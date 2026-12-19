# Malak Pages - Responsive and Manual QA Checklist

This checklist records the browser checks to perform locally. It is not marked as passed by source inspection alone; check each item after running the site in a browser.

## Viewports

| Viewport | Suggested size | Result |
|---|---:|---|
| Small mobile | 360 x 800 | [ ] Pass / [ ] Fix |
| Common mobile | 390 x 844 | [ ] Pass / [ ] Fix |
| Tablet portrait | 768 x 1024 | [ ] Pass / [ ] Fix |
| Laptop | 1366 x 768 | [ ] Pass / [ ] Fix |
| Desktop | 1440 x 900 | [ ] Pass / [ ] Fix |

## Pages and behaviors

- [ ] Login: fields, validation summary, remember-me control, and submit button fit without horizontal scrolling.
- [ ] Sign Up Patient: patient fields, gender selector, blood type, allergies, validation messages, and conditional sections fit.
- [ ] Sign Up Doctor: specialization, city, fee, license, and the active manual-approval/Pending or auto-approval notice fit and remain usable.
- [ ] Patient portal: home/doctor search, My Profile (with Notification Preferences), My Care summary cards, and appointment list stack correctly on narrow screens.
- [ ] Doctor Dashboard: profile summary, schedule, and appointment list do not overflow.
- [ ] Admin pages (`/Admin/Overview`, `/Admin/Doctors`, `/Admin/Patients`, `/Admin/Appointments`, `/Admin/Settings`): doctor detail review, status actions, settings form, and tables remain usable on mobile; tables scroll inside their container. Verify configured clinic name in the header/title and that turning **Allow dark mode** off hides the toggle and keeps light theme.
- [ ] My Profile: long medical-history and allergy text areas resize and labels remain readable.
- [ ] Header bell popover: notification items, links, mark-read actions, and empty state remain usable on mobile.
- [ ] Notification Preferences (inside My Profile): all four options and save button remain visible and keyboard-accessible.
- [ ] Doctor Profile: details and primary action remain visible without horizontal page scrolling.

## Interaction and accessibility checks

- [ ] Every input has a visible label and validation messages are readable.
- [ ] Keyboard tab order follows the visual order; buttons and links show focus styles.
- [ ] Hidden Patient/Doctor conditional fields are disabled and not submitted for the other account type.
- [ ] Long emails, phone numbers, and notification bodies wrap safely.
- [ ] No horizontal page scroll at the small-mobile widths (a contained table scroll is acceptable).
- [ ] Contrast remains sufficient in the current theme.

## Evidence

Record browser, viewport, date, page, result, and screenshot filename for any issue. Fix all overflow, clipped controls, and inaccessible actions before the responsive review is considered complete.
