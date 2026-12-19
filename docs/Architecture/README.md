# Architecture

Owner: Ashraf. How MediCare is built and why. Class diagrams are in [ClassDiagram.md](ClassDiagram.md), the data model
in [../Database/ERD.md](../Database/ERD.md) and [../Database/Schema.md](../Database/Schema.md), data flows in
[../Diagrams/DFD.md](../Diagrams/DFD.md), endpoints in [../API/README.md](../API/README.md).

## 1. Overview

MediCare is one ASP.NET Core 8 MVC web application for a clinic. Patients find doctors and book visits, doctors manage
their schedule and visits, and admins run the clinic (doctor approval, patients, appointments, settings, reports).
It is an N-tier monolith: one deployable, split into three projects so each layer has one job.

| Project | Layer | Contains | May reference |
|---|---|---|---|
| `MediCare.Web` | Presentation | MVC controllers, Razor views, view models, JSON endpoints, SignalR hub, middleware, static JS/CSS | Services (and Data only for DI wiring in `Program.cs`) |
| `MediCare.Services` | Business logic | Service interfaces (`Contracts`), real services, Fakes, DTOs, rules, factories, `IClinicClock`, DI registration | Data |
| `MediCare.Data` | Data access | EF Core entities, `ApplicationDbContext`, repositories, Unit of Work, migrations, seed | nothing in the solution |
| `MediCare.Tests` | Tests | xUnit tests for services, repositories (SQLite and SQL Server) and controllers | all |

References only point down (Web → Services → Data). Controllers never touch the `DbContext`; they call service
interfaces, which return DTOs and `ServiceResult` objects, never entities.

## 2. Component diagram

```mermaid
flowchart TB
    subgraph Browser
        UI[Razor pages + Bootstrap 5]
        JS[FullCalendar, Chart.js, SignalR client, ui-kit.js]
    end

    subgraph Web[MediCare.Web]
        C[MVC controllers]
        API[JSON endpoints<br/>/api/admin/reports, /api/doctors/id/slots]
        HUB[NotificationHub<br/>/hubs/notifications]
        MW[Middleware: Identity cookies, authorization,<br/>exception handler, Serilog request log]
    end

    subgraph Services[MediCare.Services]
        ACC[Accounts: account, patient, notifications]
        BOOK[Booking: discovery, availability, appointments]
        DOC[Doctors: profile, working hours, records, prescriptions]
        ADM[Admin: specializations, settings, reports, export,<br/>admin doctors, patients, appointments]
        CLK[IClinicClock - Cairo time]
        FAKE[Fakes - in-memory, same interfaces]
    end

    subgraph Data[MediCare.Data]
        UOW[Unit of Work + repositories]
        CTX[ApplicationDbContext - EF Core]
    end

    DB[(SQL Server / Azure SQL)]
    BLOB[(Azure Blob Storage)]
    TW[Twilio SMS]
    SG[SendGrid email]

    UI --> C
    JS --> API
    JS <--> HUB
    C --> ACC & BOOK & DOC & ADM
    API --> BOOK & ADM
    ACC & BOOK & DOC & ADM --> UOW
    ADM --> CTX
    UOW --> CTX --> DB
    ACC --> TW & SG
    ACC -- IRealtimeNotifier --> HUB
    DOC -. IFileStorage .-> BLOB
    BOOK & ACC & ADM --> CLK
```

## 3. Deployment diagram

Target deployment from `Documentation/5_System_Deployment_and_Integration.pdf`. The `deploy.yml` workflow exists; the
Azure resources are not created yet (6 Dec).

```mermaid
flowchart LR
    U[Patient / Doctor / Admin<br/>browser] -- HTTPS --> AS
    subgraph Azure
        AS[Azure App Service<br/>MediCare.Web + Services + Data<br/>one deployable]
        SQL[(Azure SQL Database)]
        SR[Azure SignalR Service]
        BL[(Azure Blob Storage)]
        KV[Azure Key Vault]
        AI[Application Insights]
    end
    U -- WebSocket over TLS --> SR
    AS -- EF Core, TDS over TLS --> SQL
    AS -- hub messages --> SR
    AS -- HTTPS --> BL
    AS -- secrets --> KV
    AS -- logs --> AI
    AS -- HTTPS --> TW[Twilio]
    AS -- HTTPS --> SG[SendGrid]
    GH[GitHub Actions<br/>ci.yml: build + test<br/>deploy.yml: publish to App Service] --> AS
```

Local development needs only the .NET 8 SDK; with every Fake switched on it needs no database at all. See
[../Setup.md](../Setup.md).

## 4. Design patterns

| Pattern | Where | Why |
|---|---|---|
| N-tier / layered | the three projects | Each layer can change and be tested on its own (FR-ARC-01 to 06). |
| Repository | `IGenericRepository<T>` and the four specific repositories in `MediCare.Data/Repositories` | One place for queries; services do not build SQL. |
| Unit of Work | `IUnitOfWork.CompleteAsync` | Related changes (an appointment and its payment, a status change and its notification) are saved in one transaction (NFR-13). |
| Dependency injection | `MediCare.Services/Registration/*` and `Program.cs` | Every service and repository is resolved from the container through its interface. |
| Factory | `AppointmentFactory` (appointment types and fee policy), `NotificationFactory` (notification text per event) | New appointment types or notification kinds without touching the booking flow (FR-2.06, NFR-18). |
| Strategy / adapter | `ISmsSender`, `IEmailSender`, `IRealtimeNotifier`, `IFileStorage` | Twilio, SendGrid, SignalR and Blob storage are swappable; log-only versions run in development and tests. |
| Feature switch (Fake or real) | `Features:UseFakeXxx` in `appsettings.json` | Each teammate could build screens on in-memory Fakes before the real service existed (see below). |

### Fake and real implementations

Every service interface has a Fake in `MediCare.Services/Fakes` backed by one in-memory `FakeStore`, seeded from the
same `DemoData` as the database seed (same ids and names). `ServiceRegistrations` reads `Features:UseFakeXxx` per
service: `true` registers the Fake, `false` the real EF Core service. The tracked `appsettings.json` and
`appsettings.Development.template.json` select the real services; the integration test host `MediCareWebFactory` forces
all Fakes on, and local demos can enable them in an untracked development config.

| Real EF Core implementation (tracked default) | In-memory Fake |
|---|---|
| Account, Patient, Notification, DoctorDiscovery, DoctorProfile, WorkingHours, MedicalRecord, Prescription, Availability, Appointment, Payment, Specialization, ClinicSettings, Admin, Report | The same feature set, selected per feature via `Features:UseFakeXxx = true` |

File storage is local (`LocalFileStorage` / `LocalImageStorage`) rather than a Fake-backed service.

## 5. Cross-cutting concerns

- **Authentication and roles:** ASP.NET Core Identity with cookies. Roles Patient, Doctor and Admin; admins only come
  from the seed. Password policy 8+ characters with upper, lower, digit and symbol; lockout for 10 minutes after 5
  failures. Unapproved or suspended doctors and inactive patients cannot sign in; a deactivated patient's session ends
  within a minute (security stamp). Controllers are restricted with `[Authorize(Roles = …)]`; patient and doctor ids
  come from claims (`patient_id`, `doctor_id`) added by `MediCareClaimsPrincipalFactory`, so users only reach their own data.
- **Time:** the database stores UTC; working hours are in clinic time; only `IClinicClock` (Africa/Cairo) converts, and
  every screen, notification, report year/month bucket, demographics age and export timestamp uses Cairo time.
- **Errors:** services return `ServiceResult` with a fixed `ErrorCode` that the UI maps to a friendly message.
  Unexpected exceptions go to `GlobalExceptionHandler`, which logs them with the request's trace id and shows `/Error`
  with only that id (no stack trace or data).
- **Logging:** Serilog to console and a daily rolling file (`logs/`, 14 days), one line per request, admin actions
  logged with the admin's user id. Application Insights is planned for Azure (not wired in code yet).
- **Security:** EF Core parameterised queries (no string SQL), Razor encoding against XSS, anti-forgery tokens on every
  POST, HTTPS and HSTS outside development, secrets only in User Secrets or Key Vault, never in the repository.
- **Real-time:** `NotificationHub` at `/hubs/notifications`; `SignalRRealtimeNotifier` sends `notify` to a user by
  their user id. Azure SignalR Service in production.
- **Health:** `/health` returns Healthy or Unhealthy for the deploy pipeline's smoke check.

## 6. Request lifecycle (example: admin cancels an appointment)

1. `POST /Admin/Appointments/{id}/cancel` with the reason and anti-forgery token.
2. Identity cookie → `[Authorize(Roles = "Admin")]` → `AdminAppointmentsController.Cancel`.
3. `AdminAppointmentService.CancelAsync` validates the reason, loads the appointment, checks it is Pending or Confirmed.
4. `AppointmentService.AdminCancelAsync` sets the status and reason and saves through the Unit of Work.
5. The admin service sends one notification to the patient and one to the doctor (`INotificationService`), which stores
   them, pushes them through SignalR and sends SMS/email if the user and clinic allow it.
6. The controller sets a success message and redirects back to the filtered list.
