# MediCare – Clinic Management & Appointment System

MediCare is an ASP.NET Core 8 MVC clinic management platform for **Patients**, **Doctors**, and **Clinic Administrators**.

---

## Core Capabilities

- **Public Discovery & Doctor Profiles:** Search approved specialists by name, specialty, city, and available clinic date; view doctor working hours and upcoming open slots in Cairo time (`Africa/Cairo`).
- **Booking & Appointments:** FullCalendar slot selection, double-booking prevention (DB filtered unique index + service validation), booking confirmation, cancellation, and rescheduling.
- **Patient Care Portal (`My Care`) & Prescriptions:** Read-only view of upcoming/past appointments, medical records, documents, prescription history, and printable HTML prescriptions (`@media print`).
- **Accounts & Notifications:** ASP.NET Core Identity (Patient / Doctor / Admin roles), E.164 phone validation, in-app SignalR live notifications + bell counter, 24h reminder background worker, and optional SendGrid/Twilio adapters.
- **Admin Overview, Doctor Review & Reports:** Doctor approval lifecycle with admin-only contact/license review, patient access control, appointment oversight, clinic settings & specializations, Chart.js analytics, and Cairo-time PDF/Excel report exports.

---

## Solution Structure (`MediCare.sln`)

```text
medcare/
├── .github/
│   ├── PULL_REQUEST_TEMPLATE.md
│   └── workflows/
│       ├── ci.yml                 # Build + test in Release on develop/main
│       └── deploy.yml             # Publish + Azure App Service deploy on main
├── Design/
│   └── medicare-final-prototype.html
├── Documentation/                 # Original project deliverables (PDFs)
├── docs/                          # Technical, QA, UI/UX, and CI/CD documentation
├── src/
│   ├── MediCare.Data/             # EF Core DbContext, entities, configurations, migrations, Unit of Work & Seed
│   ├── MediCare.Services/         # Service contracts, DTOs, real EF services, Fakes, clock, DI registration
│   └── MediCare.Web/              # ASP.NET Core MVC controllers, Razor views, SignalR hub, UI Kit CSS/JS
└── tests/
    └── MediCare.Tests/            # xUnit unit tests (SQLite/stubs), Integration Smoke & Auth tests, Schema Freeze
```

### Dependency Direction

`MediCare.Web` -> `MediCare.Services` -> `MediCare.Data` (one-way). Controllers call service interfaces only and never inject `ApplicationDbContext` directly.

---

## Clean-Machine Setup & Run Guide

### Prerequisites

- **.NET 8 SDK** (`8.0.x` — verify with `dotnet --version`).
- **Database (optional for Quick Demo):**
  - Windows: SQL Server LocalDB (included with Visual Studio) **or**
  - Any OS: Docker running SQL Server 2022 (`mcr.microsoft.com/mssql/server:2022-latest`).

### 1. Clone & Restore

```bash
git clone https://github.com/DEPI-grad-project/medcare.git
cd medcare
dotnet restore
dotnet tool restore
```

### 2. Quick Demo Mode (In-Memory Fakes — No Database Required)

The tracked `src/MediCare.Web/appsettings.json` selects the real EF Core services (`Features:UseFake* = false`), so running against SQL Server uses the setup in step 3. For a database-free demo, set every `Features:UseFake*` flag (including `UseFakePayment`) to `true` in a local, untracked `src/MediCare.Web/appsettings.Development.json` (or via User Secrets), then run:

```bash
dotnet run --project src/MediCare.Web
```

Open `https://localhost:7100` (or `http://localhost:5100`). In `Development`, use the top-bar **Role Switcher** (`Patient` / `Doctor` / `Admin`) or the Fake demo credentials documented in [FAKE-DEMO-GUIDE.md](FAKE-DEMO-GUIDE.md). Data resets on restart.

### 3. Full Database Mode (SQL Server)

1. Copy the git-ignored template:
   - PowerShell: `Copy-Item src/MediCare.Web/appsettings.Development.template.json src/MediCare.Web/appsettings.Development.json`
   - Bash: `cp src/MediCare.Web/appsettings.Development.template.json src/MediCare.Web/appsettings.Development.json`
2. Configure your connection string if not using LocalDB (via User Secrets — never commit passwords):
   ```bash
   dotnet user-secrets init --project src/MediCare.Web
   dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=MediCare;User Id=sa;Password=<YOUR_LOCAL_PASSWORD>;TrustServerCertificate=True" --project src/MediCare.Web
   ```
3. Run `dotnet run --project src/MediCare.Web`. With `Database:MigrateOnStart=true` and `Database:SeedDemoData=true`, EF Core applies migrations and seeds demo accounts (`Demo@12345` — see [docs/Setup.md](docs/Setup.md)).
4. Note: Real EF Core implementations exist for `WorkingHours`, `MedicalRecord`, and `Prescription` (as well as the other feature services), and the tracked configuration selects them (`UseFake* = false`). Switch individual flags to `true` only for the in-memory demo described in step 2.

---

## Running Tests

From the repository root:

```bash
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release
```

- All integration smoke and authorization tests run in-memory via `WebApplicationFactory<Program>` (`MediCareWebFactory`) using `FakeStore` and `TestAuthHandler`.
- Service/repository unit tests run on in-memory SQLite (zero external dependencies).
- Optional real SQL Server query suite:
  ```bash
  MEDICARE_TEST_SQLSERVER="Server=localhost,1433;User Id=sa;Password=<YOUR_LOCAL_PASSWORD>;TrustServerCertificate=True" dotnet test
  ```

---

## Documentation Index

- **Setup & Usage:** [docs/Setup.md](docs/Setup.md) | [docs/UserManual.md](docs/UserManual.md) | [FAKE-DEMO-GUIDE.md](FAKE-DEMO-GUIDE.md)
- **Architecture & Database:** [docs/Architecture/README.md](docs/Architecture/README.md) | [docs/Database/Schema.md](docs/Database/Schema.md) | [docs/API/README.md](docs/API/README.md)
- **UI/UX & UI Kit:** [docs/UI-UX-Guidelines.md](docs/UI-UX-Guidelines.md) | [docs/UI-KIT.md](docs/UI-KIT.md) | [docs/Responsive-Review-Checklist.md](docs/Responsive-Review-Checklist.md)
- **CI/CD & Contributing:** [docs/CI-CD.md](docs/CI-CD.md) | [CONTRIBUTING.md](CONTRIBUTING.md)
- **QA & Traceability:** [docs/QA/Test-Plan.md](docs/QA/Test-Plan.md) | [docs/QA/Test-Cases.md](docs/QA/Test-Cases.md) | [docs/QA/Bug-Reports.md](docs/QA/Bug-Reports.md) | [docs/QA/Requirements-Traceability.md](docs/QA/Requirements-Traceability.md)
