# Flyout menu, "Categories" title and logout (short design)

## Intent
The home screen is titled "Inventory", which reads like the app name, and there is no way to sign out. The app will grow into a full inventory product with many modules, so navigation must scale. All UI text is in English (app and API).

## Goals
- Home header reads **Categories**.
- After login, a flyout (hamburger) menu is available with module entries and **Sign out**.
- Sign out asks for confirmation, clears the stored session and returns to the login screen.

## Non-goals
- No new modules (Products, Stock, Suppliers); the menu only shows Categories now.
- No profile screen, no bottom tabs, no API changes.

## Anti-goals
- The menu must never be reachable from the login screen.
- Signing out must not leave a usable token in SecureStorage.

## Constraints
- .NET MAUI Shell, existing `SessionService.RemoveAccessTokenAsync`.
- Works on Mac Catalyst and iOS (iPhone and iPad); flyout is a drawer on phone.

## Approaches
1. **Native Shell flyout (chosen by user):** low code, built-in gesture and hamburger icon, scales per module.
2. Custom hamburger inside `HomePage`: full visual control but reimplements gesture, animation and navigation per module. Rejected.
3. Account menu or bottom tabs: shown as mockups, user chose the flyout.

## Design (decided)
- `AppShell`: enable flyout; the Login page keeps the menu hidden (`FlyoutBehavior="Disabled"` on its ShellContent) and the Home content uses `Flyout`. Flyout items: **Categories** (current page). Flyout footer: **Sign out**.
- Remove the hand-drawn blue header from `HomePage`; use the Shell navigation bar with title **Categories** and the hamburger icon. `HomeViewModel.Title` becomes "Categories".
- Sign out: confirmation alert "Sign out" / "Are you sure you want to sign out?" with **Sign out** and **Cancel**. On confirm: `ISessionService.RemoveAccessTokenAsync()`, then `Shell.Current.GoToAsync("//LoginPage")`. If clearing fails, show an error alert and stay signed in.

## Left to the builder (my calls)
- Exact flyout styling and header content (app name plus user e-mail if already available from `me`, else app name only).
- Adding a unit test for the sign-out flow (confirm, cancel, failure) following the existing test project.
- Updating README and `startInventory.md` with the new flow.
