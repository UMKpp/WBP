# Workspace Booking Platform

Workspace Booking Platform (WBP) is a web application for reserving meeting rooms and hot desks. It includes employee booking tools, manager approvals, and administration of the workspace catalog and booking policy.

## User roles

| Role | Responsibilities |
| --- | --- |
| Employee | Search availability, book a room or desk, manage personal bookings, and view the monthly calendar and notifications. |
| Manager | Use the employee tools, view team bookings, and approve or reject eligible team requests. Rejection requires a reason. Managers cannot decide on their own bookings. |
| Admin | Manage offices, floors, resources, amenities, users, and booking settings. View upcoming bookings and utilization reports. |

New registrations receive the Employee role and join the existing Development team.

## Main features

- Availability search by office, resource type, date, time, capacity, and amenities.
- One-time and weekly recurring bookings, with a separate result for each occurrence.
- Booking edits, cancellation, audit history, and an in-app notification inbox.
- A monthly calendar in **My bookings** that includes past, current, and upcoming bookings.
- Configurable booking limits and manager approval for rooms above the configured capacity threshold.
- SQLite overlap prevention for Pending and Approved bookings on the same resource. Back-to-back bookings are allowed.

## Technology and architecture

| Area | Technologies |
| --- | --- |
| Backend | C#, .NET 10, ASP.NET Core Web API, ASP.NET Core Identity, JWT, EF Core 10, SQLite, Swagger |
| Frontend | React 19, TypeScript, Vite, Bootstrap 5, React Router, TanStack Query, React Hook Form, Zod |
| Testing | MSTest, Moq, ASP.NET Core test host, Vitest, Testing Library, Playwright |

| Clean Architecture layer | Purpose |
| --- | --- |
| `WBP.Domain` | Entities and enums. It has no project dependencies. |
| `WBP.Application` | Booking rules, use cases, and contracts. It depends on Domain. |
| `WBP.Infrastructure` | EF Core, SQLite, Identity, and implementations of application contracts. |
| `WBP.API` | HTTP endpoints, authorization, validation responses, and dependency injection. |

### Main folders

```text
backend/
  WBP.sln
  .config/dotnet-tools.json
  src/
    WBP.Domain/
    WBP.Application/
    WBP.Infrastructure/Persistence/Migrations/
    WBP.API/
  tests/
    WBP.UnitTests/
    WBP.IntegrationTests/
frontend/
  src/                React pages, components, services, and test setup
e2e/                  Playwright configuration and test directories
docs/                 Project documentation directory
postman/              Postman collection directory
.github/workflows/    GitHub Actions configuration directory
```

## Local setup

### Prerequisites

- A current .NET 10 SDK and supported .NET and ASP.NET Core 10 runtimes.
- Node.js 22.12 or later in the 22.x line, or Node.js 24 or later, with npm.
- PowerShell for the commands below. Run them from the repository root unless shown otherwise.
- SQLite runs within the API and needs no separate server. A trusted localhost development certificate is needed only for the HTTPS setup.

### 1. Configure the backend

Generate a local signing key and store it in the API project's User Secrets.

```powershell
$wbpSigningBytes = New-Object byte[] 32
$wbpRandom = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $wbpRandom.GetBytes($wbpSigningBytes)
    @{ 'Jwt:SigningKey' = [Convert]::ToBase64String($wbpSigningBytes) } |
        ConvertTo-Json -Compress |
        dotnet user-secrets set --project backend/src/WBP.API
} finally {
    $wbpRandom.Dispose()
    Remove-Variable wbpSigningBytes, wbpRandom
}

```

The default JWT issuer is `WBP.API` and the audience is `WBP.Client`. Use `Jwt__SigningKey` in the environment when configuring the key outside development.

### 2. Apply database migrations

The default connection string is `Data Source=wbp.db`. The API uses `backend/src/WBP.API/wbp.db` by default. Override it with `ConnectionStrings__DefaultConnection` to use a separate SQLite file.

```powershell
dotnet tool restore --tool-manifest backend/.config/dotnet-tools.json
Push-Location backend
dotnet ef database update --project src/WBP.Infrastructure --startup-project src/WBP.API
Pop-Location
```

The initial migration creates the tables, overlap triggers, demo catalog, and default booking policy. Use the migration history in `WBP.Infrastructure/Persistence/Migrations` when updating an existing database.

### 3. Set up demo accounts

Set a distinct password for each account in User Secrets. Each password must be 9 to 128 characters and include an uppercase letter, a lowercase letter, a number, and a symbol.

| Account | Sign-in email | User Secrets key |
| --- | --- | --- |
| Admin | `admin1@wbp.com` | `DemoUsers:Admin:Password` |
| Manager | `man111@wbp.com` | `DemoUsers:Manager:Password` |
| Employee 1 | `emp1@wbp.com` | `DemoUsers:Employee1:Password` |
| Employee 2 | `emp2@wbp.com` | `DemoUsers:Employee2:Password` |

The following command block prompts for passwords without displaying them. Environment variable equivalents use double underscores, for example `DemoUsers__Admin__Password`.

```powershell
$wbpDemoPasswords = @{}
try {
    foreach ($account in 'Admin', 'Manager', 'Employee1', 'Employee2') {
        $password = Read-Host "Password for $account" -AsSecureString
        $wbpDemoPasswords["DemoUsers:${account}:Password"] = [Net.NetworkCredential]::new('', $password).Password
    }
    $wbpDemoPasswords | ConvertTo-Json -Compress |
        dotnet user-secrets set --project backend/src/WBP.API
} finally {
    $wbpDemoPasswords.Clear()
    Remove-Variable password, wbpDemoPasswords -ErrorAction SilentlyContinue
}

dotnet run --project backend/src/WBP.API --launch-profile https -- --seed-demo
```

The Development-only seed applies pending migrations, configures the four accounts, and fills the demo floors with hot desks. To check the accounts, use `--check-demo-accounts` in place of `--seed-demo`. To reset existing demo passwords and revoke their refresh sessions, use `--reset-demo-passwords`. Stop the API before running these commands against its database.

### 4. Run the API and frontend

For local HTTP, start the backend in one terminal.

```powershell
dotnet run --project backend/src/WBP.API --launch-profile http
```

In a second terminal, start Vite. Keep the TLS certificate and key settings empty for this session.

```powershell
$env:VITE_API_URL = 'http://localhost:5297'
$env:WBP_FRONTEND_TLS_CERT = ''
$env:WBP_FRONTEND_TLS_KEY = ''
npm.cmd --prefix frontend ci
npm.cmd --prefix frontend run dev
```

Open [the local frontend](http://localhost:5173). Use the same loopback hostname for both services.

For local HTTPS, start the backend in one terminal.

```powershell
dotnet dev-certs https --trust
dotnet run --project backend/src/WBP.API --launch-profile https
```

In a second terminal, export the development certificate for Vite and start the frontend.

```powershell
New-Item -ItemType Directory -Force frontend/secrets | Out-Null
dotnet dev-certs https --trust --export-path frontend/secrets/localhost.pem --format PEM --no-password
if (!(Test-Path frontend/.env.local)) {
    Copy-Item frontend/.env.example frontend/.env.local
}
npm.cmd --prefix frontend ci
npm.cmd --prefix frontend run dev
```

- Open the [frontend](https://localhost:5173) and check the [API health endpoint](https://localhost:7093/health).
- `frontend/.env.example` defines `VITE_API_URL`, `WBP_FRONTEND_TLS_CERT`, and `WBP_FRONTEND_TLS_KEY`. Keep both services on HTTPS with the same hostname for the refresh cookie.
- Development CORS origins are configured in `backend/src/WBP.API/appsettings.Development.json`. Keep local credentials and private keys out of Git.

## Build and test

```powershell
dotnet build backend/WBP.sln
dotnet test backend/WBP.sln --no-build
npm.cmd --prefix frontend run typecheck
npm.cmd --prefix frontend run build
npm.cmd --prefix frontend test
npm.cmd --prefix e2e ci
npm.cmd --prefix e2e exec -- playwright install chromium
npm.cmd --prefix e2e test
```

- MSTest projects are under `backend/tests`. Vitest reads `frontend/src/tests`.
- Playwright starts Vite on port 14173 and the API on port 17093 over loopback HTTP. It seeds and removes its own temporary SQLite database. Both ports must be free.

## API and project documentation

Open [Swagger UI](https://localhost:7093/swagger) with the API running in Development for method details, request schemas, and responses. Protected requests use a bearer access token. Login, refresh, and logout use the `X-WBP-CSRF: 1` header for refresh-cookie operations.

| Route under `/api/v1` | Purpose |
| --- | --- |
| `/auth` | Registration, login, token refresh, logout, and password change |
| `/availability` | Free and occupied intervals for matching resources |
| `/bookings` and `/bookings/history` | Personal bookings and history, including data used by the calendar |
| `/bookings/recurring` and `/bookings/{bookingId}/audit` | Weekly series creation and booking audit history |
| `/manager/bookings` | Team bookings and manager decisions |
| `/notifications` | Personal notifications and read status |
| `/offices`, `/floors`, `/resources`, and `/amenities` | Workspace catalog reads and Admin management |
| `/users` and `/teams` | Admin user and team APIs. The Admin UI exposes user management. |
| `/booking-policy` | Signed-in users can read booking limits. Admins can update them. |
| `/admin/bookings/upcoming` and `/admin/reports` | Admin dashboard bookings, utilization, and most-booked resources |

The API uses UTC for booking timestamps. The frontend displays booking dates and times in the user's local time. The `docs/` and `postman/` directories are placeholders for additional project documentation and collections.
