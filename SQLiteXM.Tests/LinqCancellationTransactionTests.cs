using FluentAssertions;
using SQLiteXM;

namespace SQLiteXM.Tests;

[Collection("Sequential")]
public class LinqCancellationTransactionTests : TestBase
{
    [Theory]
    [InlineData("table-count")]
    [InlineData("query-count")]
    [InlineData("projected-sum")]
    [InlineData("table-foreach")]
    [InlineData("query-foreach")]
    [InlineData("table-stream")]
    [InlineData("query-stream")]
    [InlineData("table-dictionary")]
    [InlineData("query-dictionary")]
    [InlineData("table-dictionary-element")]
    [InlineData("query-dictionary-element")]
    [InlineData("table-lookup")]
    [InlineData("query-lookup")]
    [InlineData("table-lookup-element")]
    [InlineData("query-lookup-element")]
    [InlineData("table-until")]
    [InlineData("query-until")]
    public async Task CancelledLinqRead_FaultsTransactionAndRollsBackEarlierWrite(string operation)
    {
        await InitializeSqliteXMAsync();
        string name = $"CancelledLinq_{Guid.NewGuid():N}";
        bool faulted;
        bool cancelled = false;

        await using (SxmTransaction ctx = new SxmTransaction(TestDatabaseName))
        {
            await ctx.InsertAsync(new SimpleEntity { Name = name, Age = 17 });
            SxmTable<SimpleEntity> table = ctx.GetTable<SimpleEntity>();
            IQueryable<SimpleEntity> query = table.Where(entity => entity.Name == name);
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            try
            {
                await ExecuteCancelledReadAsync(operation, table, query, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            faulted = ctx.IsFaulted;
        }

        bool persisted;
        await using (SxmTransaction verify = new SxmTransaction(TestDatabaseName))
        {
            IQueryable<SimpleEntity> rows = verify.GetTable<SimpleEntity>().Where(entity => entity.Name == name);
            persisted = await rows.AnyAsync();
            if (persisted)
            {
                await rows.DeleteAsync();
            }
        }

        cancelled.Should().BeTrue("the cancelled LINQ operation must report cancellation");
        faulted.Should().BeTrue("a cancelled database operation must fault its transaction");
        persisted.Should().BeFalse("disposing a faulted transaction must roll back earlier writes");
    }

    private static async Task ExecuteCancelledReadAsync(string operation, SxmTable<SimpleEntity> table, IQueryable<SimpleEntity> query, CancellationToken token)
    {
        switch (operation)
        {
            case "table-count":
                await table.LongCountAsync(entity => entity.Age > 0, token);
                break;
            case "query-count":
                await query.LongCountAsync(entity => entity.Age > 0, token);
                break;
            case "projected-sum":
                await query.Select(entity => entity.Age).SumAsync(token);
                break;
            case "table-foreach":
                await table.ForEachAsync(entity => { }, token);
                break;
            case "query-foreach":
                await query.ForEachAsync(entity => { }, token);
                break;
            case "table-stream":
                await foreach (SimpleEntity entity in table.AsAsyncEnumerable().WithCancellation(token))
                {
                    _ = entity;
                }
                break;
            case "query-stream":
                await foreach (SimpleEntity entity in query.AsAsyncEnumerable().WithCancellation(token))
                {
                    _ = entity;
                }
                break;
            case "table-dictionary":
                await table.ToDictionaryAsync(entity => entity.Age, EqualityComparer<int>.Default, token);
                break;
            case "query-dictionary":
                await query.ToDictionaryAsync(entity => entity.Age, EqualityComparer<int>.Default, token);
                break;
            case "table-dictionary-element":
                await table.ToDictionaryAsync(entity => entity.Age, entity => entity.Name!, EqualityComparer<int>.Default, token);
                break;
            case "query-dictionary-element":
                await query.ToDictionaryAsync(entity => entity.Age, entity => entity.Name!, EqualityComparer<int>.Default, token);
                break;
            case "table-lookup":
                await table.ToLookupAsync(entity => entity.Age, EqualityComparer<int>.Default, token);
                break;
            case "query-lookup":
                await query.ToLookupAsync(entity => entity.Age, EqualityComparer<int>.Default, token);
                break;
            case "table-lookup-element":
                await table.ToLookupAsync(entity => entity.Age, entity => entity.Name!, EqualityComparer<int>.Default, token);
                break;
            case "query-lookup-element":
                await query.ToLookupAsync(entity => entity.Age, entity => entity.Name!, EqualityComparer<int>.Default, token);
                break;
            case "table-until":
                await table.ForEachUntilAsync(entity => false, token);
                break;
            case "query-until":
                await query.ForEachUntilAsync(entity => false, token);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown LINQ operation.");
        }
    }
}
