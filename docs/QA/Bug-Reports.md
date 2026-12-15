# MediCare Bug & Integration Gap Reports (Day 9)

Owner: Natalie  
Branch Audited: `integration` (synced into `natalie-9-10`)  
Rule Applied: External teammate defects are documented by **Service + Method** without modifying teammates' files. Only Natalie-owned defects were fixed during the Day 9 Fix pass.

---

## Summary

| ID | Severity | Area | Owner | Service / Method / File | Status |
|---|---|---|---|---|---|
| `BUG-001` | Medium (P2) | Doctor Profile UI | Natalie | `Views/DoctorProfiles/Profile.cshtml` | **Fixed** (Day 9) |
| `BUG-002` | High (P1) | Doctors Real Services | Leqaa | `IWorkingHoursService`, `IMedicalRecordService`, `IPrescriptionService` (`ServiceRegistrations.AddDoctorsFeature`) | **Open** (Not in `integration`) |
| `BUG-003` | High (P1) | Document Download Ownership | Leqaa | `IMedicalRecordService.GetDocumentAsync` | **Open** (Contract gap) |
| `BUG-004` | High (P1) | Appointment Notification Link (404) | Mohamed | `AppointmentsController` (`Details` action) | **Open** |
| `BUG-005` | Medium (P2) | Dashboard Coupling to `FakeStore` | Dashboard / Account Owner | `DashboardController.Doctor`, `DashboardController.Admin` | **Open** |
| `BUG-006` | Medium (P2) | Dead Doctor Navigation Links | Leqaa | `Views/Shared/_Nav.cshtml` (Doctor `Schedule` & `Patients`) | **Open** |
| `BUG-007` | Low (P3) | Prototype Token & Hover Parity | Natalie | `wwwroot/css/ui-kit.css` | **Fixed** (Day 9) |

---

## Detailed Reports

### `BUG-001` — Doctor Profile arch avatar missing inner circular badge & crumb style (Fixed)
- **Severity:** Medium (P2)
- **Owner:** Natalie
- **Location:** `src/MediCare.Web/Views/DoctorProfiles/Profile.cshtml`
- **Observed Behavior:** `<span class="doc-arch" aria-hidden="true">@d.Name.Initials()</span>` omitted the nested `<span>` required by `.doc-arch > span` in `ui-kit.css`, causing initials to sit directly on the arch without the circular `--paper` badge shown in `prototype.html` and `Home/Index.cshtml`. The back link also used `.btn.out.sm` instead of `.ui-crumb`.
- **Expected Behavior:** Match `prototype.html` (`#p-prof`) and `Home/Index.cshtml` by wrapping initials in `<span>` inside `.doc-arch` and using `.ui-crumb` (`44px` touch target).
- **Resolution:** Fixed in `natalie-9-10` (`Views/DoctorProfiles/Profile.cshtml`).

---

### `BUG-002` — Real implementations for Working Hours, Medical Records, and Prescriptions missing on `integration` (Open)
- **Severity:** High (P1)
- **Owner:** Leqaa
- **Service & Methods:**
  - `IWorkingHoursService` (`GetScheduleAsync`, `SaveWeeklyAsync`, `AddVacationAsync`, `RemoveVacationAsync`)
  - `IMedicalRecordService` (`CreateAsync`, `GetByPatientAsync`, `GetForDoctorAsync`, `AddDocumentAsync`, `GetDocumentAsync`)
  - `IPrescriptionService` (`CreateAsync`, `GetForPatientAsync`, `GetPrintDataAsync`)
  - Registration: `ServiceRegistrations.AddDoctorsFeature` (`src/MediCare.Services/Registration/ServiceRegistrations.cs`, lines 53–60)
- **Observed Behavior:** Switching `Features:UseFakeWorkingHours`, `Features:UseFakeMedicalRecord`, or `Features:UseFakePrescription` to `false` throws `FeatureFlags.NotReady(...)` at application startup because no real EF Core service implementations are registered on `integration`.
- **Expected Behavior:** Real EF Core implementations should be merged and registered in the `else` branches of `AddDoctorsFeature` so full database mode works end-to-end.
- **Impact:** Patient `MyCare` records/documents and `Prescriptions` pages can only be verified against Fakes on `integration`.

---

### `BUG-003` — `IMedicalRecordService.GetDocumentAsync` lacks caller ownership parameters (Open)
- **Severity:** High (P1)
- **Owner:** Leqaa
- **Service & Method:** `IMedicalRecordService.GetDocumentAsync(int documentId, CancellationToken ct = default)` (`src/MediCare.Services/Contracts/Doctors/IDoctorServices.cs`, line 33)
- **Observed Behavior:** The agreed integration contract (`GetDocumentAsync(documentId, userId, role)`) is not present on `IMedicalRecordService`; `FakeMedicalRecordService.GetDocumentAsync` also fetches any document by ID without verifying patient, treating doctor, or admin ownership.
- **Expected Behavior:** Update `IMedicalRecordService.GetDocumentAsync` (via a `contract-change` PR) and its real/fake implementations to accept caller identity/role and enforce ownership checks (`NotAllowed`) before returning `DocumentContentDto`, enabling Natalie to wire a safe download endpoint on `MyCare`.
- **Workaround in UI:** Document `Download` buttons in `Views/MyCare/Index.cshtml` remain intentionally `disabled` with explanatory helper text so unauthenticated/unauthorized document access cannot occur.

---

### `BUG-004` — Notification link `/Appointments/Details/{id}` returns 404 (Open)
- **Severity:** High (P1)
- **Owner:** Mohamed
- **Service / Controller / Method:** `NotificationFactory.ForAppointment` (`src/MediCare.Services/Accounts/NotificationFactory.cs`) links to `/Appointments/Details/{id}`; `AppointmentsController` (`src/MediCare.Web/Controllers/AppointmentsController.cs`)
- **Observed Behavior:** `AppointmentsController` defines `Index`, `Cancel`, and `Reschedule`, but has no `Details(int id)` action. Clicking an appointment notification in the inbox navigates to `/Appointments/Details/{id}` and triggers a 404 `/Error/404`.
- **Expected Behavior:** `AppointmentsController` should implement `[HttpGet("Appointments/Details/{id:int}")] Details(int id, CancellationToken ct)` backed by `IAppointmentService.GetByIdAsync` with ownership verification, or `NotificationFactory` and `AppointmentsController` should align on an existing route.

---

### `BUG-005` — `DashboardController` directly injects `FakeStore` even when real Identity/EF services are active (Open)
- **Severity:** Medium (P2)
- **Owner:** Account / Dashboard Owner
- **Location:** `src/MediCare.Web/Controllers/DashboardController.cs` (lines 24, 75, 93)
- **Observed Behavior:** `DashboardController` depends directly on `FakeStore` and reads `account?.Email`, `account?.Phone`, and `account?.LicenseNumber` from `_fakeStore.Accounts` inside `Doctor()` and `Admin()`. When running with `UseFakeAccount = false` and `UseFakeDoctorProfile = false` against SQL Server, newly registered or non-fake accounts do not exist in `_fakeStore.Accounts`, resulting in blank contact/license metadata on the dashboard.
- **Expected Behavior:** Controllers should depend only on service interfaces (`IAccountService`, `IDoctorProfileService`, etc.) rather than `FakeStore` directly.

---

### `BUG-006` — Doctor navigation links for Schedule and Patients are `#` placeholders (Open)
- **Severity:** Medium (P2)
- **Owner:** Leqaa
- **Location:** `src/MediCare.Web/Views/Shared/_Nav.cshtml` (lines 22–23)
- **Observed Behavior:** Signed-in Doctor users see `Schedule` and `Patients` tabs pointing to `href="#"`.
- **Expected Behavior:** Point these navigation links to the Doctor Schedule and Doctor Patients controllers once Leqaa merges those screens.

---

### `BUG-007` — Missing prototype CSS tokens (`--blue-d`, `--sky`, `--caramel`) and `.docrow` hover transition (Fixed)
- **Severity:** Low (P3)
- **Owner:** Natalie
- **Location:** `src/MediCare.Web/wwwroot/css/ui-kit.css`
- **Observed Behavior:** `:root[data-theme="light"]` and `:root[data-theme="dark"]` omitted `--blue-d`, `--sky`, and `--caramel` tokens from `prototype.html`, and `.docrow` lacked the smooth `translateX(4px)` hover micro-interaction defined in `prototype.html`.
- **Expected Behavior:** Include all `prototype.html` tokens in both light and dark themes and apply `.docrow:hover` transition (automatically disabled under `prefers-reduced-motion: reduce`).
- **Resolution:** Fixed in `natalie-9-10` (`wwwroot/css/ui-kit.css`).
