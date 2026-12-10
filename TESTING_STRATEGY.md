# Testing strategy

The backend suite contains validator tests and PostgreSQL-backed API tests for tenant isolation, branch grants, duplicate branch codes, account deactivation, concurrent refresh rotation, catalog search and product visibility. Trade tests cover FIFO cost across layers with discounts, exact release of a layer's value over partial sales, idempotent retry, request ids reused across branches, oversell rejection, credit rules, concurrent sales racing for the same stock, branch and tenant scope, and cost hiding for staff. Integration tests use a new schema inside the explicitly configured disposable test database.

On Android, type-check, run component tests and export a production bundle. Test sign-in, business switching by reauthentication, branch selection, account creation, grant updates and sign-out on Android hardware with a trusted HTTPS endpoint. Include English and Tamil, dark mode, text scaling and keyboard input in the device run.

Later modules require concurrent stock posting, idempotent retry, delayed synchronization, returns with original costing, split payment allocation and daily cash reconciliation tests. Run workflow and performance suites against representative PostgreSQL data and device/network profiles before release.
