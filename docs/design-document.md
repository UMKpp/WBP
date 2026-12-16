# Workspace Booking Platform

Software Design Document

## 1. Introduction

The Workspace Booking Platform (WBP) lets employees reserve meeting rooms and hot desks. Managers handle team booking requests, and administrators maintain the workspace catalog and booking policy.

This document describes the implemented web application, API, database, and booking rules. The [README](../README.md) covers local setup and development commands.

## 2. User Roles

| Role | Responsibilities |
| --- | --- |
| Employee | Search availability, create single or recurring bookings, edit or cancel eligible bookings, and view booking details, audit history, the calendar, and notifications. |
| Manager | Use the employee booking tools, view team bookings, and approve or reject eligible team requests. |
| Admin | Manage offices, floors, rooms, desks, amenities, users, roles, and booking policy. View upcoming bookings, utilization, and most-booked resources. |

Guests can register. The API assigns new accounts the Employee role and the Development team. Signed-in users can change their password or log out. Manager permissions include the employee booking tools.

![WBP use case diagram](./use-case-diagram.drawio.svg)

[Editable use case diagram](./use-case-diagram.drawio)

## 3. Technology Stack

| Technology | Purpose |
| --- | --- |
| C# and .NET 10 | Implement and run the backend. |
| ASP.NET Core Web API | Expose HTTP endpoints, enforce authorization, and return validation errors. |
| ASP.NET Core Identity and JWT | Manage accounts, verify passwords, and authenticate API requests. |
| Entity Framework Core and SQLite | Map C# entities to tables, query data, and apply migrations. |
| React, TypeScript, and Vite | Build the browser UI, check types, and run the frontend development server. |
| Bootstrap and React Router | Provide responsive layouts and client-side navigation. |
| React Hook Form and Zod | Manage form inputs and validate them before submission. |
| TanStack Query | Load server data and refresh affected views after changes. |
| MSTest, Moq, and ASP.NET Core test host | Provide infrastructure for backend unit and integration tests. |
| Vitest, Testing Library, and Playwright | Provide infrastructure for frontend component and browser tests. |

The repository contains test projects and runner configuration. Automated test cases are still outstanding.

## 4. System Architecture

The backend follows Clean Architecture. The API connects HTTP requests to use cases, while Infrastructure implements the data access contracts used by the application.

| Project | Responsibility | Direct project references |
| --- | --- | --- |
| `WBP.API` | Controllers, authentication setup, authorization, and dependency injection. | Application, Infrastructure |
| `WBP.Application` | Booking rules, use cases, data contracts, and interfaces for persistence. | Domain |
| `WBP.Domain` | Entities and enums for users' bookings, workspace resources, and related records. | None |
| `WBP.Infrastructure` | EF Core mappings, SQLite access, Identity storage, migrations, and service implementations. | Application, Domain |

React calls the API through a shared HTTP client. Requests and responses use JSON where applicable. The local setup uses HTTPS to support the browser's secure refresh cookie.

![WBP system architecture and project dependencies](./architecture.drawio.svg)

[Editable architecture diagram](./architecture.drawio)

## 5. Database Design

SQLite stores the application data in a local file. EF Core maps both the domain entities and ASP.NET Core Identity tables. Migrations define the schema and initial catalog and policy data.

| Area | Main entities and relationships |
| --- | --- |
| Workspace catalog | An office has floors, and a floor has rooms and desks. Resources and amenities have a many-to-many relationship through `ResourceAmenities`. |
| Accounts | `AspNetUsers` stores accounts. `AspNetUserRoles` links users and roles. Users may belong to a team, and a team may reference a manager. |
| Bookings | Each booking belongs to a user and a resource. A booking may belong to a weekly recurrence. |
| History and notifications | Audit entries reference the booking and the user who made the change. Notifications belong to a user and can reference a booking. |
| Policy and sessions | `Policies` stores booking limits. `RefreshTokens` stores hashed refresh tokens, expiry and revocation times, and optional replacement links. |

Most application IDs are GUIDs stored as SQLite `TEXT`. Foreign keys enforce the relationships. Composite keys identify rows in junction tables. Unique indexes prevent duplicate floor numbers within an office and duplicate resource names on the same floor. Booking timestamps use UTC ticks stored as `INTEGER`. Check constraints enforce valid booking ranges, allowed statuses, and limits such as positive resource capacity.

SQLite triggers check inserts and updates for overlaps between Pending or Approved bookings on the same resource. Updates exclude the current booking. A booking ending exactly when another starts is allowed.

![WBP physical SQLite entity relationship diagram](./erd.drawio.svg)

[Editable entity relationship diagram](./erd.drawio)

## 6. Authentication and Authorization

ASP.NET Core Identity creates accounts, hashes passwords, and verifies login credentials. A successful login returns a signed JWT access token and sets a refresh cookie.

| Item | Implementation |
| --- | --- |
| Access token | Expires after 15 minutes. React holds it in memory and sends it as a Bearer token on protected requests. |
| Refresh token | The browser holds it in a Secure, HttpOnly, SameSite Strict cookie. SQLite stores its SHA-256 hash. Each issued token has a seven-day expiry. |
| Session refresh | The frontend attempts to restore the session after reload and refreshes near token expiry. The API rotates the refresh token on success. Reuse of an unexpired rotated token revokes the user's refresh sessions. |
| Logout and password changes | Logout revokes the refresh session and clears the cookie. A successful password change revokes all refresh sessions and updates the Identity security stamp, which invalidates existing access tokens. |
| Role policies | Employee access allows Employee, Manager, and Admin. Manager access allows Manager and Admin. Admin access requires Admin. Booking ownership and team rules are also checked by the backend. |

The API validates the token signature, issuer, audience, expiry, and account security stamp. Login, refresh, and logout require a CSRF header. The frontend can refresh and retry a protected request once after a 401. A 403 is shown as a permissions error.

Development uses API User Secrets for the JWT signing key and demo account passwords. These settings are separate from SQLite, which stores registered accounts and password hashes.

![WBP registration and login flow](./authentication-flow.drawio.svg)

The [editable authentication flow](./authentication-flow.drawio) includes a second page for protected requests, refresh rotation, logout, and password changes.

## 7. API Design

The REST API uses routes under `/api/v1`. Clients send JSON request bodies for operations such as login and booking creation. Booking requests use UTC timestamps. List endpoints that support pagination return the items, page number, page size, and total count.

| Route group | Purpose |
| --- | --- |
| `/auth` | Register, log in, refresh tokens, change password, and log out. |
| `/availability`, `/bookings` | Search availability and manage personal bookings, recurrence, and history. |
| `/manager/bookings` | View team bookings and submit approval decisions. |
| `/notifications` | List personal notifications and mark them as read. |
| Catalog, user, policy, and Admin report routes | Maintain workspace data and view reports according to the caller's role. |

The API validates request fields and checks business rules before saving. Errors use ProblemDetails. Common responses are 400 for invalid requests, 401 for missing or invalid authentication, 403 for insufficient permissions, 404 for unavailable records, and 409 for conflicts such as overlapping bookings. Swagger exposes the API schema in Development.

## 8. Booking Business Rules

| Rule | Implemented behavior |
| --- | --- |
| Availability | Searches active rooms and desks by date and time, with filters such as office, capacity, and amenities. Results show free and busy intervals. The API rechecks availability when saving. |
| Booking limits | Start must be before end and cannot be in the past. The seeded policy allows up to 240 minutes for a room, 480 minutes for a desk, 30 days of advance booking, and five active bookings per user. Admins can change these limits. |
| Overlap prevention | Pending and Approved bookings block the same resource during overlapping intervals. The application checks first, and SQLite triggers enforce the rule during the write. |
| Manager approval | A room above the configured capacity threshold starts Pending. Desks and rooms at or below the threshold start Approved. The seeded threshold is ten people. Eligible managers can decide future Pending team bookings, and rejection requires a reason. Managers cannot decide their own bookings. |
| Recurring bookings | Weekly occurrences are seven days apart in UTC. The API supports up to four occurrences, subject to policy, and returns a result for each. A failed occurrence can appear alongside successful ones. |
| Editing and cancellation | The owner can change or cancel a Pending or Approved booking before it starts. Edits recheck policy and approval requirements. Cancellation keeps the record and releases the slot. |
| Audit and notifications | Booking changes record the actor, UTC timestamp, and previous and new values. The same transaction saves the relevant in-app notifications. Pending requests notify eligible approvers, and decision messages include the rejection reason when applicable. |

The five statuses are **Pending**, **Approved**, **Rejected**, **Cancelled**, and **Completed**. Approved desk bookings display as **Booked** in the UI. Elapsed Approved bookings are completed when the relevant booking views are read.

![WBP booking and manager approval flow](./booking-flow.drawio.svg)

[Editable booking flowchart](./booking-flow.drawio)

## 9. Frontend Design

- `frontend/src/pages/` contains role dashboards and booking, approvals, administration, and account screens.
- `components/` holds shared layouts, form fields, status badges, tables, and loading and error states.
- React Router guards signed-in pages and role-specific routes. API authorization also applies to direct requests.
- React Hook Form and Zod validate form entries. The shared client maps API errors to messages that pages can display.
- TanStack Query manages loading, pagination, and reloading after successful changes. The authentication session holds the current access token separately.
- Bootstrap breakpoints, responsive tables, and a collapsible sidebar support different screen sizes. The monthly calendar uses a compact day grid on phones and shows full cards for the selected date.

## 10. Design Decisions and Trade-offs

| Decision | Reason and trade-off |
| --- | --- |
| Clean Architecture | Separates booking rules from HTTP and database code. This makes each layer easier to explain and change, with additional project and contract files. |
| SQLite | Uses a local file and avoids installing a separate database server under office laptop restrictions. The supplied setup is suited to a local development installation. |
| Identity, JWT, and a refresh cookie | Identity handles password management. Short-lived JWTs identify authenticated API requests, and the secure cookie lets the browser restore the session. Local setup requires HTTPS and a signing key. |
| React, TypeScript, and Bootstrap | Reusable components and type checking help keep screens consistent. Bootstrap supplies responsive layout primitives without a separate calendar or charting library. |
| EF Core and database triggers | EF Core handles persistence and migrations. The triggers enforce overlap rules at the database boundary during competing writes. |

The calendar combines paginated booking and history responses in the browser. Team management is available through Admin APIs, while the Admin UI focuses on users and the default Development team workflow. Automated test infrastructure is configured, and test cases remain to be written.
