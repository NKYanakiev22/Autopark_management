# DriveOps JSON API and console client

The API is hosted by the existing MVC application; `DriveOps.ApiClient` is a separate C# console client that communicates with it over JSON. Both use the existing ASP.NET Core Identity accounts and application cookie. The MVC interface remains available. Trust the development certificate for local use with `dotnet dev-certs https --trust`; use a trusted HTTPS certificate in production and never send credentials over HTTP.

## Authentication and account

| Method and route | Behavior |
| --- | --- |
| `POST /api/account/register` | Creates a standard `User` account, signs it in, returns `201`. JSON: `fullName`, `email`, `password`, `confirmPassword`. |
| `POST /api/account/login` | Signs in with email/password, returns `204` and a session cookie; invalid credentials or a locked account return `401`. Identity lockout policy applies. |
| `POST /api/account/logout` | Signs out the current session, returns `204`. |
| `GET /api/account/settings` | Returns the signed-in user's name and email. |
| `PUT /api/account/settings` | Updates name/email; optionally provide `currentPassword`, `newPassword`, and `confirmNewPassword` to change the password. |

Registration, login, and authenticated endpoints exchange the cookie automatically. Email must be valid; account password requirements and lockout are enforced by Identity. Duplicate emails return `400` during registration and `409` during settings updates. API authentication failures return `401`, and role failures return `403` rather than redirecting to MVC pages.

## Fleet operations

All mutations require `Content-Type: application/json`. JSON-only writes prevent HTML form submissions from using the cookie; do not enable untrusted cross-origin credentialed requests.

| Method and route | Access and behavior |
| --- | --- |
| `GET /api/vehicles?search=...` | Signed-in users; returns vehicles ordered by registration number. Search matches make/model/registration. Non-admin users see only `Active` vehicles. |
| `GET /api/vehicles/{id}` | Signed-in users; returns details or `404` if missing/not visible. |
| `POST /api/vehicles`, `PUT /api/vehicles/{id}`, `DELETE /api/vehicles/{id}` | Admin only. Create returns `201`, update `200`, delete `204`; duplicate registration and delete-with-history return `409`. |
| `GET /api/drivers[?search=...]`, `GET /api/drivers/{id}` | Admin only; search matches full name, email, or license number. |
| `POST /api/drivers`, `PUT /api/drivers/{id}`, `DELETE /api/drivers/{id}` | Admin only; duplicate email returns `409`, missing IDs return `404`. |
| `GET /api/fuel-logs`, `GET /api/fuel-logs/{id}` | Admin only. |
| `POST /api/fuel-logs`, `PUT /api/fuel-logs/{id}`, `DELETE /api/fuel-logs/{id}` | Admin only; requires an existing vehicle and positive litres/cost. |
| `GET /api/maintenance`, `GET /api/maintenance/{id}` | Admin only. |
| `POST /api/maintenance`, `PUT /api/maintenance/{id}`, `DELETE /api/maintenance/{id}` | Admin only; requires an existing vehicle and valid record fields. |

Vehicle create/update accepts a complete object such as `{"make":"Ford","model":"Transit","registrationNumber":"FLE-200","manufactureYear":2022,"currentMileage":1000,"status":"Active"}`. Make/model are limited to 50 characters, registration to 15, status to 30, year must be 1950–2100, and mileage must be non-negative. Driver, fuel, and maintenance request property names use camel case and correspond to their DTO fields (`driverId`, `fuelLogId`, and `maintenanceRecordId` in responses).

## Bookings, dashboard, and reports

| Method and route | Access and behavior |
| --- | --- |
| `GET /api/bookings`, `GET /api/bookings/{id}` | Signed-in users see only their own bookings; admins see all. A user's other booking IDs return `404`. |
| `POST /api/bookings` | Signed-in users submit `{ "vehicleId": 1, "purpose": "Client visit", "startAt": "2030-01-15T12:00:00Z", "endAt": "2030-01-15T13:00:00Z" }`. The server sets owner/status, requires an active vehicle and future positive interval, and returns `409` on overlap. Times are rounded to minute precision. |
| `POST /api/bookings/{id}/cancel` | Owner or admin; other users cannot cancel another user's reservation. |
| `PUT /api/bookings/{id}/status` | Admin only, JSON `{ "status": "Approved" }` or `{ "status": "Cancelled" }`. Conflicting reservations cannot be approved. |
| `GET /api/dashboard` | Any signed-in user; booking counts and recent booking details are scoped to that user, or global for admins. |
| `GET /api/reports` | Admin only; returns JSON vehicle/maintenance/fuel totals, monthly booking counts, and popular maintenance services. |

Cancelled bookings do not block availability; intervals that only touch at their boundaries do not overlap. Pending and approved reservations are treated as conflicts.

## Run the application and client

From the repository root, start the application:

```powershell
dotnet run --project ".\Управление на автопарк\Управление на автопарк.csproj" --launch-profile https
```

In a second terminal run the client with the HTTPS URL shown by the application (the default HTTPS profile uses port `7072`):

```powershell
dotnet run --project .\DriveOps.ApiClient -- https://localhost:7072/
```

Choose `login` or `register`; passwords are not echoed. The client stores the cookie only in memory and exposes commands for vehicle CRUD (`list`, `details`, `create`, `update`, `delete`), bookings (`bookings`, `booking-details`, `book`, `cancel`, `booking-status`), drivers (`drivers`, `driver-details`, `driver-create`, `driver-update`, `driver-delete`), fuel logs (`fuel-logs`, `fuel-details`, `fuel-create`, `fuel-update`, `fuel-delete`), maintenance (`maintenance`, `maintenance-details`, `maintenance-create`, `maintenance-update`, `maintenance-delete`), dashboard/reports (`dashboard`, `reports`), account settings (`settings`, `update-settings`), and `logout`/`quit`. Dates are entered in ISO 8601 format. Admin-only commands return `403` for standard users. The client does not bypass TLS validation or follow redirects; it requires a trusted HTTPS certificate.

The development administrator credentials and production bootstrap configuration are described in the web project's `README.md`. Standard accounts can register directly through this API or the MVC page.

## Design and verification

`BookingService` contains the booking-period rule and depends on `IBookingAvailability`, while `EfBookingAvailability` implements the database query. The test suite combines Moq-isolated service tests with SQLite in-memory repository and controller tests. Run it from the repository root:

```powershell
dotnet test ".\Управление на автопарк.sln"
```