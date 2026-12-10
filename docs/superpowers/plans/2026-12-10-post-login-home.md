# Mobile: post-login Home, Categories module and Welcome name — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Land users on a new Home after login (welcome name, module shortcuts, category counts) and move the categories list to a `CategoriesPage` reachable from the flyout.

**Architecture:** Rename the current page and view model to Categories, then add a new `HomePage`/`HomeViewModel` that reads `/users/me` and `/categories/summary` through the existing repositories. The route `HomePage` stays, so `LoginViewModel` (`GoToAsync("//HomePage")`) is unchanged.

**Tech Stack:** .NET MAUI Shell (net10.0), CommunityToolkit.Mvvm, NUnit.

**Spec:** `docs/superpowers/specs/2026-12-10-post-login-home-and-category-summary-design.md`
**Depends on:** InventoryAPI plan `2026-12-10-username-rule-and-category-summary.md` deployed for the real data. Until then the app must degrade gracefully.

## Global Constraints

- English UI text. Greeting `Welcome, {userName}`; fallback `Welcome` when the name is missing or the call fails.
- Counters show `--` while loading, on any failure, or when `canManageCategories` is false (mock login).
- A failed `/users/me` or summary call never blocks Home or the shortcuts, and never signs the user out on non-401 errors.
- Shortcut cards: **Categories** active; **Products**, **Stock**, **Suppliers** disabled with the label "Coming soon".
- Flyout order: Home, Categories. Login keeps the flyout disabled. Existing categories behavior and tests unchanged.
- Test project links source files explicitly (`tests/InventoryMobile.Tests/InventoryMobile.Tests.csproj`); every renamed or new plain-.NET file must be re-linked there.

## Review Focus

- `userName` absent or `null` in `/users/me` (old API): greeting `Welcome`.
- Summary returns 404 or throws: counters `--`, Home stays usable, no crash.
- Rapid reopen of Home (OnAppearing twice): no duplicate overlapping loads.
- Sign out then log in as another user: Home shows the new user's name, not a cached one.
- Tapping "Coming soon" cards does nothing; tapping Categories navigates to `//CategoriesPage` and back via flyout Home works.

---

### Task 1: Rename Home to Categories

**Files:**
- Rename (use `git mv`): `Views/HomePage.xaml(.cs)` → `Views/CategoriesPage.xaml(.cs)`; `ViewModels/HomeViewModel.cs` → `ViewModels/CategoriesViewModel.cs`; `tests/InventoryMobile.Tests/HomeViewModelEditTests.cs` → `CategoriesViewModelEditTests.cs`
- Modify: the renamed files (class names, `x:Class`, `x:DataType`, test class name), `AppShell.xaml` (the Categories `ShellContent` gets `Route="CategoriesPage"` and `views:CategoriesPage`; temporarily keep it the only content so the app still runs), `MauiProgram.cs` (register `CategoriesPage`, `CategoriesViewModel`), `tests/.../InventoryMobile.Tests.csproj` links, `LoginViewModel.cs:77` to `"//CategoriesPage"` (temporary, reverted in Task 3).

**Interfaces:**
- Produces: `CategoriesViewModel` (same members and constructor as today's `HomeViewModel`), `CategoriesPage` (same members as `HomePage`), route `CategoriesPage`.

- [ ] **Step 1:** Rename the test class and file first so the suite references `CategoriesViewModel`. Run `dotnet test` in `tests/InventoryMobile.Tests`. Expected: FAIL (type not found).
- [ ] **Step 2:** Perform the renames and edits listed above (pure rename, no behavior change; `Title` stays "Categories").
- [ ] **Step 3:** Run `dotnet test` (Expected: 32 PASS) and build Mac Catalyst and iOS Simulator with the commands in `~/Documents/startInventory.md` (Expected: 0 errors).
- [ ] **Step 4: Commit** `refactor: rename Home to Categories` (after authorization).

### Task 2: Home data layer and view model

**Files:**
- Create: `Models/Response/CategorySummaryResponse.cs`, `ViewModels/HomeViewModel.cs`
- Modify: `Models/Response/CurrentUserResponse.cs`, `Repositories/Categories/ICategoryRepository.cs`, `Repositories/Categories/CategoryRepository.cs`, the fake in `tests/.../CategoriesViewModelEditTests.cs` and any other `ICategoryRepository` fake, `tests/.../InventoryMobile.Tests.csproj` (link `CurrentUserResponse.cs`, `ICurrentUserRepository.cs`, `HomeViewModel.cs`)
- Test: `tests/InventoryMobile.Tests/HomeViewModelTests.cs` (new), `tests/InventoryMobile.Tests/CategoryRepositoryUpdateTests.cs` (summary request)

**Interfaces:**
- Produces:
  - `public sealed record CategorySummaryResponse([property: JsonPropertyName("activeCount")] int ActiveCount, [property: JsonPropertyName("inactiveCount")] int InactiveCount);`
  - `CurrentUserResponse(Guid UserId, string? UserName = null)` with `[JsonPropertyName("userName")]` on `UserName`
  - `Task<CategorySummaryResponse> ICategoryRepository.GetSummaryAsync(CancellationToken cancellationToken)` calling `GET categories/summary` through `AuthenticatedApiClient`
  - `public sealed partial class HomeViewModel : BaseViewModel` with ctor `(ICurrentUserRepository currentUser, ICategoryRepository categories, bool canLoad)`, observable `string GreetingText` (default `"Welcome"`), `string ActiveCountText`, `string InactiveCountText` (default `"--"`), and `[RelayCommand] Task LoadAsync(CancellationToken)`; `Title = "Home"`.

- [ ] **Step 1: Failing tests** in `HomeViewModelTests` with fakes: `LoadAsync_Success_ShowsNameAndCounts` (greeting `Welcome, Ana Silva`, counts `"12"`/`"3"`); `LoadAsync_NameMissing_FallsBackToWelcome` (null and blank); `LoadAsync_SummaryFails_KeepsDashesAndGreeting`; `LoadAsync_CurrentUserFails_StillLoadsCounts`; `LoadAsync_CannotLoad_DoesNotCallRepositories`; `LoadAsync_WhileRunning_SecondCallIgnored`; `LoadAsync_SecondUser_ReplacesPreviousName`. In `CategoryRepositoryUpdateTests` add a `GetSummaryAsync_ParsesCounts` case following that file's existing HTTP-fake style.
- [ ] **Step 2: Run** `dotnet test --filter "HomeViewModelTests|GetSummaryAsync"`. Expected: FAIL.
- [ ] **Step 3: Implement** the interfaces. `LoadAsync`: return if `IsBusy` or `!canLoad`; set `IsBusy`; run the user and summary calls independently, each in its own try/catch (`Exception` except `OperationCanceledException`), so one failure leaves the other's result; reset to defaults at the start so a new user never sees the previous name.
- [ ] **Step 4: Run** `dotnet test`. Expected: all PASS.
- [ ] **Step 5: Commit** `feat: add home view model and category summary client` (after authorization).

### Task 3: Home page, flyout and navigation

**Files:**
- Create: `Views/HomePage.xaml`, `Views/HomePage.xaml.cs`
- Modify: `AppShell.xaml` (Home `ShellContent` `Title="Home"`, `Route="HomePage"`, listed before Categories), `MauiProgram.cs` (register `HomePage` transient, `HomeViewModel` transient with `canLoad: useRealLogin`), `ViewModels/LoginViewModel.cs:77` back to `"//HomePage"`

**Interfaces:**
- Consumes: `HomeViewModel` from Task 2, route `CategoriesPage` from Task 1.
- Produces: `HomePage(HomeViewModel)` whose `OnAppearing` runs `LoadCommand`; Categories card `Clicked` calls `Shell.Current.GoToAsync("//CategoriesPage")`.

- [ ] **Step 1: Implement** the page: title "Home"; greeting label bound to `GreetingText` (heading); two stat cards (Active, Inactive) bound to the count texts; a grid of four shortcut cards, Categories enabled, others `IsEnabled="False"` with a "Coming soon" caption. Phone: single column; larger idioms: two columns, `MaximumWidthRequest="780"` like the categories page.
- [ ] **Step 2: Build** Mac Catalyst and iOS Simulator (commands in `~/Documents/startInventory.md`) and run `dotnet test`. Expected: 0 errors, all PASS.
- [ ] **Step 3: Manual check (user):** login lands on Home with `Welcome, <name>`; counts match the Categories list; Categories card and flyout both open the list; flyout Home returns; Sign out still works and a second login shows the new name; with the old API, counters `--` and greeting `Welcome`.
- [ ] **Step 4: Commit** `feat: add post-login home` (after authorization).

### Task 4: Docs and simulator

**Files:** Modify `README.md` (navigation and Home), `~/Documents/startInventory.md` (flow, test count, resume point).

- [ ] **Step 1:** Describe Home, Categories module, flyout order and the API dependency; update the test count.
- [ ] **Step 2:** Give the user the simulator update command from `startInventory.md` (build + terminate + install, without launch), and the boot commands if the simulator is not Booted.
- [ ] **Step 3: Commit** `docs: describe post-login home` (README only, after authorization).
