# 05 — Domain model and PostgreSQL schema (Promotion engine)

Status: `DESIGN_ONLY` — nothing in this document has been applied. No connection was opened, no
migration was generated, no `DbContext` or C# file was created.

Companion: [`05A-schema-reference.sql`](05A-schema-reference.sql) — reference DDL only, headed
**NOT APPLIED / NOT A MIGRATION**. Where this document and that file disagree, this document wins and
the SQL file is the bug.

Binding inputs, in the order they were read:

| # | Source | What it binds here |
| --- | --- | --- |
| 1 | `02B-DESIGN-KERNEL.md` | aggregate names and roots, condition-tree shape and bounds, reward variants, money law, limits table, claim protocol, idempotency key |
| 2 | `02-PATTERN-CATALOG.md` | the 35 configurations the schema has to express without a new code path |
| 3 | `docs/architecture/22-promotion-discount.md` §C, D, J, K, N, O, P, Q, R, AC, AD, AT, AU, AV, BC, BD | benefit/eligibility vocabulary, coupon model, limits, reservation, currency and rounding law, failure matrix, ownership matrix |
| 4 | `docs/architecture/31-postgresql-persistence-foundation.md`, `docs/architecture/30-tenant-edition-database-foundation.md` | schema-per-module, per-module migration history, no cross-schema FK, tenant/edition resolution |
| 5 | `src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure/Persistence/PromotionDbContext.cs`, `Migrations/20260823210000_InitialPromotion.cs`, `Migrations/20260919134400_MerchandisingCampaignFoundation.cs` | the real `promotion` schema as it stands today |
| 6 | `src/backend/Modules/Settlement/Tooba.Settlement.Infrastructure/Persistence/Migrations/20261016140000_AddSettlementShippingGroupFees.cs`, `src/backend/Modules/Wallet/.../20260827180000_InitialWallet.cs`, `src/backend/Modules/Order/.../20261115120000_AddShipmentDispatchPlans.cs` | house migration style (`IF NOT EXISTS` raw SQL, `pk_`/`fk_`/`ck_`/`ix_` names, `numeric(19,4)`, idempotency-key unique index, `IsConcurrencyToken`) |
| 7 | `06-CONTRACTS.md` | `ClaimState` wording (`Reserved/Committed/Released/Expired`), money scale table, `PromotionClaimRequest.IdempotencyKey`, `BeneficiaryAllocation` |

Out of scope, deliberately: no EF Core mapping, no migration class, no `PromotionDbContext` edit. This
document states what the mapping *must* produce.

---

## 1. Conventions this schema inherits (not invented)

| Convention | Value | Evidence |
| --- | --- | --- |
| Schema | one schema per module: `promotion` | `PromotionDbContext.Schema = "promotion"` |
| Physical names | snake_case, produced by `EFCore.NamingConventions` | `ToobaNpgsql.ConfigureModuleContext` calls `UseSnakeCaseNamingConvention()` |
| Migration history | `promotion.__ef_migrations_history` | `ToobaNpgsql.ConfigureModuleContext`: `MigrationsHistoryTable("__ef_migrations_history", schema)` |
| Keys | `uuid`, generated in the application by UUIDv7 (`IIds.NewId()`), never by the database | `Tooba.BuildingBlocks/TmarFoundation.cs:46` |
| Timestamps | `timestamp with time zone` | every existing column; `DateTimeOffset` in the domain |
| Money | `numeric(19,4)` | `promotions.fixed_amount`, `settlement.shipping_group_fees.customer_charge_amount` |
| Rates | `numeric(19,8)` | `promotions.percentage_rate` |
| Enums | stored as `character varying(n)` strings, not integers | `HasConversion<string>()` on `Status`, `StackingPolicy`, `DiscountKind` |
| Optimistic concurrency | integer column + `IsConcurrencyToken()`, not `xmin` | `CartDbContext.cs:58`, `StoryDbContext.cs:53` |
| Cross-module FK | forbidden; every FK in this design is `promotion.* → promotion.*` | `31-postgresql-persistence-foundation.md` §Cross-module guards |
| Long-running DDL | `CREATE ... IF NOT EXISTS`, `ADD CONSTRAINT ... NOT VALID` then `VALIDATE`, `SET LOCAL lock_timeout` | `20261016140000_AddSettlementShippingGroupFees.cs`; `lock_timeout` already used in tests |
| Business logic in the database | none. No trigger, no function, no rule, no RLS policy, no generated column that computes money | §BF.15 / §AX "no arbitrary executable code from Admin/DB" |

Two naming decisions worth stating because they look inconsistent until explained:

- New tables are **not** prefixed `promotion_` (`coupons`, `campaign_budgets`), matching the existing
  `promotions` / `merchandising_campaigns`. Child tables that would be ambiguous on their own carry the
  prefix (`promotion_versions`, `promotion_condition_nodes`, `promotion_rewards`).
- Index names use the `ix_` prefix even when the index is unique, because that is what EF Core emits for
  this module today (`ix_merchandising_promotion_types_code` is unique). Uniqueness is stated in a SQL
  comment, not encoded in the name.
- **Casing is not uniform, on purpose.** `promotions.status` stores the PascalCase values produced by
  `HasConversion<string>()` (`Draft`, `Active`, `Expired`, plus the appended `Scheduled`, `Paused`,
  `Archived`), and its persisted values are permanent. Every state column *introduced* here
  (`promotion_versions.state`, `coupons.state`, `promotion_redemptions.state`,
  `campaign_budgets.state`) is lower_snake, because it has no pre-existing values to preserve. A
  migration that "normalises" the legacy column would rewrite live data and break the enum contract in
  `06-CONTRACTS.md`; that is why it is not in this design.

---

## 2. Tenant and edition isolation — the mechanism that actually exists

**Mechanism found: isolation by database selection, not by a tenant column.** The request-scoped
`CommerceContext` carries a `DatabaseConnectionReference`; `IDatabaseConnectionResolver` maps it to a
connection string; the module `DbContext` is built on that string and owns only its schema.

- `src/backend/BuildingBlocks/Tooba.Persistence/ToobaNpgsql.cs` — `ResolveForContext(ICurrentCommerceContext, IDatabaseConnectionResolver)`; a missing context throws `platform.edition.unconfigured`. This is the single place a module is allowed to obtain a connection string.
- `docs/architecture/30-tenant-edition-database-foundation.md` §"Connection-reference resolution": *"`IDatabaseConnectionResolver` maps `ConnectionReference` (e.g. `tenant-alpha`) to `Tooba:PostgreSQL:ConnectionReferences` … Business modules must not parse Host or pick strings."* §"Marketplace vs Single-Store": *"Marketplace requests never resolve a store from Host and never open another store's database. `Tenant` on `CommerceContext` is null."*
- `docs/architecture/31-postgresql-persistence-foundation.md` §"Tenant-aware connection flow" repeats the same chain.

Consequences the schema must comply with, and does:

1. **No `tenant_id` column is added to any business table.** The existing `promotion.promotions`,
   `merchandising_campaigns` and their children have none; only `promotion.outbox_messages` carries
   `tenant_id`, as event metadata (required because an event is published outside the request that
   produced it). Adding a tenant column to the new tables would create a second, competing isolation
   mechanism that nothing enforces, which is exactly what this task forbids.
2. **Every unique constraint is database-local, and that is correct.** `coupons.code` is unique per
   database; in `SingleStore` one database is one tenant, so "code 20OFF exists" in tenant A cannot
   collide with tenant B. In `Marketplace` one deployment database serves the marketplace, and
   `Tenant` is null, so a tenant dimension would have nothing to hold.
3. **`Tenant` still appears as a *fact*, not as a column.** Condition family `context` has fact
   `tenant`, whose value is stored in `promotion_condition_nodes.value_text`. That is eligibility
   comparison against `CommerceContext`, not row-level isolation. A row with a tenant predicate that
   does not match resolves to "not eligible" and fails closed (§BC "Cross-tenant promotion leak —
   Yes, deny").
4. **A secondary in-database mechanism exists elsewhere and is not adopted here.** `Story` and
   `Reviews` carry a `tenant_id` column and filter in queries (`StoryDbContext.cs:42`,
   `AdminStoryGridQueryEngine.cs:35`). Those modules support many tenants in one database; Promotion
   runs on the same per-deployment database resolution as Order/Settlement/Wallet, so importing their
   pattern would be a second mechanism. If a future deployment needs many tenants inside one
   promotion database, that is an architect decision with an isolation test, not a silent column.
5. **Edition does not change DDL.** `Marketplace` and `SingleStore` run the identical schema; they
   differ only in how many databases the migration is applied to (§11).

---

## 3. Aggregate map

```text
Promotion (existing root: PromotionDefinition -> promotion.promotions)
  └── owns PromotionVersion (promotion.promotion_versions)          [drives rule_schema_version]
        ├── owns ConditionNode  (promotion.promotion_condition_nodes)
        ├── owns Reward         (promotion.promotion_rewards)
        │     ├── owns RewardTarget  (promotion.promotion_reward_targets)
        │     └── owns RewardTier    (promotion.promotion_reward_tiers)
        └── references CampaignBudget (promotion.campaign_budgets, nullable)

Coupon            (promotion.coupons)            -> one promotion, optional pinned version
Redemption        (promotion.promotion_redemptions)  [claim / usage authority]
  └── owns RedemptionReward (promotion.promotion_redemption_rewards)
UsageCounter      (promotion.promotion_usage_counters)  [derived, bounded, lockable]
CampaignBudget    (promotion.campaign_budgets)         [budget + quota pool]
```

`promotion_usage_counters` is not a sixth aggregate root: it is a concurrency-safe projection of
`promotion_redemptions`, and it can always be rebuilt from that table (`§10.6`).

Merchandising (`merchandising_campaigns`, `merchandising_promotion_types`, …) is untouched. A
merchandising campaign that needs a price effect references a `PromotionId`; the schema gives it no
discount column of its own.

---

## 4. Money columns

### 4.1 Precision decision

Every money amount is `numeric(19,4)`. Every rate is `numeric(19,8)`. Every funding share is
`numeric(9,8)`. There is no other monetary type in the schema.

Why `numeric(19,4)` and not `numeric(19,2)`, minor-unit integers, or `numeric(18,0)`:

| Argument | Reasoning |
| --- | --- |
| **Storage scale ≥ display scale, for every currency we will ever onboard.** | The rounding law in `PromotionRounding.cs:15-19` and `AuthoredCurrency.cs:39` is: `IRR`, `JPY`, `KRW` → scale 0, everything else → scale 2, midpoint away from zero. That is *today's* table. Scale 4 is the smallest scale that also holds the ISO 4217 currencies with 3 minor digits (`KWD`, `BHD`, `JOD`, `OMR`, `TND`, `LYD`) and the two with 4 (`CLF`, `UYW`). Onboarding a Gulf or Gulf-adjacent market is therefore a currency-table change, not a `ALTER COLUMN TYPE` on a financial table. |
| **IRR/IRT need integer headroom, not fractions.** | `numeric(19,4)` holds 15 integer digits — `999,999,999,999,999.9999`. A single IRR order is `10^6…10^9`; a lifetime campaign budget is `10^11…10^12`. That is three to four orders of magnitude of headroom, and the fractional part costs 4 bytes of a 9-byte value, not a separate column. |
| **`IRT`/`TMN`/`TOMAN` are *not* currencies.** | `AuthoredCurrency.Parse` rejects them (`AuthoredCurrency.cs:25-28`). There is no toman column, no toman scale, and no thousand-rial display unit stored anywhere. The rial is stored as `IRR` with scale 0 at rounding time; the database keeps scale 4 so it can also store a 2-decimal currency without a second table. |
| **Consistency at the composition boundary.** | `promotions.fixed_amount` is already `numeric(19,4)`; `settlement.shipping_group_fees.customer_charge_amount` is `numeric(19,4)`. A promotion benefit and the settlement row that funds it must have identical storage precision, otherwise a `numeric(19,2)` discount composed against a `numeric(19,4)` charge silently rounds twice — once in the discount, once in the settlement. |
| **Why not minor-unit integers.** | The contracts carry `decimal Amount` in major units (`06-CONTRACTS.md` §C1 `Money`), and Pricing stores major-unit decimals. Converting to minor units would insert a scale conversion inside the money path, which §AV and §BF.15 exist to prevent. Wallet's `numeric(18,0)` is correct *for wallet* because wallet is single-currency IRR by construction; Promotion is currency-agnostic and cannot take that shortcut. |
| **Rate scale 8.** | Matches `promotions.percentage_rate numeric(19,8)`. 8 decimal places represent every published rate exactly (`0.075`, `0.125`, `0.33`), so a stored rate never participates in a binary-float approximation. |
| **Share scale 8 with an exact-sum check.** | `platform + seller + partner = 1` is a `CHECK` (`ck_promotion_versions_funding_shares`, `ck_promotion_rewards_funding_shares`). A 1/3 split is normalised once on write (the residual goes to the platform share) so the stored triple sums to exactly `1.00000000`; the constraint is then a real guard rather than a rounding lottery. |

### 4.2 The no-float invariant

`CHECK` cannot inspect a column's type, so the invariant is enforced three ways:

1. It is stated once, here, and in `05A-schema-reference.sql` §"Verification queries".
2. A read-only CI query fails the build if any column in `promotion` is floating point:

   ```sql
   SELECT table_name, column_name, data_type
   FROM information_schema.columns
   WHERE table_schema = 'promotion'
     AND data_type IN ('real', 'double precision', 'money')
     AND table_name NOT LIKE '\_\_ef%';
   ```
   (`money` is included because it is float-adjacent and locale-dependent.)
3. Integration tests assert the CLR type of `Money.Amount` is `decimal` — already true
   (`06-CONTRACTS.md` §C1), so the mapping cannot pass a `double` through unnoticed.

### 4.3 Currency adjacency rules

| Rule | Enforcement |
| --- | --- |
| Any row with a money column other than zero also has a currency | `ck_promotion_versions_money_currency` (version caps/floors), `ck_promotion_rewards_kind_shape` (amount-bearing rewards), `promotion_redemptions.currency NOT NULL` |
| Currency is a 3-letter uppercase ASCII code | `CHECK (currency ~ '^[A-Z]{3}$')` on every currency column |
| A benefit never mixes currencies | one `currency` per redemption, one per reward; the version's `guardrail_currency` guards caps and floor; per-reward currency must equal the redemption currency — domain invariant at claim time (a wrong-currency reward is dropped before the redemption row exists, §AU "Currency mismatch → fail that benefit") |
| A budget is single-currency by construction | `campaign_budgets.currency` is part of the natural key; a version referencing a budget of another currency fails closed |

---

## 5. Aggregate 1 — Promotion (extended, existing table)

**Purpose.** Identity, scope, lifecycle and publication state of a promotion. It is the row an admin
lists, the row an order references, and the row whose `rule_schema_version` decides *which evaluator*
reads it.

**Primary key.** `promotions.promotion_id uuid`.

**Natural / unique keys.** None. A name is not unique (two campaigns may both be "Nowruz sale"); the
legacy `coupon_code` is deliberately **not** unique (`ix_promotions_coupon_code` is a plain index), and
this design does not tighten it — coupon identity moves to `promotion.coupons` where it *is* unique.

**State machine.**

| From | To | Trigger | Guard |
| --- | --- | --- | --- |
| `Draft` | `Scheduled` | publish with `effective_from > EffectiveAt` | a `published` version exists |
| `Draft` | `Active` | publish with `effective_from <= EffectiveAt` | a `published` version exists |
| `Scheduled` | `Active` | clock/`EffectiveAt` reaches `effective_from` | — |
| `Scheduled` | `Draft` | retract before start | no redemption rows exist |
| `Active` | `Paused` | admin/policy | — |
| `Paused` | `Active` | admin/policy | window still open |
| `Active`/`Paused` | `Expired` | `EffectiveAt >= effective_to` (job or lazy) | — |
| any non-`Active` | `Archived` | admin | no `reserved` redemption exists |

Forbidden: `Expired → Active` (clone into a new promotion instead: history must not be revived),
`Archived → *`. `Scheduled`, `Paused`, `Archived` are **appended** to `PromotionStatus`
(`Draft=0, Active=1, Expired=2` keep their values, per `06-CONTRACTS.md` "enum members are never
renumbered"). Because the column is a string, appending states needs no DDL.

**Enforced in the database**

| Invariant | Object |
| --- | --- |
| `effective_to` after `effective_from` | `ck_promotions_window` (added, `NOT VALID` → `VALIDATE`; existing rows satisfy it because `PromotionDefinition.Create` already rejects the inverse) |
| `rule_schema_version ∈ {0,1}` | `ck_promotions_rule_schema_version` |
| guardrail money has a currency | `ck_promotions_guardrail_currency` |
| default funding shares are complete and sum to 1 | `ck_promotions_funding_shares` |
| `priority` is never null (deterministic ordering) | `NOT NULL` |
| optimistic concurrency | `row_version integer NOT NULL DEFAULT 0` + `IsConcurrencyToken()` |

**Enforced in the domain (not in the database, and why)**

| Invariant | Why not DB |
| --- | --- |
| allowed state transitions | a transition matrix needs either a trigger (prohibited) or a second `promotion_status_transitions` table with 20 static rows; the state machine is 12 lines of C# and the transition is inside one `SaveChanges` |
| "no discount column may be edited while `Active`" | column-level immutability needs a trigger; today it is `UpdateEditableFields` throwing `DefinitionActiveImmutable` |
| seller-scope cannot reference another seller's offer (§R) | requires Catalog facts; cross-module join forbidden by §31 |
| guardrails (`MinPriceFloor`, `max benefit`) are satisfiable by the reward set | depends on the version's rewards; asserted at publish |

**Columns added by this design.** All are additive; ten are nullable, and `rule_schema_version` /
`row_version` are `NOT NULL DEFAULT 0` (catalog-only on PostgreSQL ≥ 11, so no rewrite and no backfill).

`rule_schema_version smallint NOT NULL DEFAULT 0` · `row_version integer NOT NULL DEFAULT 0` ·
`published_at` · `archived_at` · `stacking_group_code` · `funding_platform_share` ·
`funding_seller_share` · `funding_partner_share` · `min_price_floor_amount` ·
`max_benefit_amount` · `max_order_discount_amount` · `guardrail_currency`.

`rule_schema_version` is the single most important column in the migration: `0` means "legacy flat
columns, legacy evaluator, default open" (§11.3).

---

## 6. Aggregate 2 — PromotionVersion (owned by Promotion)

**Purpose.** The immutable, publishable, hash-identified rule document: condition tree root, reward
set, limits, guardrails, funding default, budget reference. `Order` snapshots
`(PromotionId, PromotionVersionNumber, rewards, funding, evidence)` and never re-reads this row for a
placed order.

**Primary key.** `promotion_version_id uuid`.

**Natural / unique keys.**

| Key | Index | Meaning |
| --- | --- | --- |
| `(promotion_id, version_number)` | `ix_promotion_versions_number` UNIQUE | the number a human reads and an order cites |
| `(promotion_id)` `WHERE state='draft'` | `ix_promotion_versions_single_draft` UNIQUE | exactly one working version per promotion |
| `(promotion_id)` `WHERE is_current` | `ix_promotion_versions_single_current` UNIQUE | exactly one version an evaluator may read |
| `payload_hash` | plain index | publish idempotency / duplicate-publish detection |

**State machine.**

| From | To | Trigger | Guard |
| --- | --- | --- | --- |
| `Draft` | `Published` | publish | validation passed (`node_count`, `max_depth`, share sums, tier monotonicity), hash computed, `published_at` set |
| `Draft` | `Abandoned` | discard working copy | — |
| `Published` | `Retired` | a newer version publishes, or the promotion is archived | `retired_at` set; rows are never deleted |

Forbidden: `Published → Draft` (that would make a cited version editable), `Retired → *`.
`Published` rows are append-only: any economic change is a **new** row.

**Enforced in the database**

| Invariant | Object |
| --- | --- |
| `version_number >= 1` | `ck_promotion_versions_number` |
| `valid_to > valid_from` | `ck_promotion_versions_window` |
| declared node count `1..256` | `ck_promotion_versions_node_count` |
| declared depth `1..8` | `ck_promotion_versions_max_depth` |
| declared reward count `1..32` | `ck_promotion_versions_reward_count` |
| `published ⇒ published_at IS NOT NULL` | `ck_promotion_versions_published_at` |
| `retired ⇒ retired_at IS NOT NULL` | `ck_promotion_versions_retired_at` |
| `is_current ⇒ state='published'` | `ck_promotion_versions_current_published` |
| money cap/floor ⇒ `guardrail_currency` present | `ck_promotion_versions_money_currency` |
| funding shares complete or absent, each `>= 0`, sum `= 1` | `ck_promotion_versions_funding_shares` |
| `max_total_redemptions > 0` when present | `ck_promotion_versions_total_limit` |
| budget reference is not cross-currency | domain (needs the budget row; a `CHECK` cannot read another table) |

**Enforced in the domain**

- `condition_node_count` and `condition_max_depth` are **claims by the publisher**: the publish use
  case counts the tree inside the same transaction and refuses on mismatch (`ConditionTreeTooDeep`,
  `ConditionTreeTooLarge`, `ConditionGroupEmpty`). The database bounds the claim; `§7.4` explains how
  far the structure itself is constrained.
- Economic immutability after publish. The database cannot freeze columns without a trigger, so the
  control is: version rows are INSERT-only except for `state`, `published_at`, `retired_at`,
  `is_current`; `redemptions → versions` is `ON DELETE RESTRICT` so a cited version cannot disappear;
  and `payload_hash` makes a silent edit detectable by a nightly application-side recompute. This
  residual risk is recorded as accepted, not claimed as enforced.

---

## 7. Condition-tree persistence

### 7.1 The three candidate representations

| | (a) Adjacency list + one typed child table per fact family | (b) One node table with a discriminator + typed value columns | (c) `jsonb` document on the version |
| --- | --- | --- | --- |
| Shape | `condition_nodes` (id, parent, kind, sort) + `target_predicates`, `context_predicates`, `party_predicates`, `history_predicates`, `money_predicates`, `logistics_predicates`, `payment_predicates`, `time_predicates`, `trigger_predicates` | `condition_nodes` (id, version, parent, depth, kind, family, fact, operator, typed value columns) | `promotion_versions.condition_tree jsonb` |
| Typed integrity | **Best.** Each family table has exactly its columns, `NOT NULL`, real types (`uuid`, `timestamptz`, `numeric`), no nullable value bag | **Good.** Every value column has a real type; one per-family `CHECK` arm decides which column a leaf may use. Per-*fact* precision (e.g. "`customer_party_id` is a uuid, `customer_segment` is text") is a domain assert | **Worst.** A valid document is whatever the C# validator accepted; the database can only say "json". A typo in a key is a valid row |
| Admin query/filter | One index per family table — but the admin filter has to know which table to hit per dimension, so "category = X **or** brand = Y" becomes a `UNION` over families | One table, one predicate kind per hot dimension, partial indexes: `WHERE predicate_family='target' AND value_uuid=$1`. Composable with any other filter, and one query for the admin grid | `jsonb_path_exists` / GIN. Works, but cannot be combined cheaply with relational filters and cannot be indexed per dimension without `jsonb_ops` pain |
| Versioning / immutability | Rows are immutable once written; FK `RESTRICT` from nodes to version | Same | Bester on paper (one value), but only because integrity moved entirely into the application |
| Migration cost to add a leaf family | New table + new `predicate_kind` arm + 9 FKs to maintain | New family: one `CHECK` arm (`NOT VALID` → `VALIDATE`, no long lock). New fact inside a family: extend one arm | Nothing in the database — which is the problem: the schema silently accepts what the code does not understand |
| Evaluation hot path (tree is loaded whole, then evaluated in memory) | 9 tables → either a 10-way `LEFT JOIN` producing a sparse, wide rowset, or 10 round trips per evaluation | Two statements: one for the version rows, one for all nodes (`WHERE promotion_version_id = ANY($1)`) | One statement, zero assembly |
| Structural bounds (`depth ≤ 8`) | Composable-FK trick possible | Composable-FK trick possible | **Impossible.** Only a stored number and a recursive `CHECK` (not allowed) — or a trigger (prohibited) |
| Cycle prevention | Composable-FK trick | Composable-FK trick | Application only |

### 7.2 Recommendation: **(b) — one node table, closed-set discriminator, typed value columns**

The deciding argument is the one the kernel hands us: **evaluation happens in memory on an already
loaded version**. The tree is at most 256 nodes and is read whole; there is no query that reads a
fragment. Option (a) pays a permanent 9-table fan-out on the hot path — and still needs the
discriminator, because a node row without `predicate_family` cannot know which of the nine child tables
to join. So (a) is (b) *plus* nine tables, nine FKs and nine index sets, minus some nullability. Option
(c) buys a one-statement read at the price of moving every integrity guarantee into C#, and it cannot
express the depth bound structurally at all.

What (b) costs, stated plainly: it is a **nullable value bag**. A leaf row has up to nine value columns,
of which one or two are meaningful. That is the price, and it is paid down by three mechanisms:

1. `node_kind` / `group_operator` / `predicate_family` / `predicate_fact` / `comparison_operator` are
   each constrained to a closed set, and `predicate_fact` must belong to its `predicate_family`
   (`ck_promotion_condition_nodes_family_fact`, nine arms). A leaf whose family has no fact is
   impossible.
2. A per-family value `CHECK` (`ck_promotion_condition_nodes_family_value`, nine arms) requires the
   correct value column to be present: `target` needs `value_uuid`; `context` needs `value_text`;
   `party` needs `value_uuid` or `value_text`; `history` needs a comparison and an operand; `money`
   needs a range operator and, per fact, either `value_amount` + `value_currency` (subtotals) or
   `value_int` (item count, quantity); `logistics`/`payment` need `value_text`; `time`
   needs a timestamp or a bounded integer; `trigger` needs a boolean-shaped `value_int ∈ {0,1}`.
3. Per-fact type precision stays a domain assert, and that is acceptable *because* evaluation is
   typed: a leaf is materialised into a closed-set C# `Predicate` before any fact comparison, and an
   unmappable row is rejected at load with `PredicateUnknown` — the same code publish validation
   raises, so a bad row cannot be created through the API in the first place.

Anything genuinely per-fact (e.g. "`prior_uses` requires both `value_uuid` (promotion) and
`value_window_days`") is still expressed as a sub-arm of the family value check, because those are the
two facts where a missing operand changes the *meaning*, not just the value.

### 7.3 Table shape

```text
promotion.promotion_condition_nodes
  node_id              uuid      PK
  promotion_version_id uuid      FK -> promotion_versions (RESTRICT)
  parent_node_id       uuid      NULL  ─┐ composite FK
  parent_depth         smallint  NULL  ─┘ (parent_node_id, parent_depth) -> (node_id, depth)
  depth                smallint  NOT NULL CHECK 1..8
  sort_order           integer   NOT NULL CHECK >= 0
  node_kind            varchar(16)  'group' | 'predicate'
  group_operator       varchar(8)   NULL  'all' | 'any' | 'not'
  predicate_family     varchar(16)  NULL  target|context|party|history|money|logistics|payment|time|trigger
  predicate_fact       varchar(32)  NULL  (closed per family)
  comparison_operator  varchar(8)   NULL  eq|neq|lt|lte|gt|gte|in|not_in|between|exists
  value_uuid           uuid         NULL
  value_text           varchar(128) NULL
  value_int            integer      NULL
  value_int_secondary  integer      NULL
  value_amount         numeric(19,4) NULL
  value_currency       varchar(3)   NULL
  value_rate           numeric(19,8) NULL
  value_timestamp      timestamptz  NULL
  value_window_days    integer      NULL
  created_at           timestamptz  NOT NULL
```

Fact-name note: facts are stored lower_snake (`customer_segment`, `prior_uses`, `cart_subtotal`,
`time_of_day_window`). The kernel's PascalCase names (`PriorUses(promotionId, window)`) map 1:1 and the
mapping is asserted by a unit test over the closed set, so a rename cannot silently orphan rows.

### 7.4 How `depth ≤ 8` and `node_count ≤ 256` are enforced

**Depth is a structural invariant, not a validation.**

1. `depth smallint NOT NULL CHECK (depth BETWEEN 1 AND 8)`.
2. `UNIQUE (node_id, depth)` — `ix_promotion_condition_nodes_node_depth` — gives the composite FK a
   target.
3. `FOREIGN KEY (parent_node_id, parent_depth) REFERENCES promotion_condition_nodes (node_id, depth)`
   — a child can only point at a real parent *at the depth the child scored for it*.
4. `CHECK (parent_node_id IS NULL OR parent_depth = depth - 1)` — the child's claim about its parent's
   depth must be exactly one less.
5. `CHECK ((parent_node_id IS NULL AND depth = 1) OR (parent_node_id IS NOT NULL AND depth > 1))` and
   `UNIQUE (promotion_version_id) WHERE parent_node_id IS NULL` — exactly one root, at depth 1.

Together: every edge increases depth by exactly 1, so a chain cannot exceed 8 without violating (1);
a cycle is impossible because a cycle would require a depth to be greater than itself; and a subtree
cannot be reparented into a deeper position without rewriting its depths. This is the reason a `jsonb`
document cannot compete on this criterion.

**Node count is bounded by the declared column plus a publish-time count.**

`promotion_versions.condition_node_count` carries `CHECK BETWEEN 1 AND 256`, and the publish use case
counts the tree in the same transaction:
`SELECT count(*) FROM promotion.promotion_condition_nodes WHERE promotion_version_id = $1`, comparing
to the declared value and to 256. The database bounds the number that ships; it cannot bound the number
of rows that exist without an aggregate `CHECK` (not a thing) or a deferred constraint trigger
(prohibited). The residual gap — a direct `INSERT` past 256 outside the publish path — is closed by the
fact that published versions are only created by one code path, and by the read-only audit query in
`05A-schema-reference.sql` §5 that any operator can run:

```sql
SELECT v.promotion_version_id, v.condition_node_count AS declared, count(n.*) AS actual
FROM promotion.promotion_versions v
LEFT JOIN promotion.promotion_condition_nodes n USING (promotion_version_id)
GROUP BY v.promotion_version_id, v.condition_node_count
HAVING v.condition_node_count <> count(n.*) OR count(n.*) > 256 OR count(n.*) = 0;
```

### 7.5 Load query the evaluator must use

```sql
-- 1 statement for the whole forest of N candidate versions
SELECT node_id, promotion_version_id, parent_node_id, depth, sort_order, node_kind,
       group_operator, predicate_family, predicate_fact, comparison_operator,
       value_uuid, value_text, value_int, value_int_secondary, value_amount,
       value_currency, value_rate, value_timestamp, value_window_days
FROM promotion.promotion_condition_nodes
WHERE promotion_version_id = ANY($1::uuid[])
ORDER BY promotion_version_id, parent_node_id NULLS FIRST, sort_order;
```

Served by `ix_promotion_condition_nodes_tree (promotion_version_id, parent_node_id, sort_order)` — a
single index scan per version, already in child order, so the in-memory assembly is a linear pass with
no sort.

---

## 8. Reward-set persistence

### 8.1 How `1..n` typed rewards are stored so a new type is additive

`promotion.promotion_rewards` is one row per reward, discriminated by `reward_kind`, ordered by
`sort_order`, with:

- **columns shared by ≥ 2 kinds**: `percentage_rate`, `amount` + `currency`, `cap_amount`,
  `min_subtotal`, `trigger_quantity`, `gift_variant_id`, `gift_quantity`, `nth_selector`,
  `bundle_completeness`, `bundle_choose_n`, `credit_destination`, `loyalty_mode`,
  `points_multiplier`, `points_fixed`, `recipient_role`, plus the three funding shares;
- **two typed child tables** for the shapes that are genuinely repeated rows:
  `promotion_reward_tiers` (`QuantityTier`, `SpendTier`) and `promotion_reward_targets`
  (`targetLines`, `bundleSet` membership, `shipping_methods`).

`reward_kind` is a closed set of exactly the 14 kernel variants:

`line_percentage_off`, `line_fixed_amount_off`, `line_target_price`, `cart_fixed_amount_off`,
`cart_percentage_off`, `quantity_tier`, `spend_tier`, `nth_item`, `gift_line`, `bundle_price`,
`shipping_discount`, `deferred_credit`, `loyalty_points`, `referral_reward`.

Adding reward type #15 is therefore: one new `reward_kind` value, one new arm in
`ck_promotion_rewards_kind_shape`, and — only if the new variant needs a parameter no existing column
can carry — one nullable column. **No new table, no change to any existing row, no backfill**, because
the check only ever *widens*: `ALTER TABLE ... ADD CONSTRAINT ... NOT VALID` then `VALIDATE CONSTRAINT`
(SHARE UPDATE EXCLUSIVE, concurrent reads and writes allowed) accepts every previously valid row.

Three variant-specific decisions worth calling out:

| Variant | Representation | Why not a new table |
| --- | --- | --- |
| `referral_reward` | two rows of the same kind, `recipient_role ∈ {'referrer','referee'}`, same `sort_order` family | C4 says referral is the only multi-recipient reward; a `recipient_role` column covers it and keeps `AppliedPromotion.BeneficiaryAllocation` a list |
| `bundle_price` | one row (`bundle_completeness ∈ {all_of, choose_n}`, `bundle_choose_n`) + `role='bundle_member'` rows in `promotion_reward_targets` with `required_quantity` | membership is a set → it belongs in a row table, not an array column |
| `gift_line` | `gift_variant_id`, `gift_quantity`, `trigger_quantity`; availability is *not* stored | inventory facts come from `IGiftAvailabilityProbe`; a cached `is_available` column would be a stale second truth |

`ck_promotion_rewards_kind_shape` is one expression with one arm per kind-shape family (percentage
kinds need `percentage_rate` in `(0,1]`; fixed kinds need `amount > 0` **and** `currency`; tier kinds
need no scalar benefit; gift needs `gift_variant_id` + `gift_quantity` + `trigger_quantity`; bundle
needs `bundle_completeness` and `bundle_choose_n > 0` iff `choose_n`; nth-item needs `nth_selector` and
`trigger_quantity >= 1`; shipping needs exactly one of rate/amount; deferred credit needs
`credit_destination`; loyalty needs `loyalty_mode` and its matching operand).

`ck_promotion_rewards_recipient_role` keeps `recipient_role` meaningful: it is `'customer'` for every
kind except `referral_reward`, where it must be `'referrer'` or `'referee'`.

### 8.2 How per-reward funding splits are stored

Funding is stored at three different levels, and only the first is configuration:

| Level | Where | Shape | Enforced |
| --- | --- | --- | --- |
| **Configured split per reward** | `promotion_rewards.funding_platform_share / funding_seller_share / funding_partner_share` | three `numeric(9,8)` ratios, `NULL` group = inherit the promotion default | `ck_promotion_rewards_funding_shares`: either all three `NULL`, or all three present, each `>= 0`, sum `= 1` |
| **Configured default per promotion** | `promotions.funding_*_share`, mirrored on the version | same three columns | `ck_promotions_funding_shares`, `ck_promotion_versions_funding_shares` |
| **Actual attribution per reward, per claim** | `promotion_redemption_rewards.funding_platform_amount / _seller_amount / _partner_amount` | three `numeric(19,4)` **amounts** | `ck_promotion_redemption_rewards_funding_sum`: `platform + seller + partner = benefit_amount` |

The kernel's requirement "Σ funding over lines == customer benefit" is thus split into two claims the
database can actually check: *ratios sum to 1* at configuration time, and *amounts sum to the benefit*
at claim time. Per-**line** attribution is deliberately not stored here — see §14: the accepted
per-line allocation belongs to the Order snapshot (§Z, §AB, §BD), and duplicating it would create a
second truth that settlement and returns would eventually disagree with.

---

## 9. Aggregates 3–5

### 9.1 Coupon

**Purpose.** Code identity, binding to one promotion (optionally a pinned version), claim policy and
per-coupon limits. A coupon is a trigger; it computes nothing (§J).

**PK** `coupons.coupon_id uuid`.

**Natural key** `code`, unique, stored **normalised** (trim + uppercase) exactly as
`PromotionCouponNormalizer.Normalize` already produces for `promotions.coupon_code`
(`src/backend/Modules/Promotion/Tooba.Promotion.Domain/Policies/PromotionCouponNormalizer.cs`), with
`CHECK (code = upper(code))` so case-normalisation cannot drift. Case-insensitive uniqueness is
therefore a property of the write path plus this check, not of a functional index — one mechanism, not
two (§K "case normalization").

**State machine.** `Draft → Active → {Revoked | Expired}`; `Draft → Revoked`; `Revoked`/`Expired`
terminal. `Revoked ⇒ revoked_at IS NOT NULL` and `¬Revoked ⇒ revoked_at IS NULL`
(`ck_coupons_revoked_at`).

**Binding.** `code_kind ∈ {shared, unique, customer_bound, organization_bound, seller_bound}`
covering §J's list; `ck_coupons_binding` requires the corresponding party column to be present for the
bound kinds. `promotion_version_id` is nullable: `NULL` means "whatever version is current", which is
what §Y needs (re-evaluate against the current version at checkout).

**DB-enforced:** unique code, `max_redemptions > 0` when present, binding completeness, revoked/expiry
shape, `expires_at` in the future at insert time is *not* enforced (a coupon may be created already
expired for a batch import; the evaluator fails closed).
**Domain-enforced:** "a coupon may not be bound to a promotion of another tenant/market" (no tenant
column, §2), and rate limiting / enumeration defence (§K), which belongs to the edge, not the domain.

**Deliberately not a table:** coupon batches. Bulk code generation stores `batch_reference varchar(64)`
on each coupon. A `coupon_batches` aggregate is not in the kernel and would add a second lifecycle with
no rule attached to it.

### 9.2 Redemption (`PromotionRedemption` — the claim)

**Purpose.** The usage authority. One row = one claimed usage of one promotion version by one scope,
with the money and funding actually granted. This is the row the limits table, the idempotency
contract and the concurrency protocol all hang from.

**PK** `promotion_redemptions.redemption_id uuid` — this **is** `PromotionClaim.ClaimId`.

**Unique keys.**

| Key | Index | Purpose |
| --- | --- | --- |
| `(promotion_version_id, idempotency_key)` | `ix_promotion_redemptions_idempotency` UNIQUE | the idempotency contract (kernel limits table; `06-CONTRACTS.md` §C2) |
| `(order_id, promotion_version_id)` `WHERE order_id IS NOT NULL` | `ix_promotion_redemptions_order` UNIQUE | an order cannot commit the same version twice |

**State machine** (aligns with `ClaimState` in `06-CONTRACTS.md` §C2; the kernel's "consume" is
`Committed`):

| From | To | Trigger | Money/budget effect |
| --- | --- | --- | --- |
| — | `Reserved` | `ReserveAsync` at checkout commit | counter `reserved_count += 1`; budget `reserved_amount += benefit` |
| `Reserved` | `Committed` | `CommitAsync(orderId)` on order placed | counter `reserved → committed` (one decrement, one increment); budget `reserved → committed` |
| `Reserved` | `Released` | `ReleaseAsync(Cancelled \| PaymentFailed \| Superseded)` | counter `reserved_count -= 1`; budget `reserved_amount -= benefit` |
| `Reserved` | `Expired` | TTL sweeper (`expires_at < now`) | same as `Released`, reason `Expired` |
| `Committed` | — | terminal | budget stays **consumed** |

`Committed` is terminal **on purpose**: after the order is placed the money has moved through
Settlement, and "un-consuming" it would make the budget ledger disagree with settlement. A
post-placement cancellation is a Returns/Settlement compensation (§AB), not a redemption state
transition. This is recorded as a design decision, not an omission.

**DB-enforced:** funding amounts sum to the benefit; `state`/timestamp coherence
(`ck_promotion_redemptions_state_times`: `reserved` has neither `committed_at` nor `released_at`;
`committed` has `committed_at`; `released`/`expired` have `released_at` and a `release_reason`); at
least one of `cart_id` / `checkout_session_id` present (`ck_promotion_redemptions_scope` via
`num_nonnulls(...) >= 1`); `benefit_amount >= 0`; `currency` shape; `idempotency_key` non-empty.
**Domain-enforced:** that the benefit equals the sum of `promotion_redemption_rewards` (a two-table
invariant; the publish/claim transaction asserts it), and that the reward set matches the version that
was evaluated.

### 9.3 UsageCounter

**Purpose.** The lockable, per-scope counter from the kernel limits table — one row per
`(version, scope_kind, scope_id)` — so a limit check is one row lock instead of a `COUNT(*)` over the
redemption table (which cannot be made race-free at READ COMMITTED).

**PK** `(promotion_version_id, scope_kind, scope_id)` — composite, no surrogate key: the primary key
*is* the lock target, and its column order is the lock order (§10.2).

`scope_kind ∈ {version, customer, organization, coupon}`:
`('version', promotion_version_id)` for the total limit, `('customer', customer_party_id)`,
`('organization', organization_party_id)`, `('coupon', coupon_id)`.

**Invariants.** `reserved_count >= 0`, `committed_count >= 0`
(`ck_promotion_usage_counters_non_negative`). The *limit* is not stored here — it lives on the version,
so raising a cap is a version change and never rewrites thousands of counter rows.

**Rebuildable.** §10.6 gives the reconciliation query; the counter is a cache with a lock, and the
redemption table is the evidence.

### 9.4 CampaignBudget

**Purpose.** Durable, concurrency-safe money and unit pool (§AT: "do not treat Analytics spend counters
as budget authority").

**PK** `campaign_budgets.budget_id uuid`.
**Natural key** `(code, period_start, currency)` unique — a periodic campaign reuses its `code` and
gets a fresh row per period and per currency, which is why the key carries both.

**State machine.** `Active ⇄ Paused`, `Active|Paused → Closed`; `Closed` terminal. A new period is a
new row, never a reopened one.

**DB-enforced**

| Invariant | Object |
| --- | --- |
| `budget_amount > 0` | `ck_campaign_budgets_amount` |
| `reserved >= 0`, `committed >= 0` | `ck_campaign_budgets_non_negative` |
| **`reserved + committed <= budget_amount`** | `ck_campaign_budgets_not_oversubscribed` |
| `quota_units > 0` when present, `reserved_units + committed_units <= quota_units` | `ck_campaign_budgets_quota` |
| no unit counters when no quota | `ck_campaign_budgets_units_without_quota` |
| `period_end > period_start` when present | `ck_campaign_budgets_period` |
| currency shape, single currency per row | `ck_campaign_budgets_currency_shape` |

The oversubscription check is the *second* net. The first net (§10) either holds the row lock while it
re-reads and mutates, or performs the equivalent conditional
`UPDATE ... WHERE reserved + committed + $benefit <= budget_amount`. In both forms the guard is
evaluated against the winner's committed value, so a claim that loses the race writes nothing; and if a
future code path ever forgot the guard entirely, `ck_campaign_budgets_not_oversubscribed` still makes
the over-committed row unwritable rather than merely unlikely.

---

## 10. Concurrency: reserve / commit / release, and the last unit

### 10.1 The exact rows involved

| Operation | Rows written |
| --- | --- |
| Reserve | `INSERT promotion_redemptions (state='reserved')`; `INSERT promotion_redemption_rewards` × n; `UPDATE promotion_usage_counters` (version, customer?, organization?, coupon?); `UPDATE campaign_budgets` |
| Commit | `UPDATE promotion_redemptions SET state='committed', order_id=…, committed_at=… WHERE state='reserved'`; counter `reserved→committed`; budget `reserved→committed` |
| Release | `UPDATE promotion_redemptions SET state='released', released_at=…, release_reason=… WHERE state='reserved'`; counter `reserved −1`; budget `reserved − benefit` |

### 10.2 Lock order (the deadlock-avoidance rule)

**Global, single, total order, used by every writer including the sweeper:**

```text
1. campaign_budgets      ascending budget_id
2. promotion_usage_counters   ascending (scope_kind, scope_id) within one promotion_version_id
3. promotion_redemptions      the single row being transitioned
```

Why this order:

- **Budgets first** — a budget shortage aborts the claim *before* any counter is touched, so the abort
  path writes nothing and needs no compensation.
- **Counters second** — they are the highest-contention rows in the system (a hot coupon's per-version
  counter is touched by every claim); taking them early keeps the hold time on the budget row short.
- **The redemption row last** — it is exclusively owned by the transition (`UPDATE ... WHERE
  state='reserved'`), and no other code path ever locks it before a budget or counter, so including it
  in the order cannot create a cycle.

Implementation rule, and this is the part that is easy to get wrong: **each row is locked by its own
statement, in ascending key order.** A single
`SELECT … WHERE budget_id = ANY($1) ORDER BY budget_id FOR UPDATE` does **not** guarantee lock
acquisition order in PostgreSQL, because a sequential or bitmap scan locks rows in heap order and the
sort happens afterwards (or not at all, with a hash-based plan). With at most a handful of budgets and
four scopes per checkout, one statement per row in sorted order is both cheap and correct.

```sql
-- budget (repeat per budget_id, ascending)
SELECT budget_id, budget_amount, reserved_amount, committed_amount,
       quota_units, reserved_units, committed_units
FROM promotion.campaign_budgets
WHERE budget_id = $1
FOR UPDATE;

-- counter (repeat per (scope_kind, scope_id), ascending scope_kind then scope_id)
SELECT promotion_version_id, scope_kind, scope_id, reserved_count, committed_count
FROM promotion.promotion_usage_counters
WHERE promotion_version_id = $1 AND scope_kind = $2 AND scope_id = $3
FOR UPDATE;   -- 0 rows => INSERT ... ON CONFLICT DO NOTHING, then re-SELECT FOR UPDATE
```

**Isolation level:** `READ COMMITTED` (the PostgreSQL default). The locks, not the isolation level,
provide the serialisation; `SERIALIZABLE` would add `40001` retries to the hottest path in checkout for
no additional guarantee here. A `40P01` (deadlock) or `40001` must be retried by the caller with the
same idempotency key — which is safe by construction because the retry is a no-op re-read (§10.5).

**Nothing else is locked.** `promotions`, `promotion_versions`, `promotion_condition_nodes` and
`promotion_rewards` are read with no row lock at all: they are immutable config, and a concurrent
publish inserts a new version row and flips `is_current`, which an in-flight evaluation must not care
about because it already resolved its version id (and its redemption cites that version).

### 10.3 Two transactions claim the last unit — exactly what happens

Setup: one counter row for `(version V, 'version', V)` with `reserved_count = 0, committed_count = 9`,
`max_total_redemptions = 10`; one budget row with `budget_amount = 100.0000`,
`reserved_amount = 99.0000`, `committed_amount = 0`; benefit of the claim is `1.0000`.

```text
T1                                         T2
BEGIN;                                     BEGIN;
--- step 1: budget, ascending ----------    --- step 1: budget, ascending ----------
SELECT ... FROM campaign_budgets
  WHERE budget_id = $1 FOR UPDATE;  -- locks
                                            SELECT ... FROM campaign_budgets
                                              WHERE budget_id = $1 FOR UPDATE;  -- BLOCKS
-- sees 99 + 0 + 1.0000 <= 100.0000 -> OK
--- step 2: counter --------------------    (still blocked; holds nothing)
SELECT ... FROM promotion_usage_counters
  WHERE ... FOR UPDATE;             -- locks
-- sees 9 + 0 + 1 <= 10 -> OK
--- step 3: insert claim ---------------
INSERT INTO promotion_redemptions (...state='reserved'...);
INSERT INTO promotion_redemption_rewards (...);
--- step 4: mutate ---------------------
UPDATE promotion_usage_counters
   SET reserved_count = reserved_count + 1 ...;
UPDATE campaign_budgets
   SET reserved_amount = reserved_amount + 1.0000 ...;
COMMIT;                                     -- T2 unblocks and re-reads the row it was waiting on
                                            -- (READ COMMITTED: after the wait, the locked row is
                                            --  re-fetched at its new version)
                                            -- sees 100 + 0 + 1.0000 > 100.0000
                                            -- -> guard fails in the claim use case
                                            -- -> ClaimRejected.BudgetExhausted, transaction ROLLBACK
                                            -- -> no redemption row, no counter change, no budget write
```

The loser gets **`ClaimRejected` with `ClaimRejected.BudgetExhausted` (or `.LimitReached`)**, which is a
result, not an exception (`06-CONTRACTS.md` §C2). It never gets a partial claim, and it never sees the
item as available. The exactly-once guarantee is that the *check and the increment happen under the
same row lock*; a `COUNT(*)`-then-`INSERT` sequence would let both transactions pass the check, which
is precisely the failure §AD rejects ("check only" loses the race).

An equivalent single-statement form is available for the common (single-budget) case and preserves the
same semantics: `UPDATE promotion.campaign_budgets SET reserved_amount = reserved_amount + $2,
updated_at = $3 WHERE budget_id = $1 AND reserved_amount + committed_amount + $2 <= budget_amount
RETURNING budget_id`. Zero rows returned means "insufficient", and the conditional `WHERE` is
re-evaluated against the winner's committed value for exactly the same reason. It is not the v1
default because it hides the guard inside SQL where the step-by-step trace above is no longer
inspectable in a test; measure before adopting it, and keep the row order rule either way.

Three independent nets, in order of first line of defence:

1. row lock + re-read (the protocol);
2. `ck_campaign_budgets_not_oversubscribed` — a concurrent bug cannot write an oversubscribed row;
3. `ix_promotion_redemptions_idempotency` UNIQUE — a duplicated attempt cannot become two claims.

### 10.4 Sweepers

Two background jobs, both using `FOR UPDATE SKIP LOCKED` on a small partial index, never a table scan,
and neither holding a transaction across more than one batch item:

```sql
-- expired reservations, oldest first, 100 at a time
SELECT redemption_id FROM promotion.promotion_redemptions
WHERE state = 'reserved' AND expires_at < now()
ORDER BY expires_at
LIMIT 100
FOR UPDATE SKIP LOCKED;
```

then, per row and inside its own transaction: lock budget → counter → transition the redemption
(same order as §10.2). `ix_promotion_redemptions_reserved_expiry` is partial (`state='reserved'`), so
the index stays tiny regardless of how many committed claims exist.

`FOR UPDATE SKIP LOCKED` is already this codebase's claim idiom (`NpgsqlOutboxDispatcherStore.cs:31`,
`CartExpiryScanner.cs:69`), so this is not a new mechanism.

### 10.5 Idempotency

| Question | Answer |
| --- | --- |
| **Key** | `promotion_redemptions.(promotion_version_id, idempotency_key)`, `UNIQUE`. The kernel's limits table names exactly this pair; `06-CONTRACTS.md` §C2 requires "re-issuing the same key returns the existing claim". |
| **Who generates it** | The **caller** (Checkout/Order), never the engine. The kernel fixes the recipe: `(cartId \| checkoutSessionId, attempt)`, ≤160 chars, ASCII, case-sensitive, stable across retries. `promotion_claims` never mints a key, because a self-generated key cannot deduplicate an unknown-acknowledgement retry. |
| **Scope** | Unique *per promotion version* rather than globally, because one checkout can claim several promotions under the same attempt; a global key would let the second promotion's claim collide with the first. Uniqueness "per tenant" (§C2) is satisfied because the tenant **is** the database (§2). |
| **Duplicate insert** | `INSERT … ON CONFLICT (promotion_version_id, idempotency_key) DO NOTHING` followed by `SELECT` of the existing row, returning **the existing claim: same `redemption_id`, same state, same amounts**. Not an error, not a new row. `ReserveAsync` is a pure function of the key after the first success. |
| **Duplicate after release** | Returns the existing `Released`/`Expired` claim. It does **not** re-reserve; re-reserving under the same key would silently hand out a second benefit for one attempt. A genuine new attempt must use a new key (new `attempt`). |
| **Raw duplicate (no ON CONFLICT)** | `23505` on the unique index → mapped to `ClaimConflict`, then re-read and return the existing row. That is the second net, not the primary path. |
| **Commit / Release idempotency** | Conditional `UPDATE … WHERE redemption_id=$1 AND state='reserved'`; `0 rows` means it already moved. `CommitAsync` on an already-`committed` claim with the **same** `order_id` is a no-op success; with a **different** `order_id` it is `ClaimConflict` (a claim is not transferable). |
| **Storage type** | `varchar(160)`, matching `settlement.shipping_group_fees.idempotency_key varchar(160)`, and longer than wallet's 128 because the kernel composes two identifiers plus an attempt. |

### 10.6 The counter is derived — reconciliation query

```sql
SELECT c.promotion_version_id, c.scope_kind, c.scope_id,
       c.reserved_count, c.committed_count,
       count(*) FILTER (WHERE r.state = 'reserved')  AS actual_reserved,
       count(*) FILTER (WHERE r.state = 'committed') AS actual_committed
FROM promotion.promotion_usage_counters c
LEFT JOIN promotion.promotion_redemptions r
       ON r.promotion_version_id = c.promotion_version_id
      AND (   (c.scope_kind = 'version'      AND r.promotion_version_id = c.scope_id)
           OR (c.scope_kind = 'customer'     AND r.customer_party_id = c.scope_id)
           OR (c.scope_kind = 'organization' AND r.organization_party_id = c.scope_id)
           OR (c.scope_kind = 'coupon'       AND r.coupon_id = c.scope_id))
GROUP BY 1, 2, 3, 4, 5
HAVING c.reserved_count <> count(*) FILTER (WHERE r.state = 'reserved')
    OR c.committed_count <> count(*) FILTER (WHERE r.state = 'committed');
```

Any row returned is a bug; the fix is a `SELECT`-verified rebuild of that counter row, inside the same
lock order. This is why the counter may be rebuilt without loss.

---

## 11. Additive migration strategy — both editions

`M` is one migration, named `AddComposablePromotionEngine` (timestamp at authoring time, `2026xxxxxxxxxx`),
applied through the existing per-module path. Nothing in this section is destructive: no `DROP COLUMN`,
no `ALTER COLUMN TYPE`, no `NOT NULL` added to an existing column without a validated check, no data
rewrite of an existing column.

### 11.1 Steps (identical for both editions)

| # | Step | Kind | Lock | Notes |
| --- | --- | --- | --- | --- |
| 0 | Pre-flight, read-only | — | none | `SELECT version()` ≥ 12; `SELECT count(*) FROM promotion.promotions`; confirm no `pg_stat_activity` waiter older than a minute; record the count as the backfill expectation |
| 1 | `CREATE TABLE IF NOT EXISTS` × 10 (`promotion_versions`, `promotion_condition_nodes`, `promotion_rewards`, `promotion_reward_targets`, `promotion_reward_tiers`, `coupons`, `promotion_redemptions`, `promotion_redemption_rewards`, `promotion_usage_counters`, `campaign_budgets`) + their indexes | **create** | `ACCESS EXCLUSIVE` on each *new* table only — nothing existing is touched | `IF NOT EXISTS` keeps the step re-runnable after a failed batch |
| 2 | `ALTER TABLE promotion.promotions ADD COLUMN IF NOT EXISTS …` × 12: 10 nullable, plus `row_version` and `rule_schema_version` as `NOT NULL DEFAULT 0` | **alter** | `ACCESS EXCLUSIVE` on `promotions` for milliseconds; on PostgreSQL ≥ 11 a `NOT NULL DEFAULT <constant>` add is **catalog-only** — no rewrite, no backfill | set `SET LOCAL lock_timeout = '3s'`; on `55P03` retry the step, never extend the timeout. On a PG ≤ 10 target, split this into nullable add → batched backfill → `CHECK … NOT VALID` → `VALIDATE` → `SET NOT NULL` |
| 3 | Add the `CHECK` constraints `NOT VALID` (window, funding shares, guardrail currency, rule-schema domain, archived-at), then `VALIDATE CONSTRAINT` each | **alter** | `NOT VALID` is catalog-only; `VALIDATE` takes `SHARE UPDATE EXCLUSIVE` (reads and writes continue) | existing rows satisfy every one of them (`PromotionDefinition.Create` already rejects the inverse window; shares are all `NULL`; `archived_at` is `NULL`) |
| 4 | Backfill legacy version 1: `INSERT INTO promotion.promotion_versions … SELECT` for promotions with no version, in batches of 200, `ON CONFLICT (promotion_id, version_number) DO NOTHING` | **backfill** | inserts into a new table only; `promotions` is read, never written | the legacy flat columns become `All`-group equality predicates (§11.4) |
| 5 | Shadow comparison over a recorded fixture set: legacy evaluator vs versioned evaluator, assert identical eligibility and identical benefit per line | — | none | this is the acceptance evidence, not a step that writes |
| 6 | Enable `Promotion:VersionedEvaluation:Enabled` per deployment; set `rule_schema_version = 1` per promotion in batches **only** after the shadow run for that set is green | **backfill + config** | row-level `UPDATE`, 5 000 rows per transaction | the legacy evaluator stays compiled and reachable |
| 7 | Down path: flag off first; then `DROP TABLE` the ten new tables, but only after `SELECT count(*)` on `promotion_redemptions` and `promotion_usage_counters` is 0 | **drop** | `ACCESS EXCLUSIVE` on the dropped tables | added columns are left in place (nullable/unread, and `NOT NULL DEFAULT 0` on a dropped column costs nothing) — dropping them is a later change with its own soak |

Reverse order for `Down()`: exactly 7 → 1. A `Down()` that drops a column the running build still reads
is the failure mode this ordering exists to prevent.

The blocking exposure is therefore **two catalog updates on `promotion.promotions`** (steps 2 and 3's
`NOT VALID` adds). Steps 1, 3's `VALIDATE`s, 4 and 6 take no `ACCESS EXCLUSIVE` lock on any existing table.

### 11.2 What existing `PromotionDefinition` rows do

They survive **unchanged**:

- no column is dropped, retyped or narrowed;
- `status`, `priority`, `effective_from`, `effective_to`, `stacking_policy`, `discount_kind`,
  `percentage_rate`, `fixed_amount`, `coupon_code`, `offer_id`, `category_id`, `seller_party_id`,
  `market`, `sales_channel`, `currency`, `customer_party_id`, `organization_party_id`,
  `minimum_quantity`, `minimum_subtotal` all keep their exact meaning;
- `rule_schema_version` defaults to `0`, which routes them to the legacy evaluator;
- `PromotionDefinition.ComputeDiscount` / `IsEligible` keep working, so
  `PromotionBatchEvaluationTests`, `PromotionCqrsNormalizationTests` and
  `PromotionArchitectureGuardTests` stay green (`06-CONTRACTS.md` §C8) — and that green suite is the
  proof of the claim, not this paragraph.

### 11.3 Explicit default-open behaviour for legacy rows

**Stated once, unambiguously:** a promotion row with `rule_schema_version = 0` (every pre-existing row,
and every row created by a build that has not written a version) is evaluated by the **legacy flat-field
path with exactly today's semantics**, and it is **never** skipped, hidden or rejected because it has no
version rows. The migration cannot disable a live promotion. The three-valued rules:

| Row state | Which path | Result |
| --- | --- | --- |
| `rule_schema_version = 0`, no version rows | legacy | applies exactly as today |
| `rule_schema_version = 0`, version rows exist (backfilled) | legacy, until flipped | applies as today; the version is inert |
| `rule_schema_version = 1`, `is_current` version exists | versioned | applies by the typed tree |
| `rule_schema_version = 1`, no `is_current` version (publish failed) | **fail closed for that promotion** with `InvalidRuleConfig` (§BC) | never a partial stack, and an admin alert |

The bound is `ck_promotions_rule_schema_version CHECK (rule_schema_version IN (0,1))`; unknown values
are impossible, so an evaluator that sees one has a corrupt row rather than a version it does not
understand.

### 11.4 The legacy-version backfill shape

For each legacy promotion, version 1 is a faithful translation, not an upgrade:

```text
condition tree  = group(all)
  ├── predicate(target, offer)         value_uuid = offer_id            (if not null)
  ├── predicate(target, variant)       value_uuid = catalog_variant_id  (if not null)
  ├── predicate(target, category)      value_uuid = category_id         (if not null)
  ├── predicate(target, seller)        value_uuid = seller_party_id     (if not null)
  ├── predicate(context, market)       value_text = market              (if not null)
  ├── predicate(context, sales_channel) value_text = sales_channel      (if not null)
  ├── predicate(context, currency)     value_text = currency            (if not null)
  ├── predicate(party, customer)       value_uuid = customer_party_id   (if not null)
  ├── predicate(party, organization)   value_uuid = organization_party_id (if not null)
  ├── predicate(money, quantity)       >= minimum_quantity              (if not null)
  ├── predicate(money, cart_subtotal)  >= minimum_subtotal              (if not null)
  └── predicate(trigger, coupon_present) = (coupon_code is not null)    (if not null)
reward (sort_order 1) = percentage_off -> percentage_rate
                      | fixed_amount_off -> amount + currency, target = the promotion's target set
limits   = none        (a legacy promotion has no configured caps)
budget   = none
```

Every leaf above is an **equality** predicate except the two `>=` thresholds, which is exactly what
`PromotionDefinition.IsEligible` does today — which is what makes the shadow comparison in step 5 a
meaningful test rather than a rewrite. `payload_hash` for these rows is computed from the same
canonicalisation as a native publish, so a backfilled version is indistinguishable in shape from a
hand-authored one.

### 11.5 Marketplace

- One database per deployment (`CommerceContext.DatabaseConnectionReference`, §2), so `M` runs once.
- `M` is applied by the deployment pipeline through `PromotionDbContext`'s design-time factory
  (`TOOBA_DESIGN_TIME_CONNECTION`), exactly like `20260919134400_MerchandisingCampaignFoundation`.
- During the `ACCESS EXCLUSIVE` window on `promotion.promotions` (steps 2 and 4, milliseconds each), an
  in-flight checkout that reads `promotions` waits. Checkout's authoritative window is ~1 s; the
  mitigation is `lock_timeout = 3s` on the migration plus a low-traffic window, not a longer wait.
- Steps 1, 3, 6 and 8 take no lock on `promotions`, so the total blocking exposure is two catalog
  updates.

### 11.6 SingleStore

- **N databases, one per tenant.** The same `M` runs against each tenant database; each has its own
  `promotion.__ef_migrations_history`, so a tenant that has not been migrated simply has no rows in that
  table — the per-database history *is* the fleet progress tracker (§31 "Apply later per database").
- **Deploy order is fixed:** (1) deploy the build with `VersionedEvaluation:Enabled = false`; (2)
  migrate tenants one at a time, sequentially, each tenant's steps 1–6 committed before the next starts
  (no cross-database statement, no cross-database transaction); (3) run the shadow comparison per
  tenant; (4) flip the flag for that tenant. A partially migrated fleet is therefore a **supported
  state for exactly one release**, and it is safe because the build only reads the new tables when the
  flag is on.
- **Per-tenant backfill size is smaller**, so batches can be coarser (200 promotions), but the rule is
  unchanged: bounded batch, separate transaction, idempotent.
- **No config/registry change.** The migration does not touch `Tooba:PostgreSQL:ConnectionReferences`
  or the control-plane registry; adding a tenant still means adding a connection reference and then
  running migrations against it (§30 "Deferred: per-tenant migrations" remains deferred — this design
  does not build an orchestrator).

---

## 12. Indexing plan

Every index below exists for a named query. Nothing is "for symmetry".

### 12.1 Evaluation hot path (6 statements per evaluation, all set-based)

| Query | Index | Why |
| --- | --- | --- |
| **E1** candidate promotions: `status='Active' AND effective_from <= $1 AND (effective_to IS NULL OR effective_to > $1)` | `ix_promotions_active_window (effective_from, effective_to) WHERE status='Active'` (new) | partial → the index holds only live promotions; the existing `ix_promotions_status_effective_from` is retained but is now redundant for this path (leave it; dropping is a separate decision) |
| **E1 residual** `market / sales_channel / currency` (nullable-OR filters) | none | an `(market, sales_channel, currency)` index cannot serve `col IS NULL OR col = $x`; the set is already `O(10^2)` after the partial index and the filter is applied in memory. Adding an index here would be cargo cult |
| **E2** current versions: `WHERE promotion_id = ANY($1) AND is_current` | `ix_promotion_versions_single_current` (UNIQUE, partial) | one row per promotion, index-only |
| **E3** condition forest: `WHERE promotion_version_id = ANY($1) ORDER BY promotion_version_id, parent_node_id NULLS FIRST, sort_order` | `ix_promotion_condition_nodes_tree (promotion_version_id, parent_node_id, sort_order)` | the composite order *is* the assembly order: no sort node in the plan, one scan per version |
| **E4** rewards: `WHERE promotion_version_id = ANY($1) ORDER BY sort_order` | `ix_promotion_rewards_order (promotion_version_id, sort_order)` UNIQUE | doubles as the sibling-order guarantee |
| **E5** reward targets: `WHERE reward_id = ANY($1)` | `ix_promotion_reward_targets_reward (reward_id, role)` | one scan for all rewards of all versions |
| **E6** tiers: `WHERE reward_id = ANY($1) ORDER BY sort_order` | `ix_promotion_reward_tiers_order (reward_id, sort_order)` UNIQUE | same |

Six statements, not sixteen: this is the concrete payoff of choosing one node table (§7.2). Option (a)
would need either a 10-way join or ten round trips for E3 alone.

### 12.2 Claim path (reserve / commit / release)

| Query | Index |
| --- | --- |
| budget row lock by id | `pk_campaign_budgets` |
| counter row lock by `(version, scope_kind, scope_id)` | `pk_promotion_usage_counters` — the PK is the lock target, in lock order |
| idempotent reserve lookup / duplicate detection | `ix_promotion_redemptions_idempotency (promotion_version_id, idempotency_key)` UNIQUE |
| commit by claim id | `pk_promotion_redemptions` |
| commit by order (`order_id, version`) | `ix_promotion_redemptions_order` UNIQUE partial |
| release by claim id | `pk_promotion_redemptions` |
| coupon claim → coupon row + its limits | `ix_coupons_code` UNIQUE, `pk_coupons` |

### 12.3 Admin / operations

| Query | Index | Note |
| --- | --- | --- |
| Promotion library: `status` + window, newest first | `ix_promotions_status_effective_from` (existing) + `ix_promotions_active_window` | no new composite: the library is a bounded page plus a status filter |
| "which live promotions target category X" | `ix_promotion_condition_nodes_target (value_uuid) WHERE node_kind='predicate' AND predicate_family='target'` | partial → the index holds only target leaves |
| "…target market/currency X" | `ix_promotion_condition_nodes_context (value_text) WHERE node_kind='predicate' AND predicate_family='context'` | one index for four context facts; `value_text` is already selective enough at v1 volume |
| "…target customer/organization X" | `ix_promotion_condition_nodes_party (value_uuid) WHERE node_kind='predicate' AND predicate_family='party'` | |
| version history of one promotion | `ix_promotion_versions_number (promotion_id, version_number)` UNIQUE | ordered scan |
| "which rewards are gifts / bundle deals" | `ix_promotion_rewards_kind (reward_kind)` | small, low-cardinality, but turns a full scan into an index scan on a growing table |
| "which rewards are scoped to category X" | `ix_promotion_reward_targets_fact (selector_kind, selector_id) WHERE selector_id IS NOT NULL` | reverse lookup for the reward-side selector set |
| coupon list by promotion | `ix_coupons_promotion (promotion_id)` | |
| coupon expiry sweeper | `ix_coupons_active_expiry (state, expires_at) WHERE state='active'` | partial |
| coupon bound to a customer | `ix_coupons_customer (customer_party_id) WHERE customer_party_id IS NOT NULL` | partial |
| redemptions of a version by state | `ix_promotion_redemptions_version_state (promotion_version_id, state)` | the usage panel and the reconciliation query |
| redemptions of a customer | `ix_promotion_redemptions_customer (customer_party_id, promotion_version_id) WHERE customer_party_id IS NOT NULL` | support: "why was I blocked" |
| redemptions of a coupon | `ix_promotion_redemptions_coupon (coupon_id, state) WHERE coupon_id IS NOT NULL` | |
| reservation expiry sweeper | `ix_promotion_redemptions_reserved_expiry (expires_at) WHERE state='reserved'` | tiny partial index, the sweeper's `SKIP LOCKED` scan |
| find claims by checkout session | `ix_promotion_redemptions_checkout (checkout_session_id) WHERE checkout_session_id IS NOT NULL` | support + duplicate-attempt diagnosis |
| redemptions by order | `ix_promotion_redemptions_order` UNIQUE partial | Order → Promotion reconcile |
| budgets by code/period | `ix_campaign_budgets_code_period (code, period_start, currency)` UNIQUE | natural key |
| budget period scheduler | `ix_campaign_budgets_active_period (state, period_end) WHERE state='active'` | partial |
| reward targets uniqueness (per instruction) | `ix_promotion_reward_targets_unique_id (reward_id, role, selector_kind, selector_id) WHERE selector_id IS NOT NULL` and `…_unique_code (…) WHERE selector_code IS NOT NULL` | two partial uniques because exactly one of id/code is populated (§8) |
| tier threshold uniqueness | `ix_promotion_reward_tiers_quantity (reward_id, min_quantity) WHERE min_quantity IS NOT NULL`, `…_subtotal (reward_id, min_subtotal) WHERE …` | duplicate thresholds are impossible; monotonic ordering is a domain assert |
| condition sibling order | `ix_promotion_condition_nodes_sibling (parent_node_id, sort_order) WHERE parent_node_id IS NOT NULL` UNIQUE | deterministic child order, no row-order dependence (§N) |
| one root per version | `ix_promotion_condition_nodes_single_root (promotion_version_id) WHERE parent_node_id IS NULL` UNIQUE | |
| composite-FK support | `ix_promotion_condition_nodes_node_depth (node_id, depth)` UNIQUE | required by the depth FK (§7.4) |
| redemption reward uniqueness | `ix_promotion_redemption_rewards_unique (redemption_id, reward_id)` UNIQUE | |
| publish duplicate detection | `ix_promotion_versions_payload_hash (payload_hash)` | also the "did this exact document already publish" query |

Deliberately **not** indexed: `promotions.name` (no prefix-search requirement yet; add a `pg_trgm` GIN
only when the admin search needs it), `promotion_rewards.percentage_rate` (nobody filters by rate),
`promotion_redemptions.idempotency_key` alone (useless without the version), `promotion_condition_nodes
(value_amount)` (money predicates are evaluator-internal, never an admin filter).

---

## 13. What we deliberately do NOT store

| Not stored | Why | Owner instead |
| --- | --- | --- |
| Base price, price books, authored/contract price | §A/§G: Promotion must not rewrite Pricing | Pricing |
| Per-quote or per-cart evaluation results | a cart estimate is a `PREVIEW` and must not become truth (§X, §BA) | recomputed by the caller |
| **Per-line** benefit and funding allocation of an accepted order | §Z/§AB/§BD: the accepted per-line snapshot is Order's. A copy here would be the second truth that returns would dispute | Order snapshot |
| The full evaluation evidence document (which condition fired, per line) | same: Order stores the accepted evidence; Promotion keeps `applied_rank` + `resolution_code` for support only | Order snapshot |
| Reward formula results (`computed_at` cached discount per promotion) | a cached outcome is a stale second engine | none — recompute |
| Customer history facts (`LifetimeOrderCount`, `LifetimeSpend`, `MembershipTier`, prior usage across promotions) | §D + §C3: Promotion reads them through `ICustomerHistoryFactsReader`; a local copy would drift and would need its own tenant scope | Party/Order projection |
| Carrier/shipping raw rates and zones | §V: "do not mutate the carrier raw rate"; Promotion stores a shipping **discount** only | Fulfillment |
| Inventory availability or gift reservations | `IGiftAvailabilityProbe` is a live read; a stored `is_available` is a phantom-gift generator | Inventory |
| Wallet/gift-card balances and credit issuance state | §BF DEFERRED; a `DeferredCredit` reward is *instructions*, executed post-order | Wallet/Payment |
| Loyalty points balances | same: the reward is a multiplier/points **instruction** | Loyalty (post-P00) |
| Any expression string, script, formula text or executable JSON | §AX / §BF.15: config must never execute code | nobody — permanently forbidden |
| Float/`real`/`double precision`/`money` columns | §P/§AV/§BF.15 | nobody |
| FX rates or pre-converted amounts | §AU: no silent conversion | Pricing/FX policy |
| Analytics counters as eligibility truth (impressions, spend counters) | §AC/§AS/§AT | Analytics (observation only) |
| Marketing copy, banner text, badge labels, translations of a promotion | §AG | Content/PageComposition |
| Approval/authorization state (`who may approve`, role names) | §AP/§AQ | SpiceDB |
| Manual admin price overrides | §M: not the same thing as a promotion | later, if ever, with its own audit |
| `tenant_id` columns | §2: isolation is database selection; a column would be a second mechanism | `CommerceContext` |
| Coupon-code plaintext in logs, and full codes in any event payload | §K: "do not log full sensitive/private coupon codes" | none — logging policy |
| Soft-deleted versions or promotions | §I/§Z: history is append-only; retirement is a state, deletion is not a feature | none |
| A `coupon_batches` aggregate, a `promotion_status_transition` table, a `promotion_audit` table | not in the kernel; audit is §AR's durability requirement and belongs to the audit store, not to a fourth lifecycle | Audit (§AR) |
| Row-level security policies | would be a second isolation mechanism and a policy-per-table maintenance burden; §2 mechanism is connection-level | none |

---

## 14. Cross-check: the 35 patterns against storage (no pattern needs a new code path)

| Pattern | Storage mechanism |
| --- | --- |
| P0-01 percentage off one offer | `predicate(target, offer)` + `reward(line_percentage_off)` |
| P0-02 percentage off a category | `predicate(target, category)` + `line_percentage_off` |
| P0-03 percentage off a brand | `predicate(target, brand)` (fact exists, `value_uuid`) |
| P0-04 seller-funded seller scope | `predicate(target, seller)` + reward `funding_seller_share = 1` |
| P0-05 fixed amount off a line | `reward(line_fixed_amount_off)` with `amount` + `currency` |
| P0-06 fixed amount off a cart | `reward(cart_fixed_amount_off)` + `predicate(money, cart_subtotal)` |
| P0-07 capped percentage | `reward.cap_amount` on the percentage kind |
| P0-08 fixed target price | `reward(line_target_price)` (`amount` = target price) |
| P0-09 quantity break | `reward(quantity_tier)` + `promotion_reward_tiers` |
| P0-10 spend tier | `reward(spend_tier)` + tiers keyed by `min_subtotal` |
| P0-11 nth item | `reward(nth_item)` + `nth_selector` + `trigger_quantity` |
| P0-12 buy X get Y same | `reward(gift_line)` + `predicate(money, quantity)` |
| P0-13 buy X get Y different | `gift_line` with `gift_variant_id` ≠ trigger selector |
| P0-14 bundle fixed price | `reward(bundle_price)` + `role='bundle_member'` rows, `bundle_completeness='all_of'` |
| P0-15 mix and match | same + `bundle_completeness='choose_n'`, `bundle_choose_n`, `required_quantity` |
| P0-16 free shipping above threshold | `predicate(money, cart_subtotal)` + `reward(shipping_discount, rate=1)` |
| P0-17 shipping scoped | `shipping_discount` + `role='shipping_target'` rows |
| P0-18 shipping partial | `shipping_discount` with `percentage_rate` or `amount` |
| P0-19 free-shipping coupon | + `promotion.coupons` + `predicate(trigger, coupon_present)` |
| P0-20 single-use coupon | coupon `max_redemptions = 1` + `usage_counters('coupon')` |
| P0-21 multi-use with total cap | coupon `max_redemptions = N` + `usage_counters('coupon')` |
| P0-22 per-customer cap | coupon `max_per_customer` + `usage_counters('customer')` |
| P0-23 first-purchase coupon | `predicate(history, first_purchase)` + `max_per_customer = 1` |
| P0-24 stackable coupon + automatic | `stacking_policy='stackable'` on both versions |
| P0-25 gift with purchase | `gift_line` + `predicate(money, cart_subtotal)` |
| P0-26 wallet credit | `reward(deferred_credit)` + `credit_destination` |
| P0-27 loyalty tier / points | `predicate(party, membership_tier)` + `reward(loyalty_points)` |
| P0-28 referral | two `reward(referral_reward)` rows with `recipient_role` |
| P0-29 co-funded | funding shares `0.5/0.5/0` on the reward |
| P0-30 platform cross-seller | `predicate(target, seller)` × n under `any` + `funding_platform_share = 1` |
| P0-31 exclusive best-of | `stacking_policy='best_of'` + `stacking_group_code` |
| P0-32 budget/quota campaign | `campaign_budgets` + version `campaign_budget_id` + `max_total_redemptions` |
| P0-33 scheduled flash | `promotions.status='scheduled'` + version `valid_from/valid_to` |
| P0-34 B2B organization | `predicate(party, organization)` + `predicate(target, seller)` |
| P0-35 payment-method conditional | `predicate(payment, payment_method)` |

Every row above is data in the tables of §5–§9. None requires a new table, a new code path, or a new
evaluator branch — which is the "configurations, not code paths" thesis of `02-PATTERN-CATALOG.md`,
checked against the schema rather than asserted.

---

## 15. Open items and unverified claims

| # | Item | Status |
| --- | --- | --- |
| 1 | Nothing in this document was executed. No connection, no `EXPLAIN`, no planner output. Index choices are argued from query shape and cardinality, not from measured plans | **unverified by execution** (as instructed) |
| 2 | `ck_promotion_condition_nodes_family_fact` / `…_family_value` are the largest expressions in the design; whether they should be split per family for readability is a code-review concern, not a semantics one | design decision |
| 3 | Whether `story`-style `tenant_id` should eventually replace per-DB isolation for SingleStore is an **architect** decision (§2.4); this design neither needs nor blocks it, because no new table carries a tenant column | open, owner-level |
| 4 | Post-placement cancellation semantics (`Committed` is terminal, §9.2) needs explicit confirmation from Returns/Settlement before implementation; the alternative (a compensating reversal state) would change the budget ledger contract | open, needs sign-off |
| 5 | Tier monotonicity and per-fact type precision are domain asserts (§7.2, §8.1), so a hand-written SQL `INSERT` can create a semi-valid draft that only publish validation rejects. Accepted: drafts are not evaluable | accepted risk |
| 6 | Published-version column immutability is not DB-enforced (no triggers, §6); it relies on a single INSERT-only write path plus `payload_hash` detectability | accepted risk, recorded |
| 7 | The backfill translation in §11.4 is a design, not a measured equivalence; step 7's shadow comparison is the evidence gate and has not been run | **unverified by execution** |
| 8 | `numeric(19,4)` headroom is arithmetic (`15` integer digits), not a load test against the largest real IRR campaign budget | unverified against production data |


---

## 16. Amendment R2 — campaign layer, funding ownership, seller scope

Added after the independent review so this document agrees with `05A-schema-reference.sql`. The DDL is
authoritative; this section names what changed and why.

| Change | Table | Reason |
| --- | --- | --- |
| `owner_kind ∈ {platform,seller,partner}` + `owner_party_id` | `promotion.campaign_budgets` | Closes SEC-01: a pool with no owner makes "may this seller spend this pool?" unexpressible. `CHECK ck_campaign_budgets_owner_shape` requires an owner identity for seller/partner pools and forbids one for platform pools |
| New table `promotion.commercial_campaigns` | — | Fix 3: the owner model is campaign → rule(s) → revision(s). A campaign carries its own owner, purpose, validity, budget and approval requirement |
| `campaign_id` (nullable, FK → `commercial_campaigns`) | `promotion.promotion_versions` | A rule may belong to a campaign or stand alone, per §2 of the owner document |
| `scope_seller_party_id` (nullable) | `promotion.promotion_versions` | Closes SEC-02 structurally: seller scope is a revision boundary, not merely an authorable predicate leaf. `NULL` means platform-wide |
| `seller_party_id` (nullable) | `promotion.promotion_redemptions` | Records which seller's line a claim was made against, so cross-seller leakage is detectable after the fact and in settlement |

Nothing in this amendment alters an existing column, so the additive-migration strategy in §11 is
unchanged: create the new table, add nullable columns (no backfill required), add the CHECKs `NOT VALID`
then `VALIDATE`, and leave existing rows default-open on `rule_schema_version = 0`.

Existing `promotion.promotions` rows become standalone draft rules with `campaign_id IS NULL` and
`scope_seller_party_id IS NULL`; that is exactly their current meaning.
