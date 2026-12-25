"""Run only the guarded provisioning PostgreSQL suite on GitHub-hosted Linux."""

import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
import tempfile
import time
import xml.etree.ElementTree as ET


DOCKER = ("docker", "--host", "unix:///var/run/docker.sock")
IMAGE = "docker.io/library/postgres:18"
HOST = "127.0.0.1"
DATABASE = "buildpro_test_provisioning_ci"
NEIGHBOR = "buildpro_test_provisioning_neighbor"
BOOTSTRAP = "buildpro_bootstrap"
OWNER = "buildpro_test_owner"
PROVISIONER = "buildpro_provisioner_test"
INITIALIZER = "buildpro_role_initializer_test"
DATA_DIR = "/var/lib/postgresql/18/docker"
PROJECT = "scripts/account-provisioning/tests/BuildPro.AccountProvisioning.Tests.csproj"
TEST_CLASS = "BuildPro.AccountProvisioning.Tests.Integration.ProvisioningPostgresTests"
TRX_NS = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"
TEST_COUNT = 26
EXPECTED = {"total": TEST_COUNT, "executed": TEST_COUNT, "passed": TEST_COUNT, "failed": 0, "notExecuted": 0}


class VerificationError(Exception):
    """Fixed diagnostic safe for publishing."""


def require(condition, message):
    if not condition:
        raise VerificationError(message)


def run(*args, timeout=30, **kwargs):
    return subprocess.run(
        args, text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
        timeout=timeout, **kwargs
    )


def checked(result, message):
    require(result.returncode == 0, message)
    return result.stdout.strip()


def inside_sql(container, target, statement, password):
    return run(
        *DOCKER, "exec", "-i", container, "sh", "-c",
        'IFS= read -r PGPASSWORD; export PGPASSWORD; exec psql "$@"', "psql",
        "-XwAtq", "-v", "ON_ERROR_STOP=1", "-h", HOST, "-U", BOOTSTRAP, "-d", target,
        input=f"{password}\n{statement}\n",
    )


def host_sql(port, statement, passfile):
    return run(
        "psql", "-XwAtq", "-v", "ON_ERROR_STOP=1", "-h", HOST, "-p", str(port),
        "-U", OWNER, "-d", DATABASE, input=statement,
        env={
            "PATH": os.environ["PATH"], "PGPASSFILE": str(passfile),
            "PGCONNECT_TIMEOUT": "5", "PGSSLMODE": "disable",
        },
    )


def published_port(container, bootstrap_file):
    info = json.loads(checked(run(*DOCKER, "inspect", container), "Container inspection failed."))[0]
    require(info["Id"] == container and info["State"]["Running"] and info["Config"]["Image"] == IMAGE,
            "Unexpected disposable container identity.")
    [binding] = info["NetworkSettings"]["Ports"]["5432/tcp"]
    port = int(binding["HostPort"])
    require(binding["HostIp"] == HOST and 0 < port <= 65535,
            "The database port was not published exclusively on loopback.")

    mounts = {mount["Destination"]: mount for mount in info["Mounts"]}
    require(len(info["Mounts"]) == 2 and mounts.keys() == {"/run/buildpro-bootstrap", "/var/lib/postgresql"},
            "Unexpected mounts on the disposable PostgreSQL container.")
    secret_mount = mounts["/run/buildpro-bootstrap"]
    data_mount = mounts["/var/lib/postgresql"]
    require(secret_mount["Type"] == "bind" and not secret_mount["RW"]
            and secret_mount["Source"] == str(bootstrap_file)
            and data_mount["Type"] == "volume" and data_mount["RW"]
            and re.fullmatch(r"[a-f0-9]{64}", data_mount["Name"]),
            "The bootstrap bind or disposable data volume was not verified.")
    return port


def provision(container, port, root, bootstrap_password, owner_password, restricted_passwords):
    # TCP readiness excludes the image's temporary socket-only bootstrap server.
    deadline = time.monotonic() + 60
    while run(*DOCKER, "exec", container, "pg_isready", "-h", HOST, "-d", DATABASE, "-U", BOOTSTRAP).returncode:
        require(time.monotonic() < deadline, "PostgreSQL did not become ready.")
        time.sleep(1)

    identity = checked(inside_sql(container, DATABASE, f"""
        SELECT s.system_identifier, d.oid
        FROM pg_catalog.pg_control_system() s CROSS JOIN pg_catalog.pg_database d
        WHERE d.datname = current_database() AND d.datname = '{DATABASE}'
          AND current_user = '{BOOTSTRAP}' AND d.datdba = (SELECT oid FROM pg_roles WHERE rolname = current_user)
          AND current_setting('server_version_num')::int / 10000 = 18
          AND NOT pg_is_in_recovery() AND current_setting('data_directory') = '{DATA_DIR}'
          AND current_setting('password_encryption') = 'scram-sha-256'
          AND (SELECT bool_and(error IS NULL AND auth_method = 'scram-sha-256') FROM pg_hba_file_rules);
        """, bootstrap_password), "PostgreSQL could not report its bootstrap identity.")
    require(re.fullmatch(r"[1-9][0-9]*\|[1-9][0-9]*", identity), "Bootstrap identity or SCRAM safeguards were not verified.")

    checked(inside_sql(container, "postgres", f"""
        SET log_min_error_statement = panic;
        CREATE ROLE {OWNER} LOGIN PASSWORD '{owner_password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        CREATE ROLE {PROVISIONER} LOGIN PASSWORD '{restricted_passwords[PROVISIONER]}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        CREATE ROLE {INITIALIZER} LOGIN PASSWORD '{restricted_passwords[INITIALIZER]}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
        ALTER DATABASE {DATABASE} OWNER TO {OWNER};
        CREATE DATABASE {NEIGHBOR} OWNER {OWNER};
        REVOKE CONNECT, TEMPORARY ON DATABASE {DATABASE}, {NEIGHBOR}, postgres, template1 FROM PUBLIC;
        GRANT CONNECT ON DATABASE {DATABASE} TO {PROVISIONER}, {INITIALIZER};
        """, bootstrap_password), "Disposable database ownership could not be configured.")
    checked(inside_sql(container, DATABASE, f"""
        REVOKE CREATE ON SCHEMA public FROM PUBLIC;
        GRANT USAGE ON SCHEMA public TO {PROVISIONER}, {INITIALIZER};
        GRANT EXECUTE ON FUNCTION pg_catalog.pg_control_system() TO {OWNER}, {PROVISIONER}, {INITIALIZER};
        ALTER ROLE {BOOTSTRAP} NOLOGIN PASSWORD NULL;
        """, bootstrap_password), "The metadata grant or bootstrap lockdown failed.")

    passfile = root / "pgpass"
    logins = {OWNER: owner_password, **restricted_passwords}
    passfile.write_text("".join(f"{HOST}:{port}:{DATABASE}:{login}:{secret}\n"
                               for login, secret in logins.items()), encoding="utf-8")
    wrong_passfile = root / "pgpass-negative"
    wrong_passfile.write_text(f"{HOST}:{port}:{DATABASE}:{OWNER}:{secrets.token_hex(32)}\n", encoding="utf-8")
    # Confirm the mapped endpoint from the runner host using the unprivileged owner.
    observed = checked(host_sql(port, f"""
        SELECT s.system_identifier, d.oid
        FROM pg_catalog.pg_control_system() s CROSS JOIN pg_catalog.pg_database d
        JOIN pg_catalog.pg_roles r ON r.oid = d.datdba
        JOIN pg_catalog.pg_roles b ON b.rolname = '{BOOTSTRAP}'
        WHERE d.datname = current_database() AND d.datname = '{DATABASE}'
          AND r.rolname = session_user AND r.rolname = current_user AND r.rolname = '{OWNER}'
          AND r.rolcanlogin AND NOT (r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
          AND NOT b.rolcanlogin AND NOT pg_catalog.pg_has_role(r.oid, b.oid, 'MEMBER')
          AND pg_catalog.has_schema_privilege(r.oid, 'public', 'USAGE')
          AND pg_catalog.has_schema_privilege(r.oid, 'public', 'CREATE')
          AND current_setting('server_version_num')::int / 10000 = 18 AND NOT pg_is_in_recovery();
        """, passfile), "The runner could not authenticate as the disposable database owner.")
    require(observed == identity, "The published endpoint did not match the verified database owner, OID and system identifier.")
    require(host_sql(port, "SELECT 1;", wrong_passfile).returncode != 0
            and inside_sql(container, DATABASE, "SELECT 1;", bootstrap_password).returncode != 0,
            "A negative authentication check accepted a disallowed login.")
    neighbor_oid = checked(host_sql(port, f"""
        SELECT oid FROM pg_catalog.pg_database
        WHERE datname = '{NEIGHBOR}' AND datallowconn
          AND datdba = (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = current_user);
        """, passfile), "The runner could not verify the disposable neighboring database.")
    require(re.fullmatch(r"[1-9][0-9]*", neighbor_oid) and neighbor_oid != identity.split("|")[1],
            "The disposable neighboring database identity was not verified.")

    system_id, database_oid = map(int, identity.split("|"))
    proof = root / "proof.json"
    proof.write_text(json.dumps(dict(Host=HOST, Port=port, Database=DATABASE, Owner=OWNER,
                                     SystemIdentifier=system_id, DatabaseOid=database_oid)), encoding="utf-8")
    for path in (proof, passfile):
        metadata = path.stat()
        require(metadata.st_uid == os.geteuid() and metadata.st_mode & 0o777 == 0o600,
                "A temporary PostgreSQL ownership or credential file was not private.")
    return {
        "BUILDPRO_DISPOSABLE_POSTGRES_PROOF": str(proof),
        "BUILDPRO_PROVISIONING_TEST_NEIGHBOR_OID": neighbor_oid,
        "BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING":
            f"Host={HOST};Port={port};Database={DATABASE};Username={OWNER};Passfile={passfile};SSL Mode=Disable",
    }


def inspect_trx(source, destination, report, private_values):
    tree = ET.parse(source)
    root = tree.getroot()
    ns = {"trx": TRX_NS}
    definitions = root.findall("trx:TestDefinitions/trx:UnitTest", ns)
    results = root.findall("trx:Results/trx:UnitTestResult", ns)
    counters = root.find("trx:ResultSummary/trx:Counters", ns)
    require(counters is not None, "TRX counters were missing.")
    actual = {key: int(counters.attrib[key]) for key in EXPECTED}
    report("TRX results " + ", ".join(f"{key}={value}" for key, value in actual.items()))

    # Retain structured TRX evidence while dropping all free-form runner and test output.
    root.set("name", "BuildPro account provisioning PostgreSQL")
    for element in root.iter():
        for child in list(element):
            if child.tag.rsplit("}", 1)[-1] in {"Output", "RunInfos", "CollectorDataEntries", "ResultFiles", "TestSettings"}:
                element.remove(child)
        for attribute in ("computerName", "relativeResultsDirectory"):
            element.attrib.pop(attribute, None)
        for attribute in ("storage", "codeBase"):
            if attribute in element.attrib:
                element.set(attribute, "BuildPro.AccountProvisioning.Tests.dll")
    ET.register_namespace("", TRX_NS)
    sanitized = ET.tostring(root, encoding="utf-8", xml_declaration=True)
    require(not any(value.encode("utf-8") in sanitized for value in private_values),
            "TRX evidence could not be published safely.")
    destination.write_bytes(sanitized)

    verified_ids = set()
    for definition in definitions:
        method = definition.find("trx:TestMethod", ns)
        if method is not None and method.get("className") == TEST_CLASS:
            verified_ids.add(definition.get("id"))

    for result in results:
        name = result.get("testName", "").removeprefix(f"{TEST_CLASS}.")
        if (result.get("testId") in verified_ids and result.get("outcome") != "Passed"
                and re.fullmatch(r"[A-Za-z0-9_]+", name)):
            report(f"Non-passing test {name}.")

    require(actual == EXPECTED and len(definitions) == len(verified_ids) == len(results) == TEST_COUNT
            and {result.get("testId") for result in results} == verified_ids
            and all(result.get("outcome") == "Passed" for result in results),
            f"The integration gate requires the {TEST_COUNT} provisioning cases, all passed, with zero failures or skips.")


def verify(root, evidence, report):
    bootstrap_file = root / "bootstrap"
    container_id = root / "container-id"
    bootstrap_password = secrets.token_hex(32)
    owner_password = secrets.token_hex(32)
    restricted_passwords = {login: secrets.token_hex(32) for login in (PROVISIONER, INITIALIZER)}
    bootstrap_file.write_text(bootstrap_password + "\n", encoding="utf-8")

    try:
        checked(run(*DOCKER, "pull", IMAGE, timeout=180), "The PostgreSQL 18 image could not be pulled.")
        container = checked(run(
            *DOCKER, "run", "--detach", "--rm", "--pull=never", "--cidfile", str(container_id),
            "--publish", f"{HOST}::5432",
            "--env", f"POSTGRES_DB={DATABASE}", "--env", f"POSTGRES_USER={BOOTSTRAP}",
            "--env", "POSTGRES_PASSWORD_FILE=/run/buildpro-bootstrap",
            "--env", "POSTGRES_HOST_AUTH_METHOD=scram-sha-256",
            "--env", "POSTGRES_INITDB_ARGS=--auth-local=scram-sha-256 --auth-host=scram-sha-256",
            "--mount", f"type=bind,src={bootstrap_file},dst=/run/buildpro-bootstrap,readonly",
            IMAGE,
        ), "Disposable PostgreSQL container could not start.")
        require(re.fullmatch(r"[a-f0-9]{64}", container) and container_id.read_text().strip() == container,
                "Docker did not return the expected disposable container ID.")
        port = published_port(container, bootstrap_file)
        target_env = provision(container, port, root, bootstrap_password, owner_password, restricted_passwords)
        report("Verified PostgreSQL 18 on a private volume and loopback, with matching ownership proof and disabled bootstrap login.")
        bootstrap_file.unlink()

        environment = {key: value for key, value in os.environ.items()
                       if not key.startswith(("PG", "NPGSQL", "BUILDPRO_"))}
        temp = root / "test-temp"
        temp.mkdir()
        environment.update(target_env, TMPDIR=str(temp), TMP=str(temp), TEMP=str(temp))
        test_run = run(
            "dotnet", "test", PROJECT, "--configuration", "Release", "--no-build", "--no-restore",
            "--filter", f"FullyQualifiedName~{TEST_CLASS}.", "--results-directory", str(root),
            "--logger", "trx;LogFileName=raw.trx", env=environment, timeout=420,
        )
        report(f"dotnet test exit code {test_run.returncode}.")
        trx = root / "raw.trx"
        require(trx.is_file(), "The test runner did not produce TRX evidence.")
        inspect_trx(trx, evidence / "provisioning.trx", report,
                    (bootstrap_password, owner_password, *restricted_passwords.values(),
                     target_env["BUILDPRO_PROVISIONING_TEST_CONNECTION_STRING"]))
        require(test_run.returncode == 0, "The .NET test command failed.")
    finally:
        if container_id.exists():
            owned_container = container_id.read_text().strip()
            require(re.fullmatch(r"[a-f0-9]{64}", owned_container), "The disposable cleanup identifier was invalid.")
            checked(run(*DOCKER, "rm", "-fv", owned_container), "Disposable PostgreSQL container or volume cleanup failed.")
            report("Removed the disposable PostgreSQL container and its anonymous data volume.")


def main():
    require(sys.platform == "linux" and os.environ.get("GITHUB_ACTIONS") == "true"
            and os.environ.get("RUNNER_ENVIRONMENT") == "github-hosted" and os.geteuid() != 0,
            "This verification must run on an unprivileged GitHub-hosted Linux runner.")
    os.umask(0o077)
    runner_temp = Path(os.environ["RUNNER_TEMP"]).resolve(strict=True)
    evidence = runner_temp / "buildpro-provisioning-evidence"
    evidence.mkdir()

    def report(message):
        print(message, flush=True)
        with (evidence / "diagnostics.log").open("a", encoding="utf-8") as log:
            log.write(message + "\n")

    try:
        report("Starting the hosted provisioning PostgreSQL verification.")
        with tempfile.TemporaryDirectory(prefix="buildpro-provisioning-pg-", dir=runner_temp) as directory:
            verify(Path(directory), evidence, report)
    except VerificationError as error:
        report(f"Verification failed. {error}")
        return 1
    except Exception:
        # Docker, subprocess and parser exceptions can contain unsanitized data.
        report("Verification failed while running a command or reading evidence. Raw output was withheld.")
        return 1
    report(f"Accepted {TEST_COUNT} provisioning PostgreSQL tests, with zero failures and zero skips.")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except KeyboardInterrupt:
        sys.exit("Hosted verification cancelled.")
    except Exception:
        sys.exit("Hosted verification preflight failed.")
