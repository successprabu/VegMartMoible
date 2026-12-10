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
| POST /branches/{branchId}/purchases | Post a purchase: adds stock as FIFO layers, records payments, credit and transport charges |
| GET /branches/{branchId}/purchases?before= | Page through purchases, 30 at a time, newest first |
| GET /branches/{branchId}/purchases/{id} | Purchase bill with lines and payments |
| POST /branches/{branchId}/sales | Post a sale: checks stock, takes FIFO cost, records split payments and credit |
| GET /branches/{branchId}/sales?before= | Page through sales, 30 at a time, newest first |
| GET /branches/{branchId}/sales/{id} | Sale bill with lines, payments and (owners and managers) cost |
| GET /branches/{branchId}/stock?search=&after=&inStock= | Quantity and FIFO value on hand per product, 30 per page |
| GET /branches/{branchId}/stock/{productId}/movements?before= | Stock ledger for one product, 50 per page, newest first |
| GET /branches/{branchId}/today | Today's sales, cost, gross profit, credit, purchases, transport and stock value |

Authorization is checked against current API state. Out-of-scope branch writes return 404. Invalid input returns a validation problem. Duplicate identifiers return 409. The API exposes unauthenticated `/health/live` and `/health/ready` endpoints.

Trade routes accept a branch the account is assigned to (owners: any branch of the business) and return 404 otherwise. Each bill carries a `clientRequestId` the app creates once per bill and reuses on retry: a repeat returns the bill already posted with 200 instead of posting again, and reusing it for another branch returns 409. Lines take `quantity` (up to 3 decimals), `rate` and `discount` (up to 2 decimals). Payments take one entry per mode (`Cash`, `Upi`, `Card`, `Bank`) and cannot exceed the total. An unpaid balance needs a customer or supplier. A sale that asks for more than the branch holds returns 409 with a `shortages` list of `productId`, `requested` and `available`. A busy branch (database deadlock) returns 503 and the app can retry with the same request id. Staff accounts receive `null` for stock value, cost of goods and gross profit. Bill numbers run per branch as `S-00001` and `P-00001`.

Assigned managers and staff can read active catalog entries. Owners can read inactive products as well. Product pages contain up to 30 entries and a `nextAfter` cursor. Use the returned cursor with the same filters to load the next page.
