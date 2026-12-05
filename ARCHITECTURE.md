# Architecture

VegMarket is an Android client backed by an ASP.NET Core 10 modular monolith and PostgreSQL. The Android build uses React Native 0.88 through Expo SDK 58 for its native project configuration and Android Keystore integration. The API is the sole authority for tenant isolation and authorization and will own stock posting and financial totals. [Expo SDK 58 compatibility](https://docs.expo.dev/versions/v58.0.0/)

| Layer | Responsibility |
| --- | --- |
| Domain | Business entities, stock costing and ledger rules |
| Application | Use cases, validation, contracts and authorization decisions |
| Persistence | EF Core mappings, migrations and PostgreSQL transactions |
| Infrastructure | Token issuance and external service integrations |
| API | HTTP routing, authentication, error handling and composition |

Phase 1 establishes organization provisioning, session rotation, branches and branch-specific feature access before posting any financial data. The Android app starts with localized authentication, branch selection, tab navigation and business settings. Branch and account administration use the same API as the mobile client.

Azure PostgreSQL Flexible Server supports PostgreSQL 17. Target that major for development and production to reduce version differences, and validate the runtime and region when provisioning. [Azure supported PostgreSQL versions](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-supported-versions)

Each operation gets its organization, user and session from authenticated server-side state. Branch access is evaluated per request. Use an organization-qualified foreign key wherever one tenant-owned record references another.
