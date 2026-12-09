# Workspace Booking Platform

Phase 1 scaffolds an ASP.NET Core API and a React frontend. The API exposes a health check and the frontend renders a home page. The scaffold includes SQLite, Identity, and JWT bearer dependencies for later phases. Starting the API currently requires no connection string, credentials, or database setup.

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

Use Windows with .NET SDK 10.0.402, Node.js 22.17.0, and npm 11.8.0. Open the repository in VS Code and run these commands from the repository root in separate terminals.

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

The pinned EF Core CLI is available for later phases. From the repository root, run `dotnet tool restore --tool-manifest backend/.config/dotnet-tools.json` when needed. Run EF commands from `backend/` so the CLI can find that manifest.

## Project references

| Project | Direct references | Purpose |
| --- | --- | --- |
| Domain | None | Keeps domain code independent. |
| Application | Domain | Gives future use cases access to domain types. |
| Infrastructure | Application, Domain | Lets persistence and external services implement application contracts and map domain types. |
| API | Application, Infrastructure | Hosts HTTP endpoints and composes the application and its implementations. |
| UnitTests | Application, Domain | Tests the core layers in isolation. |
| IntegrationTests | API | Exercises the HTTP host through `WebApplicationFactory`. |
