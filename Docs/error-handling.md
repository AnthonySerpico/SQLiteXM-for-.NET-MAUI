# Error Handling

This guide explains how SQLiteXM reports failures, which exception types you can
expect, and how to write recovery logic that stays correct as the library evolves.

---

## The Short Version

SQLiteXM deliberately does **not** funnel every failure into a single exception type.
Three categories reach your code, and each one needs different handling:

| Category | Exception type | What it means |
|----------|----------------|---------------|
| Library operational failure | `SxmException` | SQLiteXM could not complete the operation. Branch on `ErrorCode`. |
| SQLite engine failure | `Microsoft.Data.Sqlite.SqliteException` | SQLite itself refused the operation. Inspect `SqliteErrorCode`. |
| Standard .NET exception | `OperationCanceledException`, `ArgumentException`, `InvalidOperationException`, and similar | Cancellation, usage errors, and runtime conditions. SQLiteXM does not wrap these. Handle exactly as you would anywhere else. |

The most important consequence: **catching `SxmException` alone is not sufficient.**
For example, a `SqliteException` will pass straight through it.

```csharp
try
{
	await customer.SaveAsync();
}
catch (SxmException ex)
{
	// Library-level failure.
}
catch (SqliteException ex)
{
	// SQLite engine failure — NOT wrapped, and not caught above.
}
```

---

## Why SQLite Exceptions Are Not Wrapped

`SqliteException` propagates unchanged, by design. It carries `SqliteErrorCode` and
`SqliteExtendedErrorCode`, and those values are what recovery decisions depend on —
retrying on `SQLITE_BUSY`, backing off on `SQLITE_LOCKED`, reporting a constraint
violation to the user. Wrapping it would either discard that detail or force you to
dig it back out of an inner exception.

```csharp
int sqliteBusy = 5; // SQLITE_BUSY: another connection holds a lock on the database.

try
{
    await customer.SaveAsync();
}
catch (SqliteException ex) when (ex.SqliteErrorCode == sqliteBusy)
{
	// SQLiteXM's BusyTimeout has already elapsed by this point. Retrying after a
	// short delay is reasonable only if the operation is safe to repeat (idempotent).
}
```

Because SQLiteXM never produces this type itself, there is no SQLiteXM error code
for "a SQLite error occurred." If you need the engine's own detail, catch `SqliteException`.

---

## Branching on `SxmException`

`SxmException.ErrorCode` is the supported way to distinguish library failures. It is
strongly typed, and the same value is mirrored in `Data["sxmErrorCode"]` for logging.

```csharp
catch (SxmException ex) when (ex.ErrorCode == SxmDefines.SxmErrorCode.TableHasDependents)
{
	// Drop the referencing tables first.
}
```

Prefer exception filters (`when`) over `if` tests inside the `catch` body. A filter
that does not match leaves the exception travelling up the stack untouched, which
preserves the original stack trace for handlers above you.

Never branch on `ex.Message`. Message text is not part of the contract and may be
reworded in any release.

### Error Codes

Every value below is produced by library code — codes that became unreachable were
removed in 2.0.0. Two of them, `AcquireLease` and `NoDatabaseExists`, are currently
raised only by internal components that no public API calls, so you are unlikely
to see them.

Codes fall into two groups. **Specific conditions** identify a precise, known
situation and usually tell you exactly what to fix. **Failure categories** classify
a wrapped operational failure by the kind of operation that failed; for these, the
category tells you *where* the failure happened and `InnerException` carries the
root cause.

#### Specific conditions

| Code | Meaning |
|------|---------|
| `MissingSQL` | A required SQL statement was not supplied. |
| `LockDb` | The database lock could not be acquired. |
| `NoDatabaseExists` | The named database does not exist. |
| `UnknownSynchCommand` | Unrecognized table synchronization command. |
| `UnknownSqlStatement` | The named statement is not in `SqlStatements.json`. |
| `InvalidDBName` | The database name is not valid. |
| `DbVersionFormatError` | The database version number is malformed. |
| `AcquireLease` | A shared connection is closing and cannot be acquired. |
| `ConnectionBlockedBackgrounded` | Connection creation blocked because the app is backgrounded. |
| `TableHasDependents` | The table is referenced by foreign keys and cannot be dropped. |

#### Failure categories

| Code | Meaning |
|------|---------|
| `ConnectionFailure` | A connection could not be created or released. |
| `LockFailure` | Acquiring or releasing a connection lock failed unexpectedly. |
| `QueryFailure` | A query or statement failed to execute. |
| `SchemaFailure` | A schema operation failed, such as building the schema, creating a table, or reading the database version. |
| `DataConversionFailure` | A database value could not be read or converted to the expected type, usually an entity/schema mismatch. |
| `MappingFailure` | An entity, column, or association could not be mapped. |
| `TransactionFailure` | A transaction could not be created, or a `COMMIT` or `ROLLBACK` failed. |

For any category code, `ex.Message` already carries the root-cause text from the
underlying exception, and `InnerException` remains available for the full detail:

```csharp
catch (SxmException ex) when (ex.ErrorCode == SxmDefines.SxmErrorCode.QueryFailure)
{
	logger.LogError(ex.InnerException, "Query failed: {Message}", ex.Message);
}
```

---

## Diagnostic Context

A SQLiteXM failure carries two distinct pieces of text, and they never hold the
same string:

- **`Message`** answers *what went wrong*. On a wrapped failure it is the message
  of the underlying exception, hoisted to the top level so the root cause is
  readable without unwrapping `InnerException`.
- **`Context`** answers *what SQLiteXM was doing*. For example, the database,
  table, or SQL statement involved.

`Context` is most valuable on the pass-through path, where a bare
`SqliteException` would otherwise tell you nothing about the operation that
surfaced it.

`SxmException` exposes its context directly through the `Context` property, while
other exception types, such as `SqliteException`, carry the same information and are
read through the `GetSxmContext()` extension method, which works on everything
SQLiteXM can surface, so you never need to know where the value is stored:

```csharp
catch (SxmException ex)
{
	logger.LogError(ex, "SQLiteXM failure {Code}: {Context}", ex.ErrorCode, ex.Context);
}
catch (SqliteException ex)
{
	logger.LogError(ex, "SQLite failure {Code} during {Context}", ex.SqliteErrorCode, ex.GetSxmContext());
}
```

A few things to keep in mind:

- **Context is never null.** Both `Context` and `GetSxmContext()` return an empty
  string when nothing was recorded, so they can be logged or concatenated without
  a null check. An empty result means no context was attached — for example on a
  validation guard such as `TableHasDependents`, which is thrown directly rather
  than wrapped and whose message already names the table and its dependents.
- **The innermost context wins.** An existing value is never overwritten, so the
  most specific operation is the one you see.
- **Context is independent of logging.** Attaching context is done at the point
  of failure, not by the logger. Turning logging off does not remove it.
- **Do not branch on it.** The wording is free-form and may change. Use `ErrorCode`.

---

## What Can Each API Throw?

The tables below answer the question you actually have at a call site: *what is
worth catching here, and what would I do about it?*

**How to read them.** The **`SxmException` codes** column lists the `ErrorCode`
values worth catching — failures that are realistically likely and that you can
act on, whether that means fixing the code, telling the user, or retrying. The
**Also possible** column lists the other exception types that can reach you, and
is the reason you still want a general arm at the end. The **Notes** column
answers the question behind the question: *did anything change, and is my data
intact?*

Two things to keep in mind before using these tables:

- **Completeness varies by design.** Narrow APIs such as `CommitTransactionAsync` list
  every `SxmException` code they can produce. Façade APIs such as `SaveAsync`
  run through the connection, query, and mapping layers, so their realistic
  failure surface is most of the enum. For those, the table names the codes you
  will actually hit and then says *any code from an inner operation*. That is a
  deliberate statement, not an omission — treat those lists as a starting point,
  not a closed set.
- **`SqliteException` is listed separately on purpose.** It is never wrapped, so
  it bypasses a `catch (SxmException)` arm entirely. Where it appears in **Also
  possible**, a `catch (SqliteException)` arm is the difference between handling
  the failure and missing it.

Cancellation is omitted from every row. Any `async` API here can throw
`OperationCanceledException` when you pass a token that is signalled, and the
handling is always the same — let it through.

### Startup and Initialization

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmDatabase.StartInitialization` | — | none | Fire-and-forget. Initialization runs in the background and **failures do not surface here** — they surface at `EnsureReadyAsync`. |
| `SxmDatabase.InitializeAsync` | `InvalidDBName`, `DbVersionFormatError`, `UnknownSynchCommand` — all mean a malformed SQL statements file<br>`SchemaFailure` | `ArgumentException`, `InvalidOperationException`, `SqliteException` | `InvalidOperationException` means the database name was already registered. `ArgumentException` comes from options validation, an unreadable stream, or a problem in the SQL statements file (for a file problem, the specific reason is in the inner exception). Both are setup bugs — fix the call, do not retry. |
| `SxmDatabase.EnsureReadyAsync` | `InvalidDBName`, `DbVersionFormatError`, `UnknownSynchCommand`, `SchemaFailure`, `MappingFailure` | `ArgumentException`, `InvalidOperationException`, `InvalidDataException`, `SqliteException` | Surfaces failures from the background initialization started by `StartInitialization`: whatever `InitializeAsync` or `RegisterEntitiesAsync` threw arrives here unchanged, so the notes on those two rows apply. Await it before first use. |
| `SxmDatabase.RegisterEntitiesAsync` | `SchemaFailure`, `MappingFailure` | `ArgumentException`, `InvalidOperationException`, `InvalidDataException`, `SqliteException` | `ArgumentException` means a type does not derive from `SxmEntity` or is abstract. `InvalidOperationException` means SQLiteXM is not initialized yet, or two entity classes share a name. `InvalidDataException` means the entity's `[Table(Database = ...)]` names a database that is not configured. On failure the entity's registration is rolled back, so a corrected retry is safe. Returns silently for a null or empty list once SQLiteXM is initialized. |

### Entities

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmEntity.SaveAsync` | `DataConversionFailure` (entity and stored schema have diverged), `ConnectionBlockedBackgrounded` (app is backgrounded)<br><br>**Plus any code from the underlying connection, query, or mapping operation** | `InvalidOperationException`, `SqliteException` | Runs through connection acquisition, statement execution, and value mapping, so connection, lock, query and conversion failures all surface here. **Inside a faulted transaction this returns without doing anything rather than throwing** — a silent no-op, not a success. `SqliteException` is the arm that catches constraint violations. An entity type that has not been registered throws `InvalidOperationException` when the entity is constructed, before `SaveAsync` can be called. |
| `SxmEntity.DeleteAsync` | `QueryFailure`, `SchemaFailure`<br><br>**Plus any code from the underlying connection or query operation** | `InvalidOperationException`, `SqliteException` | No-ops if the record does not exist, and no-ops inside a faulted transaction. A foreign-key violation arrives as `SqliteException`, not `SxmException`. |

### Queries and Statements

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmSql.RunStatementAsync` | `QueryFailure`, `ConnectionFailure`, `ConnectionBlockedBackgrounded` (app is backgrounded), `DataConversionFailure` (typed overloads: a row could not be converted to the result type), `UnknownSqlStatement` (parameter-object overloads: the statement has no identifiable target table), `MissingSQL` (a named statement whose SQL text is empty), `TransactionFailure` (the commit failed) | `ArgumentException`, `SqliteException` | **`ArgumentException` covers the most common mistakes:** a null or empty name, a name that is not in the statements file, and SQL that SQLite cannot compile (a syntax error, or a table or column that does not exist). None of these arrives as `SxmException` or `SqliteException`. Each call uses a private connection, so `LockDb` and `AcquireLease` do not occur. Constraint violations arrive as `SqliteException` — this is the most common place to need that arm. |
| `SxmTransaction.RunStatementAsync` | Same as `SxmSql.RunStatementAsync` | `ArgumentException`, `ObjectDisposedException`, `SqliteException` | Reuses the transaction's existing connection, so connection-acquisition codes are less likely. A failure marks the context faulted: subsequent writes and `RunStatementAsync` calls no-op (a skipped statement returns an empty list) and `CommitTransactionAsync` throws until you call `RollbackTransactionAsync`. |
| `SxmTable<T>.LoadWith` / enumeration | — | `ArgumentException`, `SqliteException`, `InvalidOperationException`, `NotSupportedException` | **`LoadWith` validates the navigation property immediately** and throws `ArgumentException` (or `ArgumentNullException`) at the call if the expression does not select a registered navigation property. **Execution of the query is deferred:** query failures surface when the query is enumerated or awaited, and they are not wrapped, so a query that fails to run arrives as `SqliteException`. Put the `try` around both the `LoadWith` call and the enumeration. `NotSupportedException` means an expression LinqToDB cannot translate. |

### Transactions

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmTransaction.CommitTransactionAsync` | `TransactionFailure` | `InvalidOperationException`, `ObjectDisposedException`, `SqliteException` | `InvalidOperationException` means an earlier operation on this context failed — call `RollbackTransactionAsync` instead. No-ops when no transaction is open. **If the commit throws, the work was not persisted.** Call `RollbackTransactionAsync` to discard it. Otherwise, when the transaction block exits, SQLiteXM retries the commit and, if that also fails, attempts a rollback before rethrowing. |
| `SxmTransaction.RollbackTransactionAsync` | `TransactionFailure` | `ObjectDisposedException`, `SqliteException` | Clears the faulted state even if the rollback fails, so the context is reusable afterwards. Safe to call when no transaction is open. |

### Connections and Lifecycle

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmLifecycleManager.OnSleep`<br>`SxmLifecycleManager.OnResume` | — | — | **Deliberately do not throw.** Both are idempotent and safe to call from platform lifecycle callbacks without a `try`. See [Application Lifecycle](application-lifecycle.md). |

### Schema and Diagnostics

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmSql.DropTableAsync` | `TableHasDependents` — other tables reference this one<br>`QueryFailure`, `SchemaFailure`, `ConnectionFailure`, `ConnectionBlockedBackgrounded`, `TransactionFailure` | `ArgumentException`, `SqliteException` | `TableHasDependents` is raised **before any DDL runs**, so the schema is untouched and the message names every dependent table in the order you need to drop them. `ArgumentException` means the table name is null or blank. |

<!-- The following section is a placeholder for future expansion. It is not yet complete.
### Key-Value Store

Every `SxmStore` method shares one shape, so they are listed together.

| API | `SxmException` codes | Also possible | Notes |
|---|---|---|---|
| `SxmStore.GetTypeAsync`<br>`SxmStore.RemoveAsync`<br>`SxmStore.ContainsKeyAsync`<br>`SxmStore.ClearAsync` | `QueryFailure`<br><br>**Plus any code from connection acquisition** | `ArgumentNullException`, `InvalidOperationException`, `SqliteException` | `ArgumentNullException` means a null or empty key. `InvalidOperationException` means an ambient transaction is open against a different database. **Missing keys are not errors**: `GetTypeAsync` returns `null` and `RemoveAsync` returns `false`. |

-->
---

## Cancellation and Usage Errors

These propagate unchanged so that normal .NET semantics hold:

- `OperationCanceledException` / `TaskCanceledException` — cooperative cancellation.
  Let these through; do not convert them into failures.
- `ArgumentException`, `InvalidOperationException`, `NotSupportedException` — these
  signal a bug in calling code. Fix the call, do not catch and continue.
- `OutOfMemoryException` — never wrapped. Allocating a wrapper while memory is
  exhausted could itself fail and replace a clear error with a confusing one.

```csharp
try
{
	await LoadAsync(cancellationToken);
}
catch (OperationCanceledException)
{
	return;     // Expected when the user navigates away.
}
```

Truly fatal conditions such as `StackOverflowException` are not listed above
because the runtime does not deliver them to managed `catch` blocks at all — the
process terminates. No library policy applies.

---

## A Complete Handler

Ordering matters: the most specific filters come first, and the general
`SxmException` catch comes after the targeted ones.

```csharp
try
{
	await SxmSql.DropTableAsync(nameof(Customer));
}
catch (OperationCanceledException)
{
	throw;                                      // Never swallow cancellation.
}
catch (SxmException ex) when (ex.ErrorCode == SxmDefines.SxmErrorCode.TableHasDependents)
{
	await ShowAsync("Remove the referencing tables first.");
}
catch (SxmException ex)
{
	logger.LogError(ex, "SQLiteXM failure {Code}: {Context}", ex.ErrorCode, ex.Context);
	throw;
}
catch (SqliteException ex)
{
	logger.LogError(ex, "SQLite failure {Code}", ex.SqliteErrorCode);
	throw;
}
```

---

## Related Reading

- [Application Lifecycle](application-lifecycle.md) — handling
  `ConnectionBlockedBackgrounded` during app backgrounding.
- [Schema Evolution](schema-evolution.md) — `TableHasDependents` and dependent-table
  drop ordering.
- [Concurrency](concurrency.md) — lock contention and `SQLITE_BUSY`.
