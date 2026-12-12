# API specification

All routes below use `/api/v1`. Authenticated requests carry a Bearer access token. JSON enums use the names `Owner`, `Manager` and `Staff`.

| Method and route | Behavior |
| --- | --- |
| POST /auth/login | Authenticate using organization slug, login and password |
| POST /auth/refresh | Exchange the current refresh token for a rotated token pair |
| POST /auth/logout | Revoke the current session |
| GET /auth/me | Return the authenticated account and business |
| POST /auth/password | Change the signed-in account's password, given the current one, and sign out its other sessions |
| POST /setup | Create the first business and owner. Requires the `X-Setup-Token` header to match the `Setup__Token` setting (at least 32 characters). Returns 404 when no token is configured and 409 once any business exists |
| GET /branches | List branches visible to the account with edit capability |
| POST /branches | Create a branch as the owner |
| PUT /branches/{id} | Update the name and address with branch edit permission |
| GET /users?offset=0 | List up to 50 accounts as the owner |
| POST /users | Create a manager or staff account and branch grants as the owner |
| PUT /users/{id} | Replace branch grants and set account status as the owner |
| GET /audit?before={id} | List up to 50 recent branch, account and catalog actions as the owner, with a cursor for older events |
| GET /categories | List organization product categories |
| POST /categories | Create a category as the owner |
| PUT /categories/{id} | Update a category name as the owner |
| GET /products?search=&categoryId=&after= | Search and page through the organization catalog |
| POST /products | Create a product with category, code, name and selling unit as the owner |
| PUT /products/{id} | Update product name, category, active status and optional retail and wholesale prices as the owner |
| GET /parties?kind=Customer&search= | List up to 50 customers or suppliers by name, with the outstanding credit balance |
| POST /parties | Add a customer or supplier (any account with a branch) |
| PUT /parties/{id} | Update name, phone, address and active status as an owner or manager |
| POST /branches/{branchId}/purchases | Post a purchase: adds stock as FIFO layers, records payments, credit and transport charges. Optional `billedAt` (see sales) |
| GET /branches/{branchId}/purchases?before= | Page through purchases, 30 at a time, newest first |
| GET /branches/{branchId}/purchases/{id} | Purchase bill with lines and payments |
| POST /branches/{branchId}/sales | Post a sale: checks stock, takes FIFO cost, records split payments and credit. Bills made offline send `billedAt`, the device time they were made: the bill lands on that business day (up to 7 days back; today if that day is closed). Older or future times return 400 |
| GET /branches/{branchId}/sales?before= | Page through sales, 30 at a time, newest first |
| GET /branches/{branchId}/sales/{id} | Sale bill with lines, payments and (owners and managers) cost |
| GET /branches/{branchId}/stock?search=&after=&inStock=&low= | Quantity and FIFO value on hand per product, 30 per page, with the branch's prices, minimum stock and a `low` flag |
| GET /branches/{branchId}/stock/{productId}/movements?before= | Stock ledger for one product, 50 per page, newest first |
| GET /branches/{branchId}/today | Today's sales, cost, gross profit, credit, purchases, transport, stock value, sale and purchase returns and the low-stock count |
| POST /branches/{branchId}/sales/{id}/returns | Return lines of a sale by `lineNumber` and `quantity`. Goods go back into stock at the cost they left with |
| POST /branches/{branchId}/purchases/{id}/returns | Return lines of a purchase to the supplier. Takes the purchase's own batch first, then the oldest stock |
| GET /branches/{branchId}/returns?kind=SaleReturn&before= | Page through sale or purchase returns, 30 at a time, newest first |
| GET /branches/{branchId}/returns/{id} | Return with lines, refunds and the amount taken off the bill's credit |
| POST /branches/{branchId}/stock-adjustments | Owners and managers post counted quantities; the API posts the difference. Reason `Count`, `Damaged` or `Other` (needs a note) |
| PUT /branches/{branchId}/products/{productId}/settings | Owners and managers set the branch's own retail and wholesale price and minimum stock. Nulls fall back to the catalog and switch the alert off |
| POST /branches/{branchId}/settlements | Receive money from a customer or pay a supplier: `clientRequestId`, `partyId`, `payments`, optional `billId` (settled first) and `note`. Spread over the party's open bills, oldest first |
| GET /branches/{branchId}/settlements?kind=Customer&before= | Page through collections (`Customer`) or supplier payments (`Supplier`), 30 at a time, newest first |
| GET /branches/{branchId}/settlements/{id} | Receipt with payments, the bills it cleared and the party balance now |
| GET /parties/{id}/statement | Account statement: the party with its balance, the opening balance and the latest 100 bills, returns and payments with the running balance, newest first |
| GET /expense-categories | Common expense categories, then the business's own, most used first |
| POST /branches/{branchId}/expenses | Record an expense: `clientRequestId`, `category` (free text up to 60), `amount`, `mode`, `note` |
| GET /branches/{branchId}/expenses?before= | Page through expenses, 30 at a time, newest first |
| POST /branches/{branchId}/expenses/{id}/void | Owners and managers cancel a mistaken expense; it stays listed as cancelled and leaves the totals |
| POST /branches/{branchId}/wastage | Owners and managers write off stock: `clientRequestId`, `reason` (`Spoiled`, `Damaged`, `WeightLoss`, `Other` with a note), `lines` of `productId` and `quantity`. Taken at FIFO cost; more than on hand returns 409 with `shortages` |
| GET /branches/{branchId}/adjustments?before= | Page through wastage and stock counts with their products and quantities. Values are null for staff |
| GET /branches/{branchId}/closing | Today's cash figures: opening cash, cash in and out by kind, expected cash, and the closing if the day is closed (`changed` when cash moved after it) |
| POST /branches/{branchId}/closing | Close today with `countedCash`, `takenOut` and `note`. Once per branch and day (409 after that) |
| GET /transfers/branches | Every branch of the business by id, code and name, for choosing the other side of a transfer |
| POST /transfers | Ask for or send stock: `clientRequestId`, `fromBranchId`, `toBranchId`, `lines` of `productId` and `quantity`, `note`, `dispatchNow` (owners and managers of the source send at once) |
| GET /transfers/{id} | Transfer with lines (asked, sent, received, short) and, for owners and managers, cost and transit loss |
| POST /transfers/{id}/dispatch | Owners and managers of the source send `lines` of `lineNumber` and `quantity` at FIFO cost. Not enough stock returns 409 with `shortages` |
| POST /transfers/{id}/receive | The destination confirms what arrived per line (no more than was sent) and an optional `note` |
| POST /transfers/{id}/cancel | Cancel a request that has not been sent. Staff can cancel only their own |
| GET /branches/{branchId}/transfers?open=true&before= | Transfers into and out of a branch, newest first; `open` keeps those still to be sent or received |
| GET /reports/summary?from=&to=&branchId= | Totals for a period of up to 366 business days: sales, returns, gross and net profit, expenses, wastage, purchases, collections and supplier payments, sales by day, per-branch comparison, top ten products, receivable, payable and stock value. Without `branchId` it covers every branch the caller can see (owners: all). Staff get null for cost and profit figures |

Authorization is checked against current API state. Out-of-scope branch writes return 404. Invalid input returns a validation problem. Duplicate identifiers return 409. The API exposes unauthenticated `/health/live` and `/health/ready` endpoints.

Trade routes accept a branch the account is assigned to (owners: any branch of the business) and return 404 otherwise. Each bill carries a `clientRequestId` the app creates once per bill and reuses on retry: a repeat returns the bill already posted with 200 instead of posting again, and reusing it for another branch returns 409. Lines take `quantity` (up to 3 decimals), `rate` and `discount` (up to 2 decimals). Payments take one entry per mode (`Cash`, `Upi`, `Card`, `Bank`) and cannot exceed the total. An unpaid balance needs a customer or supplier. A sale that asks for more than the branch holds returns 409 with a `shortages` list of `productId`, `requested` and `available`. A busy branch (database deadlock) returns 503 and the app can retry with the same request id. Staff accounts receive `null` for stock value, cost of goods and gross profit. Bill numbers run per branch as `S-00001` and `P-00001`.

Assigned managers and staff can read active catalog entries. Owners can read inactive products as well. Product pages contain up to 30 entries and a `nextAfter` cursor. Use the returned cursor with the same filters to load the next page.

Returns take `clientRequestId`, `lines` and `payments` (what is paid back now). The return total is each line's share of its posted amount, proportional and rounded to paise, with the return that takes the last of a line taking whatever is left. Whatever is not paid back comes off what is still owed on the bill (`outstanding` on the bill) and cannot exceed it, so a fully paid bill needs the whole return paid back. Asking for more than is left on a line returns 409 with a `lines` list of `lineNumber` and `returnable`; a purchase return that would take stock below zero returns 409 with `shortages`. Bills now carry `outstanding`, `returns` and, per line, `lineNumber`, `returned` and `returnedAmount`. Return numbers run per branch as `SR-00001` and `PR-00001`, stock counts as `A-00001`.

Collections and supplier payments cannot exceed what the party owes across all branches (400 otherwise), so a balance never goes below zero. Naming a `billId` that owes nothing returns 400. Retries with the same `clientRequestId` return the settlement already posted. Bills now carry `settledLater` (paid through collections or supplier payments) and `outstanding` is net of returns and those payments; a return on a bill can only take credit off what is still outstanding. `/today` adds `collections` and `supplierPayments`. Numbers run per branch as `RC-00001` (received) and `PY-00001` (paid).

`/today` adds `expenses` (not cancelled, without purchase transport), `wastage` (value lost to wastage and stock counts, at cost), `netProfit` (gross profit less expenses, transport and wastage) and `closed`. Staff get null for wastage and net profit. Expense numbers run per branch as `E-00001`; wastage shares the stock count numbers (`A-00001`).

Transfer steps lock the transfer row, so repeating a step that already happened returns the transfer as it is, and a step that no longer fits its status (receiving a request that was not sent, cancelling one that was sent) returns 409. Transfer numbers run per source branch as `T-00001`. Stock ledgers show `TransferOut` and `TransferIn` movements. `/today` wastage includes transit shortages received at the branch that day.
