# Database bootstrap scripts

## `000_baseline_schema.sql`

Creates the full schema on an **empty** database, then marks all migrations as
applied.

```bash
createdb securities_dev
psql -d securities_dev -v ON_ERROR_STOP=1 -f 000_baseline_schema.sql
```

Use it for local development, CI, and disposable test databases. It aborts if
`SecurityBookings` already exists, so it cannot damage a populated database.

**Do not run it against an existing environment.** Those already have the
schema — use `dotnet ef database update` there as normal.

## Why this exists

`dotnet ef database update` cannot build this database from scratch.

The first migration, `20251208104518_InitialMigration`, has an **empty `Up()`**,
but its model snapshot declares 29 entities as already existing. Every later
migration only `ALTER`s tables that nothing ever created. On an empty database,
EF records `InitialMigration` as applied and then fails on the next one:

```
42P01: relation "SecurityBookings" does not exist
```

The result is a database containing only `__EFMigrationsHistory`, where every
data endpoint returns 500.

Existing environments are unaffected: their schema predates this migration
history, so the gap only shows up when provisioning something new.

The proper long-term fix is to squash the migration history into a real initial
migration. That rewrites history and needs coordination across every
environment, so this script unblocks fresh databases without touching the
existing chain.

## Regenerating after adding migrations

The schema section is generated from the live `SecurityDbContext` model, not
from the migration chain (which is why it is complete). To refresh it:

1. Create a throwaway console project referencing
   `RetailCore-Securities-Management.Infrastructure`:

   ```csharp
   using Microsoft.EntityFrameworkCore;
   using Microsoft.EntityFrameworkCore.Infrastructure;
   using Microsoft.EntityFrameworkCore.Storage;
   using RetailCore_Securities_Management.Infrastructure;

   var options = new DbContextOptionsBuilder<SecurityDbContext>()
       .UseNpgsql("Host=localhost;Database=placeholder;Username=x",
           b => b.MigrationsAssembly(typeof(SecurityDbContext).Assembly.FullName))
       .Options;

   using var ctx = new SecurityDbContext(options);
   Console.Out.Write(ctx.GetService<IRelationalDatabaseCreator>().GenerateCreateScript());
   ```

   It never connects, so the connection string is a placeholder.

2. Replace the schema section of `000_baseline_schema.sql` with its output.

3. Update the `INSERT INTO "__EFMigrationsHistory"` list to include every
   migration id under `Migrations/` (filenames without `.cs`, excluding
   `*.Designer.cs` and `SecurityDbContextModelSnapshot.cs`).

4. Verify against a fresh database:

   ```bash
   createdb schema_check
   psql -d schema_check -v ON_ERROR_STOP=1 -f 000_baseline_schema.sql
   dotnet ef migrations list --project RetailCore-Securities-Management.Infrastructure \
     --startup-project RetailCore-Securities-Management.Api
   ```

   No migration should be reported as pending.

## Note on `dotnet ef` and connection strings

In `DEBUG`, `ServiceRegistration` reads `ConnectionStrings:DefaultConnection`
from configuration (not the `Dbconstring` environment variable used in
`RELEASE`), so pass it through to the startup project:

```bash
dotnet ef migrations list \
  --project RetailCore-Securities-Management.Infrastructure \
  --startup-project RetailCore-Securities-Management.Api \
  -- --ConnectionStrings:DefaultConnection "Host=localhost;Database=securities_dev;Username=..."
```
