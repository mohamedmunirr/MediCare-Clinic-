# Malak - Activity and State Diagrams

These diagrams cover the account, patient-profile, and notification scope owned by Malak, plus the role lifecycle that is shared with the team. Doctor-profile persistence and status transitions remain dependent on Leqaa's service; the doctor diagram shows that integration boundary explicitly.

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
    I --> J[Open Patient Dashboard]
    J --> K{Choose action}
    K --> L[View or update My Profile]
    K --> M[Open Notifications]
    K --> N[View own appointments]
    L --> O[Save profile changes]
    O --> J
    M --> P[Filter inbox / mark read / update preferences]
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
    G --> H[Request pending DoctorProfile from Leqaa's service]
    H --> I[Show Pending confirmation]
    I --> J[Wait for Admin decision]
    J --> K{Profile status?}
    K -- Pending --> J
    K -- Rejected or Suspended --> L[Block doctor sign-in]
    K -- Approved --> M[Allow sign-in]
    M --> N[Open Doctor Dashboard]
    N --> O[Use team-owned appointment and schedule features]
    O --> P[Log out]
    L --> P
    P --> Q([End])
```

## Admin - Activity

```mermaid
flowchart TD
    A([Start]) --> B[Sign in with Admin role]
    B --> C{Credentials and role valid?}
    C -- No --> D[Show sign-in error]
    D --> B
    C -- Yes --> E[Open Admin Dashboard]
    E --> F[Review pending doctor registrations]
    F --> G{Decision}
    G -- Approve --> H[Set doctor status Approved]
    G -- Reject --> I[Set doctor status Rejected]
    H --> J[Refresh dashboard]
    I --> J
    J --> K[Review patient access or other admin features]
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
    [*] --> Pending: Doctor registration succeeds
    Pending --> Approved: Admin approves
    Pending --> Rejected: Admin rejects
    Approved --> Suspended: Admin suspends
    Suspended --> Approved: Admin restores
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
- Doctor profile creation and status persistence are supplied by Leqaa's `IDoctorProfileService` implementation.
- SignalR Hub and realtime notifier are supplied by Mohamed.
- Shared layout bell/Toast and the authorization test helper are coordinated with Natalie.
``