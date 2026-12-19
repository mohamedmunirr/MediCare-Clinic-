# Admin reports API

Read-only JSON for the admin Overview charts. Admin role only. Owner: Ashraf.

| Method | Path | Returns |
|---|---|---|
| GET | `/api/admin/reports/summary` | `DashboardSummaryDto`: appointments, active doctors, patients, paid revenue, pending doctors |
| GET | `/api/admin/reports/monthly?year=2026` | 12 × `MonthlyPoint`: appointments that start in the month (Cairo clinic time), paid revenue for non-cancelled/non-rejected appointments |
| GET | `/api/admin/reports/top-doctors?take=5` | `NamedCount[]`, all time, `take` 1-20 |
| GET | `/api/admin/reports/top-specializations?take=5` | `NamedCount[]`, all time, by the doctor's primary specialization |
| GET | `/api/admin/reports/demographics` | `DemographicsDto`: patients by gender and age band (Under 18, 18-29, 30-44, 45-59, 60+); ages use the current Cairo clinic date |
| GET | `/api/admin/reports/revenue?year=2026` | `RevenueReportDto`: paid, pending, paid by specialization; cancelled/rejected appointments are excluded from payment rows |

`year` defaults to the current **Cairo clinic year** and must be 2000-2100 (400 otherwise). Report years, month buckets, demographics and export
timestamps all use clinic time (`IClinicClock`, Africa/Cairo); the database still stores UTC.

Downloads (MVC, not JSON): `GET /Admin/Reports/export?format=pdf|xlsx&year=2026`. The export stamps the generated time in Cairo time
(shown as "Cairo time" in the PDF header / Excel About sheet).

## Fake or real

`Features:UseFakeReport`, `UseFakeAdmin`, `UseFakeSpecialization` and `UseFakeClinicSettings` choose the implementation
(true = Fake, false = real EF services; tracked `appsettings.json` uses the real services, while the integration test host forces Fakes). The real ones read SQL Server. Both share `MediCare.Services/Admin/ReportMath.cs`, and a
test checks that the real services over the seeded demo data return the same numbers as the Fakes.

Revenue rule: a payment counts as revenue when its status is Paid and it is a consultation-fee payment for an appointment that is not
Cancelled or Rejected. The demo seed marks Completed visits Paid and Pending/Confirmed visits Pending (`DemoData.PaymentFor`).
