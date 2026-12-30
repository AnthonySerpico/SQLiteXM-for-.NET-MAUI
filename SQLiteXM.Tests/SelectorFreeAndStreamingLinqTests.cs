using FluentAssertions;
using SQLiteXM;
using System.Linq.Expressions;

namespace SQLiteXM.Tests;

/// <summary>
/// Tests for the selector-free, streaming, and predicate async LINQ extensions
/// documented in Docs/linq-queries.md.
/// </summary>
[Collection("Sequential")]
public class SelectorFreeAndStreamingLinqTests : TestBase
{
    private static string NewPrefix()
    {
        return $"NewLinq_{Guid.NewGuid().ToString("N")[..8]}";
    }

    [Fact]
    public async Task SelectorFreeAggregations_NumericProjections_ReturnExpectedValues()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.InsertAsync(new AllTypesEntity { StringValue = $"{prefix}_1", IntValue = 1, LongValue = 10, FloatValue = 1.5f, DoubleValue = 2.5, DecimalValue = 1.25m });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = $"{prefix}_2", IntValue = 2, LongValue = 20, FloatValue = 2.5f, DoubleValue = 3.5, DecimalValue = 2.25m });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = $"{prefix}_3", IntValue = 3, LongValue = 30, FloatValue = 3.5f, DoubleValue = 4.5, DecimalValue = 3.25m });

        IQueryable<AllTypesEntity> query = ctx.GetTable<AllTypesEntity>()
            .Where(entity => entity.StringValue!.StartsWith(prefix));

        IQueryable<int> intValues = query.Select(entity => entity.IntValue);
        IQueryable<long> longValues = query.Select(entity => entity.LongValue);
        IQueryable<float> floatValues = query.Select(entity => entity.FloatValue);
        IQueryable<double> doubleValues = query.Select(entity => entity.DoubleValue);
        IQueryable<decimal> decimalValues = query.Select(entity => entity.DecimalValue);

        (await intValues.SumAsync()).Should().Be(6);
        (await longValues.SumAsync()).Should().Be(60L);
        (await floatValues.SumAsync()).Should().BeApproximately(7.5f, 0.001f);
        (await doubleValues.SumAsync()).Should().BeApproximately(10.5, 0.0001);
        (await decimalValues.SumAsync()).Should().Be(6.75m);

        (await intValues.AverageAsync()).Should().Be(2.0);
        (await longValues.AverageAsync()).Should().Be(20.0);
        (await floatValues.AverageAsync()).Should().BeApproximately(2.5f, 0.001f);
        (await doubleValues.AverageAsync()).Should().BeApproximately(3.5, 0.0001);
        (await decimalValues.AverageAsync()).Should().Be(2.25m);

        (await intValues.MinAsync()).Should().Be(1);
        (await intValues.MaxAsync()).Should().Be(3);
        (await doubleValues.MinAsync()).Should().Be(2.5);
        (await doubleValues.MaxAsync()).Should().Be(4.5);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAggregations_NullableProjections_IgnoreNulls()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 4, NullableLong = 40, NullableFloat = 1.5f, NullableDouble = 2.5, NullableDecimal = 1.5m });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 6, NullableLong = 60, NullableFloat = 2.5f, NullableDouble = 3.5, NullableDecimal = 2.5m });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix });

        IQueryable<NullTestEntity> query = ctx.GetTable<NullTestEntity>()
            .Where(entity => entity.StringValue == prefix);

        IQueryable<int?> intValues = query.Select(entity => entity.NullableInt);
        IQueryable<long?> longValues = query.Select(entity => entity.NullableLong);
        IQueryable<float?> floatValues = query.Select(entity => entity.NullableFloat);
        IQueryable<double?> doubleValues = query.Select(entity => entity.NullableDouble);
        IQueryable<decimal?> decimalValues = query.Select(entity => entity.NullableDecimal);

        (await intValues.SumAsync()).Should().Be(10);
        (await longValues.SumAsync()).Should().Be(100L);
        (await floatValues.SumAsync()).Should().BeApproximately(4.0f, 0.001f);
        (await doubleValues.SumAsync()).Should().BeApproximately(6.0, 0.0001);
        (await decimalValues.SumAsync()).Should().Be(4.0m);

        (await intValues.AverageAsync()).Should().Be(5.0);
        (await longValues.AverageAsync()).Should().Be(50.0);
        (await floatValues.AverageAsync()).Should().BeApproximately(2.0f, 0.001f);
        (await doubleValues.AverageAsync()).Should().BeApproximately(3.0, 0.0001);
        (await decimalValues.AverageAsync()).Should().Be(2.0m);

        (await intValues.MinAsync()).Should().Be(4);
        (await intValues.MaxAsync()).Should().Be(6);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAggregations_AllNullValues_ReturnNull()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix });

        IQueryable<double?> doubleValues = ctx.GetTable<NullTestEntity>()
            .Where(entity => entity.StringValue == prefix)
            .Select(entity => entity.NullableDouble);
        IQueryable<decimal?> decimalValues = ctx.GetTable<NullTestEntity>()
            .Where(entity => entity.StringValue == prefix)
            .Select(entity => entity.NullableDecimal);

        (await doubleValues.AverageAsync()).Should().BeNull();
        (await doubleValues.MinAsync()).Should().BeNull();
        (await doubleValues.MaxAsync()).Should().BeNull();
        (await decimalValues.AverageAsync()).Should().BeNull();

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task AverageAsync_DirectIntAndLongSelectors_ReturnExpectedAverages()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<AllTypesEntity>().DeleteAsync();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 10, LongValue = 100 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 20, LongValue = 300 });

        SxmTable<AllTypesEntity> table = ctx.GetTable<AllTypesEntity>();

        IQueryable<AllTypesEntity> query = ctx.GetTable<AllTypesEntity>()
            .Where(entity => entity.StringValue == prefix);

        (await table.AverageAsync(entity => entity.IntValue)).Should().Be(15.0);
        (await table.AverageAsync(entity => entity.LongValue)).Should().Be(200.0);
        (await query.AverageAsync(entity => entity.IntValue)).Should().Be(15.0);
        (await query.AverageAsync(entity => entity.LongValue)).Should().Be(200.0);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task PredicateOverloadsAndLongCountAsync_ReturnExpectedResults()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_A", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_B", Age = 20 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();

        (await table.FirstAsync(entity => entity.Name == $"{prefix}_A")).Age.Should().Be(10);
        (await table.FirstOrDefaultAsync(entity => entity.Name == $"missing_{prefix}")).Should().BeNull();
        (await table.SingleAsync(entity => entity.Name == $"{prefix}_B")).Age.Should().Be(20);
        (await table.SingleOrDefaultAsync(entity => entity.Name == $"missing_{prefix}")).Should().BeNull();
        (await table.AnyAsync(entity => entity.Name!.StartsWith(prefix))).Should().BeTrue();
        (await table.CountAsync(entity => entity.Name!.StartsWith(prefix))).Should().Be(2);
        (await table.LongCountAsync(entity => entity.Name!.StartsWith(prefix))).Should().Be(2L);

        IQueryable<SimpleEntity> query = table.Where(entity => entity.Name!.StartsWith(prefix));
        (await query.CountAsync(entity => entity.Age >= 20)).Should().Be(1);
        (await query.LongCountAsync(entity => entity.Age >= 10)).Should().Be(2L);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task AsAsyncEnumerable_TableAndQueryable_StreamsMatchingRows()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_A", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_B", Age = 20 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        List<string> tableNames = new List<string>();
        await foreach (SimpleEntity entity in table.AsAsyncEnumerable())
        {
            tableNames.Add(entity.Name!);
        }

        List<string> queryNames = new List<string>();
        IQueryable<SimpleEntity> query = table.Where(candidate => candidate.Name!.StartsWith(prefix));
        await foreach (SimpleEntity entity in query.AsAsyncEnumerable())
        {
            queryNames.Add(entity.Name!);
        }

        tableNames.Should().BeEquivalentTo($"{prefix}_A", $"{prefix}_B");
        queryNames.Should().BeEquivalentTo($"{prefix}_A", $"{prefix}_B");

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task ForEachAsync_TableAndQueryable_ExecuteForMatchingRows()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_A", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_B", Age = 20 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        List<string> tableNames = new List<string>();
        await table.ForEachAsync(entity => tableNames.Add(entity.Name!));

        List<string> queryNames = new List<string>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Name!.StartsWith(prefix));
        await query.ForEachAsync(entity => queryNames.Add(entity.Name!));

        tableNames.Should().BeEquivalentTo($"{prefix}_A", $"{prefix}_B");
        queryNames.Should().BeEquivalentTo($"{prefix}_A", $"{prefix}_B");

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task MissingLinqOverloads_DictionaryLookupAndUntil_ReturnExpectedResults()
    {
        await InitializeSqliteXMAsync();
        string prefix = NewPrefix();

        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_A", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_a", Age = 20 });
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_B", Age = 30 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Name!.StartsWith(prefix));

        Dictionary<int, SimpleEntity> dictionary = await query.ToDictionaryAsync(
            entity => entity.Age,
            EqualityComparer<int>.Default);
        dictionary.Count.Should().Be(3);

        ILookup<string, string> lookup = await query.ToLookupAsync(
            entity => entity.Name!.Substring(prefix.Length),
            entity => entity.Name!,
            StringComparer.OrdinalIgnoreCase);
        lookup["_A"].Count().Should().Be(2);

        int visits = 0;
        await query.ForEachUntilAsync(entity =>
        {
            visits++;
            return false;
        });
        visits.Should().Be(1);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task ComparerDictionaryOverloads_AllTableAndQueryableVariants_ReturnExpectedValues()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();

        await ctx.InsertAsync(new SimpleEntity { Name = "Alpha", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = "Beta", Age = 20 });
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 10);

        Dictionary<string, SimpleEntity> tableKeyOnly = await table.ToDictionaryAsync(
            entity => entity.Name!, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string?> tableElement = await table.ToDictionaryAsync(
            entity => entity.Name!, entity => entity.Name, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, SimpleEntity> queryKeyOnly = await query.ToDictionaryAsync(
            entity => entity.Name!, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string?> queryElement = await query.ToDictionaryAsync(
            entity => entity.Name!, entity => entity.Name, StringComparer.OrdinalIgnoreCase);

        tableKeyOnly["ALPHA"].Age.Should().Be(10);
        tableElement["BETA"].Should().Be("Beta");
        queryKeyOnly["alpha"].Age.Should().Be(10);
        queryElement["beta"].Should().Be("Beta");

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task ComparerDictionaryOverloads_DuplicateKeysThrowForTableAndQueryable()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();

        await ctx.InsertAsync(new SimpleEntity { Name = "Alpha", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = "alpha", Age = 20 });
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 10);

        await table.Invoking(async candidate => await candidate.ToDictionaryAsync(
            entity => entity.Name!, StringComparer.OrdinalIgnoreCase))
            .Should().ThrowAsync<ArgumentException>();
        await table.Invoking(async candidate => await candidate.ToDictionaryAsync(
            entity => entity.Name!, entity => entity.Age, StringComparer.OrdinalIgnoreCase))
            .Should().ThrowAsync<ArgumentException>();
        await query.Invoking(async candidate => await candidate.ToDictionaryAsync(
            entity => entity.Name!, StringComparer.OrdinalIgnoreCase))
            .Should().ThrowAsync<ArgumentException>();
        await query.Invoking(async candidate => await candidate.ToDictionaryAsync(
            entity => entity.Name!, entity => entity.Age, StringComparer.OrdinalIgnoreCase))
            .Should().ThrowAsync<ArgumentException>();

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task DictionaryAndLookupOverloads_NullAndEmptyInputs_HandleEdges()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 0);

        Expression<Func<SimpleEntity, string?>> nullKey = null!;
        Expression<Func<SimpleEntity, string?>> nullElement = null!;
        IEqualityComparer<string> nullComparer = null!;

        await table.Invoking(async candidate => await candidate.ToDictionaryAsync(nullKey, StringComparer.OrdinalIgnoreCase)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToDictionaryAsync(nullKey, StringComparer.OrdinalIgnoreCase)).Should().ThrowAsync<ArgumentNullException>();
        await table.Invoking(async candidate => await candidate.ToDictionaryAsync(entity => entity.Name!, nullElement, StringComparer.OrdinalIgnoreCase)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToDictionaryAsync(entity => entity.Name!, nullElement, StringComparer.OrdinalIgnoreCase)).Should().ThrowAsync<ArgumentNullException>();
        await table.Invoking(async candidate => await candidate.ToDictionaryAsync(entity => entity.Name!, nullComparer)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToDictionaryAsync(entity => entity.Name!, nullComparer)).Should().ThrowAsync<ArgumentNullException>();

        await table.Invoking(async candidate => await candidate.ToLookupAsync(nullKey)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToLookupAsync(nullKey)).Should().ThrowAsync<ArgumentNullException>();
        await table.Invoking(async candidate => await candidate.ToLookupAsync(entity => entity.Name!, nullElement)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToLookupAsync(entity => entity.Name!, nullElement)).Should().ThrowAsync<ArgumentNullException>();
        await table.Invoking(async candidate => await candidate.ToLookupAsync(entity => entity.Name!, nullComparer)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToLookupAsync(entity => entity.Name!, nullComparer)).Should().ThrowAsync<ArgumentNullException>();

        Dictionary<string, SimpleEntity> emptyDictionary = await table
            .Where(entity => entity.Name == "missing")
            .ToDictionaryAsync(entity => entity.Name!, StringComparer.OrdinalIgnoreCase);
        emptyDictionary.Should().BeEmpty();

        ILookup<string, SimpleEntity> emptyLookup = await query
            .Where(entity => entity.Name == "missing")
            .ToLookupAsync(entity => entity.Name!, StringComparer.OrdinalIgnoreCase);
        emptyLookup.Should().BeEmpty();

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task LookupOverloads_AllTableAndQueryableVariants_GroupNullAndRepeatingKeys()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();

        await ctx.InsertAsync(new SimpleEntity { Name = "Alpha", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = "alpha", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = null, Age = 30 });
        await ctx.InsertAsync(new SimpleEntity { Name = "Beta", Age = 20 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 10);

        ILookup<int, SimpleEntity> tableByAge = await table.ToLookupAsync(entity => entity.Age);
        ILookup<int, string?> tableNamesByAge = await table.ToLookupAsync(entity => entity.Age, entity => entity.Name);
        ILookup<string, SimpleEntity> tableByName = await table.ToLookupAsync(entity => entity.Name!, StringComparer.OrdinalIgnoreCase);
        ILookup<string, string?> tableNamesByName = await table.ToLookupAsync(entity => entity.Name!, entity => entity.Name, StringComparer.OrdinalIgnoreCase);

        ILookup<int, SimpleEntity> queryByAge = await query.ToLookupAsync(entity => entity.Age);
        ILookup<int, string?> queryNamesByAge = await query.ToLookupAsync(entity => entity.Age, entity => entity.Name);
        ILookup<string, SimpleEntity> queryByName = await query.ToLookupAsync(entity => entity.Name!, StringComparer.OrdinalIgnoreCase);
        ILookup<string, string?> queryNamesByName = await query.ToLookupAsync(entity => entity.Name!, entity => entity.Name, StringComparer.OrdinalIgnoreCase);

        tableByAge[10].Count().Should().Be(2);
        tableNamesByAge[10].Should().Contain("Alpha").And.Contain("alpha");
        tableByName["ALPHA"].Count().Should().Be(2);
        tableNamesByName["alpha"].Should().Contain("Alpha").And.Contain("alpha");
        tableByName[null!].Should().ContainSingle();

        queryByAge[30].Should().ContainSingle();
        queryNamesByAge[30].Should().ContainSingle().Which.Should().BeNull();
        queryByName["BETA"].Should().ContainSingle();
        queryNamesByName["ALPHA"].Should().HaveCount(2);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task ForEachUntilAsync_TableAndQueryable_StopAtPredicateAndHandleEmptyQueries()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();

        await ctx.InsertAsync(new SimpleEntity { Name = "A", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = "B", Age = 20 });
        await ctx.InsertAsync(new SimpleEntity { Name = "C", Age = 30 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 20);

        int tableVisits = 0;
        await table.ForEachUntilAsync(entity =>
        {
            tableVisits++;
            return false;
        });
        tableVisits.Should().Be(1);

        int tableAllVisits = 0;
        await table.ForEachUntilAsync(entity =>
        {
            tableAllVisits++;
            return true;
        });
        tableAllVisits.Should().Be(3);

        int queryVisits = 0;
        await query.ForEachUntilAsync(entity =>
        {
            queryVisits++;
            return false;
        });
        queryVisits.Should().Be(1);

        int emptyVisits = 0;
        await table.Where(entity => entity.Name == "missing").ForEachUntilAsync(entity =>
        {
            emptyVisits++;
            return true;
        });
        emptyVisits.Should().Be(0);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task NullDictionaryKeyThrowsRatherThanAddingNullKey()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        await ctx.InsertAsync(new SimpleEntity { Name = null, Age = 10 });

        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age == 10);

        await table.Invoking(async candidate => await candidate.ToDictionaryAsync(
            entity => entity.Name!, EqualityComparer<string>.Default)).Should().ThrowAsync<ArgumentNullException>();
        await query.Invoking(async candidate => await candidate.ToDictionaryAsync(
            entity => entity.Name!, EqualityComparer<string>.Default)).Should().ThrowAsync<ArgumentNullException>();

        await ctx.RollbackTransactionAsync();
    }
}
