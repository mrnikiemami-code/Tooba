## ADDED Requirements
### Requirement: Positive Cart history survives retention
Cart SHALL durably record observed offer references in the same transaction as line writes and SHALL preserve them when cart lines or carts are deleted. Absence SHALL NOT be classified as proof of no historic use.
#### Scenario: Removed line
- **WHEN** a recorded cart line is removed
- **THEN** its positive offer usage evidence remains queryable
#### Scenario: Failed line transaction
- **WHEN** a new line transaction rolls back
- **THEN** its newly inserted usage fact rolls back with it
### Requirement: Guarded physical Offer deletion
Offer SHALL authorize and revision-check each item, reject unknown or referenced offers, coordinate against concurrent reference creation, preserve history and emit durable operation results. Single and bulk SHALL use the same command; Archive SHALL NOT substitute for physical delete.
#### Scenario: Dependency or uncertain history
- **WHEN** an offer has a reference or lacks proof of historical absence
- **THEN** deletion is denied without modifying commercial data
#### Scenario: Provably unused offer
- **WHEN** authorized deletion has a matching revision and all owning-domain and concurrency checks prove safe disposal
- **THEN** the offer is physically removed and a durable receipt remains
