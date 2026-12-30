using SQLiteXM;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Xunit;

namespace SQLiteXM.Tests;

/// <summary>
/// Performance and scale validation tests for multi-database support.
/// These tests validate that the multi-database architecture performs well
/// with larger datasets and under concurrent load.
/// </summary>
/// <remarks>
/// Runs in the "MultiDatabase" collection because these tests call
/// <c>SxmDatabase.ResetForTestingAsync()</c>, which mutates process-wide state. They must be
/// serialized against the other multi-database tests that do the same.
/// To exclude from quick test runs: dotnet test --filter "Category!=Performance"
/// To run only performance tests: dotnet test --filter "Category=Performance"
/// </remarks>
[Collection("MultiDatabase")]
[Trait("Category", "Performance")]
public class MultiDatabasePerformanceTests : IDisposable
{
    private static readonly string TestFolder;
    private readonly string _testStatementsPath;
    private readonly string _testId;
    private readonly string _testDbFolder;
    private bool _disposed = false;

    static MultiDatabasePerformanceTests()
    {
        TestFolder = Path.Combine(TestBase.TestRootFolder, "MultiDatabasePerformance");
        Directory.CreateDirectory(TestFolder);
    }

    public MultiDatabasePerformanceTests()
    {
        _testId = Guid.NewGuid().ToString("N");
        _testStatementsPath = Path.Combine(TestFolder, $"statements_{_testId}.json");
        _testDbFolder = Path.Combine(TestFolder, _testId);
        Directory.CreateDirectory(_testDbFolder);
    }

    public void Dispose()
    {
        if (_disposed) return;

#if !KEEP_PERF_TEST_FILES
        try
        {
            if (File.Exists(_testStatementsPath))
                File.Delete(_testStatementsPath);

            if (Directory.Exists(_testDbFolder))
            {
                Directory.Delete(_testDbFolder, true);
            }
        }
        catch { }
#else
        Console.WriteLine($"Performance test files preserved at: {_testDbFolder}");
        Console.WriteLine($"Test ID: {_testId}");
#endif

        // CRITICAL: Reset SQLiteXM state so subsequent tests work correctly
        try
        {
            SxmDatabase.ResetForTestingAsync().GetAwaiter().GetResult();
            // Re-initialize with the standard test configuration from TestBase
            var initOptions = new SxmDatabaseOptions
            {
                DatabaseFolderOverride = Path.Combine(TestBase.TestRootFolder, "test_database")
            };
            var testStatementsPath = Path.Combine(initOptions.DatabaseFolderOverride, "statements.json");
            using var stream = File.OpenRead(testStatementsPath);
            SxmDatabase.InitializeAsync(stream, initOptions).GetAwaiter().GetResult();

            // Re-register standard test entities
            SxmDatabase.RegisterEntitiesAsync(
                typeof(SimpleEntity),
                typeof(AllTypesEntity),
                typeof(TimeTypeTextEntity),
                typeof(ExplicitColumnEntity),
                typeof(IndexedEntity),
                typeof(ParentEntity),
                typeof(ChildEntity),
                typeof(TriggerEntity),
                typeof(RequiredFieldEntity)
            ).GetAwaiter().GetResult();
        }
        catch { }

        _disposed = true;
    }

    private void CreateMultiDatabaseSqlStatements()
    {
        var json = @"{
  ""version"": 1,
  ""databases"": [
    {
      ""database"": ""products"",
      ""isDefault"": true
    },
    {
      ""database"": ""orders"",
      ""isDefault"": false
    },
    {
      ""database"": ""audit"",
      ""isDefault"": false
    }
  ]
}";
        File.WriteAllText(_testStatementsPath, json);
    }

    #region Bulk Insert Performance Tests

    [Fact]
    public async Task TransactedInsert_10000Products_CompletesInReasonableTime()
    {
        CreateMultiDatabaseSqlStatements();
        SxmDatabaseOptions options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using FileStream stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        List<Product> products = new List<Product>(10_000);
        for (int i = 0; i < 10_000; i++)
        {
            products.Add(new Product
            {
                Name = $"Product {i}",
                Price = i * 1.5m,
                InStock = i % 2 == 0
            });
        }

        SxmConnection connection = new SxmConnection("products", shared: false);
        await using (SxmTransaction transaction = await SxmTransaction.CreateAsync(connection))
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            foreach (Product product in products)
            {
                await product.SaveAsync();
            }
            await transaction.CommitTransactionAsync();
            stopwatch.Stop();

            Console.WriteLine($"10,000 transacted inserts completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
            Assert.True(stopwatch.Elapsed.TotalSeconds < 60,
                $"10K inserts took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <60s)");
        }

        await using (SxmTransaction context = new SxmTransaction("products"))
        {
            int count = context.GetTable<Product>().Count();
            Assert.Equal(10_000, count);
        }
    }

    [Fact]
    public async Task BulkInsert_10000Products_ReportsElapsedTime()
    {
        CreateMultiDatabaseSqlStatements();
        SxmDatabaseOptions options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using FileStream stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        List<Product> products = new List<Product>(10_000);
        for (int i = 0; i < 10_000; i++)
        {
            products.Add(new Product
            {
                Name = $"Product {i}",
                Price = i * 1.5m,
                InStock = i % 2 == 0
            });
        }

        SxmConnection connection = new SxmConnection("products", shared: false);
        await using (SxmTransaction transaction = await SxmTransaction.CreateAsync(connection))
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            int inserted = await transaction.BulkInsertAsync(products);
            await transaction.CommitTransactionAsync();
            stopwatch.Stop();

            Console.WriteLine($"10,000 bulk inserts completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
            Assert.Equal(10_000, inserted);
            Assert.True(stopwatch.Elapsed.TotalSeconds < 60,
                $"10K bulk inserts took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <60s)");
        }

        await using (SxmTransaction context = new SxmTransaction("products"))
        {
            int count = context.GetTable<Product>().Count();
            Assert.Equal(10_000, count);
        }
    }

    [Fact]
    public async Task BulkInsert_AcrossMultipleDatabases_PerformsWell()
    {
        // Arrange
        CreateMultiDatabaseSqlStatements();
        var options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using var stream2 = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream2, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product), typeof(Order), typeof(AuditLog));

        var stopwatch = Stopwatch.StartNew();

        // Act - Insert 5,000 entities into each of 3 databases (15,000 total) using sequential transactions
        // Products database
        var productConnection = new SxmConnection("products", shared: false);
        await using (var productTransaction = await SxmTransaction.CreateAsync(productConnection))
        {
            for (int i = 0; i < 5_000; i++)
            {
                await new Product { Name = $"Product {i}", Price = i, InStock = true }.SaveAsync();
            }
            await productTransaction.CommitTransactionAsync();
        }

        // Orders database
        var orderConnection = new SxmConnection("orders", shared: false);
        await using (var orderTransaction = await SxmTransaction.CreateAsync(orderConnection))
        {
            for (int i = 0; i < 5_000; i++)
            {
                await new Order { CustomerName = $"Customer {i}", Total = i * 10, IsPaid = true }.SaveAsync();
            }
            await orderTransaction.CommitTransactionAsync();
        }

        // Audit database
        var auditConnection = new SxmConnection("audit", shared: false);
        await using (var auditTransaction = await SxmTransaction.CreateAsync(auditConnection))
        {
            for (int i = 0; i < 5_000; i++)
            {
                await new AuditLog { Action = $"Action {i}", Timestamp = DateTime.Now }.SaveAsync();
            }
            await auditTransaction.CommitTransactionAsync();
        }

        stopwatch.Stop();

        // Assert - Should complete in under 90 seconds (3 databases)
        Console.WriteLine($"15,000 inserts across 3 databases completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
        Assert.True(stopwatch.Elapsed.TotalSeconds < 90,
            $"15K inserts across 3 DBs took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <90s)");

        // Verify counts
        using (var productContext = new SxmTransaction("products"))
        {
            Assert.Equal(5_000, productContext.GetTable<Product>().Count());
        }
        using (var orderContext = new SxmTransaction("orders"))
        {
            Assert.Equal(5_000, orderContext.GetTable<Order>().Count());
        }
        using (var auditContext = new SxmTransaction("audit"))
        {
            Assert.Equal(5_000, auditContext.GetTable<AuditLog>().Count());
        }
    }

    #endregion

    #region Query Performance Tests

    [Fact]
    public async Task Query_LargeDataset_50KRecords_PerformsEfficiently()
    {
        CreateMultiDatabaseSqlStatements();
        SxmDatabaseOptions options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using FileStream stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        SxmConnection connection = new SxmConnection("products", shared: false);
        await using (SxmTransaction transaction = await SxmTransaction.CreateAsync(connection))
        {
            for (int i = 0; i < 50_000; i++)
            {
                await new Product
                {
                    Name = $"Product {i}",
                    Price = i % 1000,
                    InStock = i % 3 == 0
                }.SaveAsync();
            }
            await transaction.CommitTransactionAsync();
        }

        await using (SxmTransaction context = new SxmTransaction("products"))
        {
            IQueryable<Product> query = context.GetTable<Product>()
                .Where(p => p.Price > 500 && p.InStock)
                .OrderBy(p => p.Price)
                .Take(100);

            Stopwatch stopwatch = Stopwatch.StartNew();
            List<Product> results = query.ToList();
            stopwatch.Stop();

            Assert.True(results.Count > 0);
            Assert.True(results.Count <= 100);
            Console.WriteLine($"Indexed query of 50K records completed in {stopwatch.Elapsed.TotalMilliseconds:F0}ms");
            Assert.True(stopwatch.Elapsed.TotalSeconds < 5,
                $"Query took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <5s)");
        }
    }

    [Fact]
    public async Task Query_ComplexLinq_LargeDataset_PerformsWell()
    {
        CreateMultiDatabaseSqlStatements();
        SxmDatabaseOptions options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using FileStream stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        for (int i = 0; i < 20_000; i++)
        {
            await new Product
            {
                Name = $"Product {i % 100}",
                Price = (i % 500) * 2.5m,
                InStock = i % 5 != 0
            }.SaveAsync();
        }

        await using (SxmTransaction context = new SxmTransaction("products"))
        {
            IQueryable<Product> query = context.GetTable<Product>()
                .Where(p => p.InStock && p.Price >= 100 && p.Price <= 800)
                .OrderByDescending(p => p.Price)
                .ThenBy(p => p.Name)
                .Skip(50)
                .Take(100);

            Stopwatch stopwatch = Stopwatch.StartNew();
            List<Product> results = query.ToList();
            stopwatch.Stop();

            Assert.True(results.Count > 0);
            Assert.True(results.Count <= 100);
            Console.WriteLine($"Complex query on 20K records completed in {stopwatch.Elapsed.TotalMilliseconds:F0}ms");
            Assert.True(stopwatch.Elapsed.TotalSeconds < 5,
                $"Complex query took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <5s)");

            for (int i = 0; i < results.Count - 1; i++)
            {
                Assert.True(results[i].Price >= results[i + 1].Price ||
                           (results[i].Price == results[i + 1].Price &&
                            string.Compare(results[i].Name, results[i + 1].Name) <= 0));
            }
        }
    }

    [Fact]
    public async Task Aggregates_LargeDataset_PerformEfficiently()
    {
        // Arrange
        CreateMultiDatabaseSqlStatements();
        var options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using var stream5 = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream5, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Order));

        // Create 30K orders
        for (int i = 0; i < 30_000; i++)
        {
            await new Order
            {
                CustomerName = $"Customer {i % 1000}",
                Total = i * 5.0m,
                IsPaid = i % 4 != 0
            }.SaveAsync();
        }

        // Act - Run multiple aggregates
        var stopwatch = Stopwatch.StartNew();

        await using (var context = new SxmTransaction("orders"))
        {
            var count = context.GetTable<Order>().Count(o => o.IsPaid);
            var sum = context.GetTable<Order>().Where(o => o.IsPaid).Sum(o => o.Total);
            var average = context.GetTable<Order>().Where(o => o.IsPaid).Average(o => o.Total);
            var max = context.GetTable<Order>().Max(o => o.Total);
            var min = context.GetTable<Order>().Min(o => o.Total);

            stopwatch.Stop();

            // Assert
            Assert.True(count > 0);
            Assert.True(sum > 0);
            Assert.True(average > 0);
            Assert.True(max > min);
            Console.WriteLine($"5 aggregate operations on 30K records completed in {stopwatch.Elapsed.TotalMilliseconds:F0}ms");
            Assert.True(stopwatch.Elapsed.TotalSeconds < 5,
                $"Aggregates took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <5s)");
        }
    }

    #endregion

    #region Concurrency Tests

    [Fact]
    public async Task ConcurrentWrites_MultipleDatabases_100Operations_NoDeadlocks()
    {
        // Arrange
        CreateMultiDatabaseSqlStatements();
        SxmDatabaseOptions options = new SxmDatabaseOptions
        {
            DatabaseFolderOverride = _testDbFolder,
            BusyTimeout = 5_000
        };

        await SxmDatabase.ResetForTestingAsync();
        using FileStream stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product), typeof(Order));

        List<Product> productsToInsert = new List<Product>(50);
        List<Order> ordersToInsert = new List<Order>(50);
        for (int i = 0; i < 50; i++)
        {
            productsToInsert.Add(new Product
            {
                Name = $"Product {i}",
                Price = i * 10,
                InStock = true
            });
            ordersToInsert.Add(new Order
            {
                CustomerName = $"Customer {i}",
                Total = i * 100,
                IsPaid = true
            });
        }

        Task[] tasks = new Task[100];
        Stopwatch stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < 50; i++)
        {
            Product product = productsToInsert[i];
            Order order = ordersToInsert[i];
            tasks[i * 2] = Task.Run(() => product.SaveAsync());
            tasks[i * 2 + 1] = Task.Run(() => order.SaveAsync());
        }

        await Task.WhenAll(tasks);
        stopwatch.Stop();
        // Assert - No exceptions, completes in reasonable time
        Console.WriteLine($"100 concurrent writes completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
        Assert.True(stopwatch.Elapsed.TotalSeconds < 30,
            $"100 concurrent writes took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <30s)");

        // Verify all entities were created
        using (var productContext = new SxmTransaction("products"))
        {
            var products = productContext.GetTable<Product>().ToList();
            Assert.Equal(50, products.Count);
            Assert.Equal(Enumerable.Range(0, 50).Select(i => $"Product {i}").OrderBy(n => n),
                products.Select(p => p.Name).OrderBy(n => n));
            Assert.All(products, p => Assert.True(p.InStock));
        }
        using (var orderContext = new SxmTransaction("orders"))
        {
            var orders = orderContext.GetTable<Order>().ToList();
            Assert.Equal(50, orders.Count);
            Assert.Equal(Enumerable.Range(0, 50).Select(i => $"Customer {i}").OrderBy(n => n),
                orders.Select(o => o.CustomerName).OrderBy(n => n));
            Assert.All(orders, o => Assert.True(o.IsPaid));
        }
    }

    [Fact]
    public async Task ConcurrentWrites_SingleDatabase_100Transactions_ReportsElapsedTime()
    {
        CreateMultiDatabaseSqlStatements();
        SxmDatabaseOptions options = new SxmDatabaseOptions
        {
            DatabaseFolderOverride = _testDbFolder,
            BusyTimeout = 5_000
        };

        await SxmDatabase.ResetForTestingAsync();
        using FileStream stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        const int writeCount = 100;
        List<Product> productsToInsert = new List<Product>(writeCount);
        for (int i = 0; i < writeCount; i++)
        {
            productsToInsert.Add(new Product
            {
                Name = $"SingleDatabaseProduct {i}",
                Price = i,
                InStock = true
            });
        }

        TaskCompletionSource<bool> startSignal = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Task[] writers = new Task[writeCount];
        for (int i = 0; i < writeCount; i++)
        {
            Product product = productsToInsert[i];
            writers[i] = Task.Run(async () =>
            {
                await startSignal.Task;
                SxmConnection connection = new SxmConnection("products", shared: false);
                await using SxmTransaction transaction = await SxmTransaction.CreateAsync(connection);
                await product.SaveAsync();
                await transaction.CommitTransactionAsync();
            });
        }

        Stopwatch stopwatch = Stopwatch.StartNew();
        startSignal.SetResult(true);
        await Task.WhenAll(writers);
        stopwatch.Stop();

        Console.WriteLine($"100 concurrent writes to one database completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
        Assert.True(stopwatch.Elapsed.TotalSeconds < 30,
            $"100 same-database writes took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <30s)");

        await using (SxmTransaction context = new SxmTransaction("products"))
        {
            List<Product> persisted = context.GetTable<Product>()
                .Where(product => product.Name!.StartsWith("SingleDatabaseProduct "))
                .ToList();
            Assert.Equal(writeCount, persisted.Count);
            Assert.Equal(productsToInsert.Select(product => product.Name).OrderBy(name => name),
                persisted.Select(product => product.Name).OrderBy(name => name));
        }
    }

    [Fact]
    public async Task HighConcurrency_200SimultaneousOperations_HandlesGracefully()
    {
        // Arrange
        CreateMultiDatabaseSqlStatements();
        var options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using var stream7 = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream7, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product), typeof(Order), typeof(AuditLog));

        // Act - Simulate 200 concurrent operations across 3 databases
        var stopwatch = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, 200).Select(async i =>
        {
            // Each task does a write to one of the three databases
            if (i % 3 == 0)
            {
                await new Product { Name = $"P{i}", Price = i, InStock = true }.SaveAsync();
            }
            else if (i % 3 == 1)
            {
                await new Order { CustomerName = $"C{i}", Total = i * 5, IsPaid = true }.SaveAsync();
            }
            else
            {
                await new AuditLog { Action = $"Action{i}", Timestamp = DateTime.Now }.SaveAsync();
            }
        }).ToArray();

        await Task.WhenAll(tasks);
        stopwatch.Stop();

        // Assert
        Console.WriteLine($"200 concurrent operations across 3 databases completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
        Assert.True(stopwatch.Elapsed.TotalSeconds < 45,
            $"200 operations took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <45s)");

        // Verify correct distribution
        using (var productContext = new SxmTransaction("products"))
        {
            var productCount = productContext.GetTable<Product>().Count();
            Assert.InRange(productCount, 60, 70); // ~67 expected (200/3)
        }
    }

    [Fact]
    public async Task MixedReadWrite_HighConcurrency_PerformsWell()
    {
        // Arrange
        CreateMultiDatabaseSqlStatements();
        var options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using var stream8 = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream8, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product), typeof(Order));

        // Pre-populate with some data
        for (int i = 0; i < 100; i++)
        {
            await new Product { Name = $"InitialProduct{i}", Price = i * 5, InStock = true }.SaveAsync();
            await new Order { CustomerName = $"InitialCustomer{i}", Total = i * 10, IsPaid = true }.SaveAsync();
        }

        // Act - Simulate 100 users doing mixed read/write operations
        var stopwatch = Stopwatch.StartNew();

        var tasks = Enumerable.Range(0, 100).Select(async i =>
        {
            // Each "user" does: create product, query products, create order, query orders
            var product = new Product { Name = $"User{i}Product", Price = i * 2, InStock = true };
            await product.SaveAsync();

            using (var productContext = new SxmTransaction("products"))
            {
                var products = productContext.GetTable<Product>().Where(p => p.Price < 500).ToList();
                Assert.NotEmpty(products);
            }

            var order = new Order { CustomerName = $"User{i}", Total = i * 20, IsPaid = true };
            await order.SaveAsync();

            using (var orderContext = new SxmTransaction("orders"))
            {
                var orders = orderContext.GetTable<Order>().Where(o => o.Total > 100).ToList();
                Assert.NotEmpty(orders);
            }
        }).ToArray();

        await Task.WhenAll(tasks);
        stopwatch.Stop();

        // Assert
        Console.WriteLine($"100 concurrent users (400 operations) completed in {stopwatch.Elapsed.TotalSeconds:F2} seconds");
        Assert.True(stopwatch.Elapsed.TotalSeconds < 60,
            $"Mixed operations took {stopwatch.Elapsed.TotalSeconds:F2}s (expected <60s)");

        // Verify final counts
        using (var productContext = new SxmTransaction("products"))
        {
            Assert.Equal(200, productContext.GetTable<Product>().Count());
        }
        using (var orderContext = new SxmTransaction("orders"))
        {
            Assert.Equal(200, orderContext.GetTable<Order>().Count());
        }
    }

    #endregion

    #region Memory & Resource Tests

    [Fact]
    public async Task LongRunningOperations_1000Iterations_NoMemoryLeak()
    {
        // Arrange
        CreateMultiDatabaseSqlStatements();
        var options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using var stream9 = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream9, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        // Force GC and get baseline memory
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var initialMemory = GC.GetTotalMemory(true);

        // Act - Perform 1000 operations with contexts
        for (int i = 0; i < 1000; i++)
        {
            await new Product { Name = $"Product{i}", Price = i, InStock = true }.SaveAsync();

            await using (var context = new SxmTransaction("products"))
            {
                var products = context.GetTable<Product>().Where(p => p.InStock).ToList();
            }

            // Periodic GC to prevent false positives
            if (i % 100 == 0)
            {
                GC.Collect(0);
            }
        }

        // Force GC and measure final memory
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var finalMemory = GC.GetTotalMemory(true);

        // Assert - Memory growth should be reasonable (<100MB for 1000 operations)
        var memoryGrowthMB = (finalMemory - initialMemory) / 1024.0 / 1024.0;
        Console.WriteLine($"Memory growth after 1000 operations: {memoryGrowthMB:F2}MB");
        Assert.True(memoryGrowthMB < 100,
            $"Memory grew by {memoryGrowthMB:F2}MB (expected <100MB)");

        // Verify all operations completed
        await using (var context = new SxmTransaction("products"))
        {
            Assert.Equal(1000, context.GetTable<Product>().Count());
        }
    }

    /// <summary>
    /// Initializes the products database for the update-operation tests and seeds
    /// <paramref name="count"/> products inside a single transaction.
    /// </summary>
    /// <remarks>
    /// Seeding is deliberately transactional so that setup cost does not dominate the
    /// tests below; the behavior under measurement is the update path, not the insert path.
    /// </remarks>
    private async Task<List<Product>> InitializeProductsAsync(int count)
    {
        CreateMultiDatabaseSqlStatements();
        var options = new SxmDatabaseOptions { DatabaseFolderOverride = _testDbFolder };

        await SxmDatabase.ResetForTestingAsync();
        using var stream = File.OpenRead(_testStatementsPath);
        await SxmDatabase.InitializeAsync(stream, options);
        await SxmDatabase.RegisterEntitiesAsync(typeof(Product));

        var products = new List<Product>(count);

        await using (var seedContext = new SxmTransaction("products"))
        {
            for (int i = 0; i < count; i++)
            {
                var product = new Product
                {
                    Name = $"Product {i}",
                    Price = i,
                    InStock = false
                };
                await product.SaveAsync();
                products.Add(product);
            }
        }

        return products;
    }

    /// <summary>
    /// Correctness test for the update path over a meaningful dataset.
    /// </summary>
    /// <remarks>
    /// Deliberately contains no timing assertion. Wall-clock thresholds on this path measure
    /// host fsync latency rather than SQLiteXM behavior, so correctness is asserted here and
    /// cost characteristics are covered by the two tests that follow.
    /// </remarks>
    [Fact]
    public async Task UpdateOperations_LargeDataset_ApplyAllChanges()
    {
        // Arrange
        const int recordCount = 200;
        var products = await InitializeProductsAsync(recordCount);

        // Act - update every product
        foreach (var product in products)
        {
            product.InStock = true;
            product.Price = product.Price * 1.1m;
            await product.SaveAsync();
        }

        // Assert - every change was persisted, and no rows were duplicated
        await using var context = new SxmTransaction("products");

        Assert.Equal(recordCount, context.GetTable<Product>().Count());
        Assert.True(context.GetTable<Product>().All(p => p.InStock));

        var reloaded = context.GetTable<Product>().OrderBy(p => p.id).ToList();
        for (int i = 0; i < recordCount; i++)
        {
            Assert.Equal(i * 1.1m, reloaded[i].Price);
        }
    }

    /// <summary>
    /// Verifies that batching updates inside a single <see cref="SxmTransaction"/> is
    /// substantially cheaper than the autocommit path, where every save pays its own commit.
    /// </summary>
    /// <remarks>
    /// Asserts a <em>ratio</em> rather than an absolute duration. The ratio is independent of
    /// host disk speed, so this test is stable across machines while still failing loudly if
    /// transaction batching ever stops amortizing commits.
    /// </remarks>
    [Fact]
    public async Task UpdateOperations_TransactionBatching_OutperformsAutocommit()
    {
        // Arrange - two disjoint halves so neither measurement warms the other's rows
        const int batchSize = 150;
        var products = await InitializeProductsAsync(batchSize * 2);

        var autocommitSet = products.Take(batchSize).ToList();
        var transactionalSet = products.Skip(batchSize).Take(batchSize).ToList();

        // Act - autocommit: each SaveAsync opens its own connection and commits independently
        var autocommitWatch = Stopwatch.StartNew();
        foreach (var product in autocommitSet)
        {
            product.InStock = true;
            await product.SaveAsync();
        }
        autocommitWatch.Stop();

        // Act - transactional: one shared connection, one commit for the whole batch
        var transactionalWatch = Stopwatch.StartNew();
        await using (var context = new SxmTransaction("products"))
        {
            foreach (var product in transactionalSet)
            {
                product.InStock = true;
                await product.SaveAsync();
            }
        }
        transactionalWatch.Stop();

        // Assert
        var autocommitMs = autocommitWatch.Elapsed.TotalMilliseconds;
        var transactionalMs = transactionalWatch.Elapsed.TotalMilliseconds;
        var speedup = autocommitMs / Math.Max(transactionalMs, 0.001);

        Console.WriteLine(
            $"{batchSize} updates - autocommit: {autocommitMs:F0}ms " +
            $"({autocommitMs / batchSize:F2}ms/update), " +
            $"transactional: {transactionalMs:F0}ms " +
            $"({transactionalMs / batchSize:F2}ms/update), " +
            $"speedup: {speedup:F1}x");

        Assert.True(speedup >= 2.0,
            $"Transactional batching was only {speedup:F1}x faster than autocommit " +
            $"(expected >=2x). Commit amortization may have regressed.");

        // Both paths must still be correct
        await using var verifyContext = new SxmTransaction("products");
        Assert.True(verifyContext.GetTable<Product>().All(p => p.InStock));
    }

    /// <summary>
    /// Benchmark: reports update throughput for the autocommit and transactional paths.
    /// </summary>
    /// <remarks>
    /// This is an observation harness, not a correctness test - it has no pass/fail threshold,
    /// matching the approach used by <c>LargeSchemaInitializationBenchmarkTests</c>. Elapsed
    /// times are written to the test output so regressions can be tracked over time without
    /// making the suite sensitive to host disk latency.
    /// </remarks>
    [Fact]
    public async Task UpdateOperations_LargeDataset_ReportsThroughput()
    {
        // Arrange
        const int recordCount = 1000;
        var products = await InitializeProductsAsync(recordCount);

        // Measure - autocommit path (one commit per save)
        var autocommitWatch = Stopwatch.StartNew();
        foreach (var product in products)
        {
            product.Price = product.Price * 1.1m;
            await product.SaveAsync();
        }
        autocommitWatch.Stop();

        // Measure - transactional path (one commit for the whole batch)
        var transactionalWatch = Stopwatch.StartNew();
        await using (var context = new SxmTransaction("products"))
        {
            foreach (var product in products)
            {
                product.InStock = true;
                await product.SaveAsync();
            }
        }
        transactionalWatch.Stop();

        // Report - no assertions on duration by design
        Console.WriteLine("=== Update throughput benchmark ===");
        Console.WriteLine($"Records:       {recordCount}");
        Console.WriteLine(
            $"Autocommit:    {autocommitWatch.Elapsed.TotalSeconds:F2}s " +
            $"({autocommitWatch.Elapsed.TotalMilliseconds / recordCount:F2}ms/update, " +
            $"{recordCount / autocommitWatch.Elapsed.TotalSeconds:F0} updates/sec)");
        Console.WriteLine(
            $"Transactional: {transactionalWatch.Elapsed.TotalSeconds:F2}s " +
            $"({transactionalWatch.Elapsed.TotalMilliseconds / recordCount:F2}ms/update, " +
            $"{recordCount / transactionalWatch.Elapsed.TotalSeconds:F0} updates/sec)");

        // Only correctness is asserted
        await using var verifyContext = new SxmTransaction("products");
        Assert.Equal(recordCount, verifyContext.GetTable<Product>().Count());
    }

    #endregion

    #region Test Entity Classes

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
    [Table(IsColumnAttributeRequired = false, Database = "products")]
    public class Product : SxmEntity
    {
        public string? Name { get; set; }
        [Index]
        public decimal Price { get; set; }
        public bool InStock { get; set; }
    }

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
    [Table(IsColumnAttributeRequired = false, Database = "orders")]
    public class Order : SxmEntity
    {
        public string? CustomerName { get; set; }
        public decimal Total { get; set; }
        public bool IsPaid { get; set; }
    }

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)]
    [Table(IsColumnAttributeRequired = false, Database = "audit")]
    public class AuditLog : SxmEntity
    {
        public string? Action { get; set; }
        public DateTime Timestamp { get; set; }
    }

    #endregion
}
