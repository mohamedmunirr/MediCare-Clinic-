# Malak - Activity and State Diagrams

These diagrams cover the account, patient-profile, and notification scope owned by Malak, plus the role lifecycle that is shared with the team. Doctor-profile persistence and status transitions use `IDoctorProfileService` (`DoctorProfileService` for the EF implementation, `FakeDoctorProfileService` for the in-memory demo), and doctor registration approves automatically or stays Pending according to Admin Settings `ApproveDoctorsManually`.

## Patient - Activity

```mermaid
flowchart TD
    A([Start]) --> B[Open Sign Up]
    B --> C[Enter account and patient details]
    C --> D{Validation passes?}
    D -- No --> E[Display validation errors]
    E --> C
    D -- Yes --> F[Create Identity user]
    F --> G[Assign Patient role]
    G --> H[Create PatientProfile and default notification preferences]
    H --> I[Sign in]
    I --> J[Open Patient Portal]
    J --> K{Choose action}
    K --> L[View or update My Profile]
    K --> M[Open notification bell popover]
    K --> N[View own appointments]
    L --> O[Save profile changes]
    O --> J
    M --> P[Mark read or update preferences on My Profile]
    P --> J
    N --> J
    J --> Q[Log out]
    Q --> R([End])
```

## Doctor - Activity

```mermaid
flowchart TD
    A([Start]) --> B[Open Sign Up as Doctor]
    B --> C[Enter account, specialization, city, fee and license]
    C --> D{Server validation passes?}
    D -- No --> E[Display errors]
    E --> C
    D -- Yes --> F[Create Identity user]
    F --> G[Assign Doctor role]
    G --> H{ApproveDoctorsManually?}
    H -- Yes --> I[Create Pending DoctorProfile]
    I --> J[Show Pending confirmation]
    J --> K[Wait for Admin decision]
    K --> L{Profile status?}
    L -- Pending --> K
    L -- Rejected or Suspended --> M[Block doctor sign-in]
    L -- Approved --> N[Allow sign-in]
    H -- No --> O[Create Approved DoctorProfile]
    O --> P[Sign in and redirect to Doctor Dashboard]
    N --> Q[Open Doctor Dashboard]
    P --> Q
    Q --> R[Use appointment, video consultation and prescription features]
    R --> S[Log out]
    M --> S
    S --> T([End])
```

## Admin - Activity

```mermaid
flowchart TD
    A([Start]) --> B[Sign in with Admin role]
    B --> C{Credentials and role valid?}
    C -- No --> D[Show sign-in error]
    D --> B
    C -- Yes --> E[Open Admin Overview]
    E --> F[Open Admin Doctors and review pending registrations]
    F --> G{Decision}
    G -- Approve --> H[Set doctor status Approved]
    G -- Reject --> I[Set doctor status Rejected]
    H --> J[Refresh doctor list]
    I --> J
    J --> K[Review admin detail, patients, appointments, settings and reports]
    K --> E
    E --> L[Log out]
    L --> M([End])
```

## Patient - State

```mermaid
stateDiagram-v2
    [*] --> Active: Patient registration succeeds
    Active --> Suspended: Admin disables patient access
    Suspended --> Active: Admin restores access
```

## Doctor - State

```mermaid
stateDiagram-v2
    [*] --> Pending: Registration with manual approval on
    [*] --> Approved: Registration with manual approval off
    Pending --> Approved: Admin approves
    Pending --> Rejected: Admin rejects
    Approved --> Suspended: Admin suspends
    Suspended --> Approved: Admin reinstates
    Rejected --> [*]
```

## Admin - State

```mermaid
stateDiagram-v2
    [*] --> SignedOut
    SignedOut --> Authenticated: Valid Admin credentials and Admin role
    SignedOut --> Locked: Failed sign-in attempts reach Identity lockout threshold
    Locked --> SignedOut: Lockout period expires / authorized reset
    Authenticated --> SignedOut: Logout or session expiry
```

## Ownership notes

- Patient and account creation, patient profile DTO mapping, inbox persistence, preferences, and email/SMS adapters are in Malak's scope.
- Doctor profile creation and status persistence use `IDoctorProfileService` (`DoctorProfileService` real implementation, `FakeDoctorProfileService` for demos).
- SignalR Hub and realtime notifier are supplied by Mohamed.
- Shared layout bell/Toast and the authorization test helper are coordinated with Natalie.
``