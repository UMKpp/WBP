# WBP API Contract

The development API base URL is `https://localhost:7093/api/v1`. All routes in the tables are relative to that base URL. The URL prefix identifies API version 1. Swagger is available at `/swagger` in Development. The health check is `GET /health` at the API origin and returns a plain-text health status.

## Shared conventions

| Access label | Allowed callers |
| --- | --- |
| Public | No access token required. Refresh and logout use the refresh cookie as described below. |
| Signed in | Employee, Manager, or Admin |
| Manager access | Manager or Admin. Team scope and booking eligibility are checked separately. |
| Admin | Admin only |

- Send `Authorization: Bearer <accessToken>` on protected routes. Access tokens expire in 15 minutes.
- Login returns the access token in JSON and sets the `__Secure-WbpRefresh` cookie. The cookie is Secure, HttpOnly, SameSite Strict, scoped to `/api/v1/auth`, and expires after seven days. Send credentials and `X-WBP-CSRF: 1` for login, refresh, and logout. Refresh rotates the cookie and issues a new access token.
- Send JSON bodies with `Content-Type: application/json`. IDs are GUID strings. Use ISO 8601 UTC timestamps with a `Z` suffix for booking writes. Date-only values use `YYYY-MM-DD`.
- **Page** in the tables means a JSON object with `items`, `page`, `pageSize`, and `totalCount`. The defaults are page 1 and 20 items. Page size is limited to 1–100. **Paging** means the optional `page` and `pageSize` query parameters.
- **No body** in the response column means the response has no JSON payload. Protected routes can also return **401** for missing or invalid authentication and **403** for insufficient permission. Those shared codes are omitted from individual protected rows unless the endpoint has additional handling.
- Errors use ProblemDetails. Field validation can include an `errors` object keyed by field. Rule violations generally return **400**, unavailable or out-of-scope records **404**, and conflicts **409**.

```json
{
  "title": "The resource is already booked during the requested period.",
  "status": 409
}
```

Resource type values are `1` Room and `2` Desk. Booking statuses are `1` Pending, `2` Approved, `3` Rejected, `4` Cancelled, and `5` Completed.

## Authentication

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `POST /auth/register` | Create an Employee account in the Development team | Public | `fullName`, `email`, `password` | **201** no body; **400** validation; **409** duplicate email |
| `POST /auth/login` | Verify credentials and start a session | Public | `email`, `password`; CSRF header | **200** token JSON and refresh cookie; **400** invalid request or missing CSRF header; **401** rejected credentials |
| `POST /auth/refresh` | Rotate the refresh token and issue a new JWT | Public | Refresh cookie; CSRF header | **200** token JSON and replacement cookie; **400** missing CSRF header; **401** invalid, expired, or revoked session |
| `POST /auth/logout` | Revoke the refresh session and clear the cookie | Public | Refresh cookie if present; CSRF header | **204** no body; **400** missing CSRF header |
| `POST /auth/change-password` | Change the signed-in user's password and invalidate existing sessions | Signed in | `currentPassword`, `newPassword` | **204** no body and refresh cookie cleared; **400** invalid current or new password; **401** invalid session |

Token JSON contains `accessToken` and `expiresInSeconds` (900). Registration and password changes require 9–128 characters and apply Identity's password policy. Login verifies the existing password.

## Availability

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /availability` | Find free and busy intervals for active resources | Signed in | Required `dateUtc`, `startTimeUtc`, `endTimeUtc`; optional `officeId`, `type`, `minimumCapacity`, repeated `amenityIds` | **200** array of resource availability objects; **400** invalid query or interval |

The query covers a single UTC date. Times use `HH:mm` or include seconds. Each result has `resource` with `id`, `name`, `type`, `capacity`, `officeId`, `floorId`, and `amenities` (each with `id` and `name`). Each item in `slots` has `startTimeUtc`, `endTimeUtc`, and `isAvailable`.

## Bookings and recurring bookings

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /bookings` | List the caller's ongoing and upcoming bookings | Signed in | Paging, optional `status` | **200** page of bookings; **400** invalid query |
| `GET /bookings/history` | List the caller's elapsed or terminal bookings | Signed in | Paging, optional `status` | **200** page of bookings; **400** invalid query |
| `POST /bookings` | Create a booking | Signed in | Booking body | **201** booking with Location header; **400** invalid request; **409** conflict |
| `GET /bookings/{bookingId}` | Read an owned booking | Signed in | Path `bookingId` | **200** booking; **404** missing or unowned; **409** if completing an elapsed booking encounters a write conflict |
| `PUT /bookings/{bookingId}` | Update an eligible owned booking | Signed in | Path `bookingId`; booking body | **200** booking; **400** invalid request; **404** missing or unowned; **409** ineligible or conflicting booking |
| `POST /bookings/{bookingId}/cancel` | Cancel an eligible owned booking | Signed in | Path `bookingId`; no body | **200** updated booking; **404** missing or unowned; **409** ineligible booking or concurrent write conflict |
| `POST /bookings/recurring` | Request a weekly series | Signed in | Booking body plus `occurrenceCount` (1–4, subject to policy) | **200** recurrence result, including per-occurrence failures; **400** invalid series request; **409** policy unavailable |
| `GET /admin/bookings/upcoming` | List future Pending and Approved bookings by Employees and Managers, nearest first | Admin | Paging | **200** page of upcoming booking details; **400** invalid query |

Booking body example (use an existing resource and future times within policy).

```json
{
  "resourceId": "00000000-0000-0000-0000-000000000001",
  "startTimeUtc": "2030-01-15T03:30:00Z",
  "endTimeUtc": "2030-01-15T04:30:00Z"
}
```

- **Booking** has `id`, `resourceId`, `resourceName`, `startTimeUtc`, `endTimeUtc`, `status`, and nullable `recurrenceId`.
- **Recurrence result** has nullable `recurrenceId` and `occurrences`. Each occurrence has `number`, `startTimeUtc`, `endTimeUtc`, and either `booking` or `error` and `message`. Occurrences are seven days apart in UTC.
- **Upcoming booking details** has `id`, `employeeName`, `resourceName`, `resourceType`, `officeName`, `floorNumber`, `startTimeUtc`, `endTimeUtc`, and `status`.
- The personal and team list endpoints can return **409** if recording completion of elapsed bookings encounters a write conflict.

## Manager approvals and team bookings

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /manager/bookings` | List bookings within the caller's team scope | Manager access | Paging, optional `status` | **200** page of team items with `booking`, `userId`, `fullName`, `teamId`; **400** invalid query |
| `POST /manager/bookings/{bookingId}/decision` | Decide a future Pending team booking owned by another user | Manager access | Path `bookingId`; `decision` (`1` approve, `2` reject) and `reason` | **200** updated booking; **400** invalid decision or missing rejection reason; **404** missing or out of scope; **409** ineligible booking or concurrent write conflict |

Rejection requires a non-blank reason of up to 500 characters. Approval can omit the reason and requires an active resource.

```json
{ "decision": 2, "reason": "Use a smaller room for this meeting." }
```

## Offices and floors

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /offices` | List offices | Signed in | Paging, optional `search` | **200** page of offices; **400** invalid query |
| `GET /offices/{officeId}` | Read one office | Signed in | Path `officeId` | **200** office; **404** missing |
| `POST /offices` | Create an office | Admin | `name`, `location` | **201** office and Location header; **400** validation; **409** duplicate name |
| `PUT /offices/{officeId}` | Update an office | Admin | Path `officeId`; `name`, `location` | **200** office; **400** validation; **404** missing; **409** duplicate name |
| `DELETE /offices/{officeId}` | Delete an office without floors | Admin | Path `officeId` | **204** no body; **404** missing; **409** office has floors |
| `GET /floors` | List floors | Signed in | Paging, optional `search`, `officeId` | **200** page of floors; **400** invalid query |
| `GET /floors/{floorId}` | Read one floor | Signed in | Path `floorId` | **200** floor; **404** missing |
| `POST /floors` | Create a floor | Admin | `officeId`, integer `floorNumber` | **201** floor and Location header; **400** validation or unknown office; **409** number already used in that office |
| `PUT /floors/{floorId}` | Update a floor | Admin | Path `floorId`; `officeId`, integer `floorNumber` | **200** floor; **400** validation or unknown office; **404** missing; **409** duplicate floor number |
| `DELETE /floors/{floorId}` | Delete a floor without resources | Admin | Path `floorId` | **204** no body; **404** missing; **409** floor has resources |

An office has `id`, `name`, and `location`. A floor has `id`, `officeId`, and `floorNumber`.

## Resources and amenities

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /resources` | List resources; inactive resources are visible to Admins only | Signed in | Paging; optional `search`, `officeId`, `floorId`, `type`, `minimumCapacity`, `amenityId`, `isActive` | **200** page of resources; **400** invalid query |
| `GET /resources/{resourceId}` | Read one visible resource | Signed in | Path `resourceId` | **200** resource; **404** missing or inactive for a non-Admin |
| `POST /resources` | Create a room or desk | Admin | Resource body | **201** resource and Location header; **400** invalid fields, floor, or amenities; **409** duplicate name on the floor |
| `PUT /resources/{resourceId}` | Update a resource and its amenity assignments | Admin | Path `resourceId`; resource body | **200** resource; **400** invalid fields, floor, or amenities; **404** missing; **409** duplicate name on the floor |
| `PATCH /resources/{resourceId}/status` | Activate or deactivate a resource | Admin | Path `resourceId`; boolean `isActive` | **204** no body; **400** invalid body; **404** missing |
| `DELETE /resources/{resourceId}` | Delete a resource without bookings | Admin | Path `resourceId` | **204** no body; **404** missing; **409** resource has bookings |
| `GET /amenities` | List amenities | Signed in | Paging, optional `search` | **200** page of amenities; **400** invalid query |
| `GET /amenities/{amenityId}` | Read one amenity | Signed in | Path `amenityId` | **200** amenity; **404** missing |
| `POST /amenities` | Create an amenity | Admin | `name` | **201** amenity and Location header; **400** validation; **409** duplicate name |
| `PUT /amenities/{amenityId}` | Rename an amenity | Admin | Path `amenityId`; `name` | **200** amenity; **400** validation; **404** missing; **409** duplicate name |
| `DELETE /amenities/{amenityId}` | Delete an amenity with no resource assignments | Admin | Path `amenityId` | **204** no body; **404** missing; **409** amenity is assigned to a resource |

A resource body has `name`, numeric `type`, positive integer `capacity`, `floorId`, boolean `isActive`, and the complete `amenityIds` array. An empty array clears assignments. A resource response has `id`, `name`, `type`, `capacity`, `floorId`, `officeId`, `isActive`, and `amenities`. An amenity has `id` and `name`.

## Users and roles

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /users` | List users and roles | Admin | Paging, optional `search`, `teamId`, `role` | **200** page of users; **400** invalid query |
| `POST /users` | Create an Employee account using the registration rules | Admin | `fullName`, `email`, `password` | **201** no body; **400** validation; **409** duplicate email |
| `PUT /users/{userId}/profile` | Update a user's name and email | Admin | Path `userId`; `fullName`, `email` | **204** no body; **400** validation; **404** missing; **409** duplicate email or Identity conflict |
| `PUT /users/{userId}/role` | Set the user's role and revoke sessions on a role change | Admin | Path `userId`; `role` of `Employee`, `Manager`, or `Admin` | **204** no body; **400** invalid role; **404** missing; **409** last Admin or other Identity conflict |
| `PUT /users/{userId}/team` | Assign or clear team membership | Admin | Path `userId`; required `teamId` field with a GUID or `null` | **204** no body; **400** invalid or unknown team; **404** missing user; **409** Identity update conflict |
| `DELETE /users/{userId}` | Delete an eligible user | Admin | Path `userId` | **204** no body; **404** missing; **409** protected account, linked records, or Identity conflict |
| `GET /teams` | List teams | Admin | Paging, optional `search` | **200** page of teams; **400** invalid query |
| `POST /teams` | Create a team | Admin | `name` | **201** team; **400** validation; **409** duplicate name |
| `PUT /teams/{teamId}/manager` | Assign or clear a team manager | Admin | Path `teamId`; required `managerId` field with a GUID or `null` | **204** no body; **400** invalid body or eligible Manager not found; **404** missing team; **409** manager assigned elsewhere or Identity conflict |
| `DELETE /teams/{teamId}` | Delete an eligible team | Admin | Path `teamId` | **204** no body; **404** missing; **409** default team or existing associations |

A user has `id`, `fullName`, `email`, `teamId`, and `roles` (string array). A team has `id`, `name`, `managerId`, and `managerFullName`. Manager and team references can be null.

## Booking policies

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /booking-policy` | Read current booking limits | Signed in | None | **200** policy; **404** policy missing |
| `PUT /booking-policy` | Update configurable booking limits | Admin | Policy body | **200** updated policy; **400** validation; **404** policy missing |

The policy body requires positive integers for `maximumRoomBookingDurationInMinutes`, `maximumDeskBookingDurationInMinutes`, `maximumDaysAheadToBook`, and `maximumActiveBookings`. It also requires a non-negative `approvalCapacityThreshold`. The response adds `id` and `maximumWeeklyRecurrenceOccurrences`.

## Notifications

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /notifications` | List the caller's notifications | Signed in | Paging, optional `isRead`, `search` | **200** page of notifications; **400** invalid query |
| `PATCH /notifications/{notificationId}/read` | Mark an owned notification as read | Signed in | Path `notificationId`; no body | **204** no body; **404** missing or unowned |

A notification has `id`, nullable `bookingId`, `message`, `isRead`, and `createdAtUtc`.

## Audit history

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /bookings/{bookingId}/audit` | View audit entries for an owned booking | Signed in | Path `bookingId`; paging | **200** page of audit entries; **400** invalid page; **404** missing or unowned booking |
| `GET /admin/bookings/{bookingId}/audit` | View audit entries for any booking | Admin | Path `bookingId`; paging | **200** page of audit entries; **400** invalid page; **404** booking missing |

An audit entry has `id`, `bookingId`, `changedByUserId`, `action`, `previousValues`, `newValues`, and `changedAtUtc`. The previous and new values are JSON strings or null.

## Utilization reports

| Method and URL | Purpose | Access | Request | Response and status |
| --- | --- | --- | --- | --- |
| `GET /admin/reports/utilization` | Summarize utilization for active resources by office and type | Admin | Report query | **200** page of utilization rows; **400** invalid filters or date range |
| `GET /admin/reports/most-booked-resources` | Rank resources by confirmed bookings in the period | Admin | Report query | **200** page of ranked resources; **400** invalid filters or date range |

The report query requires `startDateUtc` (inclusive) and `endDateUtc` (exclusive). It also accepts paging and optional `officeId`, `type`, and `search`.

- Utilization rows have `officeId`, `officeName`, `type`, `resourceCount`, `availableMinutes`, `bookedMinutes`, and `utilizationPercentage`.
- Ranked resources have `resourceId`, `resourceName`, `officeId`, `officeName`, `type`, and `bookingCount`.

Both reports use Approved and Completed bookings. Utilization measures booked minutes within the date range against the calendar minutes of active resources. The ranking counts bookings that overlap the range, including bookings for resources that are currently inactive.

See the [Software Design Document](./design-document.md) for the booking and authentication flows.
