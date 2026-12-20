# SQLiteXM Documentation

Welcome to the SQLiteXM documentation.

The documentation is organized around the way you are likely to use SQLiteXM:
start with the fundamentals, then move into the areas you need as your application
develops.

---

## 🚀 Start Here

### [Getting Started](getting-started.md)

**Start here if you are new to SQLiteXM.**

A step-by-step introduction to adding SQLiteXM to a .NET MAUI application,
initializing SQLiteXM, configuring the database, defining entities, and performing
basic database operations.

**Recommended first read.**

### [Basic Initialization](basic-initialization.md)

Getting Started shows you how to call `StartInitialization` and `EnsureReadyAsync`,
but leaves it up to you to decide *where* in your app to call them. This guide
answers that question — covering where to start initialization, where to confirm
the database is ready, and how to structure that depending on how early your app
needs database access.

**Read this when:** You've finished Getting Started and are ready to wire up
database initialization for real (`MauiProgram`, `App.OnStart()`, or before
`AppShell` is constructed).

---

## 🧱 Build Your Data Model

Once SQLiteXM is running, learn how to define and work with your application's
data model.

### [Defining Entities](defining-entities.md)

Learn how to define SQLiteXM entities and configure tables, columns, indexes,
primary keys, foreign keys, and other entity mapping features.

**Read this when:** You are designing or modifying your application's data model.

### [Supported Data Types](supported-data-types.md)

Reference for the C# data types supported by SQLiteXM and how they are mapped
to SQLite data types.

**Read this when:** You are deciding which property types to use in your entities.

---

## 💾 Work With Your Data

### [Working with Data](working-with-data.md)

Learn how to query, insert, update, and delete data using SQLiteXM, including
LINQ, SQL, entity persistence, and transactions.

**Read this when:** You are ready to build your application's data access logic.

### [LINQ Queries](linq-queries.md)

Learn SQLiteXM LINQ extensions and how to use LINQ to query and manipulate data in SQLiteXM.

**Read this when:** You want to access the database using LINQ.

### [Loading Related Data](./loading-related-data.md)

Learn how to define navigation properties and use `LoadWith` to load related entities along with
your main query, instead of fetching them one at a time.

**Read this when:** Your entities reference each other through `[ForeignKey]` and you want the
related objects filled in automatically.

### [Concurrency](concurrency.md)

Learn how to safely use SQLiteXM in concurrent scenarios, including which patterns
are safe, which are unsafe, and how to structure your code for concurrent operations.

**Read this when:** You need to perform database operations concurrently using
`Task.WhenAll`, parallel tasks, or background threads.

### [Advanced Transaction Processing](advanced-transaction-processing.md)

Learn exactly how transactions behave. Detailed explanations of when a transaction commits or rolls back, including after failures,
cancellations, and nested transactions.

**Read this when:** You need precise control over transaction processing.

### [Error Handling](error-handling.md)

Learn which exception types SQLiteXM reports, why SQLite's own exceptions are not
wrapped, and how to branch on `SxmException.ErrorCode` safely.

**Read this when:** You are writing `try`/`catch` logic around database operations
or deciding how your app should recover from failures.

---

## ⚙️ Configure Your Database

These guides explain how SQLiteXM databases are configured and initialized.
You may not need all of them when first getting started.

### [Applying Database Options](database-configuration-options.md)

SQLiteXM provides a rich set of configuration options for controlling how SQLite 
databases are initialized and managed. These include PRAGMA settings, connection pooling,
WAL checkpointing, timeouts, etc.

**Read this when:** You need to understand these options and how they are applied in your app.

### [SQL Statement File](sql-statement-file.md)

Complete reference for the `SqlStatements.json` configuration file, including
database definitions and named SQL statements.

**Read this when:** You need to create or modify `SqlStatements.json` to add 
new SQL statements or configure adding a database to your application.

---

## 🔄 As Your Application Evolves

### [Schema Evolution](schema-evolution.md)

Learn how SQLiteXM handles changes to your entity model and evolves the
underlying SQLite schema as your application changes.

**Read this when:** You add, remove, rename, or otherwise change properties,
tables, indexes, or relationships in an existing application.

### [Multiple Databases](multiple-databases.md)

Learn how to configure and work with multiple SQLite databases within the
same application.

**Read this when:** Your application needs to maintain separate SQLite databases
for different types of data.

---

## 🎨 .NET MAUI Integration

### [INotifyPropertyChanged](inotifypropertychanged.md)

Learn how SQLiteXM entities integrate with .NET MAUI data binding through
`INotifyPropertyChanged`.

**Read this when:** You want SQLiteXM entities to participate directly in
MAUI UI binding and automatically notify the UI when properties change.

### [Application Lifecycle](application-lifecycle.md)

Learn how SQLiteXM integrates with MAUI's application lifecycle events to manage
database operations during app suspension and resume.

**Read this when:** You want to add best-effort protection for database operations
during mobile app backgrounding (optional, recommended for iOS and Android apps).

### [Advanced Initialization Patterns](advanced-initialization-patterns.md)

Learn how to build a single, thread-safe "database ready" signal for apps with
multiple startup entry points, and how to guarantee the database is ready
before a headless background entry point uses it.

**Read this when:** Your app needs to initialize the database from more than
one entry point (app launch, Android `BroadcastReceiver`s, iOS background
tasks, etc).

---

## 🐞 Troubleshooting

### [Debugging SQLiteXM](debugging.md)

Learn how to configure Visual Studio to download the SQLiteXM symbol package from
nuget.org so you can set breakpoints inside SQLiteXM and step through its source
code from your own project.

**Read this when:** You want to step into SQLiteXM code while debugging, or symbols
are failing to load.

---

## 📦 About Releases

### [Versioning Policy](versioning.md)

Learn how SQLiteXM version numbers are assigned, what MAJOR, MINOR, and PATCH
changes mean, and how to judge the potential impact of upgrading.

**Read this when:** You are upgrading SQLiteXM or reviewing release notes.

---

## 📖 Reference

### [API Reference](api-reference.md)

A complete listing of every public type and member in SQLiteXM — classes, methods, properties,
attributes, enumerations, and delegates — with signatures, short descriptions, and links to the
guide that covers each feature in depth.

**Read this when:** You know what you want to do and need the exact signature, or you want to
see everything the library offers at a glance.

---

## 📚 Recommended Reading Paths

### New to SQLiteXM

Follow this path:

1. **[Getting Started](getting-started.md)**
2. **[Basic Initialization](basic-initialization.md)**
3. **[Defining Entities](defining-entities.md)**
4. **[Working with Data](working-with-data.md)**
5. **[LINQ Queries](linq-queries.md)**

This is enough to get SQLiteXM running and begin building an application.

### Building a Real Application

After the basics, explore the topics relevant to your application:

- **[Supported Data Types](supported-data-types.md)** — when defining properties
- **[Loading Related Data](loading-related-data.md)** — when entities reference each other
- **[Advanced Transaction Processing](advanced-transaction-processing.md)** — when you need precise control over transaction processing
- **[Concurrency](concurrency.md)** — when performing concurrent operations
- **[Error Handling](error-handling.md)** — when writing recovery logic around failures
- **[Applying Database Options](database-configuration-options.md)** — when applying options to your database
- **[SQL Statement File](sql-statement-file.md)** — when configuring `SqlStatements.json`
- **[INotifyPropertyChanged](inotifypropertychanged.md)** — when binding entities to the MAUI UI
- **[Application Lifecycle](application-lifecycle.md)** — when building mobile apps (optional)
- **[Advanced Initialization Patterns](advanced-initialization-patterns.md)** — when you have multiple startup entry points

### Maintaining an Existing Application

When your application begins evolving:

- **[Schema Evolution](schema-evolution.md)** — when your data model changes
- **[Multiple Databases](multiple-databases.md)** — when your application needs separate SQLite databases
- **[Versioning Policy](versioning.md)** — when upgrading to a new SQLiteXM release
- **[Debugging SQLiteXM](debugging.md)** — when you need to step into SQLiteXM source code

---

## 🗺️ Documentation at a Glance

| Document | Purpose | When to Read |
|----------|---------|--------------|
| [Getting Started](getting-started.md) | Complete first-use walkthrough | **Start here** |
| [Basic Initialization](basic-initialization.md) | Database startup for the normal UI launch path | Right after Getting Started, before building your app |
| [Defining Entities](defining-entities.md) | Entity and schema definition | When designing your data model |
| [Working with Data](working-with-data.md) | Querying and modifying data | When building data access |
| [LINQ Queries](linq-queries.md) | LINQ querying with SxmTable<T> and the async extension methods | When reading data with LINQ instead of raw SQL |
| [Loading Related Data](loading-related-data.md) | Navigation properties and `LoadWith` | When loading related entities |
| [Concurrency](concurrency.md) | Concurrent operations guide | When performing concurrent operations |
| [Advanced Transaction Processing](advanced-transaction-processing.md) | Commit/rollback rules, failures, cancellation, nesting | When you need precise control over transaction processing |
| [Error Handling](error-handling.md) | Exception types and recovery guidance | When writing `try`/`catch` around database calls |
| [Supported Data Types](supported-data-types.md) | C# → SQLite type reference | When choosing entity property types |
| [Applying Database Options](database-configuration-options.md) | Database options and configuration | When configuring initialization |
| [SQL Statement File](sql-statement-file.md) | `SqlStatements.json` reference | When configuring the statement file |
| [Schema Evolution](schema-evolution.md) | Database schema changes | When your model evolves |
| [Multiple Databases](multiple-databases.md) | Multiple SQLite databases | When one database isn't enough |
| [INotifyPropertyChanged](inotifypropertychanged.md) | MAUI binding integration | When connecting entities to the UI |
| [Application Lifecycle](application-lifecycle.md) | MAUI lifecycle integration | Optional, for mobile app backgrounding |
| [Advanced Initialization Patterns](advanced-initialization-patterns.md) | Multi-entry-point database readiness | When using BroadcastReceivers/background tasks or needing a hard startup guarantee |
| [Initialization Guarantees — Verified](advanced-initialization-patterns-test-coverage.md) | Test evidence and startup benchmarks | When you want proof behind the initialization guarantees |
| [Versioning Policy](versioning.md) | How SQLiteXM version numbers are assigned | When upgrading or reviewing release notes |
| [Debugging SQLiteXM](debugging.md) | Symbol/source debugging setup | When stepping into SQLiteXM source code |

---

## Need Help Finding Something?

If you are not sure where to look:

- **"How do I get started?"** → [Getting Started](getting-started.md)
- **"Where do I put my initialization calls?"** → [Basic Initialization](basic-initialization.md)
- **"How do I define my entity?"** → [Defining Entities](defining-entities.md)
- **"What data types can I use?"** → [Supported Data Types](supported-data-types.md)
- **"How do I query or save data?"** → [Working with Data](working-with-data.md)
- **"How do I use LINQ?"** → [LINQ Queries](linq-queries.md)
- **"How do I load related entities?"** → [Loading Related Data](loading-related-data.md)
- **"How do I perform concurrent operations?"** → [Concurrency](concurrency.md)
- **"How do I handle errors and exceptions?"** → [Error Handling](error-handling.md)
- **"How do I apply database options?"** → [Applying Database Options](database-configuration-options.md)
- **"What goes in `SqlStatements.json`?"** → [SQL Statement File](sql-statement-file.md)
- **"What happens when my schema changes?"** → [Schema Evolution](schema-evolution.md)
- **"How do I use multiple databases?"** → [Multiple Databases](multiple-databases.md)
- **"How do entities work with MAUI binding?"** → [INotifyPropertyChanged](inotifypropertychanged.md)
- **"How do I initialize the database for a BroadcastReceiver or background task?"** → [Advanced Initialization Patterns](advanced-initialization-patterns.md)
- **"How do I handle app suspension on mobile?"** → [Application Lifecycle](application-lifecycle.md)
- **"What does a version number change mean?"** → [Versioning Policy](versioning.md)
- **"How do I step into SQLiteXM source while debugging?"** → [Debugging SQLiteXM](debugging.md)