# Step 2.3 temporary integration verification

Explicit requester scope authorizes a temporary integration branch/Draft PR and CI execution only. Never merge, change the original PRs/branches/states, close Issues, publish images or modify shared databases.

Exact sources: main `ffe7b0b09e02ae7852cc63ee9c17a2717273b213`; Project `dd7711b1a4cfbe4a0ed6977d4b7ea4f88096cd24`; Catalog `17f00273067866a409f918e6ff18eb20f345f2b5`; Docker `84af0ac6f9af428a9359436685c8a1456573a5ec`.

1. Preserve seven checkout fingerprints and every existing worktree. Fresh isolated integration branch based on verified main; apply exact feature deltas, resolving shared files semantically. Preserve auth generation, Project path/history, Catalog capabilities, both live scripts, three native suites and existing supervision.
2. Keep production schema/auth/API/network policy unchanged. Add test-only Docker fixture seeding under the existing guarded operator boundary; retain nested Catalog fields and actual Project envelope helper. Prove Docker volume/container/database identity, PostgreSQL 18 owner/data directory, migrations/model parity and restricted runtime role before mutation. Backend tests use a separate fresh owned database in this exact Docker cluster; never truncate the runtime fixture.
3. Add test-only native fixture adapter accepting only explicitly proved Docker identity/HTTPS endpoint and private 0600 defines. Retain legacy fixture guards, all native assertions/deadlines, TLS/opaque Bearer/OS storage. No speculative DDS change.
4. Reuse Docker Compose/images, trusted browser NSS setup and runtime security/restart smoke. Run five Catalog live scenarios and all Project live operations against Docker. React creates a unique shared Project; native reads/renames it; React refreshes after safe service restarts and verifies the same ID/organization/revision in the same Docker database.
5. Run local safe static/unit/build checks, review source/diff/secret boundaries, publish only temporary integration branch/Draft PR with exact source provenance. A scoped CI job runs combined Docker/native/cross-client checks; suppress duplicate heavy standalone fixture/emulator jobs for this temporary branch only. Preserve ordinary feature CI behavior.
6. One deliberate native sequence per harness revision, no retry-until-pass. Capture fixed sanitized phase/results and safe JSON artifact only; no private configs/certs/raw logs/payloads. Failure keeps gates failed/unexecuted. Always ownership-check cleanup of exactly this job's resources.
7. Final A–O evidence report, current-head CI, prioritized findings, human review and merge-order handoff. Keep temporary PR Draft; retain branch/commit/evidence for review rather than deleting the only reproducible source. Cleanup concerns runtime resources, never other branches/worktrees.

Rollback: normal task-only follow-up commits on this temporary branch or human retirement of the Draft PR; no history rewrite, schema rollback or shared-data deletion.

## First execution and focused harness correction

Temporary Draft PR #28 published snapshot `a689b15`. Its combined run `41206439696` built images, passed Flutter analysis/108 tests and all safety tests, then failed backend/parity with exit 129 before API/Web/native execution. Exact owned-volume cleanup passed. Raw backend output was deliberately not uploaded. A new owned native PG18 reproduction passed all 147+182 backend tests, reproduced exit 129 with `dotnet ef ... -c Release` (default Debug artifact absent), and passed parity with `--configuration Release`; both owned local clusters were stopped. Correct only the test-image command.

The Web job `124552348413` passed 78/79 mocked browser tests; a generic status locator matched two simultaneous valid loading regions. Two held mock responses now reproduce that ambiguity deterministically; the scoped material-loading assertion passes while retaining loading, unavailable, retry and empty-state assertions. PR #25's branch remains unchanged.

Add only allowlisted backend failure counts/method names/categories and safe runtime image/resource identity to the JSON evidence, with a credential-suppression regression. These are test infrastructure corrections, not DDS/SDK/authentication changes. Native execution has not yet been attempted on this combined harness. The next exact-head run remains required.
