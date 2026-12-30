using LinqToDB;
using LinqToDB.Linq;
using SQLiteXM;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

namespace SQLiteXM
{
    /// <summary>
    /// Lightweight wrapper over LinqToDB's update builder so callers that import
    /// <see cref="SQLiteXM"/> don't need to import <c>LinqToDB</c>.
    /// Bulk updates execute immediately within the context transaction.
    /// </summary>
    /// <typeparam name="T">Entity type.</typeparam>
    public sealed class SxmUpdateSet<T> where T : class
    {
        private readonly IUpdatable<T> _inner;
        private readonly SxmTransaction? _context;

        /// <summary>
        /// Creates a new wrapper around the LinqToDB update builder instance.
        /// </summary>
        /// <param name="inner">The LinqToDB update builder instance.</param>
        /// <param name="context">The SxmTransaction whose transaction the operation executes in (null for immediate LinqToDB execution).</param>
        internal SxmUpdateSet(IUpdatable<T> inner, SxmTransaction? context = null)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _context = context;
        }

        /// <summary>
        /// Applies a set operation to the underlying update builder and returns a new wrapper
        /// to continue fluent calls.
        /// </summary>
        /// <typeparam name="TProp">Property type.</typeparam>
        /// <param name="setter">Selector for the property to set.</param>
        /// <param name="value">Value to set.</param>
        /// <returns>New <see cref="SxmUpdateSet{T}"/> that wraps the updated LinqToDB builder.</returns>
        /// <para>Example: <c>SxmUpdateSet&lt;Person&gt; update = ctx.GetTable&lt;Person&gt;().Set(p =&gt; p.IsActive, true);</c></para>
        public SxmUpdateSet<T> Set<TProp>(Expression<Func<T, TProp>> setter, TProp value)
        {
            var next = _inner.Set(setter, value);
            return new SxmUpdateSet<T>(next, _context);
        }

        /// <summary>
        /// Applies a set operation using an expression as the value provider and returns
        /// a new wrapper that continues the fluent chain.
        /// </summary>
        /// <typeparam name="TProp">Property type.</typeparam>
        /// <param name="setter">Selector for the property to set.</param>
        /// <param name="expression">Expression used to compute the new value.</param>
        /// <returns>New <see cref="SxmUpdateSet{T}"/> that wraps the updated LinqToDB builder.</returns>
        /// <para>Example: <c>SxmUpdateSet&lt;Person&gt; update = ctx.GetTable&lt;Person&gt;().Set(p =&gt; p.Score, p =&gt; p.Score + 1);</c></para>
        public SxmUpdateSet<T> Set<TProp>(Expression<Func<T, TProp>> setter, Expression<Func<T, TProp>> expression)
        {
            var next = _inner.Set(setter, expression);
            return new SxmUpdateSet<T>(next, _context);
        }

        /// <summary>
        /// Executes the bulk update immediately inside the context transaction (started lazily on the
        /// first write). The transaction auto-commits when the context is disposed without errors, or
        /// can be committed early via <see cref="SxmTransaction.CommitTransactionAsync"/>.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The number of rows updated (0 when the context is faulted and the operation was skipped).</returns>
        /// <exception cref="InvalidOperationException">Thrown when no SxmTransaction is available.</exception>
        /// <para>Example: <c>int updated = await ctx.GetTable&lt;Person&gt;().Set(p =&gt; p.IsActive, false).UpdateAsync();</c></para>
        public Task<int> UpdateAsync(CancellationToken cancellationToken = default)
        {
            if (_context == null)
                throw new InvalidOperationException(
                    "Bulk update operations require a SxmTransaction. " +
                    "Use ctx.GetTable<T>() to obtain a context-aware table, then call Set().UpdateAsync(). " +
                    "Bulk updates execute within the context transaction.");

            // Execute immediately within the context transaction.
            return _context.ExecuteWriteAsync(() => _inner.UpdateAsync(cancellationToken));
        }
    }

    /// <summary>
    /// Re-exported Linq helpers in the <c>SQLiteXM</c> namespace so library consumers
    /// don't need to add <c>using LinqToDB</c>.
    /// All canonical helpers target <see cref="SxmTable{T}"/>; forwarding overloads for <see cref="IQueryable{T}"/>
    /// are provided to enable fluent chaining after Where/Select. The read-only forwarding overloads place
    /// no constraint on the element type, so they also accept projections to value types such as
    /// <c>Select(o =&gt; o.Amount)</c>.
    /// </summary>
    public static class SxmLinqExtensions
    {
        // Use DataConnection's assembly as a stable LinqToDB assembly reference.
        private static readonly Assembly _linqToDbAssembly = typeof(LinqToDB.Data.DataConnection).Assembly;

        /// <summary>
        /// Starts a LinqToDB update builder for the supplied <see cref="SxmTable{T}"/>.
        /// The update executes immediately within the context transaction when UpdateAsync is called.
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().Set(p =&gt; p.IsActive, true).UpdateAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TProp">Property type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="setter">Expression that selects the property to set.</param>
        /// <param name="value">Value to assign.</param>
        /// <returns>An update set used to continue building and execute the bulk update.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static SxmUpdateSet<T> Set<T, TProp>(this SxmTable<T> query, Expression<Func<T, TProp>> setter, TProp value)
            where T : class
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (setter == null) throw new ArgumentNullException(nameof(setter));

            // Prefer calling LinqToDB's strongly typed helper directly.
            IQueryable<T> innerQuery = query.AsInnerQueryable();

            // LinqExtensions.Set accepts IQueryable<T>, so composed queries (for example LoadWith
            // results, which are no longer ITable<T>) still produce a provider-updatable.
            var updatable = LinqToDB.LinqExtensions.Set<T, TProp>(innerQuery, setter, value);
            return new SxmUpdateSet<T>((IUpdatable<T>)updatable!, query.DataContext);
        }

        /// <summary>
        /// Starts a LinqToDB update builder for the supplied <see cref="SxmTable{T}"/> using expression value provider.
        /// The update executes immediately within the context transaction when UpdateAsync is called.
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().Set(p =&gt; p.Score, p =&gt; p.Score + 1).UpdateAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TProp">Property type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="setter">Expression that selects the property to set.</param>
        /// <param name="expression">Expression that supplies the value or computed expression.</param>
        /// <returns>An update set used to continue building and execute the bulk update.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static SxmUpdateSet<T> Set<T, TProp>(this SxmTable<T> query, Expression<Func<T, TProp>> setter, Expression<Func<T, TProp>> expression)
            where T : class
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (setter == null) throw new ArgumentNullException(nameof(setter));
            if (expression == null) throw new ArgumentNullException(nameof(expression));

            IQueryable<T> innerQuery = query.AsInnerQueryable();

            var updatable = LinqToDB.LinqExtensions.Set<T, TProp>(innerQuery, setter, expression);
            return new SxmUpdateSet<T>((IUpdatable<T>)updatable!, query.DataContext);
        }

        /// <summary>
        /// Starts a LinqToDB update builder for the supplied <see cref="IQueryable{T}"/>.
        /// Automatically recovers SxmTransaction from LINQ chains for transactional bulk updates.
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).Set(p =&gt; p.IsActive, false).UpdateAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TProp">Property type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="setter">Expression that selects the property to set.</param>
        /// <param name="value">Value to assign.</param>
        /// <returns>An update set used to continue building and execute the bulk update.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static SxmUpdateSet<T> Set<T, TProp>(this IQueryable<T> query, Expression<Func<T, TProp>> setter, TProp value)
            where T : class
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (setter == null) throw new ArgumentNullException(nameof(setter));

            // Try to recover context from the query (works for SxmTable and LinqToDB query chains)
            var context = SxmTransaction.TryGetContextFromQuery(query);

            // Call LinqToDB helper directly using the IQueryable overload.
            var updatable = LinqToDB.LinqExtensions.Set<T, TProp>(query, setter, value);
            return new SxmUpdateSet<T>((IUpdatable<T>)updatable!, context);
        }

        /// <summary>
        /// Starts a LinqToDB update builder for the supplied <see cref="IQueryable{T}"/> using expression value provider.
        /// Automatically recovers SxmTransaction from LINQ chains for transactional bulk updates.
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).Set(p =&gt; p.Score, p =&gt; p.Score + 1).UpdateAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TProp">Property type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="setter">Expression that selects the property to set.</param>
        /// <param name="expression">Expression that supplies the value or computed expression.</param>
        /// <returns>An update set used to continue building and execute the bulk update.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static SxmUpdateSet<T> Set<T, TProp>(this IQueryable<T> query, Expression<Func<T, TProp>> setter, Expression<Func<T, TProp>> expression)
            where T : class
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (setter == null) throw new ArgumentNullException(nameof(setter));
            if (expression == null) throw new ArgumentNullException(nameof(expression));

            // Try to recover context from the query (works for SxmTable and LinqToDB query chains)
            var context = SxmTransaction.TryGetContextFromQuery(query);

            var updatable = LinqToDB.LinqExtensions.Set<T, TProp>(query, setter, expression);
            return new SxmUpdateSet<T>((IUpdatable<T>)updatable!, context);
        }

        /// <summary>
        /// Inserts many new entities using multi-row <c>INSERT ... VALUES (...), (...) RETURNING id</c>
        /// statements, executed immediately inside the owning <see cref="SxmTransaction"/>.
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().BulkInsertAsync(people);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity type constrained to <see cref="SxmEntity"/>.</typeparam>
        /// <remarks>
        /// <para>
        /// This is the bulk counterpart of <see cref="SxmEntity.SaveAsync()"/> for inserts. After the call every entity
        /// has its <c>id</c> populated from the database and its <c>synchId</c> assigned, the same post-insert state
        /// <see cref="SxmEntity.SaveAsync()"/> leaves behind. Values changed by AFTER INSERT triggers are not read back.
        /// BulkInsertAsync is not supported on tables with triggers that insert additional rows back into the same table;
        /// such inserts may fail with <see cref="InvalidOperationException"/>. Use <see cref="SxmEntity.SaveAsync()"/> for those entities instead.
        /// </para>
        /// <para>
        /// Only new entities are accepted:
        /// before any row is written. Use <see cref="SxmEntity.SaveAsync()"/> to update existing rows.
        /// </para>
        /// <para>
        /// Rows are grouped <paramref name="batchRows"/> per statement, capped so no statement binds more than
        /// 1000 parameters (larger statements bind measurably slower in Microsoft.Data.Sqlite);
        /// all batches run in the same transaction. For a standalone version that manages its own
        /// transaction see <see cref="SxmSql.BulkInsertAsync{T}"/>.
        /// </para>
        /// </remarks>
        /// <param name="table">Context-aware table obtained from <see cref="SxmTransaction.GetTable{T}"/>.</param>
        /// <param name="entities">New entities to insert.</param>
        /// <param name="batchRows">Rows per INSERT statement. Defaults to 20.</param>
        /// <param name="cancellationToken">Cancellation token checked between batches.</param>
        /// <returns>The number of rows inserted (0 when the context is faulted and the operation was skipped).</returns>
        /// <exception cref="InvalidOperationException">Thrown when the table was not obtained from an <see cref="SxmTransaction"/> or an entity already has an id.</exception>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> BulkInsertAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this SxmTable<T> table, IReadOnlyList<T> entities, int batchRows = SxmBulkInsertHelpers.DefaultBatchRows, CancellationToken cancellationToken = default)
            where T : SxmEntity
        {
            if (table == null) throw new ArgumentNullException(nameof(table));

            var context = table.DataContext
                ?? throw new InvalidOperationException(
                    "Bulk insert operations require a SxmTransaction. " +
                    "Use ctx.GetTable<T>() to obtain a context-aware table, then call BulkInsertAsync(). " +
                    "Bulk inserts execute within the context transaction.");

            return context.BulkInsertAsync(entities, batchRows, cancellationToken);
        }

        /// <summary>
        /// Asynchronously materializes the rows from the provided <see cref="SxmTable{T}"/> to a list.
        /// <para>Example: <c>List&lt;Person&gt; people = await ctx.GetTable&lt;Person&gt;().ToListAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns List<T>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<List<T>> ToListAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return ToListAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously materializes the rows from the provided <see cref="SxmTable{T}"/> to an array.
        /// <para>Example: <c>Person[] people = await ctx.GetTable&lt;Person&gt;().ToArrayAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T[].</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T[]> ToArrayAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return ToArrayAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the first element from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().FirstAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> FirstAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return FirstAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the first element or default from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().FirstOrDefaultAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> FirstOrDefaultAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return FirstOrDefaultAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().SingleAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> SingleAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SingleAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element or default from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().SingleOrDefaultAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> SingleOrDefaultAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SingleOrDefaultAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously counts elements from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>int count = await ctx.GetTable&lt;Person&gt;().CountAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> CountAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return CountAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether any element exists in the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>bool hasPeople = await ctx.GetTable&lt;Person&gt;().AnyAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> AnyAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AnyAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether all elements satisfy the predicate for the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>bool allActive = await ctx.GetTable&lt;Person&gt;().AllAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> AllAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AllAsync(innerQuery, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the maximum value from the provided <see cref="SxmTable{T}"/> using the specified selector.
        /// <para>Example: <c>int highestScore = await ctx.GetTable&lt;Person&gt;().MaxAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TResult">Selector result type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns TResult?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<TResult?> MaxAsync<T, TResult>(this SxmTable<T> table, Expression<Func<T, TResult>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return MaxAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the minimum value from the provided <see cref="SxmTable{T}"/> using the specified selector.
        /// <para>Example: <c>int lowestScore = await ctx.GetTable&lt;Person&gt;().MinAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TResult">Selector result type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns TResult?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<TResult?> MinAsync<T, TResult>(this SxmTable<T> table, Expression<Func<T, TResult>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return MinAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the number of elements in the provided <see cref="SxmTable{T}"/> as a 64-bit integer.
        /// <para>Example: <c>long count = await ctx.GetTable&lt;Person&gt;().LongCountAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> LongCountAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LongCountAsync(innerQuery, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether the sequence contains the specified element.
        /// <para>Example: <c>bool containsPerson = await ctx.GetTable&lt;Person&gt;().ContainsAsync(person);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="item">Element to find in the sequence.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> ContainsAsync<T>(this SxmTable<T> table, T item, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return ContainsAsync(innerQuery, item, cancellationToken);
        }

        /// <summary>
        /// Executes a bulk delete immediately inside the context transaction (started lazily on the
        /// first write). The transaction auto-commits when the context is disposed without errors, or
        /// can be committed early via <see cref="SxmTransaction.CommitTransactionAsync"/>.
        /// <para>Example: <c>int deleted = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; !p.IsActive).DeleteAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The number of rows deleted (0 when the context is faulted and the operation was skipped).</returns>
        /// <exception cref="InvalidOperationException">Thrown when no SxmTransaction is available.</exception>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> DeleteAsync<T>(this SxmTable<T> table, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            IQueryable<T> innerQuery = table.AsInnerQueryable();

            if (table.DataContext == null)
                throw new InvalidOperationException(
                    "Bulk delete operations require a SxmTransaction. " +
                    "Use ctx.GetTable<T>() to obtain a context-aware table, then call DeleteAsync(). " +
                    "Bulk deletes execute within the context transaction.");

            // Execute immediately within the context transaction.
            return table.DataContext.ExecuteWriteAsync(() => LinqToDB.LinqExtensions.DeleteAsync<T>(innerQuery, cancellationToken));
        }

        // ---------- Forwarding overloads for IQueryable<T> (keeps fluent chaining) ----------

        /// <summary>
        /// Dump candidate static LinqToDB helper methods with the given name to Debug output.
        /// Use this to diagnose why reflection resolution fails (for example "Set").
        /// <para>Example: <c>SxmLinqExtensions.DumpProviderCandidates("Set");</c></para>
        /// </summary>
        /// <param name="methodName">Name of the LinqToDB method to diagnose.</param>
        /// <remarks>
        /// This is a development-time diagnostic that enumerates all loaded LinqToDB assembly types.
        /// It is not trimming/AOT safe and should not be called from production code paths.
        /// </remarks>
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("DumpProviderCandidates enumerates all types and static methods in loaded LinqToDB assemblies via reflection. It is a development-time diagnostic only and is not compatible with trimming.")]
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static void DumpProviderCandidates(string methodName)
        {
            if (string.IsNullOrEmpty(methodName)) throw new ArgumentNullException(nameof(methodName));
            var assemblies = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a != null && (a.GetName().Name?.StartsWith("LinqToDB", StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();

            // prefer the DataConnection assembly
            if (!assemblies.Contains(_linqToDbAssembly))
            {
                assemblies.Insert(0, _linqToDbAssembly);
            }
            else
            {
                assemblies.Remove(_linqToDbAssembly);
                assemblies.Insert(0, _linqToDbAssembly);
            }

            Debug.WriteLine($"[SxmLinqExtensions] DumpProviderCandidates('{methodName}') scanning {assemblies.Count} assembly(ies).");
            foreach (var asm in assemblies)
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SxmLinqExtensions] Could not get types from {asm.FullName}: {ex.GetType().Name}: {ex.Message}");
                    continue;
                }

                foreach (var t in types.Where(tt => tt.IsSealed && tt.IsAbstract))
                {
                    foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public))
                    {
                        if (!string.Equals(m.Name, methodName, StringComparison.Ordinal)) continue;

                        var paramList = string.Join(", ", m.GetParameters()
                            .Select(p => $"{(p.ParameterType.IsGenericType ? p.ParameterType.GetGenericTypeDefinition().Name : p.ParameterType.Name)} {p.Name}"));
                        var genericInfo = m.IsGenericMethodDefinition ? $"<g{m.GetGenericArguments().Length}>" : "";
                        Debug.WriteLine($"[SxmLinqExtensions] Found: {t.FullName}.{m.Name}{genericInfo}({paramList}) -> DeclaringAssembly={asm.GetName().Name}");
                    }
                }
            }
        }



        /// <summary>
        /// Asynchronously materializes the query to a list (forwarding overload for IQueryable).
        /// <para>Example: <c>List&lt;Person&gt; activePeople = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToListAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns List<T>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<List<T>> ToListAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously materializes the query to an array (forwarding overload for IQueryable).
        /// <para>Example: <c>Person[] activePeople = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToArrayAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T[].</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T[]> ToArrayAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.ToArrayAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the first element (forwarding overload for IQueryable).
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).FirstAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> FirstAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.FirstAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the first element or default (forwarding overload for IQueryable).
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).FirstOrDefaultAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> FirstOrDefaultAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.FirstOrDefaultAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element (forwarding overload for IQueryable).
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.Id == id).SingleAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> SingleAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SingleAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element or default (forwarding overload for IQueryable).
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.Id == id).SingleOrDefaultAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> SingleOrDefaultAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SingleOrDefaultAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously counts elements (forwarding overload for IQueryable).
        /// <para>Example: <c>int activeCount = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).CountAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> CountAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.CountAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether any element exists (forwarding overload for IQueryable).
        /// <para>Example: <c>bool hasPeople = await ctx.GetTable&lt;Person&gt;().AnyAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> AnyAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AnyAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether all elements satisfy the predicate (forwarding overload for IQueryable).
        /// <para>Example: <c>bool allActive = await ctx.GetTable&lt;Person&gt;().AllAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> AllAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.AllAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the maximum value using the specified selector (forwarding overload for IQueryable).
        /// <para>Example: <c>int highestScore = await ctx.GetTable&lt;Person&gt;().MaxAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TResult">Selector result type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns TResult?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<TResult?> MaxAsync<T, TResult>(this IQueryable<T> query, Expression<Func<T, TResult>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.MaxAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the minimum value using the specified selector (forwarding overload for IQueryable).
        /// <para>Example: <c>int lowestScore = await ctx.GetTable&lt;Person&gt;().MinAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TResult">Selector result type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns TResult?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<TResult?> MinAsync<T, TResult>(this IQueryable<T> query, Expression<Func<T, TResult>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.MinAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the number of elements as a 64-bit integer (forwarding overload for IQueryable).
        /// <para>Example: <c>long count = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).LongCountAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> LongCountAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.LongCountAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether the sequence contains the specified element (forwarding overload for IQueryable).
        /// <para>Example: <c>bool containsPerson = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ContainsAsync(person);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="item">Element to find in the sequence.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> ContainsAsync<T>(this IQueryable<T> query, T item, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.ContainsAsync(query, item, cancellationToken);
        }

        /// <summary>
        /// Asynchronously deletes matching rows for the provided query.
        /// Automatically recovers SxmTransaction from LINQ chains so the delete executes
        /// immediately inside the context transaction and returns the real row count.
        /// <para>Example: <c>int deleted = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; !p.IsActive).DeleteAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> DeleteAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
            where T : class
        {
            if (query == null) throw new ArgumentNullException(nameof(query));

            // Try to recover context from the query (works for SxmTable and LinqToDB query chains)
            var context = SxmTransaction.TryGetContextFromQuery(query);

            if (context != null)
            {
                // Execute immediately within the context transaction.
                return context.ExecuteWriteAsync(() => LinqToDB.LinqExtensions.DeleteAsync<T>(query, cancellationToken));
            }

            // No context available - execute immediately (for backward compatibility with direct LinqToDB usage)
            return LinqToDB.LinqExtensions.DeleteAsync<T>(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average over the provided selector for the supplied <see cref="SxmTable{T}"/> returning double.
        /// <para>Example: <c>double averageScore = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (double)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, double>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable double.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (double?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, double?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average over the provided selector for the supplied <see cref="SxmTable{T}"/> returning float.
        /// <para>Example: <c>float average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (float)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, float>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable float.
        /// <para>Example: <c>float? average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (float?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float?> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, float?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average over the provided selector for the supplied <see cref="SxmTable{T}"/> returning decimal.
        /// <para>Example: <c>decimal average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (decimal)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, decimal>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable decimal.
        /// <para>Example: <c>decimal? average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (decimal?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal?> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, decimal?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        // ---------- forwarding IQueryable overloads ----------

        /// <summary>
        /// Asynchronously computes the average of the <see cref="double"/> values returned by the selector (forwarding overload for IQueryable).
        /// <para>Example: <c>double averageScore = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (double)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, double>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="double"/> values returned by the selector
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (double?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, double?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the <see cref="float"/> values returned by the selector (forwarding overload for IQueryable).
        /// <para>Example: <c>float average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (float)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, float>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="float"/> values returned by the selector
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>float? average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (float?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float?> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, float?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the <see cref="decimal"/> values returned by the selector (forwarding overload for IQueryable).
        /// <para>Example: <c>decimal average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (decimal)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, decimal>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="decimal"/> values returned by the selector
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>decimal? average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (decimal?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal?> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, decimal?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning int.
        /// <para>Example: <c>int totalScore = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Selector expression that returns int.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum result.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, int>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable int.
        /// <para>Example: <c>int? total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (int?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int?> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, int?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning long.
        /// <para>Example: <c>long total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (long)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, long>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable long.
        /// <para>Example: <c>long? total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (long?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long?> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, long?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning float.
        /// <para>Example: <c>float total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (float)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, float>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable float.
        /// <para>Example: <c>float? total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (float?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float?> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, float?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning double.
        /// <para>Example: <c>double total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (double)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, double>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable double.
        /// <para>Example: <c>double? total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (double?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, double?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning decimal.
        /// <para>Example: <c>decimal total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (decimal)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, decimal>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum over the provided selector for the supplied <see cref="SxmTable{T}"/> returning nullable decimal.
        /// <para>Example: <c>decimal? total = await ctx.GetTable&lt;Person&gt;().SumAsync(p =&gt; (decimal?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal?> SumAsync<T>(this SxmTable<T> table, Expression<Func<T, decimal?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return SumAsync(innerQuery, selector, cancellationToken);
        }

        // ---------- forwarding IQueryable overloads ----------

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (int).
        /// <para>Example: <c>int totalScore = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, int>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (int?).
        /// <para>Example: <c>int? total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (int?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int?> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, int?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (long).
        /// <para>Example: <c>long total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (long)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, long>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (long?).
        /// <para>Example: <c>long? total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (long?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long?> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, long?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (float).
        /// <para>Example: <c>float total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (float)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, float>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (float?).
        /// <para>Example: <c>float? total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (float?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns float?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float?> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, float?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (double).
        /// <para>Example: <c>double total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (double)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, double>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (double?).
        /// <para>Example: <c>double? total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (double?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, double?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (decimal).
        /// <para>Example: <c>decimal total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (decimal)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, decimal>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to compute sum asynchronously (decimal?).
        /// <para>Example: <c>decimal? total = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).SumAsync(p =&gt; (decimal?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns decimal?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal?> SumAsync<T>(this IQueryable<T> query, Expression<Func<T, decimal?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously materializes the query to a dictionary using the specified key selector.
        /// <para>Example: <c>Dictionary&lt;int, Person&gt; peopleById = await ctx.GetTable&lt;Person&gt;().ToDictionaryAsync(p =&gt; p.Id);</c></para>
        /// </summary>
        /// <typeparam name="T">Element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="table">Table to materialize.</param>
        /// <param name="keySelector">Key selector expression.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the dictionary.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, T>> ToDictionaryAsync<T, TKey>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));

            IQueryable<T> innerQuery = table.AsInnerQueryable();

            // Materialize rows asynchronously then build dictionary client-side to avoid provider overload mismatches.
            var list = await LinqToDB.Async.AsyncExtensions.ToListAsync(innerQuery, cancellationToken).ConfigureFalse();
            var keyFunc = keySelector.Compile();

            var dict = new Dictionary<TKey, T>();
            foreach (var item in list)
            {
                var k = keyFunc(item);
                if (dict.ContainsKey(k))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict[k] = item;
            }
            return dict;
        }

        /// <summary>
        /// Asynchronously materializes the query to a dictionary using the specified key and element selectors.
        /// <para>Example: <c>Dictionary&lt;int, string&gt; namesById = await ctx.GetTable&lt;Person&gt;().ToDictionaryAsync(p =&gt; p.Id, p =&gt; p.Name);</c></para>
        /// </summary>
        /// <typeparam name="T">Element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="table">Table to materialize.</param>
        /// <param name="keySelector">Key selector expression.</param>
        /// <param name="elementSelector">Element selector expression.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the dictionary.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, TElement>> ToDictionaryAsync<T, TKey, TElement>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));

            IQueryable<T> innerQuery = table.AsInnerQueryable();

            var list = await LinqToDB.Async.AsyncExtensions.ToListAsync(innerQuery, cancellationToken).ConfigureFalse();
            var keyFunc = keySelector.Compile();
            var elemFunc = elementSelector.Compile();

            var dict = new Dictionary<TKey, TElement>();
            foreach (var item in list)
            {
                var k = keyFunc(item);
                if (dict.ContainsKey(k))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict[k] = elemFunc(item);
            }
            return dict;
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to produce a dictionary asynchronously.
        /// <para>Example: <c>Dictionary&lt;int, Person&gt; peopleById = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToDictionaryAsync(p =&gt; p.Id);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<Dictionary<TKey, T>> result.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, T>> ToDictionaryAsync<T, TKey>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));

            var list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            var keyFunc = keySelector.Compile();

            var dict = new Dictionary<TKey, T>();
            foreach (var item in list)
            {
                var k = keyFunc(item);
                if (dict.ContainsKey(k))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict[k] = item;
            }
            return dict;
        }

        /// <summary>
        /// Forwarding overload for <see cref="IQueryable{T}"/> to produce a dictionary asynchronously with element selector.
        /// <para>Example: <c>Dictionary&lt;int, string&gt; namesById = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToDictionaryAsync(p =&gt; p.Id, p =&gt; p.Name);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<Dictionary<TKey, TElement>> result.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, TElement>> ToDictionaryAsync<T, TKey, TElement>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));

            var list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            var keyFunc = keySelector.Compile();
            var elemFunc = elementSelector.Compile();

            var dict = new Dictionary<TKey, TElement>();
            foreach (var item in list)
            {
                var k = keyFunc(item);
                if (dict.ContainsKey(k))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict[k] = elemFunc(item);
            }
            return dict;
        }

        /// <summary>
        /// Asynchronously materializes the table to a dictionary using the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<Dictionary<TKey, T>> result.</returns>
        /// <para>Example: <c>Dictionary&lt;string, Person&gt; peopleByName = await ctx.GetTable&lt;Person&gt;().ToDictionaryAsync(p =&gt; p.Name!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, T>> ToDictionaryAsync<T, TKey>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));

            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(table.AsInnerQueryable(), cancellationToken).ConfigureFalse();
            Func<T, TKey> keyFunc = keySelector.Compile();
            Dictionary<TKey, T> dict = new Dictionary<TKey, T>(comparer);
            foreach (T item in list)
            {
                TKey key = keyFunc(item);
                if (dict.ContainsKey(key))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict.Add(key, item);
            }
            return dict;
        }

        /// <summary>
        /// Asynchronously materializes the table to a dictionary using key and element selectors and the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<Dictionary<TKey, TElement>> result.</returns>
        /// <para>Example: <c>Dictionary&lt;string, string&gt; namesByName = await ctx.GetTable&lt;Person&gt;().ToDictionaryAsync(p =&gt; p.Name!, p =&gt; p.Email!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, TElement>> ToDictionaryAsync<T, TKey, TElement>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));

            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(table.AsInnerQueryable(), cancellationToken).ConfigureFalse();
            Func<T, TKey> keyFunc = keySelector.Compile();
            Func<T, TElement> elementFunc = elementSelector.Compile();
            Dictionary<TKey, TElement> dict = new Dictionary<TKey, TElement>(comparer);
            foreach (T item in list)
            {
                TKey key = keyFunc(item);
                if (dict.ContainsKey(key))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict.Add(key, elementFunc(item));
            }
            return dict;
        }

        /// <summary>
        /// Asynchronously materializes the query to a dictionary using the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<Dictionary<TKey, T>> result.</returns>
        /// <para>Example: <c>Dictionary&lt;string, Person&gt; activePeopleByName = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToDictionaryAsync(p =&gt; p.Name!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, T>> ToDictionaryAsync<T, TKey>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));

            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            Func<T, TKey> keyFunc = keySelector.Compile();
            Dictionary<TKey, T> dict = new Dictionary<TKey, T>(comparer);
            foreach (T item in list)
            {
                TKey key = keyFunc(item);
                if (dict.ContainsKey(key))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict.Add(key, item);
            }
            return dict;
        }

        /// <summary>
        /// Asynchronously materializes the query to a dictionary using key and element selectors and the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<Dictionary<TKey, TElement>> result.</returns>
        /// <para>Example: <c>Dictionary&lt;string, string&gt; activeNamesByName = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToDictionaryAsync(p =&gt; p.Name!, p =&gt; p.Email!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<Dictionary<TKey, TElement>> ToDictionaryAsync<T, TKey, TElement>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));

            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            Func<T, TKey> keyFunc = keySelector.Compile();
            Func<T, TElement> elementFunc = elementSelector.Compile();
            Dictionary<TKey, TElement> dict = new Dictionary<TKey, TElement>(comparer);
            foreach (T item in list)
            {
                TKey key = keyFunc(item);
                if (dict.ContainsKey(key))
                    throw new ArgumentException("An item with the same key has already been added.", nameof(keySelector));
                dict.Add(key, elementFunc(item));
            }
            return dict;
        }

        /// <summary>
        /// Asynchronously materializes the table to a lookup grouped by the selected key.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, T>> result.</returns>
        /// <para>Example: <c>ILookup&lt;int, Person&gt; peopleByAge = await ctx.GetTable&lt;Person&gt;().ToLookupAsync(p =&gt; p.Age);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, T>> ToLookupAsync<T, TKey>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(table.AsInnerQueryable(), cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile());
        }

        /// <summary>
        /// Asynchronously materializes the table to a lookup grouped by the selected key and element selector.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, TElement>> result.</returns>
        /// <para>Example: <c>ILookup&lt;int, string&gt; namesByAge = await ctx.GetTable&lt;Person&gt;().ToLookupAsync(p =&gt; p.Age, p =&gt; p.Name!);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, TElement>> ToLookupAsync<T, TKey, TElement>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(table.AsInnerQueryable(), cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile(), elementSelector.Compile());
        }

        /// <summary>
        /// Asynchronously materializes the table to a lookup using the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, T>> result.</returns>
        /// <para>Example: <c>ILookup&lt;string, Person&gt; peopleByName = await ctx.GetTable&lt;Person&gt;().ToLookupAsync(p =&gt; p.Name!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, T>> ToLookupAsync<T, TKey>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(table.AsInnerQueryable(), cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile(), comparer);
        }

        /// <summary>
        /// Asynchronously materializes the table to a lookup using key and element selectors and the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, TElement>> result.</returns>
        /// <para>Example: <c>ILookup&lt;string, string&gt; namesByName = await ctx.GetTable&lt;Person&gt;().ToLookupAsync(p =&gt; p.Name!, p =&gt; p.Email!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, TElement>> ToLookupAsync<T, TKey, TElement>(this SxmTable<T> table, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where T : class
            where TKey : notnull
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(table.AsInnerQueryable(), cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile(), elementSelector.Compile(), comparer);
        }

        /// <summary>
        /// Asynchronously materializes the query to a lookup grouped by the selected key.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, T>> result.</returns>
        /// <para>Example: <c>ILookup&lt;int, Person&gt; activePeopleByAge = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToLookupAsync(p =&gt; p.Age);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, T>> ToLookupAsync<T, TKey>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile());
        }

        /// <summary>
        /// Asynchronously materializes the query to a lookup grouped by the selected key and element selector.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, TElement>> result.</returns>
        /// <para>Example: <c>ILookup&lt;int, string&gt; activeNamesByAge = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToLookupAsync(p =&gt; p.Age, p =&gt; p.Name!);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, TElement>> ToLookupAsync<T, TKey, TElement>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile(), elementSelector.Compile());
        }

        /// <summary>
        /// Asynchronously materializes the query to a lookup using the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, T>> result.</returns>
        /// <para>Example: <c>ILookup&lt;string, Person&gt; activePeopleByName = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToLookupAsync(p =&gt; p.Name!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, T>> ToLookupAsync<T, TKey>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile(), comparer);
        }

        /// <summary>
        /// Asynchronously materializes the query to a lookup using key and element selectors and the specified key comparer.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <typeparam name="TKey">Key type.</typeparam>
        /// <typeparam name="TElement">Element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="keySelector">Expression that selects the dictionary or lookup key.</param>
        /// <param name="elementSelector">Expression that selects the dictionary or lookup element.</param>
        /// <param name="comparer">Equality comparer used for keys.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The async Task<ILookup<TKey, TElement>> result.</returns>
        /// <para>Example: <c>ILookup&lt;string, string&gt; activeNamesByName = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ToLookupAsync(p =&gt; p.Name!, p =&gt; p.Email!, StringComparer.OrdinalIgnoreCase);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static async Task<ILookup<TKey, TElement>> ToLookupAsync<T, TKey, TElement>(this IQueryable<T> query, Expression<Func<T, TKey>> keySelector, Expression<Func<T, TElement>> elementSelector, IEqualityComparer<TKey> comparer, CancellationToken cancellationToken = default)
            where TKey : notnull
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (keySelector == null) throw new ArgumentNullException(nameof(keySelector));
            if (elementSelector == null) throw new ArgumentNullException(nameof(elementSelector));
            if (comparer == null) throw new ArgumentNullException(nameof(comparer));
            List<T> list = await LinqToDB.Async.AsyncExtensions.ToListAsync(query, cancellationToken).ConfigureFalse();
            return list.ToLookup(keySelector.Compile(), elementSelector.Compile(), comparer);
        }

        // Overloads with predicate.

        /// <summary>
        /// Asynchronously returns the first element that matches the predicate from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().FirstAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> FirstAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LinqToDB.Async.AsyncExtensions.FirstAsync(innerQuery, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the first element that matches the predicate or default from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().FirstOrDefaultAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> FirstOrDefaultAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LinqToDB.Async.AsyncExtensions.FirstOrDefaultAsync(innerQuery, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element that matches the predicate from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().SingleAsync(p =&gt; p.Id == id);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> SingleAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LinqToDB.Async.AsyncExtensions.SingleAsync(innerQuery, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element that matches the predicate or default from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().SingleOrDefaultAsync(p =&gt; p.Id == id);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> SingleOrDefaultAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LinqToDB.Async.AsyncExtensions.SingleOrDefaultAsync(innerQuery, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether any element that matches the predicate exists in the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>bool hasActivePeople = await ctx.GetTable&lt;Person&gt;().AnyAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> AnyAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LinqToDB.Async.AsyncExtensions.AnyAsync(innerQuery, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously counts elements that match the predicate from the provided <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>int activeCount = await ctx.GetTable&lt;Person&gt;().CountAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> CountAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return LinqToDB.Async.AsyncExtensions.CountAsync(innerQuery, predicate, cancellationToken);
        }

        // ---------- forwarding IQueryable overloads with predicate ----------

        /// <summary>
        /// Asynchronously returns the first element matching the predicate (forwarding overload for IQueryable).
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().FirstAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> FirstAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.FirstAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the first element matching the predicate, or default if none match (forwarding overload for IQueryable).
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().FirstOrDefaultAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> FirstOrDefaultAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.FirstOrDefaultAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element matching the predicate (forwarding overload for IQueryable).
        /// Throws if no element or more than one element matches.
        /// <para>Example: <c>Person person = await ctx.GetTable&lt;Person&gt;().SingleAsync(p =&gt; p.Id == id);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T> SingleAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.SingleAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the single element matching the predicate, or default if none match (forwarding overload for IQueryable).
        /// Throws if more than one element matches.
        /// <para>Example: <c>Person? person = await ctx.GetTable&lt;Person&gt;().SingleOrDefaultAsync(p =&gt; p.Id == id);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns T?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> SingleOrDefaultAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.SingleOrDefaultAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously determines whether any element satisfies the predicate (forwarding overload for IQueryable).
        /// <para>Example: <c>bool hasActivePeople = await ctx.GetTable&lt;Person&gt;().AnyAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns bool.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<bool> AnyAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.AnyAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously counts the elements satisfying the predicate (forwarding overload for IQueryable).
        /// <para>Example: <c>int activeCount = await ctx.GetTable&lt;Person&gt;().CountAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns int.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> CountAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.CountAsync(query, predicate, cancellationToken);
        }

        // ---------- Selector-free AverageAsync overloads for IQueryable ----------

        /// <summary>
        /// Asynchronously computes the average of a sequence of <see cref="int"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>IQueryable&lt;int&gt; scores = ctx.GetTable&lt;Person&gt;().Select(p =&gt; p.Score); double average = await scores.AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="int"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync(this IQueryable<int> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of nullable <see cref="int"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (int?)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="int"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync(this IQueryable<int?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of <see cref="long"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>double average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (long)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="long"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync(this IQueryable<long> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of nullable <see cref="long"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (long?)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="long"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync(this IQueryable<long?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of <see cref="float"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>float average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (float)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="float"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float> AverageAsync(this IQueryable<float> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of nullable <see cref="float"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>float? average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (float?)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="float"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float?> AverageAsync(this IQueryable<float?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of <see cref="double"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>double average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (double)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="double"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync(this IQueryable<double> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of nullable <see cref="double"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (double?)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="double"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync(this IQueryable<double?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of <see cref="decimal"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>decimal average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (decimal)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="decimal"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal> AverageAsync(this IQueryable<decimal> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of a sequence of nullable <see cref="decimal"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>decimal? average = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (decimal?)p.Score).AverageAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="decimal"/> values to calculate the average of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the average of the sequence of values, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal?> AverageAsync(this IQueryable<decimal?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, cancellationToken);
        }

        // ---------- Selector-free SumAsync overloads for IQueryable ----------

        /// <summary>
        /// Asynchronously computes the sum of a sequence of <see cref="int"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>IQueryable&lt;int&gt; scores = ctx.GetTable&lt;Person&gt;().Select(p =&gt; p.Score); int total = await scores.SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="int"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int> SumAsync(this IQueryable<int> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of nullable <see cref="int"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>int? total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (int?)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="int"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<int?> SumAsync(this IQueryable<int?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of <see cref="long"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>long total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (long)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="long"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> SumAsync(this IQueryable<long> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of nullable <see cref="long"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>long? total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (long?)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="long"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long?> SumAsync(this IQueryable<long?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of <see cref="float"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>float total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (float)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="float"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float> SumAsync(this IQueryable<float> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of nullable <see cref="float"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>float? total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (float?)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="float"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<float?> SumAsync(this IQueryable<float?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of <see cref="double"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>double total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (double)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="double"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> SumAsync(this IQueryable<double> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of nullable <see cref="double"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (double?)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="double"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> SumAsync(this IQueryable<double?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of <see cref="decimal"/> values (forwarding overload for IQueryable).
        /// <para>Example: <c>decimal total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (decimal)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of <see cref="decimal"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal> SumAsync(this IQueryable<decimal> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the sum of a sequence of nullable <see cref="decimal"/> values
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>decimal? total = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; (decimal?)p.Score).SumAsync();</c></para>
        /// </summary>
        /// <param name="query">The sequence of nullable <see cref="decimal"/> values to calculate the sum of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the sum of the values in the sequence, or <c>null</c>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<decimal?> SumAsync(this IQueryable<decimal?> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.SumAsync(query, cancellationToken);
        }

        // ---------- Selector-free MinAsync / MaxAsync overloads for IQueryable ----------

        /// <summary>
        /// Asynchronously returns the minimum value in a generic sequence (forwarding overload for IQueryable).
        /// <para>Example: <c>int lowestScore = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; p.Score).MinAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Element type.</typeparam>
        /// <param name="query">The sequence to determine the minimum value of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the minimum value, or <c>null</c> when a nullable or reference sequence has no non-null values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> MinAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.MinAsync(query, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the maximum value in a generic sequence (forwarding overload for IQueryable).
        /// <para>Example: <c>int highestScore = await ctx.GetTable&lt;Person&gt;().Select(p =&gt; p.Score).MaxAsync();</c></para>
        /// </summary>
        /// <typeparam name="T">Element type.</typeparam>
        /// <param name="query">The sequence to determine the maximum value of.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns the maximum value, or <c>null</c> when a nullable or reference sequence has no non-null values.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<T?> MaxAsync<T>(this IQueryable<T> query, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.MaxAsync(query, cancellationToken);
        }



        /// <summary>
        /// Asynchronously computes the average of the <see cref="int"/> values returned by the selector for the supplied <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>double average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, int>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="int"/> values returned by the selector for the supplied <see cref="SxmTable{T}"/>.
        /// Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (int?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, int?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the <see cref="long"/> values returned by the selector for the supplied <see cref="SxmTable{T}"/>.
        /// <para>Example: <c>double average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (long)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, long>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="long"/> values returned by the selector for the supplied <see cref="SxmTable{T}"/>.
        /// Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().AverageAsync(p =&gt; (long?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync<T>(this SxmTable<T> table, Expression<Func<T, long?>> selector, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            IQueryable<T> innerQuery = table.AsInnerQueryable();
            return AverageAsync(innerQuery, selector, cancellationToken);
        }
        /// <summary>
        /// Asynchronously computes the average of the <see cref="int"/> values returned by the selector (forwarding overload for IQueryable).
        /// <para>Example: <c>double average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, int>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="int"/> values returned by the selector
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (int?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, int?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the <see cref="long"/> values returned by the selector (forwarding overload for IQueryable).
        /// <para>Example: <c>double average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (long)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, long>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        /// <summary>
        /// Asynchronously computes the average of the nullable <see cref="long"/> values returned by the selector
        /// (forwarding overload for IQueryable). Returns <c>null</c> when the sequence contains no non-null values.
        /// <para>Example: <c>double? average = await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AverageAsync(p =&gt; (long?)p.Score);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="selector">Expression that selects the value to aggregate.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns double?.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<double?> AverageAsync<T>(this IQueryable<T> query, Expression<Func<T, long?>> selector, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (selector == null) throw new ArgumentNullException(nameof(selector));
            return LinqToDB.Async.AsyncExtensions.AverageAsync(query, selector, cancellationToken);
        }

        // ---------- Streaming overloads for SxmTable<T> and IQueryable<T> ----------

        /// <summary>
        /// Returns an <see cref="IAsyncEnumerable{T}"/> that enumerates the table asynchronously.
        /// <para>Example: <c>await foreach (Person person in ctx.GetTable&lt;Person&gt;().AsAsyncEnumerable()) { }</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <returns>An asynchronous sequence of the query elements.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static IAsyncEnumerable<T> AsAsyncEnumerable<T>(this SxmTable<T> table)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            return LinqToDB.Async.AsyncExtensions.AsAsyncEnumerable(table.AsInnerQueryable());
        }

        /// <summary>
        /// Returns an <see cref="IAsyncEnumerable{T}"/> that enumerates the query asynchronously (forwarding overload for IQueryable).
        /// <para>Example: <c>await foreach (Person person in ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).AsAsyncEnumerable()) { }</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <returns>An asynchronous sequence of the query elements.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static IAsyncEnumerable<T> AsAsyncEnumerable<T>(this IQueryable<T> query)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            return LinqToDB.Async.AsyncExtensions.AsAsyncEnumerable(query);
        }

        /// <summary>
        /// Asynchronously enumerates the table and executes the specified action on each element.
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().ForEachAsync(p =&gt; Console.WriteLine(p.Name));</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="action">Action to execute for each element.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the operation finishes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task ForEachAsync<T>(this SxmTable<T> table, Action<T> action, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (action == null) throw new ArgumentNullException(nameof(action));
            return LinqToDB.Async.AsyncExtensions.ForEachAsync(table.AsInnerQueryable(), action, cancellationToken);
        }

        /// <summary>
        /// Asynchronously enumerates the query and executes the specified action on each element (forwarding overload for IQueryable).
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.IsActive).ForEachAsync(p =&gt; Console.WriteLine(p.Name));</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="action">Action to execute for each element.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the operation finishes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task ForEachAsync<T>(this IQueryable<T> query, Action<T> action, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (action == null) throw new ArgumentNullException(nameof(action));
            return LinqToDB.Async.AsyncExtensions.ForEachAsync(query, action, cancellationToken);
        }

        /// <summary>
        /// Asynchronously enumerates the table until the specified predicate returns false.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the operation finishes.</returns>
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().ForEachUntilAsync(p =&gt; p.IsActive);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task ForEachUntilAsync<T>(this SxmTable<T> table, Func<T, bool> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.ForEachUntilAsync(table.AsInnerQueryable(), predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously enumerates the query until the specified predicate returns false.
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that completes when the operation finishes.</returns>
        /// <para>Example: <c>await ctx.GetTable&lt;Person&gt;().Where(p =&gt; p.Age &gt;= 18).ForEachUntilAsync(p =&gt; p.IsActive);</c></para>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task ForEachUntilAsync<T>(this IQueryable<T> query, Func<T, bool> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.ForEachUntilAsync(query, predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the number of elements that match the predicate from the provided <see cref="SxmTable{T}"/> as a 64-bit integer.
        /// <para>Example: <c>long activeCount = await ctx.GetTable&lt;Person&gt;().LongCountAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="table">Table to query.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> LongCountAsync<T>(this SxmTable<T> table, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
            where T : class
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.LongCountAsync(table.AsInnerQueryable(), predicate, cancellationToken);
        }

        /// <summary>
        /// Asynchronously returns the number of elements satisfying the predicate as a 64-bit integer (forwarding overload for IQueryable).
        /// <para>Example: <c>long activeCount = await ctx.GetTable&lt;Person&gt;().LongCountAsync(p =&gt; p.IsActive);</c></para>
        /// </summary>
        /// <typeparam name="T">Entity or element type.</typeparam>
        /// <param name="query">Query to execute.</param>
        /// <param name="predicate">Predicate used to filter or stop the operation.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>A task that returns long.</returns>
        /// <exception cref="ArgumentNullException">Thrown when a required table, query, selector, predicate, comparer, or other argument is null.</exception>
        public static Task<long> LongCountAsync<T>(this IQueryable<T> query, Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return LinqToDB.Async.AsyncExtensions.LongCountAsync(query, predicate, cancellationToken);
        }
    }
}
