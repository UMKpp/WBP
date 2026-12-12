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

```powershell
dotnet run --project backend/src/WBP.API --launch-profile http
```

The health check is at [localhost:5297/health](http://localhost:5297/health).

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
