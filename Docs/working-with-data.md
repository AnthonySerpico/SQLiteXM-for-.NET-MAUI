# Reading and writing data in SQLiteXM — LINQ, SQL, and Transactional Blocks

SQLiteXM lets you read and write to a database in multiple ways: 
1. Directly using an **entity instance** — called entity DML. 
2. Executing a single **SQL statement** — embedded SQL or named SQL
3. Inside a **transactional block** that executes multiple LINQ statements as one atomic unit of work. 

The same transaction used to execute LINQ statements can also include entity DML and SQL statements, all in one atomic unit of work. 

This guide walks that spectrum end to end: from the simplest single-statement calls (`entity.SaveAsync()` and `SxmSql.RunStatementAsync(...)`) up to the fully-transactional `SxmTransaction` block that unifies entity DML, named SQL, embedded SQL, and LINQ on one transaction.

---

## Contents

- [Concepts & Conventions](#concepts--conventions)
- [The Two Execution Modes](#the-two-execution-modes)

**Standalone — each call is its own transaction**
- [Standalone Entity DML — `SaveAsync` / `DeleteAsync`](#standalone-entity-dml--saveasync--deleteasync)
- [Standalone Bulk Inserts — `SxmSql.BulkInsertAsync`](#standalone-bulk-inserts--sxmsqlbulkinsertasync)
- [Standalone SQL — `SxmSql.RunStatementAsync`](#standalone-sql--sxmsqlrunstatementasync)
  - [Quick start — embedded SQL](#quick-start--embedded-sql)
  - [Writing and Modifying Data with `RunStatementAsync`](#writing-and-modifying-data-with-runstatementasync)
  - [The RunStatementAsync overloads](#the-runstatementasync-overloads)
  - [Using named SQL statements with `SxmSql.RunStatementAsync`](#using-named-sql-statements-with-sxmsqlrunstatementasync)

**Transactional blocks — many statements, one unit of work**
- [Transactions](#transactions)
  - [Creating a transaction](#creating-a-transaction)
  - [Entity DML inside a transaction](#entity-dml-inside-a-transaction)
  - [Bulk inserts inside a transaction](#bulk-inserts-inside-a-transaction)
  - [SQL inside a transaction — `RunStatementAsync`](#sql-inside-a-transaction--runstatementasync)
  - [LINQ inside a transaction](#linq-inside-a-transaction)
  - [Manual commit and rollback (optional)](#manual-commit-and-rollback-optional)
- [Using LINQ, SQL, and Entity DML in One Transaction](#using-linq-sql-and-entity-dml-in-one-transaction)
- [Transaction performance and threading](#transaction-performance-and-threading)

**Failure handling and guidance**
- [Error Handling and Rollback](#error-handling-and-rollback)
  - [Standalone calls](#standalone-calls)
  - [Inside an `SxmTransaction` block](#inside-an-sxmtransaction-block)
  - [Exceptions to know about](#exceptions-to-know-about)
- [Choosing the Right API](#choosing-the-right-api)
- [Best Practices](#best-practices)

---

## Concepts & Conventions

> 💡 In this guide, database operation means a statement that modifies data, returns data, or when using a `RETURNING` clause, does both. This includes `SELECT`, `INSERT`, `UPDATE`, and `DELETE`, regardless of whether they're expressed as LINQ, SQL, or entity DML.

> 💡 **Prerequisites.** All examples assume that the database has been initialized. This is covered fully in: ➡️ [Getting Started](./getting-started.md).

> 💡 **Example entities.** Throughout this guide the examples use two minimal illustrative entities:
>
> ```csharp
> [Table(IsColumnAttributeRequired = false)]
> public class Customer : SxmEntity
> {
>     public string? Name  { get; set; }
>     public string? Email { get; set; }
> }
>
> [Table(IsColumnAttributeRequired = false)]
> public class Order : SxmEntity
> {
>     public long    CustomerId { get; set; }
>     public string? Product    { get; set; }
>     public decimal Amount     { get; set; }
> }
> ```
>
> User entities inherit from `SxmEntity` and have an auto-managed `id` primary-key column.

---

## The Two Execution Modes

There are only two execution modes to remember.

- **Standalone -** A single call is its own atomic unit of work. SQLiteXM opens a transaction, runs the statement, and commits (or rolls back on failure) before returning. The transaction is invisible to your code. This is the mode used by entity DML — `entity.SaveAsync()`,`entity.DeleteAsync()` and the static `SxmSql.BulkInsertAsync(...)` — and every overload of the static `SxmSql.RunStatementAsync(...)` method.
<br>&nbsp;</br>
- **Transactional block -** Many statements — of any kind — are grouped inside `await using var ctx = new SxmTransaction(...);`.  LINQ, entity DML, and SQL inside the block all run on the *same* connection and the *same* transaction, and either all commit together or all roll back together.

LINQ does not have a standalone execution mode. It is only available inside a transaction block.

| | Standalone | Transaction |
|---|---|---|
| Entity DML | ✅ | ✅ |
| Bulk Insert | ✅ | ✅ |
| SQL | ✅ | ✅ |
| LINQ | — | ✅ |



---

## Standalone Entity DML — `SaveAsync` / `DeleteAsync`

Every class that inherits from `SxmEntity` can save and delete itself from the database with a single method call:

| Method | Purpose |
|---|---|
| `SaveAsync()` | Inserts the row if it does not yet exist; updates it in place if it does. |
| `DeleteAsync()` | Removes the row identified by the entity's primary key. No-op if the row does not exist. |

The entity knows which table and database it belongs to, so you don't need to specify these.

```csharp
// INSERT — id is 0, so SaveAsync performs an insert and populates id.
Customer customer = new Customer { Name = "Ada Lovelace", Email = "ada@example.com" };
await customer.SaveAsync();

// UPDATE — same object, same call site; SaveAsync detects the existing row.
customer.Email = "ada@analytical.io";
await customer.SaveAsync();

// DELETE — removes the row; the in-memory object remains.
await customer.DeleteAsync();
```

Each call is atomic on its own. It commits if the statement succeeds and rolls back if it throws, without any commit or rollback calls in the caller's code.

> 💡 There is intentionally no `InsertAsync` or `UpdateAsync` on the public entity surface. `SaveAsync` covers both cases so call sites do not need to know or care which one happens. The one exception is inserting *many* new entities at once, which is what `SxmSql.BulkInsertAsync` (below) is for.

> 💡 When updating, `SaveAsync` performs an in-place `UPDATE`, not `INSERT OR REPLACE`. Triggers, foreign keys, and the entity's existing `id` are preserved when a row is updated.

## Standalone Bulk Inserts — `SxmSql.BulkInsertAsync`

When you have many new entities to save, calling `SaveAsync()` once per entity works but issues one `INSERT` per row. 
The static method `SxmSql.BulkInsertAsync` is the bulk counterpart: it writes the entities using multi-row INSERT statements inside a single, self-contained transaction that commits on success and rolls back on failure.

```csharp
Task<int> BulkInsertAsync<T>(List<T> entities, int statementCount = 20, string? databaseName = null, CancellationToken cancellationToken = default)
    where T : SxmEntity;
```

```csharp
List<Customer> newCustomers = new List<Customer>();
for (int i = 0; i < 1000; i++)
    newCustomers.Add(new Customer { Name = $"Customer {i}", Email = $"customer{i}@example.com" });

int rowsInserted = await SxmSql.BulkInsertAsync(newCustomers);

// Every entity now has its id populated, exactly as after SaveAsync()
Console.WriteLine($"Inserted {rowsInserted} customers; first id = {newCustomers[0].id}");
```

Key points:

- **New entities only.** Every entity must have an unset `id`. If any entity already has an `id`, an `InvalidOperationException` is thrown *before* any row is written. Use `SaveAsync()` to update existing rows.
- **One type per call.** All entities must be of exactly type `T`; a mixed list throws `ArgumentException` before any write.
- **Same post-insert state as `SaveAsync`.** After the call each entity's `id` and `synchId` are populated from the database. Values changed by `AFTER INSERT` triggers are not read back.
- **No self-inserting triggers.** `BulkInsertAsync` is not supported on tables with INSERT triggers that add rows back into the same table. Use `SaveAsync()` for those entities instead.
- **`statementCount`** controls how many rows are written per `INSERT` statement. It defaults to 20, must be at least 1 (`ArgumentOutOfRangeException` otherwise), and is automatically capped so that no single statement binds more than 1000 parameters - larger statements bind measurably slower in `Microsoft.Data.Sqlite`. Fewer, larger statements mean fewer round trips; the default suits most workloads, so only change it if measurement shows a benefit.
- **Its own transaction, always.** `SxmSql.BulkInsertAsync` never joins an ambient `SxmTransaction`. To bulk insert as part of a larger unit of work, use the transactional form described in [Bulk inserts inside a transaction](#bulk-inserts-inside-a-transaction).
- **`databaseName`** is optional; when omitted, the entity types database is used.

> 💡 **Insert is the only bulk operation with a standalone form.** Bulk *update* and *delete* are expressed as LINQ queries, so they require a transaction. See [Bulk Update Operations](./linq-queries.md#bulk-update-operations) and [Bulk Delete Operations](./linq-queries.md#bulk-delete-operations).

---


## Standalone SQL — `SxmSql.RunStatementAsync`

The static method `SxmSql.RunStatementAsync` runs a single SQL statement and returns its results immediately. Each call is its own atomic unit of work: SQLiteXM auto-commits on success and auto-rolls back on failure. The caller never sees a transaction.

### Quick start — embedded SQL

The simplest way to use `SxmSql.RunStatementAsync` is to pass the SQL text directly to the `RunStatementAsync` method. This is called *embedded* SQL because the statement lives inline in your C# code. See the four examples below.

(1) Dictionary result, no SQL parameters:

```csharp
List<Dictionary<string, object?>> rows = await SxmSql.RunStatementAsync("SELECT id, Name FROM Customer");
```

The example above shows a simple SQL SELECT that does not take any parameters. It returns a `List` of `Dictionary<string, object?>` where each Dictionary in the List represents a single row returned by the query, keyed by column name.

(2) Typed result, no SQL parameters:
```csharp
List<Customer> all = await SxmSql.RunStatementAsync<Customer>("SELECT id, Name, Email FROM Customer");
```

The example above shows another simple SQL SELECT. It returns a `List` of `Customer` objects where each Customer in the List represents a single row returned by the query. Columns are mapped to public properties by name.


**(3) Typed result, dictionary parameters:**

```csharp
Dictionary<string, object?> parms = new Dictionary<string, object?> { ["CustomerId"] = 42L };

string sql = "SELECT id, Product, Amount FROM `Order` WHERE CustomerId = @CustomerId";
List<Order> customerOrders = await SxmSql.RunStatementAsync<Order>(sql, parms);
```

The example above shows a SQL SELECT that takes one named parameter; `@CustomerId`. It returns a `List` of `Order` objects where each `Order` in the List represents a single row returned by the query.

**(4) Positional parameters:**

SQLiteXM also supports positional SQL parameters. Pass the values in a `List<object>` in the same order as the placeholders appear in the SQL statement:

```csharp
List<object> parms = new List<object> { 42L, "Widget" };

string sql = "SELECT id, Product, Amount FROM `Order` WHERE CustomerId = @p0 AND Product = @p1";
List<Order> orders = await SxmSql.RunStatementAsync<Order>(sql, parms);
```
💡 Named parameters are recommended over positional parameters for most SQL. Positional parameters can be useful when there are only one or two parameters 
and the SQL is unlikely to change. However, named parameters make the relationship between SQL and its arguments clearer and are less sensitive to 
changes.

### Writing and Modifying Data with `RunStatementAsync`

INSERT
```csharp
Dictionary<string, object?> parameters = new Dictionary<string, object?>
{
    { "Name", "Ada Lovelace" },
    { "Email", "ada@example.com" }
};

string statement = "INSERT INTO Customer (Name, Email) VALUES (@Name, @Email) RETURNING id, Name, Email";
List<Customer> created = await SxmSql.RunStatementAsync<Customer>(statement, parameters);
```
The INSERT creates the row and the RETURNING clause causes SQLite to return the newly created row. Because the result type is Customer, SQLiteXM maps the returned columns to a Customer instance.

UPDATE
```csharp
Dictionary<string, object?> parameters = new Dictionary<string, object?>
{
    { "OldEmail", "ada@analytical.com" },
    { "NewEmail", "ada@analytical.io" }
};

string statement = "UPDATE Customer SET Email = @NewEmail WHERE Email = @OldEmail RETURNING id, Name, Email";
List<Customer> updated = await SxmSql.RunStatementAsync<Customer>(statement, parameters);
```
The UPDATE modifies the existing row. Because the statement includes RETURNING, the updated row is returned as a Customer.

DELETE
```csharp
Dictionary<string, object?> parameters = new Dictionary<string, object?>
{
    { "Email", "ada@analytical.io" }
};

string statement = "DELETE FROM Customer WHERE Email = @Email RETURNING id, Name, Email";
List<Customer> deleted = await SxmSql.RunStatementAsync<Customer>(statement, parameters);
```
The DELETE removes the row. The RETURNING clause returns the row that was deleted, allowing the caller to receive it as a Customer.

> 💡 When a statement does not return rows, such as an UPDATE or DELETE without a RETURNING clause, RunStatementAsync returns an empty result list. An INSERT without a RETURNING clause returns the newly inserted record `id` and `synchId`.

### The RunStatementAsync overloads

`RunStatementAsync` has eight overloads: 2 result types × 4 SQL parameter options.

**Result types:**

- **Typed.** `Task<List<TResult>>` — Returns a list of your entity or model objects, with one instance per database row. Each column value is automatically mapped to a matching public property. Your result type must be a class with a parameterless constructor.
<br>&nbsp;</br>
- **Dictionary.** `Task<List<Dictionary<string, object?>>>` — Returns a list of Dictionaries, with one Dictionary per database row. Each dictionary maps column names to their values. Useful for ad-hoc queries or dynamic schemas.

**Typed result overloads:**

```csharp
// The SQL statement takes no parameters.
static Task<List<TResult>> RunStatementAsync<TResult>(string sqlOrStatementName, string? databaseName = default);

// `userObjectParameters` object provides the SQL parameters, settable public properties are matched by name to columns in the statement.
static Task<List<TResult>> RunStatementAsync<T, TResult>(string sqlOrStatementName, T userObjectParameters, string? databaseName = default);

// `sqlStatementParameters` Dictionary provides the SQL parameters, keyed by name to the SQL parameters in the statement.
static Task<List<TResult>> RunStatementAsync<TResult>(string sqlOrStatementName, Dictionary<string, object?> sqlStatementParameters, string? databaseName = default);

// `sqlStatementParameters` List provides the SQL parameters, matched by position to the statement's placeholders.
static Task<List<TResult>> RunStatementAsync<TResult>(string sqlOrStatementName, List<object> sqlStatementParameters, string? databaseName = default);
```

**Dictionary result overloads:**

```csharp
// The SQL statement takes no parameters.
static Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, string? databaseName = default);

// `userObjectParameters` object provides the SQL parameters, settable public properties are matched by name to columns in the statement
static Task<List<Dictionary<string, object?>>> RunStatementAsync<T>(string sqlOrStatementName, T userObjectParameters, string? databaseName = default);

// `sqlStatementParameters` Dictionary provides the SQL parameters, keyed by name to the SQL parameters in the statement.
static Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, Dictionary<string, object?> sqlStatementParameters, string? databaseName = default);

// `sqlStatementParameters` List provides the SQL parameters, matched by position to the statement's placeholders.
static Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, List<object> sqlStatementParameters, string? databaseName = default);
```

> 💡 Every overload accepts an optional trailing `databaseName`. Omit it to run against the default database; provide it to target a specific named database. 

>  This is covered fully in: ➡️ [Multi-Database Support](./multiple-databases.md).

### Using named SQL statements with `SxmSql.RunStatementAsync`

As an alternative to embedded SQL, you can define named SQL statements in your `SqlStatements.json` file and call them by name. This is called *named* SQL because the statement lives in a separate JSON file instead of inline in your C# code.

Named statements let you keep SQL out of your C# code allowing reuse of the same statement from multiple call sites. It also organizes your SQL in a single, easy to audit location. Every `RunStatementAsync` overload supports named statements.

The first argument to every `RunStatementAsync` overload is called `sqlOrStatementName`. SQLiteXM decides at runtime whether this parameter is a named statement or an embedded SQL statement. This argument is processed in the following order:
1. Conceptually, the SQL statement is looked up by name in the `SqlStatements.json` file of the project. If a statement with that name exists, its contents are used as the SQL statement.
2. If no statement with that name exists, the argument is treated as the SQL statement itself.

Because `RunStatementAsync` accepts either a named statement or SQL text, a misspelled statement name is treated as SQL. 
SQLiteXM checks the SQL before running it. If it finds SQLite cannot compile it, an `ArgumentException` is thrown with the message `The sql statement '...' could not be found or identified.` The same exception is thrown for embedded SQL that contains a syntax error, or that names a table or column that does not exist.

> ⚠️ This is an `ArgumentException`, not a `SqliteException`, so a `catch (SqliteException)` block will not see it. The message quotes only the start of the text and does not include SQLite's own explanation of what is wrong. To see that explanation, set `EnableLogging = true` and look in the SQLiteXM log file (see [Logging](./database-configuration-options.md#logging)).

In the example below, assume `GetAllCustomers` is defined in `SqlStatements.json` as `SELECT id, Name, Email FROM Customer`. The call site is then simply:

```csharp
List<Customer> all = await SxmSql.RunStatementAsync<Customer>("GetAllCustomers");
```

In the example below, assume `GetCustomerByEmail` is defined in `SqlStatements.json` as `SELECT * FROM Customer WHERE Email = @Email`.

```csharp
Customer probe = new Customer { Email = "ada@analytical.io" };
List<Customer> matches = await SxmSql.RunStatementAsync<Customer, Customer>("GetCustomerByEmail", probe); 
```

Defining named SQL statements is covered fully in: ➡️  [SQL Statements File Guide](./sql-statement-file.md).

---

## Transactions

Use transactions when you wish to run LINQ statements or when you want to combine LINQ, SQL, and entity DML in one atomic operation.

### Creating a transaction

You create a transaction using the `SxmTransaction` class. Transactions are scoped to a block of code.

Always create a transaction with `await using` so that disposal — and therefore commit or rollback — is asynchronous:

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    // ... statements ...
}   // <- auto-commit here (auto-rollback if any SQLiteXM operation fails)
```

The database targeted by the transaction is fixed at construction. The example above starts a transaction on the default database. 
To start a transaction on a non-default database, pass a database name to `SxmTransaction`. See the example below, 
which starts a transaction on a database named `Archive`:

```csharp
await using (SxmTransaction ctx = new SxmTransaction("Archive"))
{
    // Everything inside runs against the "Archive" database.
}
```

An `SxmTransaction`:

- Opens a single connection and a single SQLite transaction that live for the duration of the block.
- Registers itself as the **ambient** transaction, so any `entity.SaveAsync()` / `entity.DeleteAsync()` call inside the block enlists automatically.
- **Auto-commits** the transaction on disposal if all SQLiteXM operations succeed.
- **Rolls back** the transaction on disposal if any SQLiteXM operation throws or is cancelled. The transaction is *marked for rollback* as soon as the operation fails.

The transaction remains marked for rollback even if the exception is caught by the application. You can check this with the transaction's `IsFaulted` property; see [Advanced Transaction Processing](./advanced-transaction-processing.md).

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    try
    {
        await customer.SaveAsync();
        await order.SaveAsync(); // throws
    }
    catch
    {
        // The exception was caught, but the transaction is still
        // marked for rollback.
    }
} // rollback
```

Because commit and rollback are automatic, most code never calls `CommitTransactionAsync` or `RollbackTransactionAsync` explicitly; however, they are available for the cases that need finer control.

> ⚠️ Exceptions thrown by your own code do not mark a transaction for rollback. Catch your exception and call `RollbackTransactionAsync()` if you want the transaction rolled back. See [Exceptions From Your Own Code](./advanced-transaction-processing.md#exceptions-from-your-own-code).

### Entity DML inside a transaction

`SaveAsync()` and `DeleteAsync()` detect the ambient transaction automatically. The call site is identical to the standalone case — no transaction argument, no enlistment method:

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    Customer customer = new Customer { Name = "Grace Hopper" };
    await customer.SaveAsync();          // enlists in the transaction

    Order order = new Order
    {
        CustomerId = customer.id,
        Product    = "Compiler",
        Amount     = 42m
    };
    await order.SaveAsync();             // same transaction

}   // both saved rows commit together
```

> 💡 The same line of code that saves an entity standalone — `await customer.SaveAsync();` — participates in an `SxmTransaction` transaction automatically when written inside one. Nothing at the call site changes. The choice between standalone and transactional is made once, at the surrounding scope, not repeated at every call.

### Bulk inserts inside a transaction

`SxmTransaction` exposes its own `BulkInsertAsync` that mirrors `SxmSql.BulkInsertAsync`, with the same two differences as the SQL overloads: there is no `databaseName` parameter (the database is fixed by the transaction), and the rows are written inside the transaction rather than in one of their own.

```csharp
Task<int> BulkInsertAsync<T>(IReadOnlyList<T> entities, int statementCount = 20, CancellationToken cancellationToken = default)
    where T : SxmEntity;
```

Because it runs inside the block, the bulk insert commits or rolls back together with everything else in it:

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    Customer customer = new Customer { Name = "Grace Hopper" };
    await customer.SaveAsync();                          // entity DML

    List<Order> orders = new List<Order>
    {
        new Order { CustomerId = customer.id, Product = "Compiler",  Amount = 42m },
        new Order { CustomerId = customer.id, Product = "Debugger",  Amount = 17m },
        new Order { CustomerId = customer.id, Product = "Assembler", Amount = 9m }
    };
    int rowsInserted = await ctx.BulkInsertAsync(orders); // same transaction

}   // customer and all orders commit together — or none of them do
```

The rules are the same as the standalone form: new entities only, one type per call, and every entity's `id` and `synchId` are populated afterward. If the transaction is already faulted, the call is skipped and returns 0, consistent with the other write paths inside a faulted block.

`ctx.BulkInsertAsync(entities)` is equivalent to `ctx.GetTable<T>().BulkInsertAsync(entities)`; 
the LINQ form is covered in [LINQ Queries — Bulk Insert Operations](./linq-queries.md#bulk-insert-operations).


### SQL inside a transaction — `RunStatementAsync`

`SxmTransaction` exposes its own set of `RunStatementAsync` overloads that mirror the eight in `SxmSql`, with two differences:

- There is no `databaseName` parameter. The database is fixed by the transaction, so the `RunStatementAsync` overloads in `SxmTransaction` do not take one.
- The statement runs inside the transaction.

Both embedded SQL and named SQL statements are fully supported. The call site is identical to the standalone case, except that the transaction is used instead of `SxmSql`:

**Typed result overloads:**

```csharp
// The SQL statement takes no parameters.
Task<List<TResult>> RunStatementAsync<TResult>(string sqlOrStatementName);

// `userObjectParameters` object provides the SQL parameters, settable public properties are matched by name to columns in the statement
Task<List<TResult>> RunStatementAsync<T, TResult>(string sqlOrStatementName, T userObjectParameters);

// `sqlStatementParameters` Dictionary provides the SQL parameters, keyed by name to the SQL parameters in the statement.
Task<List<TResult>> RunStatementAsync<TResult>(string sqlOrStatementName, Dictionary<string, object?> sqlStatementParameters);

// `sqlStatementParameters` List provides the SQL parameters, matched by position to the statement's placeholders.
Task<List<TResult>> RunStatementAsync<TResult>(string sqlOrStatementName, List<object> sqlStatementParameters);
```

**Dictionary result overloads:**

```csharp
// The SQL statement takes no parameters.
Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName);

// `userObjectParameters` object provides the SQL parameters, settable public properties are matched by name to columns in the statement.
Task<List<Dictionary<string, object?>>> RunStatementAsync<T>(string sqlOrStatementName, T userObjectParameters);

// `sqlStatementParameters` Dictionary provides the SQL parameters, keyed by name to the SQL parameters in the statement.
Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, Dictionary<string, object?> sqlStatementParameters);

// `sqlStatementParameters` List provides the SQL parameters, matched by position to the statement's placeholders.
Task<List<Dictionary<string, object?>>> RunStatementAsync(string sqlOrStatementName, List<object> sqlStatementParameters);
```

Named SQL example:

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    Dictionary<string, object?> parms = new Dictionary<string, object?> { ["Status"] = "PENDING" };
    List<Order> pending = await ctx.RunStatementAsync<Order>("GetOrdersByStatus", parms);

    foreach (Order o in pending)
    {
        o.Product = o.Product + " (processed)";
        await o.SaveAsync();                 // same transaction as the read above
    }
}
```

### LINQ inside a transaction

LINQ is only available inside an `SxmTransaction`. There is no standalone LINQ execution mode.

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    List<Customer> vips = await ctx.GetTable<Customer>().Where(c => c.Email!.EndsWith("@vip.com")).ToListAsync();
}
```

In the example above, `ctx.GetTable<T>()` returns a queryable table backed by the transaction. Standard LINQ operators, along with the async and bulk-write extensions provided by SQLiteXM, all run inside the same transaction as do any `ctx.RunStatementAsync(...)` or entity DML included in the block.


For the full LINQ reference, see [LINQ Queries](./linq-queries.md).

### Manual commit and rollback (optional)

Auto-commit on dispose is the recommended pattern. When you wish to end a transaction earlier — for example, because of 
business rules — you can call the transaction methods `CommitTransactionAsync` or `RollbackTransactionAsync` explicitly.

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    await DoFirstBatchAsync(ctx);
    await ctx.CommitTransactionAsync();   // ends the first transaction

    await DoSecondBatchAsync(ctx);
}   // a new transaction started implicitly by the second batch is auto-committed here
```
CommitTransactionAsync() ends the current transaction but does not dispose the SxmTransaction object. The object can therefore be used for subsequent operations, which implicitly begin a new transaction.

`RollbackTransactionAsync()` discards the current transaction's work and clears the transaction's faulted state, so the transaction can also be reused for subsequent work.



## Using LINQ, SQL, and Entity DML in One Transaction

A defining feature of `SxmTransaction` is that a single transaction block can **freely include all three statement kinds** — entity DML, SQL (named or embedded), and LINQ — and every statement participates in the same transaction. The block either commits every change together or rolls back every change together.

```csharp
await using (SxmTransaction ctx = new SxmTransaction())
{
    // 1) LINQ read
    Customer customer = ctx.GetTable<Customer>().First(c => c.Email == "grace@example.com");

    // 2) Named SQL read
    Dictionary<string, object?> parms = new Dictionary<string, object?> { ["CustomerId"] = customer.id };
    List<Order> theirOrders = await ctx.RunStatementAsync<Order>("GetOrdersForCustomer", parms);

    // 3) Entity DML writes
    foreach (Order order in theirOrders)
    {
        order.Amount *= 1.10m;               // 10% price adjustment
        await order.SaveAsync();
    }

    // 4) Embedded SQL write
    Dictionary<string, object?> auditParms = new Dictionary<string, object?>
    {
        ["CustomerId"] = customer.id,
        ["Note"]       = "Prices adjusted"
    };

    string sqlStatement = "INSERT INTO AuditLog (CustomerId, Note) VALUES (@CustomerId, @Note)";
    await ctx.RunStatementAsync(sqlStatement, auditParms);

}   // one commit for all four steps (or one rollback if anything threw)
```

> This is the pattern to use when business logic needs to read data, make decisions, modify entities, and perform SQL-based side effects while guaranteeing that all of the resulting changes succeed or fail together.

---

## Transaction performance and threading

Do not use Task.Run to create a transaction on a background thread and then use that transaction outside the Task.Run execution flow.
Doing so can break SQLiteXM's ambient transaction architecture.
```csharp
// DO NOT DO THIS — IT CAN BREAK THE AMBIENT TRANSACTION
SxmTransaction? ctx = null;
await Task.Run(() => ctx = new SxmTransaction(), default);

await using (ctx)
{
    // ... statements ...
}
```

You might be tempted to do something like this from the UI thread to avoid blocking while the transaction is created:
```csharp
await Task.Run(async () =>
{
    await using (SxmTransaction ctx = new SxmTransaction())
    {
        // ... statements ...
    }
});
```
In this case, the transaction is safely created and used within the same `Task.Run` execution flow. While this will 
work, it is rarely necessary for typical operations.

With connection pooling enabled (the default), `new SxmTransaction()` typically completes very quickly. In testing on a 
laptop of average performance, transaction creation completed in less than 1 ms. 

**When to consider `Task.Run`:**

`Task.Run` does not make database operations inherently faster. Its purpose in this context is to keep
the UI thread responsive when database work is expected to occupy the calling thread for a noticeable
amount of time.

Consider moving the entire database operation to a background thread when the operation is expected to 
take long enough to affect UI responsiveness, such as when performing:

- **Bulk operations**: Inserting, updating, or deleting large numbers of records
- **Large queries**: Retrieving datasets with hundreds or thousands of rows
- **Expensive queries**: Complex joins, subqueries, aggregations (`SUM`, `AVG`, `GROUP BY`), or full table scans
- **Frequent rapid operations**: For example, saving on every keystroke in a search-as-you-type scenario

**Example of bulk operation that benefits from `Task.Run`:**
```csharp
// Good: bulk insert of 10,000 records on background thread
await Task.Run(async () =>
{
    await using (SxmTransaction ctx = new SxmTransaction())
    {
        for (int i = 0; i < 10000; i++)
        {
            Customer customer = new Customer { Name = $"Customer {i}" };
            await customer.SaveAsync();
        }
    }
});
```
On our test laptop, this bulk insert of 10,000 records completed in about
0.5 seconds. This includes transaction creation, all 10,000 inserts, and the
final commit. The point of using `Task.Run` here is not to reduce that
execution time, but to prevent the approximately 0.5 seconds of database work
from occupying the UI thread.

> 💡 For a large number of *new* rows, `SxmSql.BulkInsertAsync` or `ctx.BulkInsertAsync` is faster still, because it issues one multi-row `INSERT` per 20 rows instead of one per row. See [Standalone Bulk Inserts — `SxmSql.BulkInsertAsync`](#standalone-bulk-inserts--sxmsqlbulkinsertasync).

**Another consideration:**

A long-running `OnConnectionOpened` callback can also cause noticeable delays when creating a transaction on the UI 
thread. If your callback performs significant work, move the long-running work in the callback to a background thread.

---

## Error Handling and Rollback

SQLiteXM's DML APIs propagate exceptions rather than returning error codes. The recommended pattern is a standard `try` / `catch` around either the single call or the entire `await using` block.

### Standalone calls

For `entity.SaveAsync()`, `entity.DeleteAsync()`, and `SxmSql.RunStatementAsync(...)`, an exception aborts the internal auto-transaction — the write has already been rolled back by the time your `catch` runs:

```csharp
try
{
    await customer.SaveAsync();
}
catch (Exception ex)
{
    // The insert/update was rolled back. Log and recover as appropriate.
    logger.LogError(ex, "Failed to save customer.");
}
```

### Inside an `SxmTransaction` block

Inside a transaction, an exception on any statement:

1. Marks the transaction as **faulted**.
2. Causes any *subsequent* SQL statements in the same block to be silently skipped, preventing cascading errors from statements that depend on the failed one.
3. Causes the transaction to be **rolled back automatically** when the transaction is disposed.

The typical pattern is to wrap the entire `await using` block:

```csharp
try
{
    await using SxmTransaction ctx = new SxmTransaction();

    await DoWorkAsync(ctx);
    // No manual commit needed — dispose commits on success, rolls back on failure.
}
catch (Exception ex)
{
    logger.LogError(ex, "Transactional work failed and was rolled back.");
}
```

If you want to recover a faulted transaction and to reuse it — instead of letting it dispose — call `RollbackTransactionAsync()`. That discards the failed transaction, clears the faulted flag, and lets subsequent statements start fresh using the same transaction.

You cannot commit a faulted transaction. This would go against the implied all-or-nothing semantics. If you call `CommitTransactionAsync()` on a faulted transaction, an `InvalidOperationException` is thrown. 

### Exceptions to know about

| Exception | When it is thrown |
|---|---|
| `InvalidOperationException` | Calling `CommitTransactionAsync()` on a faulted `SxmTransaction` (call `RollbackTransactionAsync()` first); missing generated INSERT/UPDATE/DELETE statement for an entity type; database-name mismatch when a transaction tries to join an ambient transaction that is bound to a different database. |
| `ObjectDisposedException` | Using an `SxmTransaction` after it has been disposed. |
| `ArgumentException` | `RunStatementAsync` was given a null or empty name, a statement name that is not in `SqlStatements.json`, or embedded SQL that SQLite cannot compile (a syntax error, or a table or column that does not exist). For the last two the message is `The sql statement '...' could not be found or identified.` |

Failures that SQLite reports while a statement runs, such as a constraint violation (for example a duplicate value in a unique column), surface as `SqliteException`, unchanged and unwrapped where practical. A mistake in embedded SQL is different: SQLiteXM finds it before the statement runs and reports it as the `ArgumentException` above, so a `catch (SqliteException)` block will not see it.

---

## Choosing the Right API

| Situation | Recommended API | Why |
|---|---|---|
| Insert, update, or delete a single entity. | `entity.SaveAsync()` / `entity.DeleteAsync()` | Smallest possible surface. The entity already knows its table and database. |
| Insert many new entities of one type. | `SxmSql.BulkInsertAsync(...)` standalone, or `ctx.BulkInsertAsync(...)` inside a block | Multi-row `INSERT` statements; far fewer round trips than one `SaveAsync()` per row. |
| Run one named or embedded SQL statement and get results back. | `SxmSql.RunStatementAsync(...)` | Single-statement work with auto-commit. Accepts an optional `databaseName`. |
| When you want to execute LINQ statements. | `SxmTransaction` block | LINQ must run inside an `SxmTransaction`. |
| Two or more statements that must succeed or fail together. | `SxmTransaction` block | Auto-commit on clean dispose, auto-rollback on exception. |
| Combine LINQ with SQL and/or entity DML in one transaction. | `SxmTransaction` block | The only place all three kinds share a transaction. |
| One block of work targeted at a non-default database. | `new SxmTransaction("OtherDb")` | Fixes the database once for every statement inside. |
| Ad-hoc query against a non-default database, no transaction needed. | `SxmSql.RunStatementAsync(..., databaseName: "OtherDb")` | Only the standalone form takes a per-call `databaseName`. |
| Work spanning multiple databases in one operation. | Not supported in a single transaction. | Use separate `SxmTransaction` blocks (or standalone calls) per database. |

---

## Best Practices

- **Start simple.** If the work is a single write or a single read, use `entity.SaveAsync()` / `entity.DeleteAsync()` or `SxmSql.RunStatementAsync(...)`. There is no benefit to wrapping single statements in an `SxmTransaction`.
- **Reach for `SxmTransaction` when work is compound.** Any time correctness requires that two or more statements succeed or fail together, put them inside one `await using` block.
- **Prefer `await using` for transaction blocks.** Synchronous `using` still works but will not asynchronously commit or roll back on disposal.
- **Do not commit manually unless you have a reason.** Auto-commit on dispose is the intended pattern. Manual `CommitTransactionAsync` / `RollbackTransactionAsync` are for advanced scenarios (batch boundaries, business-rule aborts, and similar).
- **Wrap the block, not each statement.** Inside a transaction, individual failures already short-circuit the remaining writes. A single `try` / `catch` around the whole `await using` block is usually enough.
- **Do not mix databases in one transaction.** An `SxmTransaction` is bound to one database. If you need to touch a second database, open a separate transaction for it.
- **Keep transactions short-lived.** A transaction holds a database connection and an open transaction. Open it, do the work, dispose it.

