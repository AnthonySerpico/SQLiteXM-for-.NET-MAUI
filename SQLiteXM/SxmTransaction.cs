using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using Microsoft.Data.Sqlite;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Concurrent;

namespace SQLiteXM
{
    /// <summary>
    /// LINQ unit-of-work context with immediate execution and transactional semantics that mirror
    /// <see cref="SxmSqlTransaction"/>:
    /// <list type="bullet">
    /// <item><description>Write operations (bulk Update/Delete via LINQ) execute immediately inside a
    /// transaction that is started lazily on the first write ("least work" principle - read-only
    /// contexts never open a transaction).</description></item>
    /// <item><description>On <see cref="DisposeAsync"/> the transaction auto-commits when no operation
    /// has failed; if any operation threw, the transaction is rolled back.</description></item>
    /// <item><description><see cref="CommitTransactionAsync"/> may optionally be called to end the transaction early.
    /// Subsequent write operations start a new transaction.</description></item>
    /// <item><description><see cref="RollbackTransactionAsync"/> may optionally be called to discard the current
    /// transaction's work explicitly.</description></item>
    /// </list>
    /// Prefer <c>await using var ctx = new SxmTransaction();</c> so disposal can commit/rollback asynchronously.
    /// </summary>
    public class SxmTransaction : IDisposable, IAsyncDisposable
    {
        // Static registry to track DataConnection -> SxmTransaction mappings
        // This enables context recovery from IQueryable chains after LINQ operators like Where()
        private static readonly ConcurrentDictionary<DataConnection, WeakReference<SxmTransaction>> _contextRegistry
            = new ConcurrentDictionary<DataConnection, WeakReference<SxmTransaction>>();

        private bool _isDisposed = false;
        private readonly SxmConnection _sxmConnection;
        private readonly SxmSqlTransaction _sqlTransaction;
        private readonly bool _ownsTransaction;
        private LinqToDB.Data.DataConnection _linqToDbDataConnection;
        private Microsoft.Data.Sqlite.SqliteTransaction? _enlistedTransaction;
        private string? _databaseName;

        internal SxmConnection SxmConnectionForTesting => _sxmConnection;

        /// <summary>
        /// Initializes a new instance of the <see cref="SxmTransaction"/> class, creating a LINQ-enabled
        /// transactional context for the specified database.
        /// </summary>
        /// <param name="databaseName">Optional database name. If null, uses the default database. If an ambient
        /// transaction exists, the database name must match or be null.</param>
        /// <exception cref="InvalidOperationException">
        /// Thrown when an ambient transaction exists for a different database than <paramref name="databaseName"/>.
        /// </exception>
        /// <remarks>
        /// <para>
        /// This constructor establishes the transactional context that will be used for all LINQ queries
        /// and entity operations executed through this instance. It follows these rules:
        /// </para>
        /// <list type="bullet">
        /// <item>
        /// <description>
        /// If an ambient <see cref="SxmSqlTransaction"/> exists (via <see cref="SxmAmbientTransaction.Current"/>),
        /// this context joins that transaction. The <paramref name="databaseName"/> must match the ambient
        /// transaction's database or be null.
        /// </description>
        /// </item>
        /// <item>
        /// <description>
        /// If no ambient transaction exists, a new <see cref="SxmSqlTransaction"/> is created and registered
        /// as ambient. This ensures that entity persistence methods (SaveAsync/DeleteAsync) and named SQL
        /// statements automatically enlist in the same transaction.
        /// </description>
        /// </item>
        /// <item>
        /// <description>
        /// A SQLite transaction is begun lazily on the connection if one is not already active.
        /// </description>
        /// </item>
        /// </list>
        /// <para>
        /// Prefer using <c>await using var ctx = new SxmTransaction();</c> to ensure proper asynchronous
        /// disposal and automatic commit/rollback behavior.
        /// </para>
        /// </remarks>
        public SxmTransaction(string? databaseName = null)
        {
            SxmSqlTransaction? ownedTransaction = null;
            try
            {
                SxmDatabase.EnsureInitialized();

                // Callers are responsible for ensuring SxmDatabase.InitializeAsync(...) and
                // SxmDatabase.RegisterEntitiesAsync(...) (or StartInitialization) have completed
                // before constructing an SxmTransaction. Those methods set DbReady on success;
                // this constructor intentionally does not perform a blocking wait on that signal.
                SxmSqlTransaction? ambient = SxmAmbientTransaction.Current;
                if (ambient != null && ambient.Connection != null)
                {
                    // Join the existing ambient transaction so LINQ, entity writes and named SQL
                    // all execute on the same connection inside the same transaction.
                    if (databaseName != null && !string.Equals(databaseName, ambient.Connection.DatabaseName, StringComparison.Ordinal))
                        throw new InvalidOperationException(
                            $"An ambient transaction is active for database '{ambient.Connection.DatabaseName}'; " +
                            $"cannot create an SxmTransaction for database '{databaseName}'.");

                    _sqlTransaction = ambient;
                    _sxmConnection = ambient.Connection;
                    _ownsTransaction = false;
                }
                else
                {
                    // Create a private connection and register an ambient SxmSqlTransaction over it
                    // so SxmEntity.SaveAsync()/DeleteAsync() and named/embedded SQL enlist automatically.
                    ownedTransaction = SxmSqlTransaction.Create(databaseName);
                    _sqlTransaction = ownedTransaction;
                    _sxmConnection = ownedTransaction.Connection
                        ?? throw new InvalidOperationException("Failed to create SQLite connection.");
                    _ownsTransaction = true;
                }

                _databaseName = _sxmConnection.DatabaseName;

                // Begin a transaction lazily when none is open yet. This covers both owned
                // connections and freshly created ambient transactions (e.g. created via
                // SxmSqlTransaction.CreateAsync) that have not executed a statement yet.
                if (_sxmConnection.CurrentTransaction == null)
                    _sxmConnection.BeginTransaction();

                _linqToDbDataConnection = CreateLinqConnection();
            }
            catch (System.Exception ex) when (ExceptionHelper.IsNonWrappable(ex))
            {
                if (ownedTransaction != null) { try { ownedTransaction.Dispose(); } catch { /* best effort */ } }
                // Pass-through: the original exception's message cannot be changed, so Data is the
                // only place this operation detail can reach the caller.
                string context = $"SxmTransaction ctor failure. Database: '{databaseName}'.";
                ExceptionHelper.AddContext(ex, context);
                SxmLogging.Log(ex, context);
                // Cancellation/fatal - rethrow unchanged so callers/runtime can handle appropriately.
                throw;
            }
            catch (System.Exception ex)
            {
                if (ownedTransaction != null) { try { ownedTransaction.Dispose(); } catch { /* best effort */ } }
                string context = $"SxmTransaction ctor failure. Database: '{databaseName}'.";
                SxmLogging.Log(ex, context);
                throw ExceptionHelper.Wrap(ex, SxmDefines.SxmErrorCode.TransactionFailure, context);
            }
        }

        /// <summary>
        /// Private ctor used for shared connection scenarios. Receives an already-resolved
        /// <see cref="SxmSqlTransaction"/> (connection lock acquired and ambient registered by the caller).
        /// </summary>
        private SxmTransaction(SxmSqlTransaction transaction, bool ownsTransaction)
        {
            _sqlTransaction = transaction;
            _sxmConnection = transaction.Connection
                ?? throw new InvalidOperationException("Failed to create SQLite connection.");
            _ownsTransaction = ownsTransaction;
            _databaseName = _sxmConnection.DatabaseName;

            // Begin a transaction lazily when none is open yet.
            if (_sxmConnection.CurrentTransaction == null)
                _sxmConnection.BeginTransaction();

            _linqToDbDataConnection = CreateLinqConnection();
        }

        /// <summary>
        /// Creates an <see cref="SxmTransaction"/> over a caller-supplied <see cref="SxmConnection"/>.
        /// For shared connections the connection lock is acquired asynchronously and held for the
        /// lifetime of the context.
        /// The context owns the transaction: it auto-commits on <see cref="DisposeAsync"/> when no
        /// operation failed, otherwise it rolls back.
        /// </summary>
        /// <param name="conn">An existing <see cref="SxmConnection"/> instance (e.g. supplied by
        /// <c>SxmConnectionManager.RunWorkersAsync</c>).</param>
        /// <param name="waitMilliseconds">Maximum time to wait for a shared connection lock (only used for shared connections).</param>
        /// <param name="cancellationToken">Cancellation token to abort waiting for the lock.</param>
        /// <returns>An <see cref="SxmTransaction"/> that owns its transaction and, for shared connections, the connection lock.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="conn"/> is null.</exception>
        /// <exception cref="SxmException">Thrown when a shared connection lock cannot be acquired within the timeout.</exception>
        /// <exception cref="InvalidOperationException">Thrown when an ambient transaction is already active;
        /// use <c>new SxmTransaction()</c> to join it instead.</exception>
        internal static Task<SxmTransaction> CreateAsync(SxmConnection conn, int waitMilliseconds = 100, CancellationToken cancellationToken = default)
        {
            if (conn == null) throw new ArgumentNullException(nameof(conn));

            SxmDatabase.EnsureInitialized();

            // IMPORTANT: this method must NOT be 'async'. SxmSqlTransaction.CreateAsync registers
            // the ambient transaction (AsyncLocal) synchronously before its first await; that
            // registration only flows to the caller when no async state machine sits in between.
            Task<SxmSqlTransaction> transactionTask = SxmSqlTransaction.CreateAsync(conn, waitMilliseconds, cancellationToken);

            if (transactionTask.IsCompletedSuccessfully)
            {
                // Non-shared connections complete synchronously: build the context on the caller's
                // execution context so the ambient registration remains visible to the caller.
                SxmSqlTransaction sqlTransaction = transactionTask.Result;
                try
                {
                    return Task.FromResult(new SxmTransaction(sqlTransaction, ownsTransaction: true));
                }
                catch (System.Exception ex) when (ExceptionHelper.IsNonWrappable(ex))
                {
                    sqlTransaction.CleanupFailedCreate();
                    // Pass-through: the original exception's message cannot be changed, so Data is the
                    // only place this operation detail can reach the caller.
                    string context = $"SxmTransaction.CreateAsync failure. Database: '{conn.DatabaseName}'.";
                    ExceptionHelper.AddContext(ex, context);
                    SxmLogging.Log(ex, context);
                    // Cancellation/fatal - rethrow unchanged so callers/runtime can handle appropriately.
                    throw;
                }
                catch (System.Exception ex)
                {
                    // Ctor failed: release the ambient transaction so it does not leak.
                    sqlTransaction.CleanupFailedCreate();
                    string context = $"SxmTransaction.CreateAsync failure. Database: '{conn.DatabaseName}'.";
                    SxmLogging.Log(ex, context);
                    throw ExceptionHelper.Wrap(ex, SxmDefines.SxmErrorCode.TransactionFailure, context);
                }
            }

            return CreateCoreAsync(transactionTask, conn);
        }

        /// <summary>
        /// Async continuation for <see cref="CreateAsync"/> when the transaction (shared connection
        /// lease) completes asynchronously. The ambient transaction was already registered on the
        /// caller's execution context before this method was invoked.
        /// </summary>
        private static async Task<SxmTransaction> CreateCoreAsync(Task<SxmSqlTransaction> transactionTask, SxmConnection conn)
        {
            SxmSqlTransaction? sqlTransaction = null;
            try
            {
                sqlTransaction = await transactionTask.ConfigureFalse();
                return new SxmTransaction(sqlTransaction, ownsTransaction: true);
            }
            catch (System.Exception ex) when (ExceptionHelper.IsNonWrappable(ex))
            {
                if (sqlTransaction != null) { try { await sqlTransaction.DisposeAsync().ConfigureFalse(); } catch { /* best effort */ } }
                // Pass-through: the original exception's message cannot be changed, so Data is the
                // only place this operation detail can reach the caller.
                string context = $"SxmTransaction.CreateAsync failure. Database: '{conn.DatabaseName}'.";
                ExceptionHelper.AddContext(ex, context);
                SxmLogging.Log(ex, context);
                // Cancellation/fatal - rethrow unchanged so callers/runtime can handle appropriately.
                throw;
            }
            catch (System.Exception ex)
            {
                // Ctor failed after lock acquisition: release lease/ambient so it does not leak.
                if (sqlTransaction != null) { try { await sqlTransaction.DisposeAsync().ConfigureFalse(); } catch { /* best effort */ } }
                string context = $"SxmTransaction.CreateAsync failure. Database: '{conn.DatabaseName}'.";
                SxmLogging.Log(ex, context);
                throw ExceptionHelper.Wrap(ex, SxmDefines.SxmErrorCode.TransactionFailure, context);
            }
        }

        /// <summary>
        /// Creates a LinqToDB <see cref="DataConnection"/> enlisted in the connection's current
        /// SQLite transaction and registers it for context recovery from query chains.
        /// </summary>
        private DataConnection CreateLinqConnection()
        {
            Microsoft.Data.Sqlite.SqliteTransaction tx = _sxmConnection.CurrentTransaction
                ?? throw new InvalidOperationException("No open SQLite transaction on the shared connection.");

            var dc = new DataConnection(new DataOptions()
                        .UseMappingSchema(SxmMapping.Schema)
                        .UseTransaction(SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft), tx)
                        .UseInterceptor(new FaultOnExceptionInterceptor(this)));

            _enlistedTransaction = tx;
            _contextRegistry[dc] = new WeakReference<SxmTransaction>(this);
            return dc;
        }

        /// <summary>
        /// Ensures a SQLite transaction is open on the shared connection and that the LinqToDB
        /// connection is enlisted in it. Rebuilds the LinqToDB connection after an explicit
        /// commit/rollback started a new transaction.
        /// </summary>
        private void EnsureLinqConnectionCurrent()
        {
            if (_sxmConnection.CurrentTransaction == null)
                _sxmConnection.BeginTransaction();

            if (!ReferenceEquals(_enlistedTransaction, _sxmConnection.CurrentTransaction))
            {
                _contextRegistry.TryRemove(_linqToDbDataConnection, out _);
                try { _linqToDbDataConnection.Dispose(); } catch { /* best effort */ }
                _linqToDbDataConnection = CreateLinqConnection();
            }
        }

        /// <summary>
        /// Marks the owning context as faulted when any LinqToDB command fails, including reads,
        /// so a failed LINQ query rolls the transaction back on dispose. The exception is not
        /// handled here and still reaches the caller unchanged.
        /// </summary>
        private sealed class FaultOnExceptionInterceptor : LinqToDB.Interceptors.ExceptionInterceptor
        {
            private readonly SxmTransaction _owner;

            public FaultOnExceptionInterceptor(SxmTransaction owner) => _owner = owner;

            public override void ProcessException(LinqToDB.Interceptors.ExceptionEventData eventData, System.Exception exception)
            {
                _owner._sqlTransaction.EncounteredError = true;
            }
        }

        /// <summary>
        /// Gets a value indicating whether the transaction is faulted (marked for rollback).
        /// </summary>
        /// <remarks>
        /// <para>
        /// A transaction becomes faulted when a SQLiteXM operation executed in it fails or is cancelled,
        /// including writes, SQL statements, and LINQ reads. Exceptions thrown only by your own code are
        /// not visible to SQLiteXM and do not fault the transaction.
        /// </para>
        /// <para>
        /// While faulted, subsequent write operations are skipped, <see cref="CommitTransactionAsync"/> throws,
        /// and disposal rolls back the transaction. Call <see cref="RollbackTransactionAsync"/> to discard the
        /// failed work and reset this value to <see langword="false"/>.
        /// </para>
        /// <para>
        /// Nested <see cref="SxmTransaction"/> instances join the same underlying transaction and therefore
        /// report the same value.
        /// </para>
        /// </remarks>
        public bool IsFaulted => _sqlTransaction.EncounteredError;

        /// <summary>
        /// Gets a value indicating whether this instance joined a transaction that was already open,
        /// rather than starting its own.
        /// </summary>
        /// <remarks>
        /// <para>
        /// A joined transaction does not commit or roll back when disposed; the transaction that started
        /// the work decides. Explicit calls to <see cref="CommitTransactionAsync"/> and
        /// <see cref="RollbackTransactionAsync"/> still act on the whole shared transaction.
        /// </para>
        /// <para>
        /// Reusable code can check this value to leave the decision to the caller, for example by
        /// rethrowing an exception instead of rolling back when <see langword="true"/>.
        /// </para>
        /// </remarks>
        private bool IsJoined => !_ownsTransaction;

        /// <summary>
        /// True when a transaction is currently open on the shared connection.
        /// </summary>
        internal bool HasActiveTransaction => !_isDisposed && _sxmConnection.CurrentTransaction != null;

        /// <summary>
        /// Attempts to recover the SxmTransaction from a LinqToDB query provider.
        /// This enables context preservation through LINQ chains (Where, Select, etc.).
        /// </summary>
        /// <param name="query">The IQueryable to extract context from.</param>
        /// <returns>The associated SxmTransaction if found; otherwise null.</returns>
        internal static SxmTransaction? TryGetContextFromQuery<T>(IQueryable<T> query) where T : class
        {
            if (query == null) return null;

            // Fast path: if it's already an SxmTable, return its context directly
            if (query is SxmTable<T> sxmTable)
                return sxmTable.DataContext;

            // Slower path: extract the DataConnection from LinqToDB's query provider.
            // LinqToDB's ExpressionQuery<T> implements the public IExpressionQuery interface
            // which exposes the IDataContext directly, so no reflection is needed.
            try
            {
                var provider = query.Provider;
                if (provider == null) return null;

                if (provider is LinqToDB.Internal.Linq.IExpressionQuery expressionQuery
                    && expressionQuery.DataContext is DataConnection dc)
                {
                    // Look up our context from the registry
                    if (_contextRegistry.TryGetValue(dc, out var weakRef) && weakRef.TryGetTarget(out var ctx))
                    {
                        return ctx;
                    }
                }
            }
            catch
            {
                // If LinqToDB internals change, fall back to null
                // This is a best-effort recovery mechanism
            }

            return null;
        }

        // LinqToDB table access
        /// <summary>
        /// Gets a queryable table accessor for the specified entity type.
        /// </summary>
        /// <typeparam name="T">The entity type mapped to a database table. Must be a reference type.</typeparam>
        /// <returns>An <see cref="SxmTable{T}"/> instance that provides LINQ query capabilities and eager loading support.</returns>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        /// <remarks>
        /// <para>
        /// This method returns a wrapped table accessor that enables LINQ queries against the database
        /// within the current transaction. All query operations and bulk modifications (Update/Delete)
        /// executed through the returned <see cref="SxmTable{T}"/> are transactional and will either
        /// commit or rollback together when this <see cref="SxmTransaction"/> is disposed.
        /// </para>
        /// <para>
        /// The returned <see cref="SxmTable{T}"/> also exposes the LoadWith method for eager loading
        /// of related entities without requiring direct LinqToDB references in consuming code.
        /// </para>
        /// </remarks>
        public SxmTable<T> GetTable<T>() where T : class
        {
            ThrowIfDisposed();
            EnsureLinqConnectionCurrent();

            // Wrap the provider table so callers get an IQueryable-like wrapper that also
            // exposes LoadWith without referencing LinqToDB. Pass this context for transactional bulk operations.
            return new SxmTable<T>(_linqToDbDataConnection.GetTable<T>(), this);
        }

        // Make raw provider escape hatches internal to prevent consumers from calling LinqToDB APIs directly.
        // Keeps the safe public SxmTransaction surface (GetTable, bulk Update/Delete, Commit/Rollback).
        // Advanced users inside the library (or friend assemblies) can still use these helpers.

        // Opt-in: return the raw LinqToDB ITable<T> when a caller truly needs LinqToDB APIs.
        private ITable<T> GetRawTable<T>() where T : class
        {
            ThrowIfDisposed();
            EnsureLinqConnectionCurrent();
            return _linqToDbDataConnection.GetTable<T>();
        }

        // ---------- Entity operations (immediate execution) ----------

        /// <summary>
        /// Inserts the entity immediately inside the context transaction (started lazily).
        /// When the entity derives from <see cref="SxmEntity"/> its <c>id</c> property is populated
        /// with the database-generated identity value.
        /// The transaction auto-commits when the context is disposed without errors.
        /// </summary>
        /// <returns>The number of rows inserted (0 when the context is faulted and the operation was skipped).</returns>
        internal Task<int> InsertAsync<T>(T entity, CancellationToken cancellationToken = default) where T : SxmEntity
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            return ExecuteWriteAsync(async () =>
            {
                long identity = await _linqToDbDataConnection.InsertWithInt64IdentityAsync(entity, token: cancellationToken).ConfigureFalse();
                entity.id = identity;
                return 1;
            });
        }

        /// <summary>
        /// Updates the entity (by primary key) immediately inside the context transaction (started lazily).
        /// </summary>
        /// <returns>The number of rows updated (0 when the context is faulted and the operation was skipped).</returns>
        internal Task<int> UpdateAsync<T>(T entity, CancellationToken cancellationToken = default) where T : SxmEntity
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            return ExecuteWriteAsync(() => _linqToDbDataConnection.UpdateAsync(entity, token: cancellationToken));
        }

        /// <summary>
        /// Deletes the entity (by primary key) immediately inside the context transaction (started lazily).
        /// </summary>
        /// <returns>The number of rows deleted (0 when the context is faulted and the operation was skipped).</returns>
        internal Task<int> DeleteAsync<T>(T entity, CancellationToken cancellationToken = default) where T : SxmEntity
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            return ExecuteWriteAsync(() => _linqToDbDataConnection.DeleteAsync(entity, token: cancellationToken));
        }

        /// <summary>
        /// Inserts or updates the entity immediately inside the context transaction (started lazily)
        /// by delegating to <see cref="SxmEntity.SaveAsync()"/>. Existing rows are updated in place
        /// rather than deleted and reinserted, and a new row receives a database-generated <c>id</c>.
        /// </summary>
        /// <remarks>
        /// linq2db's InsertOrReplace cannot be used because it rejects identity columns, and every
        /// <see cref="SxmEntity"/> has an identity <c>id</c>. Cancellation is checked before the save starts;
        /// a cancelled call faults the context so the transaction rolls back on dispose.
        /// </remarks>
        /// <returns>The number of rows affected (0 when the context is faulted and the operation was skipped).</returns>
        internal Task<int> InsertOrReplaceAsync<T>(T entity, CancellationToken cancellationToken = default) where T : SxmEntity
        {
            if (entity == null) throw new ArgumentNullException(nameof(entity));
            return ExecuteWriteAsync(async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                await entity.SaveAsync().ConfigureFalse();
                return 1;
            });
        }

        /// <summary>
        /// Inserts many new entities using multi-row <c>INSERT ... VALUES (...), (...) RETURNING id</c>
        /// statements, executed immediately inside this context's transaction alongside LINQ, entity
        /// DML and <see cref="RunStatementAsync{TResult}(string)"/>. The transaction auto-commits when the
        /// context is disposed without errors.
        /// </summary>
        /// <remarks>
        /// <para>
        /// This is the bulk counterpart of <see cref="SxmEntity.SaveAsync()"/> for inserts. After the call every entity
        /// has its <c>id</c> populated from the database and its <c>synchId</c> assigned, the same post-insert state
        /// <see cref="SxmEntity.SaveAsync()"/> leaves behind. Values changed by AFTER INSERT triggers are not read back.
        /// BulkInsertAsync is not supported on tables with triggers that insert additional rows back into the same table;
        /// such inserts may fail with <see cref="InvalidOperationException"/>. Use <see cref="SxmEntity.SaveAsync()"/> for those entities instead.
        /// </para>
        /// <para>
        /// All entities must be new (<c>id == 0</c>) and of runtime type <typeparamref name="T"/>; the list is
        /// validated before any row is written, and any validation failure faults the context so the transaction
        /// rolls back on dispose. Rows are grouped <paramref name="statementCount"/> per INSERT statement,
        /// capped so no statement binds more than 1000 parameters. One prepared statement is reused across batches.
        /// </para>
        /// <para>
        /// Equivalent to <c>GetTable&lt;T&gt;().BulkInsertAsync(...)</c>. For a standalone insert that manages its
        /// own transaction use <see cref="SxmSql.BulkInsertAsync{T}"/>.
        /// </para>
        /// </remarks>
        /// <typeparam name="T">Entity type; must derive from <see cref="SxmEntity"/>.</typeparam>
        /// <param name="entities">New entities to insert.</param>
        /// <param name="statementCount">Rows per INSERT statement. Defaults to 20.</param>
        /// <param name="cancellationToken">Cancellation token checked between statements.</param>
        /// <returns>The number of rows inserted (0 when the context is faulted and the operation was skipped).</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="entities"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the list contains a null element or an entity of a different runtime type.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="statementCount"/> is less than 1.</exception>
        /// <exception cref="InvalidOperationException">Thrown when an entity already has an id or the entity type's schema is not registered.</exception>
        public Task<int> BulkInsertAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(IReadOnlyList<T> entities, int statementCount = SxmBulkInsertHelpers.DefaultBatchRows, CancellationToken cancellationToken = default)
            where T : SxmEntity
        {
            ThrowIfDisposed();

            try
            {
                if (statementCount < 1) throw new ArgumentOutOfRangeException(nameof(statementCount), "statementCount must be at least 1.");
                SxmBulkInsertHelpers.ValidateNewEntities(entities, nameof(entities));

                if (entities.Count == 0)
                    return Task.FromResult(0);

                Type entityType = typeof(T);
                for (int i = 0; i < entities.Count; i++)
                {
                    if (entities[i].GetType() != entityType)
                        throw new ArgumentException(
                            $"BulkInsertAsync requires all entities to be of type '{entityType.Name}'. Entity at index {i} is '{entities[i].GetType().Name}'.",
                            nameof(entities));
                }
            }
            catch
            {
                // Mark the transaction as faulted on any validation error so DisposeAsync rolls back.
                _sqlTransaction.EncounteredError = true;
                throw;
            }

            return ExecuteWriteAsync(async () =>
            {
                using var executor = CreateBulkQueryExecutor();
                return await SxmBulkInsertHelpers.InsertAsync(executor.ExecuteAsync, entities, statementCount, cancellationToken).ConfigureFalse();
            });
        }

        // ---------- Transaction management ------------------

        /// <summary>
        /// Executes a write operation immediately inside the shared context transaction.
        /// Mirrors <see cref="SxmSqlTransaction"/> semantics: once any operation has thrown (via LINQ,
        /// entity writes or named SQL on the shared transaction), subsequent operations are skipped
        /// (returning 0) and the transaction rolls back on dispose.
        /// The first failure is logged, marks the context as <see cref="IsFaulted"/>, and is rethrown.
        /// </summary>
        /// <param name="operation">The delegate performing the write and returning affected row count.</param>
        /// <returns>The number of rows affected, or 0 when the operation was skipped because the context is faulted.</returns>
        internal async Task<int> ExecuteWriteAsync(Func<Task<int>> operation)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            ThrowIfDisposed();

            if (_sqlTransaction.EncounteredError)
            {
                // Consistent with SxmSqlTransaction: silently skip subsequent statements after a failure.
                return 0;
            }

            EnsureLinqConnectionCurrent();

            try
            {
                return await operation().ConfigureFalse();
            }
            catch (System.Exception ex)
            {
                _sqlTransaction.EncounteredError = true;
                SxmLogging.Log(ex, $"SxmTransaction write operation failure. Database: '{_databaseName}'.");
                throw;
            }
        }

        /// <summary>
        /// Optionally commits the current transaction early while continuing to hold the connection.
        /// Auto-commit on dispose is the recommended pattern; use this only when you need to end the
        /// SQL transaction before the context is disposed.
        /// Write operations performed after an explicit commit start a new transaction.
        /// No-op when no transaction is open.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the context is faulted; call <see cref="RollbackTransactionAsync"/> instead.</exception>
        public async Task CommitTransactionAsync()
        {
            ThrowIfDisposed();

            if (_sqlTransaction.EncounteredError)
                throw new InvalidOperationException(
                    "Cannot commit: a previous operation on this context failed. " +
                    "Call RollbackTransactionAsync() to discard the transaction and reset the context.");

            if (_sxmConnection.CurrentTransaction == null) return;

            await _sxmConnection.FinishTransactionAsync(SxmDefines.CommitTransaction).ConfigureFalse();
        }

        /// <summary>
        /// Optionally rolls back the current transaction, discarding all uncommitted work, and resets
        /// the faulted state so the context can be used again (subsequent writes start a new transaction).
        /// No-op when no transaction is open (still clears the faulted state).
        /// </summary>
        public async Task RollbackTransactionAsync()
        {
            ThrowIfDisposed();

            try
            {
                if (_sxmConnection.CurrentTransaction != null)
                {
                    await _sxmConnection.FinishTransactionAsync(SxmDefines.RollbackTransaction).ConfigureFalse();
                }
            }
            finally
            {
                _sqlTransaction.EncounteredError = false;
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(SxmTransaction));
        }

        // ---------- Raw SQL query ------------------

        /// <summary>
        /// Execute a SQL SELECT (or any query returning rows) and materialize the result as a
        /// list of dictionaries (column name -> value). Parameters are added as @p0, @p1, ...
        /// Participates in the context transaction when one is active.
        /// Example: QueryAsync("SELECT * FROM UserRecord WHERE id = @p0", 42)
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="sql"/> is null or whitespace.</exception>
        internal async Task<List<Dictionary<string, object?>>> QueryAsync(string sql, params object?[] parameters)
        {
            if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));
            ThrowIfDisposed();

            SqliteConnection sqliteConnection = _sxmConnection.UnderlyingConnection
                ?? throw new InvalidOperationException("SQLite connection is not available.");

            // Use the shared SqliteConnection directly (safe - still not exposing it).
            await using SqliteCommand cmd = sqliteConnection.CreateCommand();
            cmd.CommandText = sql;

            // Enlist in the active shared transaction (Microsoft.Data.Sqlite requires the command's
            // Transaction property to be set when the connection has a pending local transaction).
            if (_sxmConnection.CurrentTransaction is SqliteTransaction sqliteTx)
            {
                cmd.Transaction = sqliteTx;
            }

            // Add parameters named @p0, @p1, ... to keep the API simple.
            for (int i = 0; i < (parameters?.Length ?? 0); i++)
            {
                var param = cmd.CreateParameter();
                param.ParameterName = $"@p{i}";
                param.Value = parameters![i] ?? DBNull.Value;
                cmd.Parameters.Add(param);
            }

            var results = new List<Dictionary<string, object?>>();

            await using SqliteDataReader reader = await cmd.ExecuteReaderAsync().ConfigureFalse();
            while (await reader.ReadAsync().ConfigureFalse())
            {
                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    string name = reader.GetName(i);
                    object? val = await reader.IsDBNullAsync(i).ConfigureFalse() ? null : reader.GetValue(i);
                    row[name] = val;
                }
                results.Add(row);
            }

            return results;
        }

        /// <summary>
        /// Creates a reusable executor for a series of row-returning write statements (e.g. batched
        /// <c>INSERT ... RETURNING id</c>). A single <see cref="SqliteCommand"/> is reused across calls so
        /// Microsoft.Data.Sqlite keeps the prepared statement when the SQL text repeats; only the
        /// parameter values are rebound. Dispose the returned object when the series is complete.
        /// </summary>
        internal BulkQueryExecutor CreateBulkQueryExecutor()
        {
            ThrowIfDisposed();

            SqliteConnection sqliteConnection = _sxmConnection.UnderlyingConnection
                ?? throw new InvalidOperationException("SQLite connection is not available.");

            return new BulkQueryExecutor(sqliteConnection, _sxmConnection.CurrentTransaction as SqliteTransaction);
        }

        /// <summary>
        /// Reuses one <see cref="SqliteCommand"/> for repeated row-returning statements.
        /// </summary>
        internal sealed class BulkQueryExecutor : IDisposable
        {
            private readonly SqliteCommand _cmd;
            private string? _lastSql;

            internal BulkQueryExecutor(SqliteConnection connection, SqliteTransaction? transaction)
            {
                _cmd = connection.CreateCommand();
                if (transaction != null)
                    _cmd.Transaction = transaction;
            }

            /// <summary>
            /// Executes <paramref name="sql"/> with positional parameters <c>@p0..@pN</c> and returns all rows.
            /// </summary>
            internal async Task<List<Dictionary<string, object?>>> ExecuteAsync(string sql, object?[] parameters)
            {
                if (!string.Equals(sql, _lastSql, StringComparison.Ordinal))
                {
                    _cmd.CommandText = sql;
                    _lastSql = sql;

                    _cmd.Parameters.Clear();
                    for (int i = 0; i < parameters.Length; i++)
                        _cmd.Parameters.Add(new SqliteParameter($"@p{i}", DBNull.Value));
                }

                for (int i = 0; i < parameters.Length; i++)
                    _cmd.Parameters[i].Value = parameters[i] ?? DBNull.Value;

                var results = new List<Dictionary<string, object?>>(parameters.Length == 0 ? 1 : 64);

                using SqliteDataReader reader = await _cmd.ExecuteReaderAsync().ConfigureFalse();
                int fieldCount = reader.FieldCount;
                string[] names = new string[fieldCount];
                for (int i = 0; i < fieldCount; i++)
                    names[i] = reader.GetName(i);

                while (reader.Read())
                {
                    var row = new Dictionary<string, object?>(fieldCount, StringComparer.Ordinal);
                    for (int i = 0; i < fieldCount; i++)
                        row[names[i]] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    results.Add(row);
                }

                return results;
            }

            public void Dispose() => _cmd.Dispose();
        }

        // ---------- Dispose ------------------------------

        /// <summary>
        /// Asynchronously disposes the context. When a transaction is open:
        /// commits it when no operation failed; rolls it back when the context is <see cref="IsFaulted"/>.
        /// Commit failures are logged and rethrown after a best-effort rollback.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            if (_isDisposed) return;

            try
            {
                // Only the owning context finishes the transaction. A joined context leaves
                // commit/rollback to the outer ambient SxmSqlTransaction.
                if (_ownsTransaction && _sxmConnection.CurrentTransaction != null)
                {
                    if (!_sqlTransaction.EncounteredError)
                    {
                        try
                        {
                            await _sxmConnection.FinishTransactionAsync(SxmDefines.CommitTransaction).ConfigureFalse();
                        }
                        catch (System.Exception ex)
                        {
                            SxmLogging.Log(ex, $"SxmTransaction auto-commit failure on dispose. Database: '{_databaseName}'.");
                            try { await _sxmConnection.FinishTransactionAsync(SxmDefines.RollbackTransaction).ConfigureFalse(); } catch { /* best effort */ }
                            throw;
                        }
                    }
                    else
                    {
                        try
                        {
                            await _sxmConnection.FinishTransactionAsync(SxmDefines.RollbackTransaction).ConfigureFalse();
                        }
                        catch (System.Exception ex)
                        {
                            // Log and continue cleanup; do not throw during rollback of a faulted context.
                            SxmLogging.Log(ex, $"SxmTransaction rollback failure on dispose. Database: '{_databaseName}'.");
                        }
                    }
                }
            }
            finally
            {
                CleanupLinqConnection();

                if (_ownsTransaction)
                {
                    // Disposing the owned ambient transaction pops it from the ambient stack and
                    // releases/destroys the private connection. The SQLite transaction has already
                    // been finished above, so its auto-commit is a no-op.
                    try { await _sqlTransaction.DisposeAsync().ConfigureFalse(); }
                    catch (System.Exception ex) { SxmLogging.Log(ex, $"SxmTransaction transaction dispose failure. Database: '{_databaseName}'."); }
                }

                _isDisposed = true;
            }

            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Synchronously disposes the context by blocking on <see cref="DisposeAsync"/>.
        /// </summary>
        /// <remarks>
        /// Prefer <c>await using</c> so that <see cref="DisposeAsync"/> is called instead.
        /// This overload blocks the calling thread while the transaction is committed or rolled
        /// back, which risks a deadlock if called on a UI thread or in any context with a
        /// single-threaded synchronization context. It exists to satisfy <see cref="IDisposable"/>
        /// for callers that cannot use <c>await using</c>.
        /// </remarks>
        public void Dispose()
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
            GC.SuppressFinalize(this);
        }

        private void CleanupLinqConnection()
        {
            if (_linqToDbDataConnection != null)
            {
                _contextRegistry.TryRemove(_linqToDbDataConnection, out _);
                try { _linqToDbDataConnection.Dispose(); } catch { /* best effort */ }
            }
        }

        /************************************************ RunStatementAsync (public forwarders) ************************************************/

        /// <summary>
        /// Executes a SQL statement or named statement with no parameters within this transaction and returns strongly-typed result records.
        /// </summary>
        /// <typeparam name="TResult">Type used to map each result record. Must have a parameterless constructor.</typeparam>
        /// <param name="sqlOrStatementName">Logical name of the SQL statement or direct SQL to execute.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains a list of mapped result records of type <typeparamref name="TResult"/>.</returns>
        /// <remarks>
        /// This method delegates to the underlying <see cref="SxmSqlTransaction"/> to execute the statement
        /// within the current transaction scope. The statement executes with no parameters and the results
        /// are automatically mapped to instances of <typeparamref name="TResult"/>.
        /// </remarks>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<TResult>> RunStatementAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(string sqlOrStatementName) where TResult : class, new()
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync<TResult>(sqlOrStatementName, new Dictionary<string, object?>());
        }

        /// <summary>
        /// Executes a named SQL statement mapping <paramref name="userObjectParameters"/> onto the statement's
        /// parameters and projecting results into a list of <typeparamref name="TResult"/> entities.
        /// </summary>
        /// <seealso cref="SxmSqlTransaction"/>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<TResult>> RunStatementAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(string sqlOrStatementName, T userObjectParameters) where TResult : class, new()
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync<T, TResult>(sqlOrStatementName, userObjectParameters);
        }

        /// <summary>
        /// Executes a named SQL statement with a dictionary of named parameters and projects results
        /// into a list of <typeparamref name="TResult"/> entities.
        /// </summary>
        /// <seealso cref="SxmSqlTransaction"/>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<TResult>> RunStatementAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(string sqlOrStatementName, Dictionary<string, object?> sqlStatementParameters) where TResult : class, new()
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync<TResult>(sqlOrStatementName, sqlStatementParameters);
        }


        /// <summary>
        /// Executes a SQL statement or named statement with no parameters within this transaction and returns raw result dictionaries.
        /// </summary>
        /// <param name="sqlOrStatementName">Logical name of the SQL statement or direct SQL to execute.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains a list of dictionaries, where each dictionary represents a result row with column names as keys and cell values as values.</returns>
        /// <remarks>
        /// This method delegates to the underlying <see cref="SxmSqlTransaction"/> to execute the statement
        /// within the current transaction scope. The statement executes with no parameters and returns
        /// untyped result dictionaries rather than mapped objects.
        /// </remarks>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName)
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync(sqlOrStatementName, new Dictionary<string, object?>());
        }

        /// <summary>
        /// Executes a named SQL statement mapping <paramref name="userObjectParameters"/> onto the statement's
        /// parameters and returns raw rows as dictionaries.
        /// </summary>
        /// <seealso cref="SxmSqlTransaction"/>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<Dictionary<string, object?>>> RunStatementAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(string sqlOrStatementName, T userObjectParameters)
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync<T>(sqlOrStatementName, userObjectParameters);
        }

        /// <summary>
        /// Executes a named SQL statement with a dictionary of named parameters and returns raw rows as dictionaries.
        /// </summary>
        /// <seealso cref="SxmSqlTransaction"/>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, Dictionary<string, object?> sqlStatementParameters)
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync(sqlOrStatementName, sqlStatementParameters);
        }

        /// <summary>
        /// Executes a named SQL statement with a list of positional parameter objects and projects results
        /// into a list of <typeparamref name="TResult"/> entities.
        /// </summary>
        /// <seealso cref="SxmSqlTransaction"/>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<TResult>> RunStatementAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TResult>(string sqlOrStatementName, List<object> sqlStatementParameters) where TResult : class, new()
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync<TResult>(sqlOrStatementName, sqlStatementParameters);
        }

        /// <summary>
        /// Executes a named SQL statement with a list of positional parameter objects and returns raw rows as dictionaries.
        /// </summary>
        /// <seealso cref="SxmSqlTransaction"/>
        /// <exception cref="ObjectDisposedException">Thrown if this <see cref="SxmTransaction"/> has been disposed.</exception>
        public Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, List<object> sqlStatementParameters)
        {
            ThrowIfDisposed();
            return _sqlTransaction.RunStatementAsync(sqlOrStatementName, sqlStatementParameters);
        }
    }
}
