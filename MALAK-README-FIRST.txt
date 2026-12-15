MALAK UPDATE - READ THIS FIRST

This is a full source folder based on the latest uploaded Ashraf branch, with Malak's Identity, EF Patient, Profile UI, and notification work added.

Do not replace your Git repository's entire folder blindly. Create a feature branch from the latest develop and compare/merge these files through Git. In particular, review Program.cs, ServiceRegistrations.cs, DevRole.cs, AccountController.cs and Shared/_Nav.cshtml because they are integration/shared files.

The .NET SDK was not available in the authoring environment, so a dotnet build/test could not be run here. Build and test it on the Windows Visual Studio machine before pushing.

See MALAK-IMPLEMENTATION-STATUS.md for the exact boundaries and local setup.


Additional independent work: Gender is now mapped through patient DTOs and forms; Malak-owned unit tests have been added; Patient/Doctor/Admin activity and state diagrams are in docs/Diagrams/malak-role-activity-and-state-diagrams.md; run the Responsive Review Checklist manually. Run dotnet build and dotnet test locally before pushing.

Third pass: see the 'Third pass' section at the end of MALAK-IMPLEMENTATION-STATUS.md (Link bug fix in NotificationFactory, Reminder preference enforced, Cairo time, preferences on My Profile, profile validation, session invalidation for deactivated patients, more tests). Program.cs has one new line - review it as a shared file.
