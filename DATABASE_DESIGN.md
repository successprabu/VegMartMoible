# Database design

The initial EF Core migration creates Organizations, Users, Branches, UserBranches, RefreshTokens and AuditLogs. Organization slugs are unique. Branch codes and account logins are unique within an organization. Composite foreign keys tie branch memberships to a user and branch in the same organization and bind sessions and audit actors to their organization.

Timestamps use PostgreSQL `timestamptz`. Organizations store an IANA time zone for later business-date reporting. Initial identifiers are UUIDs. The database stores a digest for each refresh token. Branch changes, account changes and their audit records commit within the same database transaction.

The product catalog migration adds ProductCategories and Products. Product codes and normalized category names are unique per organization. Products reference a category from the same organization and store a stable selling unit.

The trade and stock migration adds optional retail and wholesale prices to Products, and the tables Parties, DocumentCounters, Purchases, PurchaseLines, PurchasePayments, Sales, SaleLines, SalePayments, StockBalances, StockLayers and StockMovements. Quantities are `numeric(12,3)` (balances and ledger `numeric(14,3)`), rates `numeric(12,2)` and money `numeric(14,2)` or `numeric(16,2)`. Check constraints keep quantities positive, balances and layers non-negative, and each bill's balance equal to its total less payments. Every reference is organization-qualified. A unique index on (organization, ClientRequestId) makes bill posting idempotent, and (organization, branch, number) keeps bill numbers unique.

Posting runs in one transaction. It inserts any missing StockBalances rows, then locks the bill's rows with `SELECT … FOR UPDATE` in product order. Concurrent bills for the same products queue instead of overselling, and the fixed order avoids deadlocks. Bill numbers come from an `INSERT … ON CONFLICT DO UPDATE … RETURNING` on DocumentCounters inside the same transaction, so a rolled-back bill does not consume a number. A partial index on open StockLayers (`RemainingQuantity > 0`) by branch, product and age serves FIFO. StockMovements has a bigint identity key, which is used as the ledger cursor.

Future migrations introduce account/payment, staffing, closing and synchronization tables. Design quantities and money with explicit NUMERIC precision when their rounding and unit rules have been confirmed. Review indexes against the module's actual predicates and transaction strategies.
