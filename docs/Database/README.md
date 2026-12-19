# Database

EF Core code-first, SQL Server. The migrations are `InitialCreate` and `Day9ColumnLengths` in `src/MediCare.Data/Migrations`.
The schema is frozen after Day 9; see section 4 of `Schema.md`.
Migrations are owned by one person (see CONTRIBUTING.md); do not add your own without coordinating.

## Running it locally

```bash
dotnet tool restore                      # installs dotnet-ef from .config/dotnet-tools.json
dotnet ef database update --project src/MediCare.Data --startup-project src/MediCare.Web
```

Or let the app do it on start. Put this in `src/MediCare.Web/appsettings.Development.json` (git-ignored, so each
person creates their own):

```json
{
  "Database": { "MigrateOnStart": true, "SeedDemoData": true }
}
```

- `MigrateOnStart` applies migrations, then seeds roles (Patient, Doctor, Admin), the 4 specializations and the ClinicSettings row.
- `SeedDemoData` also seeds, only into an empty database, everything in `Seed/DemoData.cs`: 1 admin, 9 doctors
  (1-6 Approved, 7 Pending, 8 Rejected, 9 Suspended), 14 patients (6 inactive), working hours, a small appointment
  set (5 future visits #1-#5 and 3 past visits #6-#8 for testing) and their payments. Ids match the Fakes
  (`FakeStore` reads the same `DemoData`).
- Every demo account uses the dev-only password `Demo@12345` (`DbSeeder.DemoPassword`). The admin is `admin@medicare.local`.
- To reseed, drop the database: `dotnet ef database drop --project src/MediCare.Data --startup-project src/MediCare.Web --force`,
  then run the app again. Seeding only fills an empty database, so an existing database keeps its old rows.
- Browser storage is limited to the UI preferences `mc.theme` (localStorage) and `mc.tab` (sessionStorage); static
  assets carry version query strings, so a normal refresh picks up new CSS/JS after an update.

The default connection string uses LocalDB. For Docker SQL Server, override `ConnectionStrings:Default` with User Secrets
(never commit a connection string with a password):

```bash
dotnet user-secrets init --project src/MediCare.Web
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=MediCare;User Id=sa;Password=<yours>;TrustServerCertificate=True" --project src/MediCare.Web
```

## Deliberate differences from the ERD document

`Documentation/2_Database_Design_and_Data_Modeling .pdf` was the starting design. The code keeps its own design where
ASP.NET Identity and EF Core already cover the same need:

| ERD | Code | Why |
|---|---|---|
| Person, Accounts | `AspNetUsers` (`ApplicationUser`) + `PatientProfiles` / `DoctorProfiles` | Identity owns login data; profiles hold role-specific fields. |
| Roles, Permissions, RolePermission | `AspNetRoles` / `AspNetUserRoles` with three roles | Role-based authorization is enough; no per-permission rules. |
| Admins table | Admin role on a user | An admin has no extra fields. |
| Phone table | `AspNetUsers.PhoneNumber` | One phone per user. |
| Allergies table | `PatientProfiles.Allergies` (text) | Free text, not queried. |
| Status lookup tables | C# enums stored as int (`AppointmentStatus`, `DoctorStatus`, `PaymentStatus`, ...) | Fixed lists; enums are frozen, only appended. |
| Payments, PaymentStatus, PaymentType | `Payments` table, statuses and types as enums | Added 1 Dec. |

Rules worth knowing:
- `Appointments` has a filtered unique index on (DoctorId, StartUtc) for Status IN (0 Pending, 1 Confirmed, 4 Completed), which blocks double booking.
- Appointments, medical records and payments use Restrict deletes (history never disappears with a doctor or patient).
- All money columns are `decimal(18,2)`.

## Testing against a real SQL Server

`tests/MediCare.Tests/Admin/AdminQueryTests.cs` runs the real admin services (reports, specializations, clinic settings,
admin appointment list and cancel) over the seeded demo data. They always run on in-memory SQLite. To also run them on
SQL Server, each on a new database built by the real `InitialCreate` migration and dropped afterwards, set
`MEDICARE_TEST_SQLSERVER` to a connection string without a database name:

```bash
docker run -d --name mssql -e ACCEPT_EULA=Y -e 'MSSQL_SA_PASSWORD=Dev_Passw0rd!' -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
MEDICARE_TEST_SQLSERVER='Server=localhost,1433;User Id=sa;Password=Dev_Passw0rd!;TrustServerCertificate=True' dotnet test
```

(`Dev_Passw0rd!` is a throwaway local password for the container, not a project secret.)
