# Offline synchronization design

## What works offline today

Sales and purchase bills. Everything else (returns, payments, expenses, wastage, transfers, closing, administration) needs a connection, because it depends on balances that other phones change.

- **Opening the app.** The signed-in profile is kept in Keystore-backed secure storage. If the refresh call cannot reach the server, the app opens with that profile and gets a new access token on the first request that does.
- **Last seen data.** The TanStack Query cache (branches, products, stock, bills, today's totals) is saved to one JSON file in the app's private documents folder at most once a second, kept for 7 days and removed when the session ends. Screens show this data while requests fail.
- **Products for billing.** When the Sales or Purchase tab opens, the app loads every product of the working branch with its stock (up to 40 pages) and keeps it in that cache. If the product search cannot reach the server, the picker searches this list instead and says so.
- **Outbox.** A bill whose request gets no answer (no network, or no reply within 15 seconds) is saved to an outbox file with its client request id, the request body, the time it was made (`billedAt`) and its lines. Each entry belongs to one organization and one user and syncs only for them. Stock shown on the phone subtracts waiting sales and adds waiting purchases.
- **Sync.** Waiting bills are sent one at a time, oldest first: when the app opens, when it returns to the foreground, every 30 seconds while any wait, and on "Send now". A network failure stops the run and leaves the rest waiting. Because the request id is reused, a bill that did reach the server the first time is returned, not posted again.
- **Rejections.** A conclusive answer (for example 409 not enough stock, or 400) marks the entry "Not sent" with the reason and the shortage per product. The operator can retry it after fixing the cause (for example recording a purchase) or discard it after confirming. Entries are never edited in place.
- **Business day.** The server posts a bill with `billedAt` on the business day it was made, up to 7 days back. If that day's cash is already closed, the bill joins today because the closing has counted the drawer. Older or future times are rejected with 400.

## Differences from the original plan

The plan named SQLite with encryption at rest. The outbox and cache are small JSON files in app-private storage instead, which needed no new native module. They rely on Android's per-app sandbox and file-based encryption, not app-level encryption. Move to SQLite (expo-sqlite) with an encrypted key if the outbox needs queries, larger catalogs, or encryption beyond the device's.

Signing out keeps waiting bills on the phone (the confirmation says so) and they sync the next time the same user signs in.
