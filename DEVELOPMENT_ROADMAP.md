# Development roadmap

| Phase | Scope | Acceptance evidence |
| --- | --- | --- |
| 1. Foundation | Android UI, authentication, tenant isolation, branches and user management | Android release build and PostgreSQL-backed login, role, branch and session tests |
| 2. Core operations | Catalog, suppliers, customers, purchases, sales, billing and stock | Verified posting, returns, FIFO, invoice sharing and concurrent sale tests |
| 3. Additional operations | Transfers, wastage, expenses, payments, staff and daily closing | Reconciled ledger and all state transitions tested |
| 4. Connected operations | Dashboard, reports, synchronization, notifications and localization coverage | Offline replay and conflict tests, filtered report exports and language checks |
| 5. Release | Performance, security and acceptance validation, Azure rollout and Google Play | Representative release measurements, signed bundle, approved listing and deployment validation |

Start with authenticated branch administration as a vertical slice. Provision the first tenant through an operator command, enforce account status and branch grants on the API, and expose the branch workflow in Android. Exercise cross-tenant reads, concurrent refresh, revocation, input boundaries and error states before expanding into transaction posting.

Begin core operations with the organization catalog. Owners maintain categories and product master records. Accounts with a branch assignment can browse active products. Validate catalog identifiers, tenant-qualified category references and selling units at the API. Keep catalog product identifiers and base units stable for future stock and pricing references. Verify cross-tenant category assignment, inactive-product visibility and search before integrating trade posting.
