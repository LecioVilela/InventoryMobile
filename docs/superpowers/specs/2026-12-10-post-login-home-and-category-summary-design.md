# Post-login Home, Categories module and category summary (design)

Spans two repos: InventoryAPI (new endpoint) and InventoryMobile (new Home, rename). Sized as a small change in each. All UI text and API contracts in English.

## Intent
After login the user lands on a Home that is not the categories list. Categories becomes a module reached from the flyout menu, like Products and Stock will be. The app is growing into a full inventory product, so Home is the entry point to modules and a place for per-module summaries.

## Goals
- InventoryAPI: `GET /api/users/me` returns `{ "userId": guid, "userName": string }`, where `userName` is the registered username, read from the user's row (the JWT only carries the id). Additive: old apps ignore the new field. 401 and existing behavior unchanged; if the user row is gone, respond 401.
- InventoryAPI, user name rule at registration (`POST /api/users`): `username` is required, never null or empty, 1 to 80 characters, letters A-Z/a-z only (no accents, digits, dots or other symbols), words separated by single spaces, with no leading, trailing or double spaces (regex `^[A-Za-z]+( [A-Za-z]+)*$`). Violations return 400 with the error under `username`, like the existing null-character check. The domain `InventoryUser` also rejects a null or blank username. The DB column is already `NOT NULL`; no migration and no check constraint, so existing accounts keep working (user's decision). The response `userName` is a non-null string.
- InventoryAPI: `GET /api/categories/summary` returns `{ "activeCount": int, "inactiveCount": int }` for the authenticated owner only (same ownership rules as the list), requires auth, 401 without a token, documented in OpenAPI like the other endpoints.
- InventoryMobile: a new `HomePage` (post-login), shown after login and as the first flyout item **Home**. The current categories page is renamed `CategoriesPage` (class, XAML, route `CategoriesPage`, flyout item **Categories**), with `HomeViewModel` renamed `CategoriesViewModel` and the tests renamed to match.
- Home shows: greeting "Welcome, {userName}", one shortcut card per module (Categories active and tappable; Products, Stock, Suppliers as disabled "Coming soon"), and category counts "Active" and "Inactive" from the summary endpoint.
- Login navigates to `//HomePage`; sign out still returns to `//LoginPage`.

## Non-goals
- No Products, Stock or Suppliers screens, no low-stock alerts or recent movements.
- No `totalCount` on the list endpoint; the list contract is unchanged.
- No change to existing accounts' names and no DB check constraint.
- No e-mail in the greeting or elsewhere; no profile screen or editing the user name.

## Anti-goals
- Old app versions must keep working against the new API (additive change only).
- A missing `userName` (old API) or a failed `/users/me` must not block login or Home: greeting falls back to "Welcome".
- A failed or slow summary call must never block the Home or the shortcuts.
- The owner must never see another owner's counts.

## Constraints
- API deploy to Azure comes before the new app build relies on the endpoint. Until then, or on any error (404, network, 401), Home hides the counters (shows "--") and keeps shortcuts working.
- API: one query computing both counts, scoped by owner (e.g. grouped count), not two list calls.
- Existing rules: mobile tests link source files into `tests/InventoryMobile.Tests`; renamed files must be re-linked there.

## Approaches
- Counts via a dedicated summary endpoint (chosen): one call, no cost on the list, pattern reusable per module.
- `totalCount` on the list response: two calls (active/inactive), extra COUNT on every listing. Rejected by user.
- Paging everything in the app: no API change but many calls, worse as data grows. Rejected.

## Decided by the user
- Counts come from a new API endpoint (option "2" then "2": summary endpoint).
- The greeting shows the logged-in user name, so `/users/me` gains `userName`.
- Home has greeting, module shortcut cards and category counts; Categories moves behind the menu; rename Home→Categories.

## My calls (builder may adjust)
- Route name `summary` and field names `activeCount` / `inactiveCount`.
- Shortcut cards for future modules are disabled and labelled "Coming soon".
- Home refreshes counts on `OnAppearing`; counts show "--" while loading or on failure.
- Flyout order: Home, Categories.
- Mobile `CurrentUserResponse` gains `UserName` (nullable); the Home loads it with `ICurrentUserRepository` on appearing and caches it for the session.
- Tests for the user name rule (valid: `Lecio Vilela`, `demo`; invalid: empty, spaces only, `John3`, `Jo.hn`, `José`, double or edge spaces, 81 letters), then for `/users/me` (returns the registered username, 401 without token) and for the summary;  API integration tests (owner isolation, 401, empty = 0/0, counts after status change) and a unit test for the grouping; mobile tests for the Home view model (success, failure keeps shortcuts, loading state) and the renamed categories tests staying green.
- Order of work: API first (tests, commit after authorization, deploy is the user's step), then mobile, then update README, `startInventory.md` and give the simulator update command.
