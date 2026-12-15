# Local verification for account provisioning

## Windows database-free tests

From a normal operator PowerShell in the provisioning worktree, use the existing offline package cache under `D:\DeveloperData\AI\Temp\real-account-provisioning\nuget\packages`.

```powershell
$env:TEMP = 'D:\DeveloperData\AI\Temp\real-account-provisioning\tmp'
$env:TMP = $env:TEMP
powershell.exe -NoProfile -File .\scripts\account-provisioning\Verify-DatabaseFree.ps1
```

The launcher creates a fresh run directory on D:. It sends temporary files, .NET state, NuGet scratch and caches, MSBuild intermediates and binaries, and the TRX report there. It uses the existing D: package cache as its only restore source and clears database test variables. Stop if it cannot create the run directory, restore offline, build, or pass the tests. Run the launcher from a shell. If an IDE is open, check the test project's `project.assets.json` `project.restore.outputPath` and `packageFolders` before using its restore or test buttons. A normal repository restore writes `obj` inside the D: worktree, outside the dedicated run directory. Avoid IDE restore during this verification.

## Docker Desktop and WSL inventory

Run the read-only inventory as the Windows user who normally runs Docker Desktop and WSL. Print only the selected settings, since Docker configuration can contain credential metadata.

```powershell
whoami
Get-Process -Name 'Docker Desktop','com.docker.backend' -ErrorAction SilentlyContinue |
    Select-Object ProcessName,Id
Get-Service -Name 'WslService','com.docker.service' -ErrorAction SilentlyContinue |
    Select-Object Name,Status

$dockerClient = Join-Path $env:USERPROFILE '.docker\config.json'
if (Test-Path -LiteralPath $dockerClient) {
    (Get-Content -LiteralPath $dockerClient -Raw | ConvertFrom-Json).currentContext
}
$dockerSettings = Join-Path $env:APPDATA 'Docker\settings-store.json'
if (Test-Path -LiteralPath $dockerSettings) {
    (Get-Content -LiteralPath $dockerSettings -Raw | ConvertFrom-Json).CustomWslDistroDir
}
Get-Item -LiteralPath 'D:\Doc\DockerDesktopWSL\disk\docker_data.vhdx',
    'D:\Doc\DockerDesktopWSL\main\ext4.vhdx' |
    Select-Object FullName,LinkType,Target
Get-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'Docker\log\host'),
    (Join-Path $env:LOCALAPPDATA 'Docker\log\vm') |
    Select-Object FullName,LinkType,Target

Get-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss\*' |
    Select-Object DistributionName,Version,BasePath,VhdFileName
$wslSettings = Join-Path $env:USERPROFILE '.wslconfig'
if (Test-Path -LiteralPath $wslSettings) {
    Select-String -LiteralPath $wslSettings -Pattern '^\s*(\[wsl2\]|swap\s*=|swapFile\s*=)'
}
```

Confirm the VHD file under the distro's `BasePath` and check each ancestor for reparse points. For WSL 2, verify effective swap is disabled or that `swapFile` resides on D:. An absent `.wslconfig` does not prove compliance. WSL defaults to `%TEMP%\swap.vhdx`. After confirming startup will use only the approved storage, use `wsl.exe --list --verbose` to confirm the distro and `wsl.exe --distribution <approved-distribution> --exec cat /proc/swaps` to cross-check active guest swap. A configuration change or restart requires separate authorization. [WSL configuration](https://learn.microsoft.com/en-us/windows/wsl/wsl-config) · [Find the distribution VHD](https://learn.microsoft.com/en-us/windows/wsl/vhd-size)

For Docker Desktop, stop at this inventory if either log directory resolves to C:. A D: VHD alone does not relocate the host-side logs, including the WSL engine log. If the operator later verifies compliant log storage, `docker --host npipe:////./pipe/dockerDesktopLinuxEngine version --format '{{.Server.Os}}'` tests the explicit Linux engine independently of the configured context. Compare with `docker version --format '{{.Server.Os}}'` to isolate context problems. If the same explicit command succeeds for the existing Docker Desktop operator and fails for the Codex account, that distinguishes the Windows/session access boundary from an unavailable engine. For a compliant engine, also check `docker info --format '{{.OSType}} {{.DockerRootDir}} {{.Driver}}'` and `docker buildx ls` before using build storage. The engine and selected builder must both resolve to the verified D:-backed store. [Windows named-pipe permissions](https://docs.docker.com/desktop/setup/install/windows-permission-requirements) · [Docker Desktop daemon logs](https://docs.docker.com/engine/daemon/logs/)

## PostgreSQL 18 integration tests

Use an existing verified Linux runner with an ordinary Unix user, the pinned .NET SDK, PostgreSQL 18 and an approved NuGet cache. A native PostgreSQL process in an approved D:-backed WSL distro can avoid Docker Desktop completely. The runner must have a private native Linux filesystem for the proof, temporary audit directories and PostgreSQL data. A Windows drive path presented to Linux does not by itself prove support for the required Unix file ownership and modes. Check guest mounts with `findmnt -T <approved-run-root>` and match the backing storage to the verified D: virtual disk before proceeding.

Use a new private PostgreSQL cluster inside that filesystem. There must be no route to an existing database. One supported setup is a PostgreSQL 18 cluster with no TCP listener, a socket directory set to `0700`, and explicit peer mapping from the test runner's Unix user to a bootstrap login and a separate disposable database owner. Run as a user other than root. Verify the installed tools with `initdb --version`, `pg_ctl --version`, `psql --version`, and `dotnet --version`. Use the [PostgreSQL peer authentication](https://www.postgresql.org/docs/18/auth-peer.html) and [username mapping](https://www.postgresql.org/docs/18/auth-username-maps.html) procedures for that private socket. The checked-in [identity persistence workflow](../../.github/workflows/identity-persistence.yml) demonstrates the alternative SCRAM procedure and ownership proof on Linux. Its Docker steps require their own storage verification.

1. Initialize a new cluster in an empty directory with `initdb`. Start it with `pg_ctl -D <new-data-directory> -l <D-backed-server-log> -o "-c listen_addresses='' -c unix_socket_directories=<private-socket-directory> -c unix_socket_permissions=0700" -w start`. Use the verified private socket for every `psql` command. Use a distinct `buildpro_test_*` database name and a non-superuser owner with login, public-schema usage and create, and `EXECUTE` on `pg_catalog.pg_control_system()` in that database. No elevated role membership is required by the provisioning integration tests. Disable bootstrap login after setup.
2. Independently check the cluster with `pg_controldata <new-data-directory>`. As the test owner, verify the reported data directory and socket, PostgreSQL major version 18, primary status, session and current user, database name and owner, database OID, and matching system identifier. Save the observed host (absolute socket directory), port, database, owner, system identifier and OID in a proof JSON with the exact keys `Host`, `Port`, `Database`, `Owner`, `SystemIdentifier`, and `DatabaseOid`. Use `chmod 600` and verify owner and mode with `stat -c '%U %a %F' <absolute-proof-path>`. An independent approved owner must be attributable to this newly created disposable cluster. Stop on any mismatch.
3. During cluster setup, create `buildpro_test_provisioning_neighbor` under the same disposable owner and record its OID independently in `BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID`. Create the non-owner login roles `buildpro_provisioner_test` and `buildpro_role_initializer_test` with no memberships or elevated attributes. Follow the [hosted verifier](verify-hosted-postgres.py) for the database, schema and metadata grants and bootstrap lockdown. The test fixture installs the distinct table grants after applying migrations. The negative tests temporarily change effective ACLs on these two disposable databases.
4. Run the commands below from the provisioning worktree. Set `buildpro_run` to the verified private native Linux run directory, `buildpro_packages` to the verified D:-backed package cache, and the `BUILDPRO_*` variables to the verified proof, endpoint and neighboring database OID. For peer authentication, configure the private test socket mapping for the owner and both restricted logins. For SCRAM use one private passfile with an entry for each of the three logins. Keep connection settings out of command output.

```bash
set -euo pipefail
umask 077
export TMPDIR="$buildpro_run/tmp" TMP="$buildpro_run/tmp" TEMP="$buildpro_run/tmp"
export DOTNET_CLI_HOME="$buildpro_run/dotnet-home" NUGET_PACKAGES="$buildpro_packages"
export NUGET_HTTP_CACHE_PATH="$buildpro_run/nuget-http"
export NUGET_PLUGINS_CACHE_PATH="$buildpro_run/nuget-plugins" NUGET_SCRATCH="$buildpro_run/nuget-scratch"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
export MSBUILDDISABLENODEREUSE=1
mkdir -p "$TMPDIR" "$DOTNET_CLI_HOME" "$buildpro_run/test-results"
printf '<configuration><packageSources><clear /></packageSources><fallbackPackageFolders><clear /></fallbackPackageFolders></configuration>\n' \
  > "$buildpro_run/NuGet.Config"
: "${BUILDPRO_DISPOSABLE_POSTGRES_PROOF:?Set and verify the new disposable proof}"
: "${BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING:?Set the verified disposable endpoint}"
: "${BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID:?Set the verified OID of the disposable neighboring database}"
export BUILDPRO_DISPOSABLE_POSTGRES_PROOF BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID
project=scripts/account-provisioning/tests/BuildPro.AccountProvisioning.Tests.csproj
dotnet restore "$project" --artifacts-path "$buildpro_run/artifacts" \
  --configfile "$buildpro_run/NuGet.Config" --source "$buildpro_packages" -p:NuGetAudit=false
dotnet build "$project" --artifacts-path "$buildpro_run/artifacts" --no-restore -p:UseSharedCompilation=false
dotnet test "$project" --artifacts-path "$buildpro_run/artifacts" --no-build --no-restore \
  --filter 'FullyQualifiedName~BuildPro.AccountProvisioning.Tests.Integration.ProvisioningPostgresTests' \
  --results-directory "$buildpro_run/test-results" --logger 'trx;LogFileName=account-provisioning-postgres.trx'
```

Confirm the TRX reports 22 passed, zero failed and zero skipped before opening the pilot gate. `pg_ctl -D <verified-new-data-directory> -m fast -w stop` stops only the owned disposable cluster. Keep its evidence and data on D: in accordance with the authorized retention period. No pilot database, PostgreSQL backup or real account should be prepared under this test procedure. Database writes for a separate pilot require their own operator authorization after the test gate.
