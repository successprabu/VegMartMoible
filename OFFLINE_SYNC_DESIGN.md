# Offline synchronization design

Offline trade is scheduled after the server posting contracts exist. Persist authorized master data, stock snapshots and an outbox in SQLite. Commit each draft or queued transaction and its idempotency key locally in one SQLite transaction. Scope all local records to organization, user and branch, and encrypt business data at rest.

Use incremental server cursors and persisted retry state. Retry transport failures with bounded exponential backoff. A conclusive rejection, such as a stale stock conflict, stays visible for operator resolution. Keep the original payload and use explicit correction or cancellation. Cross-branch dispatch, receipts, approvals and consolidated reporting require synchronized server state.

Sale and purchase posting already takes a client-generated request id and returns the original bill on replay, which the outbox will reuse. A stale-stock rejection returns 409 with the shortage per product.

The current Android build uses Keystore-backed storage for the refresh token and device settings. Its business administration workflows use the online API.
