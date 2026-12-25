# BuildPro pilot account provisioning CLI

Status: **IMPLEMENTED, NOT YET USED.** Pilot database writes and real account creation each require separate operator authorization.

`buildpro-provision` is a one-shot operator tool. It creates organizations and business accounts and maintains them in a separately approved PostgreSQL 18 **pilot** database that already has the current BuildPro schema. It reuses the existing BuildPro code and adds no new rules of its own:

- `Organization.Create`, `User.CreateBusinessUser`, `User.AssignRole/RemoveRole/ChangeStatus/ChangePassword`;
- `IPasswordHashingService` (`PasswordHashingService`, IdentityV3 SHA-512, 220,000 iterations);
- `BuildProDbContext.SaveChangesAsync`, which applies PostgreSQL email canonicalization, takes sorted organization→user locks, runs the organization-less-administrator check and revokes sessions in the same transaction.

The tool never uses direct SQL to write accounts. Its raw SQL is limited to target verification, transaction settings and transaction-scoped advisory locks.

## Commands

Every command needs `--target-manifest <absolute path> --manifest-sha256 <hex> --target <label>`.

| Command | Options | Effect |
| --- | --- | --- |
| `target verify` | — | Read-only proof of the target. Reports any unresolved audit intents. |
| `org create` | `--name`, `--type construction\|supplier` | Creates an ACTIVE organization. Refuses a name that already exists (case-insensitive). |
| `user create` | `--organization-id`, `--full-name`, `--email`, `--roles r1,r2` | Creates an ACTIVE account in an active organization. Prompts twice for the password. |
| `user set-roles` | `--user-id`, `--expected-organization-id`, `--roles` | Replaces the roles of an ACTIVE account and revokes its sessions. |
| `user suspend` | `--user-id`, `--expected-organization-id` | Sets SUSPENDED and revokes sessions. Roles, project memberships and history are kept. |
| `user replace-password` | `--user-id`, `--expected-organization-id` | Replaces the password. The current status, including SUSPENDED, is kept. Revokes sessions and refuses reuse of the current password. |
| `audit reconcile` | `--correlation-id`, `--resolution applied\|not-applied` | Closes an intent that has no confirmed outcome. See [Audit log](#audit-log). |

Allowed roles:

- **Construction organizations:** `manager`, `procurement-officer`, `site-engineer`.
- **Supplier organizations:** `supplier`.

The tool refuses empty lists, duplicates, unknown roles, roles from the other organization type and any System Administrator role. Accounts without an organization, and accounts that hold System Administrator, cannot be changed with this tool. `--expected-organization-id` must match the account's actual organization; this stops an operator from changing an account in the wrong tenant.

Exit codes:

| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | Unexpected failure |
| 2 | Usage error |
| 3 | Rejected by a business rule |
| 4 | Target rejected or database unavailable |
| 5 | Audit failure |
| 6 | Reconciliation required |
| 7 | Cancelled |

Every message is a fixed text chosen by the tool, of the form `error <code>: <text>`. The tool never repeats exception text, SQL, parameter values, passwords, hashes or connection settings.

## Prerequisites (approver and DBA)

1. **Pilot database.** It must be PostgreSQL 18 on a primary server, named `buildpro_pilot_<suffix>`. Its migration history must exactly match the migrations compiled into this build. The latest is `20261128201659_AddTaskManagement`. Run `roles initialize` with its separate approval before using the account-provisioning manifest.

2. **Dedicated operator login** `buildpro_provisioner_<suffix>`. It needs direct grants, no PostgreSQL role memberships, and no database or schema ownership. Leave SUPERUSER, CREATEDB, CREATEROLE, REPLICATION and BYPASSRLS disabled. Set its password interactively, for example with psql `\password`.

   ```sql
   GRANT CONNECT ON DATABASE buildpro_pilot_<suffix> TO buildpro_provisioner_<suffix>;
   GRANT USAGE ON SCHEMA public TO buildpro_provisioner_<suffix>;          -- and no CREATE
   GRANT SELECT, INSERT ON public.organizations, public.users TO buildpro_provisioner_<suffix>;
   GRANT UPDATE (name) ON public.organizations TO buildpro_provisioner_<suffix>;
   GRANT UPDATE (password_hash, status) ON public.users TO buildpro_provisioner_<suffix>;
   GRANT SELECT, INSERT, DELETE ON public.user_roles TO buildpro_provisioner_<suffix>;
   GRANT SELECT ON public.roles, public."__EFMigrationsHistory" TO buildpro_provisioner_<suffix>;
   GRANT SELECT (session_id, user_id, revoked_at), UPDATE (revoked_at) ON public.authentication_sessions TO buildpro_provisioner_<suffix>;
   GRANT EXECUTE ON FUNCTION pg_catalog.pg_control_system() TO buildpro_provisioner_<suffix>;
   ```

   PostgreSQL requires `UPDATE` on at least one column for BuildPro's `FOR SHARE` organization lock. The CLI uses `name` for that grant and never issues an organization update. The session grants permit lookup and revocation without reading token hashes. The CLI verifies effective permissions on each connection, including excess table and column grants across application schemas, sequence access and schema creation rights.

   Apply the same database isolation rules to both dedicated pilot logins. Allow `CONNECT` to the approved pilot only. Deny database `CREATE` and `TEMPORARY` on that pilot and deny `CONNECT` and `TEMPORARY` on every other connectable database. Account for PostgreSQL's default grants to `PUBLIC` when planning the approved database ACLs. Keep the table and column grants for the two logins separate.

3. **Approval manifest.** This is a non-secret JSON file with exactly these fields. Unknown or duplicate fields are refused, so a `Password` field can never be read.

   ```json
   {
     "Purpose": "buildpro-pilot-account-provisioning",
     "TargetLabel": "pilot-acme",
     "Host": "db.pilot.example.org",
     "Port": 5432,
     "Database": "buildpro_pilot_acme",
     "OperatorLogin": "buildpro_provisioner_acme",
     "SystemIdentifier": 7300000000000000001,
     "DatabaseOid": 16500,
     "ExpectedSchemaVersion": "20261128201659_AddTaskManagement",
     "SslMode": "VerifyFull",
     "RootCertificatePath": "D:\\BuildProPilot\\ca.crt",
     "ApprovedOperatorAccounts": ["WORKSTATION\\operator"],
     "AuthorizationReference": "Issue #NNN approval",
     "AuthorizedUntilUtc": "2027-01-31T00:00:00+00:00",
     "AuditDirectory": "D:\\BuildProPilot\\audit\\pilot-acme"
   }
   ```

   - Take `SystemIdentifier` from `SELECT system_identifier FROM pg_control_system()` and `DatabaseOid` from `SELECT oid FROM pg_database WHERE datname = current_database()`. Capture both in a session you have verified independently.
   - The approval window must be in UTC and at most 31 days.
   - A remote host requires `SslMode` `VerifyFull`. `Disable` is accepted only for a numeric loopback tunnel.
   - The approver publishes the manifest's SHA-256 (`Get-FileHash -Algorithm SHA256`) through a separate channel. Any edit to the file invalidates the approval.

### Initialize the business-role catalog

The graduation and client-auth seeders create demo or fixture identities. For the pilot, use `roles initialize` after applying and verifying the existing migrations and obtaining separate authorization for the database write. Create a short-lived `buildpro_role_initializer_<suffix>` login with the same ownership, membership, and attribute restrictions as the provisioner. Grant it the following permissions and use the masked `\password` prompt for its credential.

```sql
GRANT CONNECT ON DATABASE buildpro_pilot_<suffix> TO buildpro_role_initializer_<suffix>;
GRANT USAGE ON SCHEMA public TO buildpro_role_initializer_<suffix>;
GRANT SELECT, INSERT ON public.roles TO buildpro_role_initializer_<suffix>;
GRANT SELECT (name) ON public.organizations TO buildpro_role_initializer_<suffix>;
GRANT SELECT (email, user_id, organization_id) ON public.users TO buildpro_role_initializer_<suffix>;
GRANT SELECT (user_id, role_id) ON public.user_roles TO buildpro_role_initializer_<suffix>;
GRANT SELECT ON public."__EFMigrationsHistory" TO buildpro_role_initializer_<suffix>;
GRANT EXECUTE ON FUNCTION pg_catalog.pg_control_system() TO buildpro_role_initializer_<suffix>;
```

The column reads cover demo detection and the existing DbContext identity checks. Issue a separate manifest with `Purpose` set to `buildpro-pilot-role-catalog` and `OperatorLogin` set to the initializer. Use the same verified target label, database OID, system identifier and restricted audit directory as for the account manifest. Distribute the new hash independently. This approval supports `target verify`, `roles initialize`, and reconciliation of role-catalog intents.

The operation asks the operator to confirm the target, then uses one audited transaction to insert missing Manager, Procurement Officer, Site Engineer and Supplier definitions. Repeating it preserves existing role IDs. A conflicting definition aborts the whole change. It creates no organization, user, assignment or System Administrator role. PostgreSQL grants role insertion at table level, so disable the temporary login after confirming the catalog and closing any unresolved audit intent. Keep its manifest and audit evidence under the approved retention policy.

`roles.initialize` records the four role codes in new audit intents. Reconciliation checks the recorded role set and uses the original four-role catalog for older intents without role codes. A future catalog expansion requires a new audit action.

## Target safety (fail closed)

A database name alone never proves the target. Before any prompt, the tool rejects:

- a manifest whose hash does not match the approved SHA-256, or that has an unknown purpose;
- an approval that has expired or whose window is too long;
- a `--target` that is not the approved label, or an operating-system account that is not on the approved list;
- `buildpro_dev`, `buildpro_test_*` (including the graduation Docker demo database), names containing demo/showcase/graduation/test/dev/sample/example, and names outside `buildpro_pilot_*`;
- logins other than `buildpro_provisioner_*`, the demo stack's `postgres` host, sockets and multi-host strings;
- any `PG*` or `NPGSQL*` environment variable.

Connection settings come only from the manifest. Pooling is off, error details are off, `search_path=public` is set, and `Options` is not allowed. On every physical connection, the tool re-proves these against the server:

- database OID and name, cluster system identifier, PostgreSQL 18 and primary role;
- `session_user` and the login's attributes, non-ownership and memberships;
- the absence of `CREATE` on `public`, and the full privilege set listed above.

Then, inside a `READ ONLY` transaction, it checks that the exact migration history matches with no model drift, and that no graduation/demo identities exist (demo organizations or `@buildpro.test` emails).

## Credentials

- Passwords are accepted only through masked console input. The tool refuses redirected input, any credential-like option (`--password`, `--token`, `--connection-string`, …) and the PG environment variables listed above.
- New passwords are entered twice. The **proposed** policy accepts 15–128 valid Unicode characters and supports spaces within passphrases. It rejects control and invisible formatting characters, whitespace at either end, a short list of commonly guessed values, and exact matches to the account name or email (including the part before `@`). It uses no character-class or character-variety rule and never trims or truncates passwords. The API and clients accept 1–1024 UTF-16 code units, which covers the proposed range even for supplementary characters. Obtain product approval of the initial credential policy before creating real accounts.
- Only the hash is stored. The tool never prints or logs passwords, hashes, session tokens, database credentials or connection strings. Plaintext lives only in process memory until it is garbage-collected; .NET strings cannot be wiped reliably.

### Operator identity verification and credential handoff

1. Before you act, confirm the account holder and their organization through the approved request, for example the cited Issue. Confirm the organization ID out of band; never take it from the requester's message alone.
2. Generate a long random passphrase locally and type it into the prompt. Do not store it in files, tickets, chat or email.
3. Give the user ID and login email through the normal channel. Give the password **only** by a separate, verified channel, such as a voice call to a number already on file, after confirming the person's identity. Never send the email and password together.
4. BuildPro has no "must change at next login" flag (the schema would need one). Ask the user to choose a new password as soon as self-service change exists. Until then, use `user replace-password` when needed.
5. If you suspect a credential was exposed, run `user replace-password`, which revokes all of that account's sessions, or `user suspend`.

## Audit log

The log is written to `<AuditDirectory>\provisioning-audit.jsonl`, which must be on `D:\`.

- **Access.** The tool creates the directory with protected permissions for the operator, SYSTEM and Administrators only. It verifies ownership and ACL entries on the directory, audit log and lock file, including explicit grants on existing files.
- **Single session.** A lock file allows only one operator session at a time.
- **Format.** Each line is a JSON record: UTC timestamp, sequence number, correlation ID, phase (`intent`, `outcome` or `reconciliation`), action, operating-system operator account, database login, target label, system identifier, database OID, authorization reference, organization/user IDs, role codes, outcome, fixed reason code, and the SHA-256 of the previous line. Records contain no names, emails, passwords, hashes or tokens.
- **Integrity.** If the hash chain is broken or the last line is incomplete, every operation is blocked until someone investigates.

Each change runs in this order:

1. The intent is written and flushed. If that fails, nothing is sent to the database.
2. One READ COMMITTED transaction re-checks eligibility, locks the organization and existing user before loading mutation state, applies the domain change, saves through `BuildProDbContext` and re-checks the organization state under the parent lock.
3. The transaction commits.
4. The outcome is written.

**Non-atomic boundary.** The file and the database cannot commit together. If the commit result is unknown, or the outcome cannot be written after a commit, the intent stays unresolved and every later change is blocked (exit 6). To resolve it:

1. Inspect the database.
2. Run `audit reconcile --correlation-id <id> --resolution applied|not-applied`.

For creations, role changes and suspensions, the tool checks your resolution against the database and refuses a contradiction. A password replacement cannot be observed without handling credentials, so record `not-applied` and run it again.

Because the files themselves can be edited, the log gives tamper *evidence*, not tamper *prevention*. Copy it regularly to the approved archive.

## Build and test

The tool needs a .NET 10 SDK; `global.json` pins it. Keep caches and outputs on D:, for example `--artifacts-path D:\...\artifacts` with `TEMP`, `DOTNET_CLI_HOME` and `NUGET_*` set to D: folders.

```powershell
dotnet build scripts/account-provisioning/BuildPro.AccountProvisioning.csproj --artifacts-path <D:\...\artifacts>
dotnet test  scripts/account-provisioning/tests/BuildPro.AccountProvisioning.Tests.csproj --artifacts-path <D:\...\artifacts>
```

The unit tests need no database. The PostgreSQL integration tests in `tests/Integration` skip when the connection variable is missing and fail closed if a configured connection lacks valid ownership proof. They require both of these variables:

- `BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING`;
- `BUILDPRO_DISPOSABLE_POSTGRES_PROOF`, which follows the existing `IsolatedDatabaseTarget` proof rules: Linux, a `buildpro_test_*` database, owner, OID and system identifier;
- `BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID`, the separately verified OID of `buildpro_test_provisioning_neighbor`, owned by the same disposable database owner.

Those tests **migrate and truncate** their database. Run them only against a separately authorized disposable database, never against a pilot, demo, development or shared database.

See [local verification](LOCAL_VERIFICATION.md) for D: storage checks and the commands to run each suite.

## Known limitations

- The initial password policy is PROPOSED and still needs approval.
- The organization-name lock serializes duplicate checks and inserts across cooperating CLI and Admin API writers. The schema has no organization-name uniqueness constraint. Supplier catalog profiles (`suppliers` rows) are not created.
- Account reactivation and organization deactivation are out of scope. Initial administrator creation and recovery require a separate approval and database-enforced privilege boundary.
- The tool runs only on Windows, because of the D: audit-volume policy. The PostgreSQL integration tests run only where the existing Linux proof guard is available.
- Verify the database-free and PostgreSQL suites for the exact delivery revision before pilot use.
