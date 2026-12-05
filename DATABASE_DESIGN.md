# Database design

The initial EF Core migration creates Organizations, Users, Branches, UserBranches, RefreshTokens and AuditLogs. Organization slugs are unique. Branch codes and account logins are unique within an organization. Composite foreign keys tie branch memberships to a user and branch in the same organization and bind sessions and audit actors to their organization.

Timestamps use PostgreSQL `timestamptz`. Organizations store an IANA time zone for later business-date reporting. Initial identifiers are UUIDs. The database stores a digest for each refresh token. Branch changes, account changes and their audit records commit within the same database transaction.

The product catalog migration adds ProductCategories and Products. Product codes and normalized category names are unique per organization. Products reference a category from the same organization and store a stable selling unit.

Future migrations introduce pricing, trade, stock ledger, account/payment, staffing, closing and synchronization tables. Design quantities and money with explicit NUMERIC precision when their rounding and unit rules have been confirmed. Review indexes against the module's actual predicates and transaction strategies.
