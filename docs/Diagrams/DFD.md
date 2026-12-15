# Data flow diagrams (DFD)

Owner: Ashraf. Updated from deliverable 3 (`Documentation/3_Data_Flow_and_System_Behavior_Modeling.pdf`) to match the
code and the database as built on 6 Dec 2026. Process numbers and external entities are the same as in that deliverable,
and the data stores are the real tables ([../Database/ERD.md](../Database/ERD.md)).

Notation in the Mermaid diagrams: rectangle = external entity, rounded box = process, cylinder = data store,
arrow = data flow (labelled with the data). Rendered by GitHub; elsewhere paste into <https://mermaid.live>.

## Data stores

| Id | Store | Tables |
|---|---|---|
| D1 | Users | AspNetUsers, AspNetRoles, AspNetUserRoles, PatientProfiles, DoctorProfiles |
| D2 | Doctor catalogue | Specializations, DoctorSpecializations, WorkingHourEntries, DoctorVacations |
| D3 | Appointments | Appointments, Payments |
| D4 | Medical records | MedicalRecords, MedicalDocuments (files in Blob storage), Prescriptions, PrescriptionItems |
| D5 | Notifications | Notifications, NotificationPreferences |
| D6 | Clinic settings | ClinicSettings |

## Level 0: context diagram

```mermaid
flowchart LR
    P[Patient]
    D[Doctor]
    A[Admin]
    N[Notification services<br/>Twilio SMS, SendGrid email]
    S((0<br/>MediCare system))

    P -- registration, sign-in, search filters,<br/>booking / cancel / reschedule, profile --> S
    S -- doctor list and profiles, free slots, booking confirmation,<br/>appointments, records, prescriptions, notifications --> P
    D -- registration, sign-in, working hours, vacations,<br/>confirm / reject, medical record, prescription --> S
    S -- schedule, appointment requests, patient details,<br/>notifications --> D
    A -- approve / reject / suspend doctors, patient access,<br/>cancel appointment + reason, specializations, settings --> S
    S -- dashboards, charts, reports, PDF / Excel exports --> A
    S -- SMS text, email message --> N
    N -- delivery result --> S
```

## Level 1: main processes

```mermaid
flowchart TB
    P[Patient]
    D[Doctor]
    A[Admin]
    N[Twilio / SendGrid]

    P1(1.0 Authentication)
    P2(2.0 User management)
    P3(3.0 Appointment management)
    P4(4.0 Doctor management)
    P5(5.0 Medical records)
    P6(6.0 Admin management and reports)
    P7(7.0 Notification handling)

    D1[(D1 Users)]
    D2[(D2 Doctor catalogue)]
    D3[(D3 Appointments)]
    D4[(D4 Medical records)]
    D5[(D5 Notifications)]
    D6[(D6 Clinic settings)]

    P & D -- credentials, sign-up details --> P1
    P1 -- new user, role, profile --> D1
    D1 -- password hash, role, status --> P1
    P1 -- session cookie with role and profile id --> P & D & A

    P -- profile changes --> P2
    P2 <-- patient profile --> D1

    P -- search filters --> P4
    P4 -- approved doctors, next free slot --> P
    D -- working hours, vacations --> P4
    P4 <-- schedule --> D2
    D1 -- doctor profile and status --> P4

    P -- booking, cancel, reschedule --> P3
    D -- confirm / reject / complete --> P3
    D2 -- working hours, vacations --> P3
    P3 <-- appointment, payment --> D3
    P3 -- appointment event --> P7

    D -- diagnosis, notes, files, medicines --> P5
    D3 -- completed visit --> P5
    P5 <-- record, documents, prescription --> D4
    P5 -- records and prescriptions --> P
    P5 -- prescription ready --> P7

    A -- doctor decision, patient access, cancel + reason,<br/>specialization, settings --> P6
    P6 <-- doctor status, patient active --> D1
    P6 <-- specializations --> D2
    P6 <-- cancelled appointment --> D3
    P6 <-- settings --> D6
    D3 -- appointments, payments --> P6
    D1 -- patient ages and genders --> P6
    P6 -- summary, charts, PDF / Excel --> A
    P6 -- approval / suspension / cancellation event --> P7

    P7 <-- message, read state, preferences --> D5
    D6 -- clinic SMS / email switches, reminder hours --> P7
    P7 -- in-app message (SignalR) --> P & D
    P7 -- SMS text, email --> N
```

## Level 2: process 3.0 appointment management

```mermaid
flowchart TB
    P[Patient]
    D[Doctor]
    D1[(D1 Users)]
    D2[(D2 Doctor catalogue)]
    D3[(D3 Appointments)]
    P7(7.0 Notification handling)

    P31(3.1 Compute free slots<br/>working hours - vacations - active bookings - past)
    P32(3.2 Book appointment<br/>factory sets type and fee)
    P33(3.3 Confirm / reject / complete)
    P34(3.4 Cancel / reschedule)
    P35(3.5 Send reminders<br/>24 h before, once)

    P -- doctor, date range --> P31
    D2 -- working hours (Cairo time), vacations --> P31
    D3 -- active appointments --> P31
    P31 -- free slots in Cairo time --> P

    P -- chosen slot, type, reason --> P32
    D1 -- approved doctor, fee, active patient --> P32
    P32 -- new Pending appointment + payment due<br/>unique index rejects a double booking --> D3
    P32 -- booking reference --> P
    P32 -- AppointmentBooked --> P7

    D -- decision --> P33
    P33 <-- status Confirmed / Rejected / Completed --> D3
    P33 -- AppointmentConfirmed / Rejected --> P7

    P -- cancel or new time --> P34
    P34 <-- status Cancelled or new start --> D3
    P34 -- AppointmentCancelled / Rescheduled --> P7

    D3 -- confirmed visits starting soon, not reminded --> P35
    P35 -- ReminderSentAtUtc --> D3
    P35 -- AppointmentReminder --> P7
```

## Level 2: process 6.0 admin management and reports

```mermaid
flowchart TB
    A[Admin]
    D1[(D1 Users)]
    D2[(D2 Doctor catalogue)]
    D3[(D3 Appointments)]
    D6[(D6 Clinic settings)]
    P7(7.0 Notification handling)

    P61(6.1 Review doctors<br/>approve, reject, suspend, reinstate)
    P62(6.2 Manage patient access<br/>search, suspend, restore)
    P63(6.3 Manage appointments<br/>filter, page, cancel with reason)
    P64(6.4 Specializations and clinic settings)
    P65(6.5 Reports<br/>monthly, top doctors and specialties,<br/>demographics, revenue)
    P66(6.6 Export PDF / Excel)

    A -- status filter, search, action --> P61
    P61 <-- doctor status --> D1
    P61 -- DoctorApproved / Rejected / Suspended --> P7

    A -- search, active filter, grant / revoke --> P62
    P62 <-- patient active flag, security stamp --> D1
    P62 -- access changed --> P7

    A -- filters, reason --> P63
    P63 <-- appointment status, cancel reason --> D3
    P63 -- AppointmentCancelled to patient and doctor --> P7

    A -- name, settings form --> P64
    P64 <-- specializations --> D2
    P64 <-- settings row --> D6

    A -- year --> P65
    D3 -- appointments, paid payments --> P65
    D1 -- birth dates, genders, doctor names --> P65
    D2 -- primary specialization --> P65
    P65 -- summary and chart data (JSON) --> A
    P65 -- report data --> P66
    P66 -- PDF / XLSX file --> A
```

## Changes from deliverable 3

- The waitlist (marked Optional in deliverable 3) is not built, so it is not shown.
- Payments are stored with appointments (D3) because revenue reports read them.
- Clinic settings (D6) is a store of its own: notification handling reads the SMS/email switches and reminder hours from it.
- Process 6.0 now includes export (6.6), which the reports requirement FR-4.09 adds.
