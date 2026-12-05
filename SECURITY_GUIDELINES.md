# Security guidelines

Use HTTPS end to end and validate database TLS in deployed environments. Keep access tokens in app memory and refresh tokens in Android Keystore-backed storage. Use short-lived signed access tokens, hashed refresh tokens, atomic rotation and server-side session checks. The server applies account, organization and branch controls on protected actions.

Use a cryptographically random signing key, private database connectivity, least-privilege database roles and managed secrets. Keep sensitive-data logging disabled. Restrict access to database backups, production diagnostics and signing material. Review login throttling and proxy forwarding with real App Service traffic before release.

The foundation audits branch and account mutations. Production readiness also requires monitoring, backup restore exercises, dependency review, local business-data encryption when SQLite is introduced, and security review of the release build.
