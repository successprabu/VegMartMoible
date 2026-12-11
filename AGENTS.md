# VegMarket contributor instructions

Keep Android workflows in the React Native application and business rules in the ASP.NET Core API. Follow the module and dependency boundaries in [ARCHITECTURE.md](ARCHITECTURE.md).

Before starting a feature, trace roles, tenant and branch scope, online and offline behavior, transaction boundaries, validation, UI states, and regression tests. Keep API contracts and the relevant project documentation current.

Scope every database query to the authenticated organization and, where applicable, to an authorized branch. Never trust tenant IDs or role information supplied by the app. Use decimal arithmetic and immutable historical prices and costs. Correct posted inventory and financial entries with linked reversals. Test concurrent posting and replay against PostgreSQL.

Keep secrets and signing material out of source control. The API applies pending migrations at startup on every deploy to main, so a merged migration reaches production on its own: say so in the pull request, keep it additive where possible, and review its script (`dotnet ef migrations script --idempotent`) before merging. Obtain explicit permission before modifying production data or provisioning paid services. Run relevant checks before calling a module complete and report checks that could not run.
