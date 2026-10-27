# BuildPro Domain Layer

The domain layer is free of persistence and transport dependencies. `Identity/` implements the approved Organization, User, Role and UserRole slice with controlled construction, role assignment and password-hash values. `Materials/` implements controlled UUIDv7 creation and approved field validation for MaterialCategory and Material; persistence and update/reference behavior remain deferred. The other 24 logical entities remain deferred to their feature slices.

Do not add `RFQMaterialRequest` or any other persisted entity without an approved design change.
