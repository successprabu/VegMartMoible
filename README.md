# MySuccess VegMart

MySuccess Technologies · Modernize · Digitize · AI

VegMart is an Android application for vegetable-market businesses. The current build supports signing in, creating and editing branches, managing staff access, reviewing audit history and maintaining a searchable product catalog. The Android UI supports English and Tamil and system, light and dark appearance. The API is backed by PostgreSQL with organization and branch checks on protected operations.

## Start the API

1. Install the .NET 10 SDK and start a dedicated PostgreSQL 17 development database.
2. Set `ConnectionStrings__Market` and `Auth__SigningKey` in the API process environment. The signing key must be Base64-encoded cryptographic random bytes, at least 32 bytes. Keep both values out of version control.
3. Restore tools with `dotnet tool restore`. Review the script from `dotnet ef migrations script --idempotent --project backend/src/VegMarket.Api`. Apply the reviewed migration to the development database with `dotnet ef database update --project backend/src/VegMarket.Api`.
4. Set `Provisioning__Slug`, `Provisioning__Name`, `Provisioning__TimeZone` (for example `Asia/Kolkata`), `Provisioning__Login`, `Provisioning__OwnerName` and `Provisioning__Password` in a private shell. Run `dotnet run --project backend/src/VegMarket.Api -- --provision-organization` and clear the provisioning variables afterward.
5. Run `dotnet run --project backend/src/VegMarket.Api --urls https://localhost:7140` for local API checks. Use an HTTPS binding and certificate trusted by your Android device when connecting from the app. With `ASPNETCORE_ENVIRONMENT=Development`, OpenAPI and Swagger UI are available at `/swagger`.

## Start Android

Install Node.js 22.13+ in a release line supported by Expo SDK 58, JDK 17 and Android SDK Platform 37. Configure `ANDROID_HOME` and use the Android SDK Manager for the build tools and NDK. From `mobile`, run `npm ci`, configure `EXPO_PUBLIC_API_URL` as the HTTPS origin reachable by the device (release builds use the live API from `mobile/.env.production`; put a development API in `mobile/.env.local`), and run `npm run android`. For a test APK, run the **Android test APK** workflow in GitHub Actions and download the `mysuccess-vegmart-apk` artifact, or run `eas build -p android --profile preview` from `mobile`. Use the provisioned business code, username and password to sign in. Device networking and certificate trust must match the selected development endpoint.

On Windows, the Expo prebuild configuration asks CMake to shorten generated native object paths. [CMake object path configuration](https://cmake.org/cmake/help/latest/variable/CMAKE_OBJECT_PATH_MAX.html)

## Verify

- `dotnet test backend/tests/VegMarket.UnitTests -c Release`
- Set `VEGMARKET_TEST_DATABASE` to a dedicated disposable PostgreSQL database and run `dotnet test VegMarket.slnx -c Release`.
- From `mobile`, run `npm run typecheck`, `npm test`, and `npm run bundle`.

See the [development roadmap](DEVELOPMENT_ROADMAP.md) for remaining workflows and the [deployment guide](DEPLOYMENT_GUIDE.md) for release prerequisites.
