using FluentAssertions;
using SQLiteXM;
using System.Linq.Expressions;

namespace SQLiteXM.Tests;

/// <summary>
/// Failure and edge-case coverage for LINQ overloads that can reject arguments,
/// produce no rows, encounter multiple matches, or use duplicate dictionary keys.
/// </summary>
[Collection("Sequential")]
public class LinqEdgeCaseCoverageTests : TestBase
{
    [Fact]
    public async Task PredicateOverloads_NullPredicate_ThrowBeforeExecution()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 0);
        Expression<Func<SimpleEntity, bool>> nullPredicate = null!;

        Func<Task> tableFirst = () => table.FirstAsync(nullPredicate);
        Func<Task> queryCount = () => query.CountAsync(nullPredicate);
        Func<Task> tableAny = () => table.AnyAsync(nullPredicate);
        Func<Task> querySingle = () => query.SingleAsync(nullPredicate);

        await tableFirst.Should().ThrowAsync<ArgumentNullException>();
        await queryCount.Should().ThrowAsync<ArgumentNullException>();
        await tableAny.Should().ThrowAsync<ArgumentNullException>();
        await querySingle.Should().ThrowAsync<ArgumentNullException>();
        ctx.IsFaulted.Should().BeFalse();
    }

    [Fact]
    public async Task PredicateOverloads_SingleAsyncZeroMatches_ThrowsForTableAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        string prefix = $"Edge_{Guid.NewGuid():N}";
        await ctx.InsertAsync(new SimpleEntity { Name = prefix, Age = 10 });
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Name!.StartsWith(prefix));

        Func<Task> tableAct = () => table.SingleAsync(entity => entity.Name == $"missing_{prefix}");
        Func<Task> queryAct = () => query.SingleAsync(entity => entity.Age == 99);

        await tableAct.Should().ThrowAsync<InvalidOperationException>();
        await queryAct.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task PredicateOverloads_SingleAsyncMultipleMatches_ThrowsForTableAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        string prefix = $"Edge_{Guid.NewGuid():N}";
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_A", Age = 5 });
        await ctx.InsertAsync(new SimpleEntity { Name = $"{prefix}_B", Age = 5 });
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Name!.StartsWith(prefix));

        Func<Task> tableAct = () => table.SingleAsync(entity => entity.Age == 5);
        Func<Task> queryAct = () => query.SingleAsync(entity => entity.Age == 5);

        await tableAct.Should().ThrowAsync<InvalidOperationException>();
        await queryAct.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task PredicateOverloads_FirstAsyncZeroMatches_ThrowsForTableAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        string prefix = $"Edge_{Guid.NewGuid():N}";
        await ctx.InsertAsync(new SimpleEntity { Name = prefix, Age = 10 });
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Name!.StartsWith(prefix));

        Func<Task> tableAct = () => table.FirstAsync(entity => entity.Age == 99);
        Func<Task> queryAct = () => query.FirstAsync(entity => entity.Age == 99);

        await tableAct.Should().ThrowAsync<InvalidOperationException>();
        await queryAct.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task StreamingOperations_NullTableAndQuery_ThrowArgumentNullException()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        SxmTable<SimpleEntity> nullTable = null!;
        IQueryable<SimpleEntity> nullQuery = null!;

        Action tableEnumerable = () => nullTable.AsAsyncEnumerable();
        Action queryEnumerable = () => nullQuery.AsAsyncEnumerable();

        tableEnumerable.Should().Throw<ArgumentNullException>();
        queryEnumerable.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task StreamingOperations_NullActionForTableAndQuery_ThrowArgumentNullException()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 0);

        Action tableAct = () => table.ForEachAsync(null!);
        Action queryAct = () => query.ForEachAsync(null!);

        tableAct.Should().Throw<ArgumentNullException>();
        queryAct.Should().Throw<ArgumentNullException>();
        ctx.IsFaulted.Should().BeFalse();
    }

    [Fact]
    public async Task AsAsyncEnumerable_EmptyQuery_YieldsNoRows()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string missingPrefix = $"Missing_{Guid.NewGuid():N}";
        IQueryable<SimpleEntity> query = ctx.GetTable<SimpleEntity>()
            .Where(entity => entity.Name == missingPrefix);

        List<SimpleEntity> rows = new List<SimpleEntity>();
        await foreach (SimpleEntity row in query.AsAsyncEnumerable())
        {
            rows.Add(row);
        }

        rows.Should().BeEmpty();
        ctx.IsFaulted.Should().BeFalse();
    }

    [Fact]
    public async Task AsAsyncEnumerable_CancelledEnumeration_ThrowsOperationCanceledException()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        IQueryable<SimpleEntity> query = ctx.GetTable<SimpleEntity>();
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Func<Task> act = async () =>
        {
            await foreach (SimpleEntity row in query.AsAsyncEnumerable().WithCancellation(cancellation.Token))
            {
                _ = row;
            }
        };

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ForEachAsync_ActionException_PropagatesWithoutFaultingTransaction()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string prefix = $"Edge_{Guid.NewGuid():N}";
        await ctx.InsertAsync(new SimpleEntity { Name = prefix, Age = 10 });
        IQueryable<SimpleEntity> query = ctx.GetTable<SimpleEntity>()
            .Where(entity => entity.Name == prefix);

        Func<Task> act = () => query.ForEachAsync(entity => throw new InvalidOperationException("action failed"));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("action failed");
        ctx.IsFaulted.Should().BeFalse();
        await ctx.RollbackTransactionAsync();
    }

    [Fact]
    public async Task LongCountAsync_NullPredicate_ThrowsForTableAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 0);
        Expression<Func<SimpleEntity, bool>> nullPredicate = null!;

        Func<Task> tableAct = () => table.LongCountAsync(nullPredicate);
        Func<Task> queryAct = () => query.LongCountAsync(nullPredicate);

        await tableAct.Should().ThrowAsync<ArgumentNullException>();
        await queryAct.Should().ThrowAsync<ArgumentNullException>();
        ctx.IsFaulted.Should().BeFalse();
    }

    [Fact]
    public async Task LongCountAsync_CancelledToken_ThrowsForTableAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Func<Task> tableAct = () => table.LongCountAsync(cancellation.Token);
        Func<Task> queryAct = () => table.Where(entity => entity.Age >= 0).LongCountAsync(cancellation.Token);

        await tableAct.Should().ThrowAsync<OperationCanceledException>();
        await queryAct.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ToDictionaryAsync_NullSelectors_ThrowForTableAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
        IQueryable<SimpleEntity> query = table.Where(entity => entity.Age >= 0);

        Expression<Func<SimpleEntity, long>> nullKey = null!;
        Expression<Func<SimpleEntity, string?>> nullElement = null!;

        Func<Task> tableKey = () => table.ToDictionaryAsync(nullKey);
        Func<Task> queryKey = () => query.ToDictionaryAsync(nullKey);
        Func<Task> tableElement = () => table.ToDictionaryAsync(entity => entity.id, nullElement);
        Func<Task> queryElement = () => query.ToDictionaryAsync(entity => entity.id, nullElement);

        await tableKey.Should().ThrowAsync<ArgumentNullException>();
        await queryKey.Should().ThrowAsync<ArgumentNullException>();
        await tableElement.Should().ThrowAsync<ArgumentNullException>();
        await queryElement.Should().ThrowAsync<ArgumentNullException>();
        ctx.IsFaulted.Should().BeFalse();
    }

    [Fact]
    public async Task ToDictionaryAsync_DuplicateKeys_ThrowForElementSelectorAndQuery()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<SimpleEntity>().DeleteAsync();
        await ctx.InsertAsync(new SimpleEntity { Name = "A", Age = 10 });
        await ctx.InsertAsync(new SimpleEntity { Name = "B", Age = 10 });
        SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();

        Func<Task> tableAct = () => table.ToDictionaryAsync(entity => entity.Age, entity => entity.Name);
        Func<Task> queryAct = () => table.Where(entity => entity.Age == 10)
            .ToDictionaryAsync(entity => entity.Age, entity => entity.Name);

        await tableAct.Should().ThrowAsync<ArgumentException>();
        await queryAct.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task DirectAverageAsync_NullableIntAndLong_AllNullValues_ReturnNull()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        await ctx.GetTable<NullTestEntity>().DeleteAsync();
        await ctx.InsertAsync(new NullTestEntity { NullableInt = null, NullableLong = null });

        SxmTable<NullTestEntity> table = ctx.GetTable<NullTestEntity>();
        IQueryable<NullTestEntity> query = table.Where(entity => entity.NullableInt == null);

        (await table.AverageAsync(entity => entity.NullableInt)).Should().BeNull();
        (await table.AverageAsync(entity => entity.NullableLong)).Should().BeNull();
        (await query.AverageAsync(entity => entity.NullableInt)).Should().BeNull();
        (await query.AverageAsync(entity => entity.NullableLong)).Should().BeNull();
    }

    [Fact]
    public async Task DirectAverageAsync_NullableIntAndLong_EmptyQuery_ReturnNull()
    {
        await InitializeSqliteXMAsync();
        await using SxmTransaction ctx = new SxmTransaction(TestDatabaseName);
        string missingPrefix = $"Missing_{Guid.NewGuid():N}";
        IQueryable<NullTestEntity> query = ctx.GetTable<NullTestEntity>()
            .Where(entity => entity.StringValue == missingPrefix);

        (await query.AverageAsync(entity => entity.NullableInt)).Should().BeNull();
        (await query.AverageAsync(entity => entity.NullableLong)).Should().BeNull();
    }
}
