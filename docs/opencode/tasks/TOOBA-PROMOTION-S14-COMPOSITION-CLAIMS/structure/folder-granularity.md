# Folder granularity

State: `PROFESSIONAL_SHALLOW` by source-tree review.

- Domain aggregate is under the existing `Checkout/` capability.
- Application port is under existing `Checkout/Process/`; this is a multi-file process capability, not a new one-file request/use-case leaf.
- Infrastructure store is under existing `Checkout/Persistence/`; migrations remain under `Persistence/Migrations/`.
- Tests are under existing `Checkout/` and `Architecture/` test capabilities.
- No empty folders, technical-axis-first tree, new root dump, or one-folder-per-command/query was added.
