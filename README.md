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
