# Workspace Booking Platform

The ASP.NET Core API exposes a health check and the React frontend renders a home page. The backend database foundation uses EF Core, SQLite, and ASP.NET Core Identity.

## Repository layout

```text
backend/
  WBP.sln
  .config/dotnet-tools.json
  src/
    WBP.API/
    WBP.Application/
    WBP.Domain/
    WBP.Infrastructure/
  tests/
    WBP.UnitTests/
    WBP.IntegrationTests/
frontend/
e2e/
docs/
postman/
.github/workflows/
```

## Run locally

Use Windows with a serviced .NET 10 SDK (10.0.405 or later in the 10.0.4xx line), patched .NET and ASP.NET Core 10 runtimes (10.0.16 or later), Node.js 22.17.0, and npm 11.8.0. Open the repository in VS Code and run these commands from the repository root in separate terminals.

**Backend**

Configure the JWT signing key under Authentication and apply the database migrations before using the auth endpoints.

```powershell
dotnet run --project backend/src/WBP.API --launch-profile https
```

The health check is at [localhost:7093/health](https://localhost:7093/health).

**Frontend**

```powershell
npm.cmd --prefix frontend ci
npm.cmd --prefix frontend run dev
```

Vite prints the frontend address, usually [localhost:5173](http://localhost:5173). The commands use `npm.cmd` so they work in PowerShell with script execution disabled.

## Build and test

```powershell
dotnet build backend/WBP.sln
dotnet test backend/WBP.sln --no-build
npm.cmd --prefix frontend ci
npm.cmd --prefix frontend run build
npm.cmd --prefix frontend test
npm.cmd --prefix e2e ci
npm.cmd --prefix e2e exec -- playwright install chromium
npm.cmd --prefix e2e test
```

Playwright starts its own frontend instance on port 4173.

## Database setup

From the repository root, restore the pinned EF Core CLI, then apply the migration from the backend directory.

```powershell
dotnet tool restore --tool-manifest backend/.config/dotnet-tools.json
Push-Location backend
dotnet ef database update --project src/WBP.Infrastructure --startup-project src/WBP.API
Pop-Location
```

The default SQLite file is `backend/src/WBP.API/wbp.db`. Set `ConnectionStrings__DefaultConnection` to use a different file. The initial migration installs the schema, reservation triggers, and seed catalog and policy. If a future migration rebuilds the Bookings table, recreate both triggers in that migration.

To create the four demo Identity accounts, set the following keys in API user secrets or supply the corresponding environment variables. Use a distinct strong password per account.

| User secrets key | Environment variable | Username |
| --- | --- | --- |
| `DemoUsers:Admin:Password` | `DemoUsers__Admin__Password` | `admin@wbp.example` |
| `DemoUsers:Manager:Password` | `DemoUsers__Manager__Password` | `manager@wbp.example` |
| `DemoUsers:Employee1:Password` | `DemoUsers__Employee1__Password` | `employee1@wbp.example` |
| `DemoUsers:Employee2:Password` | `DemoUsers__Employee2__Password` | `employee2@wbp.example` |

Run the seed command from the repository root. The HTTP launch profile sets the Development environment.

```powershell
dotnet run --project backend/src/WBP.API --launch-profile http -- --seed-demo
```

The command applies pending migrations, creates missing demo accounts and role assignments in one transaction, and exits. Existing account passwords and policy settings are preserved on reruns.

## Project references

| Project | Direct references | Purpose |
| --- | --- | --- |
| Domain | None | Keeps domain code independent. |
| Application | Domain | Gives future use cases access to domain types. |
| Infrastructure | Application, Domain | Lets persistence and external services implement application contracts and map domain types. |
| API | Application, Infrastructure | Hosts HTTP endpoints and composes the application and its implementations. |
| UnitTests | Application, Domain | Tests the core layers in isolation. |
| IntegrationTests | API | Exercises the HTTP host through `WebApplicationFactory`. |

## Authentication

Set a high-entropy JWT signing key before starting the API. The API validates its JWT configuration at startup. From the repository root, generate a development key and store it in API user secrets without printing it.

```powershell
$wbpSigningBytes = New-Object byte[] 32
$wbpRandom = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $wbpRandom.GetBytes($wbpSigningBytes)
    dotnet user-secrets set "Jwt:SigningKey" ([Convert]::ToBase64String($wbpSigningBytes)) --project backend/src/WBP.API
} finally {
    $wbpRandom.Dispose()
    Remove-Variable wbpSigningBytes, wbpRandom
}
dotnet dev-certs https --trust
dotnet run --project backend/src/WBP.API --launch-profile https
```

Apply the database migrations before using the auth endpoints. For deployed environments, provide `Jwt__SigningKey` through protected configuration. The default issuer and audience are `WBP.API` and `WBP.Client`. Override them with `Jwt__Issuer` and `Jwt__Audience` when needed. Use a different signing key in each environment.

All endpoints are POSTs under `/api/v1/auth`.

| Endpoint | Request | Success |
| --- | --- | --- |
| `register` | JSON with `fullName`, `email`, and `password` | 201. The server assigns Employee. |
| `login` | JSON with `email` and `password`, plus `X-WBP-CSRF: 1` | 200 with an access token and a refresh cookie. |
| `refresh` | Refresh cookie and `X-WBP-CSRF: 1` | 200 with a new access token and refresh cookie. |
| `logout` | Refresh cookie and `X-WBP-CSRF: 1` | 204. The refresh session is revoked and the cookie is cleared. |
| `change-password` | Bearer access token and JSON with `currentPassword` and `newPassword` | 204. All refresh sessions and previously issued access tokens are invalidated. |

Use `Authorization: Bearer <accessToken>` on protected requests. Access tokens expire in 15 minutes. Logout revokes refresh and the existing access token can run until expiry. Refresh cookies expire after 7 days and each successful refresh rotates the cookie. Serialise refresh requests in a browser session. Reuse of an unexpired rotated token revokes all refresh sessions for the account.

The cookie is HttpOnly, Secure and SameSite=Strict. Use HTTPS on the same site for browser flows, such as Swagger at the API's HTTPS URL followed by `/swagger`, or a local frontend at `https://localhost:5173` using `credentials: 'include'` for requests that use the cookie. Development CORS allows the explicit localhost React origins in `appsettings.Development.json`. Configure deployment origins with `Cors__AllowedOrigins__0` and additional numbered entries as needed. The custom CSRF header forces cross-origin browsers to pass a CORS preflight before sending a cookie-based request.

The `EmployeeAccess`, `ManagerAccess` and `AdminAccess` policies allow Employee and above, Manager and above, and Admin only, respectively.
