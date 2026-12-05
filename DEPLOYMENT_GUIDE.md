# Deployment guide

Deploy the API to an Azure App Service Linux environment with HTTPS Only and the default Azure HTTPS endpoint. Verify the .NET 10 runtime with `az webapp list-runtimes --os linux` when choosing the App Service stack. Provision PostgreSQL Flexible Server 17 in the chosen region, with a private network path, TLS, backup retention and monitoring. Configure production settings through managed secrets, configure trusted proxy forwarding for the deployment topology and add Application Insights before production traffic.

Use a dedicated migration identity to apply reviewed migration scripts. Back up before a schema rollout. Deploy into a pre-production slot when the selected plan supports it. Validate readiness and an authenticated smoke test before swapping. Retain the previous application artifact for rollback and plan database recovery separately for any incompatible migration.

The verification workflow publishes a framework-dependent API artifact after the backend tests pass. Run it with the .NET 10 Linux runtime using `dotnet VegMarket.Api.dll` and supply the API environment settings at deployment.

Validate the Android release build against the HTTPS backend, configure the approved package identity and upload signing key, and generate the Android App Bundle with Gradle. Prepare the store listing, privacy policy and data safety disclosures from the implemented data flows before Play Console submission.

Local ARM64 verification packages use the Android debug certificate. Supply the production HTTPS origin before building for release and use the approved Play upload key for distribution.

This directory is currently inside a parent Git worktree. GitHub runs the workflow from the repository root `.github/workflows` directory. Keep the workflow at that location when publishing VegMarket as its own repository, or adapt its paths from the parent's workflow directory.

Swagger is available in Development. On Azure, set the app setting `Swagger__Enabled` to `true` to serve the API list at `/swagger` while testing, and remove it before production traffic.

For first-time setup without a local SDK, set `Database__MigrateOnStartup=true` to apply pending migrations at startup, and set `Setup__Token` to a random value of at least 32 characters. Call `POST /api/v1/setup` with the `X-Setup-Token` header to create the first business and owner. The endpoint refuses once any business exists. Remove `Setup__Token` afterward. Turn off `Database__MigrateOnStartup` once migrations are reviewed and applied by a dedicated migration identity.
