# BuildPro Domain Layer

The domain layer is intentionally free of persistence and transport dependencies. The approved logical model contains 30 entities, but entity classes are deferred until the ERD, data dictionary, exact state vocabularies, money precision, and concurrency rules receive implementation-level review.

Do not add `RFQMaterialRequest` or any other persisted entity without an approved design change.
