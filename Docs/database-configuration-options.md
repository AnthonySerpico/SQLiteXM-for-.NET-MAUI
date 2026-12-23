# SQLiteXM Database Options

SQLiteXM provides a rich set of configuration options for controlling how SQLite databases are
initialized and managed. These options include:

- PRAGMA settings
- connection pooling
- WAL checkpointing
- logging
- timeouts
- database file locations

This guide describes these options and how they are applied in your app.

---

## Contents

**Getting oriented**
- [Initializing SQLiteXM](#initializing-sqlitexm)
- [Database Options](#database-options)
- [Recommended Starting Configuration](#recommended-starting-configuration)
- [Complete Configuration Example](#complete-configuration-example)
- [Option Validation](#option-validation)

**SQLite PRAGMA Settings**
- [Foreign Key Enforcement](#foreign-key-enforcement)
- [Journal Mode](#journal-mode)
- [Synchronous Mode](#synchronous-mode)
- [Busy Timeout](#busy-timeout)
- [Cache Size](#cache-size)
- [WAL Auto-Checkpoint](#wal-auto-checkpoint)
- [Temp Store](#temp-store)

**Connections and checkpoints**
- [Connection Management](#connection-management)
  - [Connection Pooling](#connection-pooling)
  - [Default Timeout](#default-timeout)
  - [Logging](#logging)
- [WAL Checkpoint Control](#wal-checkpoint-control)
  - [CheckPointConnection](#checkpointconnection)
  - [CheckPointWalMaxSize](#checkpointwalmaxsize)

**Hooks and file location**
- [Lifecycle Hooks](#lifecycle-hooks)
  - [OnConnectionOpened](#onconnectionopened)
  - [OnConnectionClosed](#onconnectionclosed)
  - [OnSchemaSynchronized](#onschemasynchronized)
- [Database Path Customization](#database-path-customization)
  - [DatabaseFolderOverride](#databasefolderoverride)

**Guidance**
- [Best Practices](#best-practices)
- [Configuration Profiles](#configuration-profiles)
  - [Mobile-Optimized Configuration](#mobile-optimized-configuration)
  - [High-Performance Configuration (Desktop)](#high-performance-configuration-desktop)
  - [Maximum Durability Configuration](#maximum-durability-configuration)

---

## Initializing SQLiteXM

As we learned in the [`Getting Started Guide`](./getting-started.md), initialization of SQLiteXM is performed once, typically during application startup.
The following example shows a typical initialization sequence for SQLiteXM.


```csharp
    // Create an array of all the entities used by your application
    Type[] applicationEntities = new Type[]
    {
        typeof(User), 
        typeof(Order)
    };

    // Open the SqlStatements.json file from the application package
    Stream sqlStatementsStream = await FileSystem.OpenAppPackageFileAsync("SqlStatements.json");

    // Start database initialization in the background
    SxmDatabase.StartInitialization(sqlStatementsStream, databaseOptions: null, applicationEntities);
```

The second parameter of `StartInitialization()` is an optional `SxmDatabaseOptions` instance used to 
customize the operation of SQLiteXM and the SQLite database. This will be the focus of the remainder of this guide.



`SxmDatabaseOptions` provides a type-safe way to configure SQLite database initialization. You can configure PRAGMA settings, connection pooling, lifecycle hooks, and other database behaviors without writing raw SQL.

If no options are supplied, SQLiteXM uses its default configuration and SQLite's built-in defaults where applicable.


## Database Options


The following table lists all options in `SxmDatabaseOptions` and their defaults, including connection lifecycle hooks.


| Option                    | Default                                   | Typical Recommendation                                                                       |
| ------------------------- | ----------------------------------------- |  --------------------------------------------------------------------------------------------|
| [`ForeignKeys`](#foreign-key-enforcement) | `false` (Off)                             | **`true`** for applications using foreign keys                                               |
| [`JournalModeOption`](#journal-mode) | `SxmJournalMode.Delete`                   | **`Wal`** for most applications                                                              |
| [`SynchronousModeOption`](#synchronous-mode) | `SxmSynchronousMode.Full`                 | **`Normal`** when using WAL                                                                  |
| [`BusyTimeout`](#busy-timeout) | `0` Milliseconds                          | **3–5 seconds** for most applications                                                        |
| [`CacheSize`](#cache-size) | `2000` (2000 KB)                          | Start with **2–4 MB** and tune as needed                                                     |
| [`WalAutoCheckpoint`](#wal-auto-checkpoint) | `1000` (1000 Pages)                       | **250–500 pages** for many mobile applications                                               |
| [`TempStore`](#temp-store) | `SxmTempStore.Default`                    | Usually leave at default; `Memory` can improve temporary operations when memory is available |
| [`CheckPointConnection`](#checkpointconnection) | `CheckPointConnection.Off`                | Usually leave at default unless you need explicit checkpoint control                         |
| [`CheckPointWalMaxSize`](#checkpointwalmaxsize) | `null` (No Value Set)                     | Configure when using `CheckPointConnection.MaxSize`                                          |
| [`EnableConnectionPooling`](#connection-pooling) | `true`                                    | **`true`** for most applications                                                       |
| [`DefaultTimeout`](#default-timeout) | `30 seconds`                              |**30 seconds** is a reasonable starting point for general application workloads         |
| [`EnableLogging`](#logging) | `false`                                   | **`true` during development;** `false` if production logging is not desired                 |
| [`DatabaseFolderOverride`](#databasefolderoverride) | SQLiteXM folder inside LocalApplicationData                      | Usually leave at the default application-local location                                     |
| [`OnConnectionOpened(...)`](#onconnectionopened) | None registered                           | Use only when connection-specific initialization, verification, or custom logic is required |
| [`OnConnectionClosed(...)`](#onconnectionclosed) | None registered                           | Use only when connection-close handling, cleanup, or instrumentation is required            |
| [`OnSchemaSynchronized(...)`](#onschemasynchronized) | None registered                         | Use when you want to log or audit the DDL SQLiteXM runs while creating or upgrading tables   |



Of the configuration options listed above, the following are among the most commonly used:

| Option | Purpose |
|----------|----------|
| ForeignKeys | Enables SQLite foreign key enforcement |
| JournalModeOption | Controls journaling mode (WAL is recommended for most apps) |
| SynchronousModeOption | Balances performance versus durability |
| BusyTimeout | Specifies how long SQLite waits for locked resources |
| EnableConnectionPooling | Enables connection reuse for improved performance |
| EnableLogging | Enables SQLiteXM logging and diagnostics |
| DatabaseFolderOverride | Overrides the default database storage location |

---

## Recommended Starting Configuration

These three settings provide a good balance of safety, durability, and performance
for most applications and are a recommended starting point for SQLiteXM.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
    ForeignKeys = true,
    JournalModeOption = SxmJournalMode.Wal,
    SynchronousModeOption = SxmSynchronousMode.Normal
};
```

## Complete Configuration Example

The example below shows every available `SxmDatabaseOptions` setting in use.
It is provided as a reference and is not intended as a recommended configuration.

```csharp

    SxmDatabaseOptions databaseOptions = new SxmDatabaseOptions()
    {
        // ✅ SQLite PRAGMA configuration
        ForeignKeys = true,
        JournalModeOption = SxmJournalMode.Wal,
        SynchronousModeOption = SxmSynchronousMode.Normal, // Recommended with WAL
        BusyTimeout = 3000,                                // Safe for multi-threaded apps (3s)
        CacheSize = 2048,                                  // 2 MB optimized starting cache
        WalAutoCheckpoint = 250,                           // Keeps WAL small on mobile (~1MB)
        TempStore = SxmTempStore.Memory,                   // RAM-based sorting and indexing

        // ✅ WAL checkpoint control
        CheckPointConnection = CheckPointConnection.MaxSize,
        CheckPointWalMaxSize = 2048,                       // 2 MB

        // ✅ Connection pooling & command limits
        DefaultTimeout = 30,                               // 30 second command timeout
        EnableConnectionPooling = true,

        // ✅ Logging control
        EnableLogging = false,

        // ✅ Secure, app-isolated database path for mobile/desktop
        // Store database directly in user's application data folder
        DatabaseFolderOverride = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
    };

    // The lifecycle hooks below are optional and can be used to run custom logic when a connection 
    // is opened or closed, or when SQLiteXM creates or upgrades an entity's table. Most applications 
    // will not need these hooks. The examples below show how to use the supplied connection to verify 
    // PRAGMA settings, and how to log the schema changes SQLiteXM makes.

    // ✅ Connection opened lifecycle hooks
    databaseOptions.OnConnectionOpened(connection =>
    {
        using Microsoft.Data.Sqlite.SqliteCommand cmd = connection.CreateCommand();
        cmd.CommandText = $"PRAGMA synchronous";
        long? synchronous = (long?) cmd.ExecuteScalar();
        if (synchronous == null)
        {
            throw new InvalidOperationException("SQLiteXM connection failed. Unable to read PRAGMA synchronous.");
        }
    });

    // ✅ Connection closed lifecycle hooks
    databaseOptions.OnConnectionClosed(() =>
    {
    });

    // ✅ Schema synchronized lifecycle hook
    // Called once per entity table after SQLiteXM has created it or brought it in line with the class.
    // args.DdlStatements is the exact list of CREATE / ALTER / DROP statements that were executed.
    databaseOptions.OnSchemaSynchronized(args =>
    {
        string action = args.TableCreated ? "created" : "synchronized";
        System.Diagnostics.Debug.WriteLine($"{args.DatabaseName}.{args.TableName} {action} in {args.Duration.TotalMilliseconds:0} ms");

        foreach (string ddl in args.DdlStatements)
        {
            System.Diagnostics.Debug.WriteLine($"    {ddl}");
        }
    });

```

---

## Option Validation

SQLiteXM checks the values in `SxmDatabaseOptions` at the very start of initialization, before any database
file is created or opened. Options you leave unset are not checked, because the defaults are always valid.
A problem with a value you did set is handled in one of two ways:

- **Errors stop initialization.** A value that cannot work makes initialization fail with an `ArgumentException`.
  The message lists every invalid option, not only the first, so you can correct them all in one pass.
  `StartInitialization(...)` runs in the background, so the exception reaches you when you await
  `SxmDatabase.EnsureReadyAsync()`. `InitializeAsync(...)` throws it directly. An option error is not written
  to the log file, because the log file is set up later in initialization.
- **Warnings are only logged.** A value that is valid but unusual or risky does not stop initialization.
  SQLiteXM writes the warnings to its log file later in initialization, after the databases have been set up,
  and only when `EnableLogging` is `true` (see [Logging](#logging)). With logging off, warnings are not reported anywhere.

An error message looks like this:

```text
SxmDatabaseOptions validation failed with 2 error(s):
  [1] CacheSize must be > 0 KB. Current: 0 KB
  [2] DatabaseFolderOverride must be an absolute path. Current: 'data\db' (Parameter 'SxmDatabaseOptions')
```

The table shows what is checked for each option:

| Option | Error (initialization fails) | Warning (logged only) |
|---|---|---|
| `BusyTimeout` | Below `0`, or above 2,147,483,647 ms | Above 60,000 ms (1 minute) |
| `CacheSize` | `0` or below, or above 1,048,576 KB (1 GB) | Below 2,048 KB (2 MB), or above 102,400 KB (100 MB) |
| `WalAutoCheckpoint` | Below `0`, or above 1,000,000 pages | From 1 to 99 pages, or above 10,000 pages |
| `DefaultTimeout` | Below `0` | `0`, or above 300 seconds (5 minutes) |
| `CheckPointWalMaxSize` | `0` or below, or above 1,048,576 KB (1 GB) | Below 2,048 KB, above 102,400 KB, or below the WAL file's normal size (see [CheckPointWalMaxSize](#checkpointwalmaxsize)) |
| `JournalModeOption`, `SynchronousModeOption`, `TempStore`, `CheckPointConnection` | A value that is not a member of the enum, for example a number cast to the enum type | `JournalModeOption` set to `Off` or `Memory`; `SynchronousModeOption` set to `Off` or `Extra` |
| `DatabaseFolderOverride` | A relative path, or a path that contains characters not allowed in a path | — |

SQLiteXM also warns about combinations of options that do not fit together:

- `JournalModeOption` is set to a mode other than `Wal`, but an option that only applies to WAL mode is also set
  (`WalAutoCheckpoint`, `CheckPointWalMaxSize`, or `CheckPointConnection` other than `Off`).
- `JournalModeOption` is `Wal` and `WalAutoCheckpoint` is `0`, which turns off SQLite's automatic checkpointing.
- `JournalModeOption` is `Wal` and neither `WalAutoCheckpoint` nor `CheckPointConnection` is set. This one is only a
  reminder that the defaults will be used. The [Recommended Starting Configuration](#recommended-starting-configuration)
  produces it, and no action is needed.
- `EnableConnectionPooling` is `false` and `BusyTimeout` is greater than `0`.

---

## SQLite PRAGMA Settings

### Foreign Key Enforcement

**Property:** `ForeignKeys`  
**Type:** `bool?`  
**Default:** `false` (Off) 

Enables or disables foreign key constraint enforcement.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	ForeignKeys = true  // Enforce referential integrity
};
```

**When to use:**
- ✅ Enable when you need referential integrity and are using foreign keys in your schema.
- ❌ Disable when you manage integrity manually or don't use foreign keys.

---

### Journal Mode

**Property:** `JournalModeOption`  
**Type:** `SxmJournalMode?`  
**Default:** `SxmJournalMode.Delete` 

Controls SQLite's journaling mechanism for transaction durability and concurrency.

**Available Modes:**
- `SxmJournalMode.Wal` - Write-Ahead Logging (recommended for most apps)
- `SxmJournalMode.Delete` - Traditional rollback journal
- `SxmJournalMode.Truncate` - Truncate journal instead of deleting
- `SxmJournalMode.Persist` - Keep journal file
- `SxmJournalMode.Memory` - In-memory journaling
- `SxmJournalMode.Off` - No journaling (dangerous!)

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	JournalModeOption = SxmJournalMode.Wal  // Best for concurrent access
};
```

**WAL Mode Benefits:**
- Multiple readers don't block writers
- Better concurrency for read-heavy workloads
- Faster in most scenarios

**When to use:**
- ✅ `Wal` - Most .NET MAUI apps (default recommendation)
- ⚠️ `Delete` - Network file systems (WAL not supported)
- ❌ `Off` - Never in production (no ACID guarantees)

---

### Synchronous Mode

**Property:** `SynchronousModeOption`  
**Type:** `SxmSynchronousMode?`  
**Default:** `SxmSynchronousMode.Full`  

Controls how aggressively SQLite syncs data to disk.

**Available Modes:**
- `SxmSynchronousMode.Off` (0) - No syncing (fastest, risk of corruption)
- `SxmSynchronousMode.Normal` (1) - Syncs at critical moments (recommended with WAL)
- `SxmSynchronousMode.Full` (2) - Sync after every operation (slowest, most durable)
- `SxmSynchronousMode.Extra` (3) - Extra paranoid mode

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	JournalModeOption = SxmJournalMode.Wal,
	SynchronousModeOption = SxmSynchronousMode.Normal  // Good balance
};
```

**When to use:**
- ✅ `Normal` with WAL - Recommended for most apps
- ⚠️ `Full` - When absolute durability is required (slower)
- ❌ `Off` - Only for temporary/cache databases

---

### Busy Timeout

**Property:** `BusyTimeout`  
**Type:** `long?` (milliseconds)  
**Default:** `0`

How long to wait when the database is locked before returning SQLITE_BUSY.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	BusyTimeout = 5000  // Wait up to 5 seconds
};
```

**Recommendations:**
- **Single-threaded apps:** 500-1000ms
- **Multi-threaded apps:** 3000-5000ms
- **High concurrency:** 10000ms+

---

### Cache Size

**Property:** `CacheSize`  
**Type:** `long?` (kilobytes)  
**Default:** `2000` (2000 KB) 

Amount of memory SQLite uses for caching database pages.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	CacheSize = 2048  // 2 MB cache (2048 KB)
};
```

**Sizing Guidelines:**
- **Small databases (<10MB):** 2 MB - 4 MB
- **Medium databases (10-100MB):** 8 MB - 16 MB
- **Large databases (>100MB):** 16 MB - 32 MB

**Note:** SQLiteXM specifies `CacheSize` in kilobytes and converts this value to the appropriate SQLite `cache_size` representation.

**Note:** Cache memory is associated with individual SQLite connections, so increasing the cache size can increase total memory usage when multiple connections are open.

---

### WAL Auto-Checkpoint

**Property:** `WalAutoCheckpoint`  
**Type:** `long?` (pages)  
**Default:** `1000` (1000 Pages) 

Number of pages in WAL file before automatic checkpoint.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	WalAutoCheckpoint = 1000  // Checkpoint every 1000 pages (~4MB)
};
```

**Recommendations:**
- **Mobile apps:** 250-500 pages (keep WAL small)
- **Desktop apps:** 1000-2000 pages
- **High-write apps:** 5000+ pages (checkpoint less frequently)

---

### Temp Store

**Property:** `TempStore`  
**Type:** `SxmTempStore?`  
**Default:** `SxmTempStore.Default` 

Where SQLite stores temporary tables and indices.

**Available Options:**
- `SxmTempStore.Default` (0) - Use compile-time default
- `SxmTempStore.File` (1) - Store on disk
- `SxmTempStore.Memory` (2) - Store in RAM (faster)

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	TempStore = SxmTempStore.Memory  // Faster temp operations
};
```

**When to use:**
- ✅ `Memory` - Most modern devices have sufficient RAM
- ⚠️ `File` - Low-memory devices or very large temp data

---

## Connection Management

### Connection Pooling

**Property:** `EnableConnectionPooling`  
**Type:** `bool?`  
**Default:** `true`

Enables reuse of database connections instead of creating new ones. Used by Microsoft.Data.Sqlite.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	EnableConnectionPooling = true  // Reuse connections (recommended)
};
```

**Benefits:**
- Faster connection acquisition
- Reduced overhead
- Better performance under load

**When to disable:**
- Debugging connection issues
- Special connection requirements per operation

---

### Default Timeout

**Property:** `DefaultTimeout`  
**Type:** `int?` (seconds)  
**Default:** `30`

Default command timeout for database operations. Used by Microsoft.Data.Sqlite.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	DefaultTimeout = 30  // 30 second command timeout
};
```

---

### Logging

**Property:** `EnableLogging`  
**Type:** `bool?`  
**Default:** `false`

Enables SQLiteXM's log file. SQLiteXM does not record every database operation. It records the errors it
encounters and its own warnings, such as the option warnings described in [Option Validation](#option-validation).
Each entry contains the time, the operation involved and the exception details.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	EnableLogging = true  // Write SQLiteXM errors and warnings to a log file
};
```

**Log file location:** entries are written to a file named `<default database name>.log` in the database folder,
next to the database files. For example, when the default database is named `MainDb`, the file is `MainDb.log`.
The database folder is the `SQLiteXM` folder inside `LocalApplicationData`, unless you set
[`DatabaseFolderOverride`](#databasefolderoverride). All entries go to this one file, including entries about
other databases.

When the file grows beyond 4 MB, it is renamed to `<default database name>.old.log`, replacing any earlier file
of that name, and a new log file is started. At most two log files exist at a time.

---

## WAL Checkpoint Control

SQLiteXM provides fine-grained control over when and how WAL checkpointing occurs.

### CheckPointConnection

**Property:** `CheckPointConnection`  
**Type:** `CheckPointConnection?`  
**Default:** `CheckPointConnection.Off`

Controls whether, and under what condition, SQLiteXM forces a WAL checkpoint when a connection closes. Applies only when 
`JournalModeOption` is `SxmJournalMode.Wal`. SQLite's own automatic checkpointing is unaffected by this setting.

A **checkpoint** copies committed changes from the WAL file back into the main database file. SQLite offers several 
checkpoint modes; SQLiteXM uses two of them:

- **Passive** - copies as much of the WAL as it can without waiting for other readers or writers. It never blocks, 
  but it leaves the WAL file at its current size.
- **Truncate** - waits for other readers and writers to finish, copies the entire WAL, then resets the WAL file to 
  zero length. This reclaims disk space but may briefly block other connections.

**Options:**
- `CheckPointConnection.Off` - SQLiteXM does not force a checkpoint. Only SQLite's automatic checkpointing applies.
- `CheckPointConnection.OnConnectionClose` - SQLiteXM forces a passive checkpoint every time a connection closes, regardless of WAL size.
- `CheckPointConnection.MaxSize` - SQLiteXM forces a truncate checkpoint when a connection closes, but only if the WAL file is larger than `CheckPointWalMaxSize` KB at that moment. Requires `CheckPointWalMaxSize` to be set; otherwise no checkpoint is forced.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	JournalModeOption = SxmJournalMode.Wal,
	CheckPointConnection = CheckPointConnection.MaxSize,
	CheckPointWalMaxSize = 8192  // Checkpoint when connection closes if WAL > 8192 KB (8 MB)
};
```



### CheckPointWalMaxSize

**Property:** `CheckPointWalMaxSize`  
**Type:** `int?` (kilobytes)  
**Default:** `null` (No Value Set) 

WAL file size threshold, in kilobytes, used with `CheckPointConnection.MaxSize`. The size is checked only when a connection closes; 
if the WAL file is larger than this value at that moment, SQLiteXM forces a truncate checkpoint (see [CheckPointConnection](#checkpointconnection)). 
Has no effect unless `CheckPointConnection` is `MaxSize`.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	CheckPointConnection = CheckPointConnection.MaxSize,
	JournalModeOption = SxmJournalMode.Wal,
	CheckPointWalMaxSize = 8192  // Checkpoint when connection closes if WAL > 8192 KB (8 MB)
};
```

**Recommendations:**

Set `CheckPointWalMaxSize` to about **2–4 times the WAL file's normal size**.

The WAL file's normal size is roughly `WalAutoCheckpoint` × 4 KB (4 KB is SQLite's default page size). SQLite's automatic 
checkpoint copies changes into the database but does not shrink the WAL file; it reuses the file from the start. The WAL file 
therefore normally stays at about that size, and that is not a sign of a problem.

A threshold below the normal size works against you: SQLiteXM would force a truncate checkpoint on almost every connection close, 
before SQLite's automatic checkpoint ever gets a chance to run.

| Profile | `WalAutoCheckpoint` | Normal WAL size | Suggested `CheckPointWalMaxSize` |
|---|---|---|---|
| Mobile apps | 250–500 pages | 1–2 MB | 2048–8192 KB (2–8 MB) |
| Desktop apps | 1000–2000 pages (1000 is SQLite's default) | 4–8 MB | 8192–32768 KB (8–32 MB) |

When `EnableLogging` is `true`, SQLiteXM logs a warning during initialization if `CheckPointWalMaxSize` is smaller than the WAL file's 
normal size.

---

## Lifecycle Hooks

SQLiteXM allows you to hook into connection and schema lifecycle events for custom logic.

Most applications will never need lifecycle hooks. They are intended for advanced scenarios where custom logic should run whenever a SQLite connection is opened or closed, or whenever SQLiteXM changes the structure of a table.

### OnConnectionOpened

Executes custom code after a connection is opened and PRAGMA settings are applied.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	ForeignKeys = true,
	JournalModeOption = SxmJournalMode.Wal
};

// Add opened hook
options.OnConnectionOpened(connection =>
{
	// Verify PRAGMA settings
	using SqliteCommand cmd = connection.CreateCommand();
	cmd.CommandText = "PRAGMA foreign_keys";
	long? fkEnabled = (long?)cmd.ExecuteScalar();

	if (fkEnabled != 1)
	{
		throw new InvalidOperationException("Foreign keys not enabled!");
	}

	Console.WriteLine("Connection opened successfully");
});
```

**Use cases:**
- Verify PRAGMA settings
- Log connection events
- Initialize connection-specific state
- Register custom SQLite functions

---

### OnConnectionClosed

Executes custom code after a connection is closed.

```csharp
options.OnConnectionClosed(() =>
{
	Console.WriteLine("Connection closed");
	// Cleanup, logging, metrics, etc.
});
```

**Use cases:**
- Cleanup resources
- Log connection lifetime
- Update metrics
- Trigger maintenance tasks

---

### OnSchemaSynchronized

Executes custom code after SQLiteXM has created or synchronized the table for one entity class.

SQLiteXM does not use database migration scripts. When an entity is registered (through `StartInitialization` or
`RegisterEntitiesAsync`), SQLiteXM compares the entity class to its corresponding table that already exists and runs whatever
DDL - Data Definition Language, meaning `CREATE`, `ALTER`, and `DROP` statements - is needed to make them
match. This hook hands you the exact list of statements that ran, once per table.

```csharp
options.OnSchemaSynchronized(args =>
{
	string verb = args.TableCreated ? "created" : "synchronized";
	Console.WriteLine($"{args.DatabaseName}.{args.TableName} {verb} in {args.Duration.TotalMilliseconds:0} ms");

	foreach (string ddl in args.DdlStatements)
	{
		Console.WriteLine($"  {ddl}");
	}
});
```

The handler receives an `SxmSchemaSynchronizedEventArgs` with these properties:

| Property        | Type                    | Meaning                                                                                     |
| --------------- | ----------------------- | ------------------------------------------------------------------------------------------- |
| `DatabaseName`  | `string`                | The database that owns the table                                                            |
| `TableName`     | `string`                | The table name (always the entity's class name)                                             |
| `TableCreated`  | `bool`                  | `true` if the table did not exist and was created; `false` if an existing table was updated |
| `DdlStatements` | `IReadOnlyList<string>` | Every statement executed, in order. Empty when the table already matched the entity        |
| `Duration`      | `TimeSpan`              | How long the create/synchronize pass took                                                   |

A typical upgrade might report:

```
Chinook.Product synchronized in 12 ms
  ALTER TABLE "Product" RENAME COLUMN "Title" TO "Name"
  ALTER TABLE "Product" ADD COLUMN "Category" TEXT not null default 'General'
  CREATE INDEX "IDX_Product_Name" ON "Product" ("Name")
  ALTER TABLE "Product" DROP COLUMN "Barcode"
```

Handlers run synchronously on the thread performing the registration. If a handler throws, the
registration of that entity fails with the handler's exception - the same rule the connection hooks follow -
so keep handlers short and defensive.

**Use cases:**
- Write a migration audit log so support can see how a user's database was upgraded
- Surface schema changes in diagnostic or debug builds
- Collect timing metrics for schema work during startup
- Confirm in tests that an attribute change produced the DDL you expected

> 💡 The QueryGalleryDemo sample's **Schema Evolution** category is built on this hook. Each example shows
> a table's columns and indexes before and after registration, the rows that survived, and the DDL
> reported here.

---

## Database Path Customization

### DatabaseFolderOverride

**Property:** `DatabaseFolderOverride`  
**Type:** `string?`  
**Default:** `null` (SQLiteXM folder inside Environment.SpecialFolder.LocalApplicationData)

Override the default database file location.

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	DatabaseFolderOverride = Environment.GetFolderPath(
		Environment.SpecialFolder.ApplicationData
	)
};
```

**Common Locations:**

```csharp
// User's local application data folder
DatabaseFolderOverride = Environment.GetFolderPath(
	Environment.SpecialFolder.LocalApplicationData
)

// Application data folder
DatabaseFolderOverride = Environment.GetFolderPath(
	Environment.SpecialFolder.ApplicationData
)

// Custom path
DatabaseFolderOverride = Path.Combine(
	FileSystem.AppDataDirectory, "databases")
```

---


## Best Practices

### 1. **Choose the Right Journal Mode**

```csharp
// ✅ Recommended for mobile apps
JournalModeOption = SxmJournalMode.Wal

// ⚠️ Only if WAL is not supported
JournalModeOption = SxmJournalMode.Delete
```

### 2. **Pair WAL with Normal Synchronous**

```csharp
// ✅ Good balance of performance and durability
JournalModeOption = SxmJournalMode.Wal,
SynchronousModeOption = SxmSynchronousMode.Normal
```

### 3. **Enable Foreign Keys**

```csharp
// ✅ Protect data integrity
ForeignKeys = true
```

### 4. **Configure Busy Timeout**

```csharp
// ✅ Avoid SQLITE_BUSY errors
BusyTimeout = 5000  // 5 seconds
```

### 5. **Control WAL Growth**

```csharp
// ✅ Keep WAL file size manageable on mobile
WalAutoCheckpoint = 250,      // WAL normally stays at about 1 MB
CheckPointConnection = CheckPointConnection.MaxSize,
JournalModeOption = SxmJournalMode.Wal,
CheckPointWalMaxSize = 2048   // 2048 KB (2 MB) - about twice the normal WAL size
```

### 6. **Verify Settings with Hooks**

```csharp
// ✅ Catch configuration issues early
options.OnConnectionOpened(connection =>
{
	// Verify critical PRAGMA settings
});
```

### 7. **Size Cache Appropriately**

```csharp
// Small database (< 10 MB)
CacheSize = 2048  // 2 MB

// Medium database (10-100 MB)
CacheSize = 4096  // 4 MB

// Large database (> 100 MB)
CacheSize = 8192  // 8 MB
```

---

## Configuration Profiles

### Mobile-Optimized Configuration

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	ForeignKeys = true,
	JournalModeOption = SxmJournalMode.Wal,
	SynchronousModeOption = SxmSynchronousMode.Normal,
	BusyTimeout = 5000,
	CacheSize = 2048,
	WalAutoCheckpoint = 250,
	TempStore = SxmTempStore.Memory,
	CheckPointConnection = CheckPointConnection.MaxSize,
	CheckPointWalMaxSize = 2048,  // 2048 KB (2 MB)
	EnableConnectionPooling = true,
	EnableLogging = false
};
```

### High-Performance Configuration (Desktop)

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	ForeignKeys = true,
	JournalModeOption = SxmJournalMode.Wal,
	SynchronousModeOption = SxmSynchronousMode.Normal,
	BusyTimeout = 10000,
	CacheSize = 16384,  // 16 MB
	WalAutoCheckpoint = 5000,  // WAL normally stays at about 20 MB
	TempStore = SxmTempStore.Memory,
	CheckPointConnection = CheckPointConnection.MaxSize,
	CheckPointWalMaxSize = 40960,  // 40960 KB (40 MB) - about twice the normal WAL size
	EnableConnectionPooling = true,
	DefaultTimeout = 60
};
```

### Maximum Durability Configuration

```csharp
SxmDatabaseOptions options = new SxmDatabaseOptions
{
	ForeignKeys = true,
	JournalModeOption = SxmJournalMode.Wal,
	SynchronousModeOption = SxmSynchronousMode.Full,  // Maximum durability
	BusyTimeout = 30000,
	CacheSize = 4096,
	WalAutoCheckpoint = 100,  // Checkpoint frequently
	CheckPointConnection = CheckPointConnection.OnConnectionClose,
	EnableConnectionPooling = true
};
```

