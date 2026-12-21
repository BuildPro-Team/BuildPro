# BuildPro Docker local deployment

Docker runs the existing modular monolith and React production bundle with PostgreSQL for isolated local development and graduation demonstrations. Flutter remains a native Android application. Docker is an additional packaging choice requested in [Issue #26](https://github.com/BuildPro-Team/BuildPro/issues/26), not a university-mandated product requirement. Business rules, sessions and migration history are unchanged.

## Prerequisites and boundaries

Use Docker Engine with Compose v2 (`docker compose version`) or Docker Desktop **Linux containers**, Python 3.10+, OpenSSL and Git. Host .NET/Node are unnecessary for container builds; native Flutter still needs the pinned SDK/Android tooling. Run every command below from the repository root. On Windows use `python` if `python3` is unavailable; install OpenSSL (for example via Git for Windows) and put it on PATH. Keep the checkout on a local filesystem with restricted ACLs; avoid shared/synchronized folders. Docker Desktop must be running with the checkout allowed for bind mounts. Linux requires authorized access to the local Docker socket; membership in the Docker group confers substantial host privileges.

The operation wrapper supports local Unix sockets and Docker Desktop named pipes only. It rejects remote Docker contexts, inherited `COMPOSE_*`/`BUILDPRO_*` overrides, ambiguous volume ownership and existing private configuration replacement. Never reuse a development/shared/production database or import real users/customer data. Even persistent demo data belongs to the uniquely named disposable `buildpro_test_docker_*` database. The existing `buildpro_dev` is never selected or mounted.

## First-time setup

```sh
python3 scripts/docker/stack.py prepare
# Review/protect .buildpro/docker; trust ONLY ca.crt as described below.
python3 scripts/docker/stack.py config
python3 scripts/docker/stack.py build
python3 scripts/docker/stack.py db-up
python3 scripts/docker/stack.py migrate
# Optional explicit synthetic demonstration account; refused if users/orgs exist.
python3 scripts/docker/stack.py seed-demo
python3 scripts/docker/stack.py up
python3 scripts/docker/stack.py health
```

Open [BuildPro local HTTPS](https://localhost:8443). Read the synthetic login from `.buildpro/docker/demo-identity.json` locally in an editor; never paste it into tickets/logs/chat or commit it. Account creation is an explicit empty-database operation through the existing Domain/password service, never startup seeding or a new provisioning API. Each stack generates its own random password. Omitting the optional seed requires an independently approved provisioning mechanism; there is no built-in registration screen.

`prepare --port 9443` selects another unprivileged port. Configuration is deliberately immutable on rerun: preserve the files that identify the existing database and its password. Preparation never starts containers or changes a host trust store. If it fails before **any** container exists, inspect/fix the prerequisites before removing only the incomplete `.buildpro/docker` configuration and retrying. Never regenerate credentials to repair a running database.

Direct Compose commands are available for review; avoid `config` without `--quiet` on private overrides and do not bypass the migration ownership wrapper:

```sh
docker compose --env-file .buildpro/docker/.env config --quiet
docker compose --env-file .buildpro/docker/.env ps
```

## TLS trust and certificate lifecycle

Preparation creates a private per-stack CA (30 days) and a server certificate (14 days), covering `localhost`, `127.0.0.1`, emulator host alias `10.0.2.2`, internal `api`, and an explicitly selected LAN IP. No private keys or CA enter Git/build context. Only the public CA certificate is distributed to clients; **never** distribute `ca.key` or `server.key`. Trust the public CA only on authorized development/evaluation devices, and remove its trust when the demonstration ends. Do not click through certificate errors, disable verification, use curl `-k` or introduce a badCertificateCallback.

- **Windows:** review `.buildpro/docker/ca.crt`, then import it into **Current User → Trusted Root Certification Authorities** (`certmgr.msc`, Import). Restart browsers. `prepare` restricts the private directory using `icacls`; verify its Security tab contains only the intended account/inherited administrative authority. Windows mode bits alone do not enforce ACLs.
- **Linux:** install the public CA with the distribution's documented trust tool, or import it into a dedicated browser profile's Authorities store. Chromium may use NSS separately from OS trust; install `libnss3-tools` and import into the chosen profile's NSS DB. The automated browser smoke uses a private HOME/NSS database under `.buildpro/docker/browser-home`, leaves normal profiles untouched and never disables TLS checks.
- **macOS/Docker Desktop:** import the public CA into the user's login Keychain and explicitly trust it for the local demonstration; remove that entry afterwards.

To renew the leaf before expiry, preserve CA/config/database identity and run locally (never echo keys):

```sh
openssl x509 -req -in .buildpro/docker/server.csr -CA .buildpro/docker/ca.crt -CAkey .buildpro/docker/ca.key -CAcreateserial -days 14 -extfile .buildpro/docker/server.ext -out .buildpro/docker/server.crt
python3 scripts/docker/stack.py restart
```

CA renewal requires a deliberate new CA, reissuing the leaf and updating every authorized client's trust; it is not automated. Back up private configuration/keys only into restricted storage. Do not store that backup in Git or a shared drive. Deleting the private configuration loses the unique connection/ownership record; deleting Data Protection keys invalidates existing antiforgery tokens.

## Services, images and network boundaries

| Service | Build / runtime | Listener / boundary | Persistent storage |
| --- | --- | --- | --- |
| `postgres` | Official `postgres:18` | 5432 on internal `database` network; **no host port** | Project-owned `postgres_data` at `/var/lib/postgresql`; PGDATA `/var/lib/postgresql/18/docker` |
| `api` | .NET 10 SDK publish → ASP.NET Core 10 runtime | HTTPS 8443, internal `proxy` and `database`; **no host port** | Owner-only `protection_keys` at `/var/lib/buildpro/keys` |
| `web` | Node 24/npm lockfile → Nginx stable Alpine | Only published port: `127.0.0.1:8443`; `entry` + internal `proxy` networks | No user data; static assets in image |
| `tools` | Separate published .NET console runtime target | One-shot operation on `database`, operations profile; no inbound port | None |

`api`/`tools` run as UID 1654 with all capabilities dropped, no-new-privileges, read-only root and temporary `/tmp`. The API image contains published code and curl for trusted health checks; no SDK/source/build cache. Nginx's root master reads TLS material and renders configuration, then uses `nginx` workers. PostgreSQL's official entrypoint initializes only a new dedicated volume and drops to its database identity. Neither is claimed to be an entirely rootless image.

Images track maintained major/stable tags; npm uses its lockfile and .NET uses the repository's SDK pin/package versions. Tags can receive upstream patches: record `docker image inspect` IDs/digests for a presentation and use reviewed digest pins for an immutable/offline release. The stack is not an air-gapped installer; first builds need registry/NuGet/npm access and sufficient disk. Do not change project SDK/dependency pins to hide a failed build.

PostgreSQL 18's volume location differs from older images; see the [official image documentation](https://hub.docker.com/_/postgres). Do not move an existing PostgreSQL 17 directory or change the major version in place.

## HTTPS, origin, cookies and Bearer

Browser → Nginx is HTTPS. Nginx → API is also **verified HTTPS**, using the private public CA and certificate identity `api`. `proxy_ssl_verify on` prevents a substituted backend from receiving credentials. Nginx preserves the original `Host` **including its external port** and passes `Origin` unchanged. ASP.NET therefore sees a real TLS connection with the same authority as the browser. No artificial scheme rewriting or forwarded-header trust is needed. Incoming `Forwarded`, `X-Forwarded-*` and `X-Real-IP` metadata are removed; API forwarding middleware remains unenabled. Backend AllowedHosts and Nginx server names restrict exact hosts. Unknown hosts get no application content.

The [existing session contract](../architecture/AUTHENTICATION_SESSION_CONTRACT.md) remains authoritative: Web `__Host-` Secure/HttpOnly/SameSite=Lax cookies, independent antiforgery cookie and fresh in-memory CSRF tokens; native HTTPS opaque Bearer credentials in OS-backed storage. No cookie rewriting, cross-origin credential redirects, browser tokens, CORS wildcard, insecure API bypass or VITE secret exists. Nginx does not expose public HTTP, cache API responses, buffer credentials to files, or log requests/headers/query strings. API EF logging is suppressed in this deployment and framework request-start logging retains its existing restriction. Startup/runtime errors remain private; the wrapper emits only sanitized categories/counts.

The real source IP is not forwarded; all logins share the existing backend per-source limiter at Nginx's IP. This is an explicit local/demo limitation (20 attempts/minute by current default), not a scalable public brute-force defense. Do not add unrestricted forwarded-header trust to remove the limit. Review explicit proxy identity/trust and rate enforcement separately before public hosting. See [Nginx proxy header/TLS mechanics](https://nginx.org/en/docs/http/ngx_http_proxy_module.html) and [ASP.NET proxy trust guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0).

## Secrets and permissions

`docker/.env.example` documents non-secret variables only. Generated `.buildpro/docker/.env` contains only unique names, ports and hosts. Separate bootstrap, database-owner and runtime passwords, API/operator connection configurations, synthetic identity, TLS leaf/key and public CA are file-mounted Compose secrets, never build arguments or image layers. The CA private key is never mounted. API receives only its restricted runtime login; owner credentials are available solely to PostgreSQL initialization and the explicit operator process. The bootstrap superuser secret stays exclusively in the database service. PostgreSQL 18 requires its initial bootstrap role to remain superuser; it is never used by API/tools. On a fresh volume the initialization script creates separate non-superuser owner/runtime roles and transfers this database to the restricted owner. Neither operational role can create databases/roles, replicate or bypass RLS. The owner retains its database/schema ownership for approved migrations and the read-only `pg_read_all_settings` monitoring role solely to inspect the protected data-directory setting for isolation proof; this grants no server-administration or file-execution powers ([PostgreSQL predefined roles](https://www.postgresql.org/docs/18/predefined-roles.html)). The API has CONNECT, schema USAGE and DML on mapped application tables, no schema CREATE, no role administration and no EF migration-history writes. Every operator check connects with both accounts and verifies these effective restrictions. Fresh initialization revokes default PUBLIC CONNECT and TEMPORARY on the connectable system databases `postgres` and `template1`. The operator verifies that the runtime login has neither privilege on any other connectable database and has no TEMPORARY privilege on the application database. This includes grants inherited through PUBLIC or role membership. Existing disposable volumes initialized before this change can fail the check. The operator leaves non-target databases untouched and requires a separately prepared, owned stack for fresh verification.

This is technical PostgreSQL role configuration, not a business migration or automatic seed. Compose's local file secrets are bind mounts, **not** an encrypted vault and not protection against host/Docker administrators.

Linux files required by non-root containers use 0644 **inside a 0700 parent directory**; standalone Compose cannot reliably remap file-secret UID/mode. Other host users cannot traverse that directory. API keys volume is UID 1654/mode 0700. Data Protection XML is sensitive and persists on that protected volume; encryption-at-rest of keys/volumes and backup recovery are not implemented. Windows uses an explicit owner ACL instead of relying on Unix permissions. Do not loosen the parent permissions or expose private paths over file sharing.

On SELinux-enforcing Linux, the wrapper applies `container_file_t` with `chcon` only to the generated read-only mount files. The settings and CA private key stay outside that set. If the labels are reset, running `stack.py db-up` reapplies them for the owned stack.

## Explicit migrations and upgrades

Migrations are never part of API startup. Existing migrations/snapshot are compiled unchanged into the operator image; this task adds no business migration. The tool uses the current model and migration chain automatically, including reviewed future additions.

Before mutation the Python wrapper checks the **local Docker context**, exact Compose service/project, PostgreSQL 18 image/config, absence of host ports, one internal project-owned database network, and the named volume's Compose/owner/disposable labels. The .NET tool independently requires service `postgres:5432`, exact database/user from the saved ownership configuration, a `buildpro_test_docker_*` database, PostgreSQL 18, the expected data directory and actual database ownership without server-administration powers. Migration additionally grants the separate API login only the current mapped tables; readiness rejects an API login that can create schema, administer the server or update migration history. Model parity is mandatory. The name prefix alone never authorizes mutation.

For later upgrades, retain private configuration, take a verified restricted backup if the synthetic data matters, review new migrations, then:

```sh
python3 scripts/docker/stack.py down
python3 scripts/docker/stack.py build
python3 scripts/docker/stack.py db-up
python3 scripts/docker/stack.py migrate
python3 scripts/docker/stack.py up
python3 scripts/docker/stack.py health
```

`migrate` is idempotent for already-applied history. Failures return nonzero; `up`/`health` refuse pending migrations or drift. Never continue dependent verification after a failed migration. Do not use `EnsureCreated`, change migration history, reset data to repair an error, or point tooling at shared/production data. PostgreSQL health probes TCP explicitly so its Unix-only temporary initialization server cannot admit dependent services before role setup finishes. A general `/api/v1/health` HTTP 200 proves liveness only; `health` also verifies database connectivity, ownership, version and applied migrations. The Production API intentionally does not expose the Development database probe or OpenAPI.

## Showcase seeder recovery

The [showcase seeder](../../scripts/docker/showcase_seed.py) is an explicit demo operation for an owned loopback Docker stack initialized with graduation identities. It uses the existing ownership and runtime privilege checks. A local run lock serializes seeder processes for that stack. The private ledger is scoped to its Compose project and database and is saved atomically. Version 2 can read version 1 records and adds pending Material Request intents.

The GitHub Docker HTTPS CI job exercises the live seeder against its fresh, owned PostgreSQL stack: it creates the graduation identities, runs the seeder, and runs it again. The second run must reuse all six showcase accounts and every recorded business entity without creating additional records. The browser smoke check authenticates as the graduation Procurement Officer; the native HTTPS smoke check uses the separate graduation Uninvited Supplier identity so the repeated seeder passes do not exhaust one account's login quota. The separate Android emulator job retains its independent basic demo fixture.

The operator checks an existing showcase account's organization, active status, exact role, and stored credential compatibility before reuse. The Python client checks only the returned authenticated-user fields and verifies that buyer identities belong to one organization and suppliers belong to distinct organizations. It attempts to revoke every opened session on exit. Reused conversations must have the exact expected context and participant set. Notification read state is preserved because the inbox API does not identify which creation call produced a notification.

Material Requests first use a recorded server ID or a matching item marker in the same project, owner, and task scope. Before creating a header, the seeder records a project-scoped intent. The API assigns the request ID and has no idempotency key or header marker. If creation may have succeeded and the ID was lost before the ledger write, or an unmarked draft predates the ledger entry, the seeder stops the request without selecting or creating a draft. Keep the ledger and have an operator investigate the exact request using verified evidence before resuming. An unmarked draft alone is insufficient evidence to adopt it or retry the create. This recovery safeguard does not change the API or database schema.

## Android connection

Keep Flutter outside Docker and use its existing toolchain. Both clients must target the **same Nginx endpoint and database**. `API_BASE_URL` contains only the origin, without `/api/v1`.

**Authorized Android emulator:** install the public CA into the emulator's **system** trust store using its documented administrator/rooted-test-image procedure, then verify the normal Flutter/Dart HTTPS client trusts it. A user-added Android CA may be ignored by the native client; a successful browser trust prompt alone is insufficient. Do not modify release trust configuration. For a loopback-only Docker Desktop/Linux endpoint, use an authorized USB/emulator reverse route:

```sh
adb reverse tcp:8443 tcp:8443
cd mobile
flutter run --dart-define=API_BASE_URL=https://localhost:8443
```

`localhost` here reaches the workstation through the explicit adb reverse rule. Remove with `adb reverse --remove tcp:8443`. Alternatively the emulator's `https://10.0.2.2:8443` alias may reach host loopback; this is host/network dependent and must be verified with trusted TLS. The generated certificate covers both names.

**Physical phone:** first prepare a **separate** explicitly opted-in stack with `prepare --lan-address YOUR_PRIVATE_HOST_IP`; it binds only that interface. Allow TCP 8443 only from the authorized phone/test subnet using the host firewall; never open PostgreSQL/API ports. A physical phone's localhost is itself, unless an authorized USB adb reverse rule is used. Run `flutter run --dart-define=API_BASE_URL=https://YOUR_PRIVATE_HOST_IP:8443` only after the actual Dart client trusts the certificate. On a managed/non-root device that cannot trust a local system CA, use an independently authorized endpoint with a publicly trusted certificate and correct DNS, or mark device verification BLOCKED. This task does not publish one. No plaintext fallback, TLS bypass or cookie conversion is acceptable.

The existing native integration test demonstrates an explicitly scoped test-only SecurityContext with a specific public CA; it is not a release configuration. New Docker smoke verifies native HTTP Bearer transport only. A separate `Docker Flutter Android` GitHub Actions job now runs the actual Flutter APK on an Android API 35 emulator against the **same running disposable Docker Compose Backend/PostgreSQL** via an owned `adb reverse tcp:8443 tcp:8443` link. Its dedicated integration test uses the existing Android OS secure storage and the generated per-stack public CA in an explicit test-only `SecurityContext`; it does not alter production trust, native authentication or Docker networking. The job must verify login, Project creation/read from that same DB, protected-storage restoration, logout and revoked token handling. The credentials/CA are passed in a private ignored `--dart-define-from-file` fixture, with credential-safe bounded logging and cleanup of only job-owned resources. **This is a new acceptance gate; its results must be confirmed on the exact head before native Android-to-Docker may be claimed as verified.**

## Operations and diagnostics

```sh
python3 scripts/docker/stack.py status       # Services + owned database/schema state
python3 scripts/docker/stack.py health       # Verified HTTPS + database readiness
python3 scripts/docker/stack.py logs         # Sanitized counts/categories, no raw requests
python3 scripts/docker/stack.py restart      # Safe restart and readiness verification
python3 scripts/docker/stack.py down         # Stops/removes containers/networks; retains data/keys
```

Raw `docker compose logs`/`docker inspect` output can contain confidential configuration or provider errors; do not share or attach it. Use local private investigation when sanitized categories are insufficient. Never upload `.buildpro/docker`, browser profiles, logs, traces or certificates' private keys as CI artifacts. Do not routinely use `down -v`, `docker volume prune` or system prune.

**Destroy ONLY an explicitly disposable stack:** read its non-secret `BUILDPRO_PROJECT` from `.buildpro/docker/.env`, check it is the intended owned synthetic environment, then explicitly authorize:

```sh
python3 scripts/docker/stack.py destroy-disposable --confirm-project buildpro-docker-YOUR_EXACT_12_HEX_ID
```

The command checks **every** project volume's owner/disposable/Compose labels, stops only that project and removes only the exact inspected named volumes. It refuses unknown/mismatched resources. It retains local configuration for inspection. Never use this for valuable development/shared/production data. CI invokes the same ownership checks for its freshly generated disposable resources, even after failures.

## Troubleshooting and verification

| Symptom | Check / action |
| --- | --- |
| Docker command fails | Docker Desktop running/Linux engine local socket; Compose v2; allowed mount directory; use sanitized `logs`/`status` |
| Certificate not trusted / expired | Correct public CA in actual browser/native trust store; selected hostname SAN; leaf 14-day expiry; reissue and restart |
| Login 400 | Exact HTTPS origin/port; fresh CSRF bootstrap; preserved Host; no cookie/Bearer mixture; never weaken middleware |
| Login 429 | Shared proxy source/account limits; wait for Retry-After; avoid parallel login loops |
| API unhealthy | File mount readability for UID 1654; local TLS validity; no collision with old volume/config ownership |
| General health works but sign-in fails | `health`/`status` database checks, migrations, optional synthetic provisioning; liveness alone is insufficient |
| Migration refused | Correct isolated target and volume ownership/version; preserve original identity; review parity; never bypass checks |
| Phone cannot connect | Authorized adb reverse or explicit LAN binding/firewall; OS/Dart system trust; localhost meaning; VPN/Wi-Fi isolation |
| Build cannot restore | Registry/NuGet/npm connectivity, actual SDK pin, lockfile; no global version churn |

The Project/Catalog integration smoke also navigates the live Docker-served React Projects and Material Catalog pages with the explicitly seeded synthetic Manager/Procurement account, requires HTTP 200 from both real list APIs, and checks a management control before returning to Account. The newly added scenario is an acceptance check only after an exact-head workflow run reports success; adding the check is not by itself a pass claim. Actual native Flutter Android against the Docker endpoint remains a distinct verification gate.

Automated workflow: `.github/workflows/docker-local-stack.yml`. It builds all images, validates Compose, checks owned fresh PostgreSQL migrations twice/model parity, seeds an explicit synthetic identity, exercises actual React HTTPS/CSRF/cookies/logout/deep links and native Bearer transport, recreates API/web and restarts DB, tests a **pre-restart** antiforgery token and current cookie, and inspects network/ports/runtime users/key permissions/absence of SDK and secret files/history. Browser certificate checks stay enabled; test trust is private to its profile. Resources are unique, time bounded and cleaned only by ownership. It publishes no image or external deployment and does not add another Android/PostgreSQL service job.

Actual execution is recorded in [the implementation report](DOCKER_INFRASTRUCTURE_REPORT.md) and the Draft PR. A configured test or a green general health response is not execution evidence. Combined PR #24/#25 integration, physical Android, encrypted-at-rest key management, production backups/recovery, public deployment review and performance qualification remain separate gates.
