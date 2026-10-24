---
name: test-and-verification
description: "Execute and assess the existing BuildPro checks relevant to a change, recording actual results, skips, environment blockers and acceptance evidence."
---

# Test And Verification

## Trigger and preconditions

Changed files/acceptance criteria, inspected CI/commands and available runtimes. Verify database variable safety without displaying values before any backend test. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Commands and safety](../../../docs/ai/ENGINEERING_STANDARDS.md)
- [Existing aggregate workflow](../../../scripts/verify.ps1)
- [Backend/Web/Mobile CI](../../../.github/workflows/ci.yml)
- [Isolated PostgreSQL CI](../../../.github/workflows/identity-persistence.yml)
- [DB test behavior](../../../backend/tests/BuildPro.IntegrationTests/Identity/PostgresFixture.cs)

## Workflow

1. Select the smallest meaningful checks for changed behavior; add relevant regression, integration, permission/isolation and client contract checks. Configuration-only checks do not need PostgreSQL.
2. Check actual tool versions/pins and safe test configuration. Run backend restore/build/unit/API tests, real PostgreSQL checks, Web lint/tests/build and Flutter analyze/tests only where applicable and safe.
3. Record command/directory/revision/exit, test counts/skips and environment. Missing connection variables skip persistence tests; unknown/disallowed variables must not be used.
4. Map acceptance criteria to evidence, review failures and rerun affected checks after fixes. Do not broaden/repeat checks without a changed concern.

## Verification

Compare expected versus actual test discovery and CI; distinguish failed tests, blocked commands, skipped suites and manual/device gaps.

## Deliverables

Evidence-based test report and readiness gaps with sanitized output and exact command context.

## Safety boundaries

No fabricated passes, secret printing, dependency/global tooling churn or data mutation outside explicitly verified disposable test targets.
