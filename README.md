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
| `DemoUsers:Admin:Password` | `DemoUsers__Admin__Password` | `admin1@wbp.com` |
| `DemoUsers:Manager:Password` | `DemoUsers__Manager__Password` | `man111@wbp.com` |
| `DemoUsers:Employee1:Password` | `DemoUsers__Employee1__Password` | `emp1@wbp.com` |
| `DemoUsers:Employee2:Password` | `DemoUsers__Employee2__Password` | `emp2@wbp.com` |

Run the seed command from the repository root. The HTTP launch profile sets the Development environment.

```powershell
dotnet run --project backend/src/WBP.API --launch-profile http -- --seed-demo
```

The command applies pending migrations and creates or updates the four demo accounts in one transaction. It keeps the existing demo IDs, updates names and emails, and uses Identity to reset a demo password when it differs from configuration. It stops if another account owns a target email or username, or if an existing team or role assignment conflicts.

### Update hot desks in an existing demo database

Stop the local backend and run this command from the repository root:

```powershell
dotnet run --project backend/src/WBP.API --launch-profile https -- --seed-demo-desks
```

The desk-only command updates the existing SQLite database and keeps existing desk IDs, amenities and bookings. It fills each of the four demo floors with five active one-person desks, using the office and floor prefixes `COL1F`, `COL2F`, `KAN1F` and `KAN2F`. It also adds Kandy Floor 2 if it is missing. The same desk update runs as part of `--seed-demo`. Rerunning either command keeps the existing desk IDs.

### Check or recover local demo accounts

From the repository root, stop the running API before rebuilding the command or modifying demo accounts. Check that the printed database path is the one your API uses. The check reports account existence, roles, team assignments, lockout, configuration provider type, and whether the configured password matches Identity. It never prints passwords or hashes.

```powershell
dotnet run --project backend/src/WBP.API --launch-profile https -- --check-demo-accounts
```

Set the four keys in the API project's User Secrets. This PowerShell example prompts without echoing and pipes the values to the .NET CLI instead of putting them in command arguments or a workspace file. Use distinct passwords of 9 to 128 characters containing an uppercase letter, a lowercase letter, a digit, and a symbol. If you set any matching `DemoUsers__...__Password` environment variables, those override User Secrets. Use the same Windows account and database override as your API.

```powershell
$demoPasswords = @{}
try {
    foreach ($account in 'Admin', 'Manager', 'Employee1', 'Employee2') {
        $password = Read-Host "New $account demo password" -AsSecureString
        $demoPasswords["DemoUsers:${account}:Password"] = [Net.NetworkCredential]::new('', $password).Password
    }
    $demoPasswords | ConvertTo-Json -Compress | dotnet user-secrets set --project backend/src/WBP.API
} finally {
    $demoPasswords.Clear()
    Remove-Variable password -ErrorAction SilentlyContinue
}
```

Run the seed command to create or update the demo profiles, passwords and Development team assignment. Use the reset command for an explicit password reset after the profiles have been seeded. It uses Identity password resets, clears demo-account lockouts, and revokes their existing refresh sessions. The reset changes all four demo passwords together and preserves the accounts, roles, and team assignments. Run the check again, then restart the API and sign in.

```powershell
# Create or update the four demo accounts
dotnet run --project backend/src/WBP.API --launch-profile https -- --seed-demo
# Use this only when resetting existing accounts
dotnet run --project backend/src/WBP.API --launch-profile https -- --reset-demo-passwords
```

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

## Administration and resource catalog

Use the bearer token from an Admin account for writes and for user, team, and policy routes. For local testing, the development demo seed can create an Admin account. Authenticated Employee, Manager, and Admin accounts can read the booking catalog. Inactive resources are visible only to Admin accounts.

| Route under `/api/v1` | Methods | Purpose |
| --- | --- | --- |
| `/offices`, `/offices/{officeId}` | GET, POST on collection. GET, PUT, DELETE on item. | Manage office names and locations. Offices must be empty before deletion. |
| `/floors`, `/floors/{floorId}` | GET, POST on collection. GET, PUT, DELETE on item. | Manage floor numbers and office assignments. Floors with resources cannot be deleted. |
| `/resources`, `/resources/{resourceId}` | GET, POST on collection. GET, PUT on item. | Manage rooms and desks. Send the complete `amenityIds` list on a write. An empty list removes all assignments. |
| `/resources/{resourceId}/status` | PATCH | Set `isActive` to activate or deactivate a resource. Its existing bookings remain intact. |
| `/amenities`, `/amenities/{amenityId}` | GET, POST on collection. GET, PUT on item. | Manage amenities available to assign to resources. |
| `/users` | GET | List user details, roles and team assignments. |
| `/users/{userId}/role` | PUT | Set one role using `role` with Employee, Manager, or Admin. Changes revoke existing login sessions. |
| `/users/{userId}/team` | PUT | Set `teamId` to an existing team ID or explicitly send `null` to clear the assignment. |
| `/teams` | GET | List existing teams for user assignment. |
| `/booking-policy` | GET, PUT | Manage room and desk duration limits, advance days, active bookings per user, and the room capacity threshold. Manager approval applies to capacities above the threshold. |

List responses include `items`, `page`, `pageSize`, and `totalCount`. Page numbers start at 1. The default page size is 20, with a maximum of 100. Lists support `search`. Floor lists also support `officeId`, user lists support `role` and `teamId`, and resource lists support `officeId`, `floorId`, `type`, `minimumCapacity`, `amenityId`, and `isActive`. Filters can be combined. See Development Swagger for request and response schemas.

## Availability and bookings

These endpoints require a bearer access token. All times use UTC.

| Method and route | Purpose |
| --- | --- |
| `GET /api/v1/availability` | List matching active resources and free or busy intervals. |
| `POST /api/v1/bookings` | Create a booking for the signed-in user. |
| `GET /api/v1/bookings` | List the user's ongoing and upcoming Pending or Approved bookings. |
| `GET /api/v1/bookings/{bookingId}` | Read one of the user's bookings. |
| `PUT /api/v1/bookings/{bookingId}` | Change the resource or interval of a booking that has not started. |
| `POST /api/v1/bookings/{bookingId}/cancel` | Cancel a booking that has not started. |
| `GET /api/v1/bookings/history` | List the user's terminal or elapsed bookings. |

Availability takes `dateUtc` (YYYY-MM-DD), `startTimeUtc`, and `endTimeUtc` (HH:mm[:ss]) for one UTC day. Optional filters are `officeId`, `type` (Room or Desk), `minimumCapacity`, and repeated `amenityIds` parameters. A resource must have every requested amenity. Each result includes resource details and contiguous availability slots, without reservation or user identifiers. A search result is a snapshot. Booking requests check availability again before committing.

Create and update take `resourceId`, `startTimeUtc`, and `endTimeUtc`. Send ISO 8601 UTC timestamps with a `Z` suffix. The policy limits the booking duration, how far in advance it starts, and how many Pending or Approved bookings the user can still attend. Rooms above the capacity threshold begin Pending. Other bookings begin Approved. Updates recalculate the status and exclude the booking itself from conflict and active-count checks. Consecutive bookings can share an end/start boundary. Overlaps and active-limit conflicts return HTTP 409.

Both booking lists take `page`, `pageSize`, and optional `status`. Reading the owner's list, history, or an elapsed Approved booking's detail completes the applicable Approved booking and records the change once. Elapsed Pending bookings appear in history with their Pending status. Cancellation changes the status to Cancelled and releases the slot. Booking changes and their audit entries are committed together.

## Manager decisions, recurrence, notifications, and reports

| Method and route | Access and behavior |
| --- | --- |
| `PUT /api/v1/teams/{teamId}/manager` | Admin assigns a Manager who belongs to the team, or sends `managerId: null` to clear the assignment. |
| `GET /api/v1/manager/bookings` | Assigned managers list bookings for current members of the teams they manage. Supports `page`, `pageSize`, and `status`. |
| `POST /api/v1/manager/bookings/{bookingId}/decision` | Assigned manager decides a future Pending team booking. Send `decision` as 1 (Approve) or 2 (Reject), and optionally `reason`. Managers cannot decide their own bookings. |
| `POST /api/v1/bookings/recurring` | Create a weekly UTC series. Send the normal booking fields plus `occurrenceCount` from 1 to 4, subject to the configured limit. |
| `GET /api/v1/notifications` | List the caller's notifications, with pagination and an optional `isRead` filter. |
| `PATCH /api/v1/notifications/{notificationId}/read` | Mark the caller's notification as read. |
| `GET /api/v1/bookings/{bookingId}/audit` | List audit records for an owned booking. |
| `GET /api/v1/admin/bookings/{bookingId}/audit` | Admin lists audit records for any booking. |
| `GET /api/v1/admin/reports/utilization` | Admin lists utilization by office and resource type. |
| `GET /api/v1/admin/reports/most-booked-resources` | Admin ranks resources by confirmed booking count. |

Weekly occurrences are seven days apart. Each occurrence is validated and committed separately. The response includes a start and end time plus either a booking or an error for every requested occurrence. A mixed result returns HTTP 200 and the recurrence ID identifies the successfully created bookings. If every occurrence fails, the recurrence ID is null.

Booking creation, updates, cancellation, completion, and manager decisions save the actor, UTC timestamp, and previous and new values atomically with the booking. The same transaction adds an in-app notification for the owner and, for bookings awaiting approval, a notification for the assigned manager where applicable.

Audit and report lists support `page` and `pageSize`. Reports also take `startDateUtc` and `endDateUtc` (YYYY-MM-DD), with an inclusive start and exclusive end. Optional filters are `officeId`, `type`, and `search`. Both reports count Approved and Completed bookings. Utilization clips booking time to the range and divides it by calendar minutes for resources that are currently active. The ranking includes currently inactive resources so their confirmed bookings can still be counted. Both reports use the resource's current office and type.

## Frontend authentication and responsive checks

Run the API using its HTTPS launch profile after setting the JWT key and applying the migrations. In a second terminal at the repository root, export the trusted development certificate for Vite and copy the frontend environment example if no local configuration exists.

```powershell
New-Item -ItemType Directory -Force frontend/secrets | Out-Null
dotnet dev-certs https --trust --export-path frontend/secrets/localhost.pem --format PEM --no-password
if (!(Test-Path frontend/.env.local)) { Copy-Item frontend/.env.example frontend/.env.local }
npm.cmd --prefix frontend ci
npm.cmd --prefix frontend run dev
```

Open [https://localhost:5173](https://localhost:5173). The default `VITE_API_URL` is `https://localhost:7093`. Set it to the API origin if different. Vite reads `WBP_FRONTEND_TLS_CERT` and `WBP_FRONTEND_TLS_KEY` from the local configuration. Keep both origins on HTTPS with the same hostname so the existing SameSite refresh cookie works. Local environment files and exported private keys are ignored by Git.

React Router protects the workspace routes and uses the same role hierarchy as the API. The browser holds the access token in memory and restores the session with the HttpOnly cookie after a reload. Login, refresh, logout and password changes send credentials and the required CSRF header. A single shared refresh promise prevents duplicate refreshes in a tab, and Web Locks serialize refresh-cookie requests across supported same-origin tabs. Protected requests can retry once after a 401. A 403 is treated as a permissions error.

```powershell
npm.cmd --prefix frontend run typecheck
npm.cmd --prefix frontend run build
npm.cmd --prefix frontend test
npm.cmd --prefix e2e test
npm.cmd --prefix e2e run test:live
```

The default Playwright suite checks the existing home route and the Phase 6.1 layout at widths of 375, 390, 768, 1024, and 1440 pixels using mocked authentication. The live suite expects both HTTPS servers to be running and your browser to trust the localhost certificate. It registers a test account in the running API database, so use a development or isolated SQLite database. Install Chromium with `npm.cmd --prefix e2e exec -- playwright install chromium` if needed.

## Employee booking screens

Sign in as an Employee or Manager. The workspace navigation opens availability search, booking lists and history, a daily calendar, and the notification inbox. The employee dashboard shows ongoing and upcoming bookings and counts returned by the API.

Availability filters use one local date. The frontend converts the time window to UTC and uses multiple API requests when it spans more than one UTC date. Select a free interval to open the booking form. A recurring result shows the outcome of each weekly occurrence. The API checks availability and policy again when saving. Open a booking to see its status and audit history, edit it, or confirm cancellation while it remains eligible.

The calendar shows a day at a time and includes bookings spanning midnight. It loads the current and history pages from the API, which currently offers no date-filtered booking list. Notifications show the backend messages and support an unread filter and marking individual messages as read.

Phase 6.2 adds no setup beyond the [frontend HTTPS configuration](#frontend-authentication-and-responsive-checks). Apply the backend migrations and seed offices, rooms or desks, and amenities before searching. The live Playwright suite uses the Colombo demo catalog and registers a test user, so use a development database with the demo catalog or an isolated seeded SQLite database. Run `npm.cmd --prefix e2e test` for the five viewport widths and `npm.cmd --prefix e2e run test:live` for the HTTPS employee workflow.

## Manager booking screens

Open **Team workspace** for pending requests and upcoming approved bookings, **Team bookings** for the paginated team list, or **Booking approvals** to decide a request. Managers can continue using **Employee dashboard** for their personal bookings. The backend authorizes decisions using the current team assignment and booking status.

An administrator must assign the Manager account to the team and set it as that team's manager. The development demo seed assigns `man111@wbp.com` to manage Development, which includes `emp1@wbp.com` and `emp2@wbp.com`. The team list cannot distinguish a missing assignment from an assigned team with no bookings, so empty screens point users to the administrator when needed.

The manager frontend uses the existing HTTPS setup. To include the manager workflow in `npm.cmd --prefix e2e run test:live`, supply the seeded account passwords as `WBP_TEST_MANAGER_PASSWORD` and `WBP_TEST_EMPLOYEE_PASSWORD` in the test terminal. Use an isolated or development database with the demo team and Lotus meeting room. If Node needs the development certificate to make API fixture requests, set `NODE_EXTRA_CA_CERTS` to the absolute path of `frontend/secrets/localhost.pem`. The browser must trust the localhost certificate.

## Administration screens

Sign in with an Admin account and open **Administration**. The dashboard shows counts returned by the API. Offices, floors, resources, amenities, users and teams, booking policy, and utilization reports are available from the dashboard and sidebar.

Offices with floors and floors with resources cannot be deleted. Resource deactivation keeps booking history. Role changes require confirmation and end the affected user's existing sessions. Assign someone to the team with the Manager role before selecting them as that team's manager. The API prevents removal of the last administrator.

Utilization divides confirmed booked minutes by the calendar minutes of currently active resources. The backend clips Approved and Completed reservations to the selected UTC dates. The frontend adds booked and available minutes separately for each office or type before dividing them. The end date is excluded. The most-booked list also includes inactive resources. Both reports use the current office and resource type.

Use the existing HTTPS configuration. For the live Admin resource test, run the API against an isolated database with the demo catalog and Admin account, and set `WBP_TEST_ADMIN_PASSWORD` in the test terminal. Set `NODE_EXTRA_CA_CERTS` to the absolute localhost PEM path if it is needed by the Playwright API fixture. The test creates a resource, edits it, and deactivates it. Use an isolated database so test resources stay out of real data.
