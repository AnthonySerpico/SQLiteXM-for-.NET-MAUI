using QueryGalleryDemo.Examples;
using QueryGalleryDemo.Models;
using SQLiteXM;

namespace QueryGalleryDemo.Examples.SelectorFreeLinq;

[QueryExample(
    id: "sfl_1",
    name: "Selector-Free Average and Sum",
    description: "Aggregate a projected numeric query without passing another selector",
    category: QueryCategory.SelectorFreeLinq,
    type: QueryType.Linq,
    explanation: """
**How It Works:**
1. Project Track.Milliseconds as an IQueryable<long>
2. Call SumAsync() and AverageAsync() directly on the projected query
3. Call MinAsync() and MaxAsync() on the same query
4. Convert the results to a readable duration summary

**Key Concepts:**
- Selector-free overloads operate on an already-projected numeric query
- Supported numeric families include int, long, float, double, and decimal
- MinAsync and MaxAsync are translated to database aggregates
""")]
internal sealed class Sfl1Example : IQueryExampleRunner
{
    public async Task<object> RunAsync()
    {
        await using SxmTransaction ctx = new SxmTransaction("Chinook");

        SxmTable<Track> tracks = ctx.GetTable<Track>();
        IQueryable<long> durationsMs = tracks.Select(t => (long)t.Milliseconds);

        long totalDurationMs = await durationsMs.SumAsync();
        double averageDurationMs = await durationsMs.AverageAsync();
        long? shortestDurationMs = await durationsMs.MinAsync();
        long? longestDurationMs = await durationsMs.MaxAsync();

        var summary = new
        {
            TotalDurationMinutes = totalDurationMs / 1000.0 / 60.0,
            AverageDurationSeconds = averageDurationMs / 1000.0,
            ShortestDurationSeconds = shortestDurationMs / 1000.0,
            LongestDurationSeconds = longestDurationMs / 1000.0
        };

        return new[] { summary };
    }
}

[QueryExample(
    id: "sfl_2",
    name: "Nullable Selector-Free Aggregates",
    description: "Use selector-free aggregates with nullable numeric projections",
    category: QueryCategory.SelectorFreeLinq,
    type: QueryType.Linq,
    explanation: """
**How It Works:**
1. Project nullable track durations and prices
2. Call SumAsync() and AverageAsync() without selectors
3. Call MinAsync() and MaxAsync() on a nullable integer sequence
4. Return nullable results directly so an empty or all-null sequence is represented by null

**Key Concepts:**
- Nullable overloads exist for every supported numeric aggregate type
- AverageAsync, SumAsync, MinAsync, and MaxAsync return nullable results when appropriate
- Nullable aggregates return null when there are no non-null values
""")]
internal sealed class Sfl2Example : IQueryExampleRunner
{
    public async Task<object> RunAsync()
    {
        await using SxmTransaction ctx = new SxmTransaction("Chinook");

        SxmTable<Track> tracks = ctx.GetTable<Track>();
        IQueryable<int?> nullableDurations = tracks.Select(t => (int?)t.Milliseconds);
        IQueryable<decimal?> nullablePrices = tracks.Select(t => (decimal?)t.UnitPrice);

        int? totalDurationMs = await nullableDurations.SumAsync();
        double? averageDurationMs = await nullableDurations.AverageAsync();
        int? shortestDurationMs = await nullableDurations.MinAsync();
        int? longestDurationMs = await nullableDurations.MaxAsync();
        decimal? averagePrice = await nullablePrices.AverageAsync();

        var summary = new
        {
            TotalDurationMinutes = totalDurationMs / 1000.0 / 60.0,
            AverageDurationSeconds = averageDurationMs / 1000.0,
            ShortestDurationSeconds = shortestDurationMs / 1000.0,
            LongestDurationSeconds = longestDurationMs / 1000.0,
            AveragePrice = averagePrice
        };

        return new[] { summary };
    }
}

[QueryExample(
    id: "sfl_3",
    name: "Direct Selector Average Over Int and Long",
    description: "Use the direct AverageAsync selector overloads for int and long values",
    category: QueryCategory.SelectorFreeLinq,
    type: QueryType.Linq,
    explanation: """
**How It Works:**
1. Call AverageAsync with an int property directly on SxmTable<T>
2. Cast the same property to long and use the long overload
3. Filter the table and call the forwarding IQueryable overload
4. Compare the resulting averages

**Key Concepts:**
- int and long columns have direct AverageAsync(selector) overloads
- The direct form avoids writing Select(...).AverageAsync()
- The IQueryable overload keeps the same fluent pattern after filtering
""")]
internal sealed class Sfl3Example : IQueryExampleRunner
{
    public async Task<object> RunAsync()
    {
        await using SxmTransaction ctx = new SxmTransaction("Chinook");

        SxmTable<Track> tracks = ctx.GetTable<Track>();
        double averageMilliseconds = await tracks.AverageAsync(t => t.Milliseconds);
        double averageMillisecondsAsLong = await tracks.AverageAsync(t => (long)t.Milliseconds);
        double filteredAverageMilliseconds = await tracks
            .Where(t => t.UnitPrice >= 1.5m)
            .AverageAsync(t => t.Milliseconds);

        var summary = new
        {
            AverageMilliseconds = averageMilliseconds,
            AverageMillisecondsAsLong = averageMillisecondsAsLong,
            PremiumTrackAverageMilliseconds = filteredAverageMilliseconds
        };

        return new[] { summary };
    }
}

[QueryExample(
    id: "sfl_4",
    name: "Streaming Rows with AsAsyncEnumerable",
    description: "Process matching rows without materializing the full result set",
    category: QueryCategory.SelectorFreeLinq,
    type: QueryType.Linq,
    explanation: """
**How It Works:**
1. Filter premium tracks in the database
2. AsAsyncEnumerable exposes the query as an asynchronous stream
3. await foreach processes each row as it arrives
4. Accumulate a count and total without first creating a List<Track>

**Key Concepts:**
- AsAsyncEnumerable streams rows asynchronously
- Streaming avoids materializing the complete result set before processing begins
- The query remains inside the active SxmTransaction
""")]
internal sealed class Sfl4Example : IQueryExampleRunner
{
    public async Task<object> RunAsync()
    {
        await using SxmTransaction ctx = new SxmTransaction("Chinook");

        SxmTable<Track> tracks = ctx.GetTable<Track>();
        int streamedCount = 0;
        decimal streamedTotal = 0m;

        await foreach (Track track in tracks
            .Where(t => t.UnitPrice >= 1.5m)
            .AsAsyncEnumerable())
        {
            streamedCount++;
            streamedTotal += track.UnitPrice;
        }

        var summary = new
        {
            StreamedCount = streamedCount,
            StreamedTotalPrice = streamedTotal
        };

        return new[] { summary };
    }
}

[QueryExample(
    id: "sfl_5",
    name: "ForEachAsync and LongCountAsync",
    description: "Run an action for each row and count matches as a 64-bit value",
    category: QueryCategory.SelectorFreeLinq,
    type: QueryType.Linq,
    explanation: """
**How It Works:**
1. LongCountAsync counts matching rows as a 64-bit integer
2. Order and limit a second query for a small display sample
3. ForEachAsync invokes a synchronous action for every matching row
4. Return the count and collected names together

**Key Concepts:**
- LongCountAsync is useful when a result may exceed Int32.MaxValue
- ForEachAsync is a concise alternative to an await foreach loop
- Both methods accept an optional CancellationToken
""")]
internal sealed class Sfl5Example : IQueryExampleRunner
{
    public async Task<object> RunAsync()
    {
        await using SxmTransaction ctx = new SxmTransaction("Chinook");

        SxmTable<Track> tracks = ctx.GetTable<Track>();
        long premiumTrackCount = await tracks.LongCountAsync(t => t.UnitPrice >= 1.5m);

        List<string> sampleNames = new List<string>();
        await tracks
            .Where(t => t.UnitPrice >= 1.5m)
            .OrderBy(t => t.Name)
            .Take(10)
            .ForEachAsync(t => sampleNames.Add(t.Name));

        var summary = new
        {
            PremiumTrackCount = premiumTrackCount,
            SampleNames = string.Join(", ", sampleNames)
        };

        return new[] { summary };
    }
}
