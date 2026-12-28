using FluentAssertions;
using SQLiteXM;

namespace SQLiteXM.Tests;

/// <summary>
/// Explicit overload matrix for the selector-free aggregation extensions.
/// Each numeric overload is tested independently so failures identify the exact API gap.
/// </summary>
[Collection("Sequential")]
public class SelectorFreeLinqOverloadMatrixTests : TestBase
{
    private static string NewPrefix()
    {
        return $"Overload_{Guid.NewGuid().ToString("N")[..8]}";
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_Int_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 10 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 20 });
        IQueryable<int> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.IntValue);

        (await values.AverageAsync()).Should().Be(15.0);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_NullableInt_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 10 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 30 });
        IQueryable<int?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableInt);

        (await values.AverageAsync()).Should().Be(20.0);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_Long_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, LongValue = 100 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, LongValue = 300 });
        IQueryable<long> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.LongValue);

        (await values.AverageAsync()).Should().Be(200.0);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_NullableLong_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableLong = 100 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableLong = 300 });
        IQueryable<long?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableLong);

        (await values.AverageAsync()).Should().Be(200.0);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_Float_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, FloatValue = 1.5f });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, FloatValue = 2.5f });
        IQueryable<float> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.FloatValue);

        (await values.AverageAsync()).Should().BeApproximately(2.0f, 0.001f);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_NullableFloat_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableFloat = 1.5f });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableFloat = 2.5f });
        IQueryable<float?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableFloat);

        (await values.AverageAsync()).Should().BeApproximately(2.0f, 0.001f);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_Double_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DoubleValue = 2.5 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DoubleValue = 4.5 });
        IQueryable<double> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.DoubleValue);

        (await values.AverageAsync()).Should().BeApproximately(3.5, 0.0001);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_NullableDouble_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDouble = 2.5 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDouble = 4.5 });
        IQueryable<double?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableDouble);

        (await values.AverageAsync()).Should().BeApproximately(3.5, 0.0001);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_Decimal_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DecimalValue = 1.25m });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DecimalValue = 3.25m });
        IQueryable<decimal> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.DecimalValue);

        (await values.AverageAsync()).Should().Be(2.25m);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAverageAsync_NullableDecimal_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDecimal = 1.25m });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDecimal = 3.25m });
        IQueryable<decimal?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableDecimal);

        (await values.AverageAsync()).Should().Be(2.25m);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_Int_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 10 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 20 });
        IQueryable<int> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.IntValue);

        (await values.SumAsync()).Should().Be(30);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_NullableInt_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 10 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 20 });
        IQueryable<int?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableInt);

        (await values.SumAsync()).Should().Be(30);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_Long_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, LongValue = 100 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, LongValue = 200 });
        IQueryable<long> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.LongValue);

        (await values.SumAsync()).Should().Be(300L);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_NullableLong_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableLong = 100 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableLong = 200 });
        IQueryable<long?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableLong);

        (await values.SumAsync()).Should().Be(300L);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_Float_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, FloatValue = 1.25f });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, FloatValue = 2.75f });
        IQueryable<float> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.FloatValue);

        (await values.SumAsync()).Should().BeApproximately(4.0f, 0.001f);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_NullableFloat_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableFloat = 1.25f });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableFloat = 2.75f });
        IQueryable<float?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableFloat);

        (await values.SumAsync()).Should().BeApproximately(4.0f, 0.001f);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_Double_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DoubleValue = 1.25 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DoubleValue = 2.75 });
        IQueryable<double> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.DoubleValue);

        (await values.SumAsync()).Should().BeApproximately(4.0, 0.0001);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_NullableDouble_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDouble = 1.25 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDouble = 2.75 });
        IQueryable<double?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableDouble);

        (await values.SumAsync()).Should().BeApproximately(4.0, 0.0001);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_Decimal_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DecimalValue = 1.25m });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DecimalValue = 2.75m });
        IQueryable<decimal> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.DecimalValue);

        (await values.SumAsync()).Should().Be(4.0m);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeSumAsync_NullableDecimal_ReturnsExpectedValue()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDecimal = 1.25m });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableDecimal = 2.75m });
        IQueryable<decimal?> values = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableDecimal);

        (await values.SumAsync()).Should().Be(4.0m);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeMinAsync_Generic_ReturnsMinimum()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 30 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 10 });
        IQueryable<int> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.IntValue);

        (await values.MinAsync()).Should().Be(10);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeMaxAsync_Generic_ReturnsMaximum()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 30 });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, IntValue = 10 });
        IQueryable<int> values = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.IntValue);

        (await values.MaxAsync()).Should().Be(30);
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAggregations_AllNullNullableProjections_ReturnNull()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix });

        IQueryable<int?> intValues = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableInt);
        IQueryable<long?> longValues = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableLong);
        IQueryable<float?> floatValues = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableFloat);
        IQueryable<double?> doubleValues = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableDouble);
        IQueryable<decimal?> decimalValues = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix).Select(entity => entity.NullableDecimal);

        (await intValues.SumAsync()).Should().BeNull();
        (await intValues.AverageAsync()).Should().BeNull();
        (await intValues.MinAsync()).Should().BeNull();
        (await intValues.MaxAsync()).Should().BeNull();
        (await longValues.SumAsync()).Should().BeNull();
        (await floatValues.AverageAsync()).Should().BeNull();
        (await doubleValues.AverageAsync()).Should().BeNull();
        (await decimalValues.AverageAsync()).Should().BeNull();

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAggregations_EmptyProjections_ReturnSafeDefaults()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string missingPrefix = NewPrefix();

        IQueryable<int?> intValues = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == missingPrefix).Select(entity => (int?)entity.IntValue);
        IQueryable<double?> doubleValues = ctx.GetTable<AllTypesEntity>().Where(entity => entity.StringValue == missingPrefix).Select(entity => (double?)entity.DoubleValue);

        (await intValues.SumAsync()).Should().BeNull();
        (await intValues.AverageAsync()).Should().BeNull();
        (await intValues.MinAsync()).Should().BeNull();
        (await intValues.MaxAsync()).Should().BeNull();
        (await doubleValues.SumAsync()).Should().BeNull();
        (await doubleValues.AverageAsync()).Should().BeNull();

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task DirectAverageAsync_NullableIntAndLong_SxmTableOverloads_ReturnExpectedValues()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<NullTestEntity>().DeleteAsync();
        await ctx.InsertAsync(new NullTestEntity { NullableInt = 10, NullableLong = 100 });
        await ctx.InsertAsync(new NullTestEntity { NullableInt = 30, NullableLong = 300 });

        SxmTable<NullTestEntity> table = ctx.GetTable<NullTestEntity>();

        (await table.AverageAsync(entity => entity.NullableInt)).Should().Be(20.0);
        (await table.AverageAsync(entity => entity.NullableLong)).Should().Be(200.0);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task DirectAverageAsync_NullableIntAndLong_IQueryableOverloads_ReturnExpectedValues()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 10, NullableLong = 100 });
        await ctx.InsertAsync(new NullTestEntity { StringValue = prefix, NullableInt = 30, NullableLong = 300 });

        IQueryable<NullTestEntity> query = ctx.GetTable<NullTestEntity>().Where(entity => entity.StringValue == prefix);

        (await query.AverageAsync(entity => entity.NullableInt)).Should().Be(20.0);
        (await query.AverageAsync(entity => entity.NullableLong)).Should().Be(200.0);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeDecimalMinAndMax_FallbackToInMemoryComparison()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = NewPrefix();
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DecimalValue = 9.95m });
        await ctx.InsertAsync(new AllTypesEntity { StringValue = prefix, DecimalValue = 100.25m });

        List<decimal> values = await ctx.GetTable<AllTypesEntity>()
            .Where(entity => entity.StringValue == prefix)
            .Select(entity => entity.DecimalValue)
            .ToListAsync();

        values.Min().Should().Be(9.95m);
        values.Max().Should().Be(100.25m);

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAggregations_CancelledToken_ThrowsOperationCanceledException()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        IQueryable<int> values = ctx.GetTable<AllTypesEntity>().Select(entity => entity.IntValue);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Func<Task> act = () => values.SumAsync(cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task SelectorFreeAggregations_NullQuery_ThrowsArgumentNullException()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        IQueryable<int> query = null!;

        Func<Task> sum = () => query.SumAsync();
        Func<Task> average = () => query.AverageAsync();
        Func<Task> min = () => query.MinAsync();
        Func<Task> max = () => query.MaxAsync();

        await sum.Should().ThrowAsync<ArgumentNullException>();
        await average.Should().ThrowAsync<ArgumentNullException>();
        await min.Should().ThrowAsync<ArgumentNullException>();
        await max.Should().ThrowAsync<ArgumentNullException>();

        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task StreamingOperations_CancelledForEachAsync_ThrowsOperationCanceledException()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        IQueryable<AllTypesEntity> query = ctx.GetTable<AllTypesEntity>();
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Func<Task> act = () => query.ForEachAsync(entity => { }, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
