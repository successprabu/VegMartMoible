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
| PUT /products/{id} | Update product name, category and active status as the owner |

Authorization is checked against current API state. Out-of-scope branch writes return 404. Invalid input returns a validation problem. Duplicate identifiers return 409. The API exposes unauthenticated `/health/live` and `/health/ready` endpoints.

Assigned managers and staff can read active catalog entries. Owners can read inactive products as well. Product pages contain up to 30 entries and a `nextAfter` cursor. Use the returned cursor with the same filters to load the next page.
