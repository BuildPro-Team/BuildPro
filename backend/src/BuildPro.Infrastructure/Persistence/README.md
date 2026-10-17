# Persistence Foundation

`BuildProDbContext` establishes EF Core with the Npgsql PostgreSQL provider. It deliberately contains no entity mappings, migrations, automatic schema creation, or seed data.

Before generating the first migration, reconcile every mapping with `docs/design/ERD.puml`, `DATA_DICTIONARY.md`, and `DATABASE_RULES_AND_CONSTRAINTS.md`, then finalize state codes, numeric precision, indexes, and concurrency behavior.
