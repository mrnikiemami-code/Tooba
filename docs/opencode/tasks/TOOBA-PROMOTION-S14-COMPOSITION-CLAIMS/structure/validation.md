# Structure validation

Observed:
- Remote Git tree contains every expected new path exactly once.
- Path-derived namespaces were read from the candidate source.
- Existing `Tooba.slnx` project entries and Order manifest/root allowlists were inspected.
- Existing Order architecture guards were extended to include the new Application port, Infrastructure store, DI registration, Contracts-only project references, migrations and snapshot.

Not run:
- Focused .NET architecture guard tests.
- Order test project build/test.
- Physical local filesystem / Visual Studio process execution (local access is explicitly prohibited by the owner).

**Structure-State = BLOCKED** (not READY_FOR_CERTIFY) because the focused structure guards have not executed. Other observed states: Folder-Granularity `PROFESSIONAL_SHALLOW`; Solution-Explorer `CANONICAL`; Path-Namespace `EXACT` by source inspection; Physical-Copy `CLEAN`; Root-Allowlist `ENFORCED`.
