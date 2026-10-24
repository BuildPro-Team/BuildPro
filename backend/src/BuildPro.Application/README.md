# BuildPro Application Layer

This layer will coordinate BuildPro use cases, DTOs, authorization policies, validation, and transactional application services. The module catalog records the ten logical backend boundaries approved in the architecture documentation.

`Authentication` implements approved ADR-007 login orchestration, bounded shared login quotas, session policy/credential rules and interfaces for the PostgreSQL store/clock. HTTP/CSRF remains in API and transactional persistence remains in Infrastructure.

No procurement commands or state machines are implemented yet; exact transitions and dependent resource authorization policies retain their existing approval status. Authentication is not a grant of tenant/Project access. See the [session contract](../../../docs/architecture/AUTHENTICATION_SESSION_CONTRACT.md).
