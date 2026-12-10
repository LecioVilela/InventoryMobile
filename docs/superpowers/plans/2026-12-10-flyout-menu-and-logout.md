# Flyout Menu, "Categories" Title and Sign Out Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the hand-drawn "Inventory" header with a Shell nav bar titled "Categories", add a flyout menu after login, and add a confirmed Sign out.

**Architecture:** Sign-out logic lives in a plain-.NET `SignOutViewModel` (testable, linked into the test project like the other view models) that depends on `ISessionService` and a small `IShellHost` abstraction for dialogs and navigation. `AppShell` enables the flyout only for the Home content and binds the footer button to the view model.

**Tech Stack:** .NET MAUI Shell (net10.0), CommunityToolkit.Mvvm, NUnit.

**Spec:** `docs/superpowers/specs/2026-12-10-flyout-menu-and-logout-design.md`

## Global Constraints

- All UI text in English.
- Flyout never reachable from the login screen.
- Sign out must not leave a usable token in SecureStorage.
- Confirmation copy: title "Sign out", message "Are you sure you want to sign out?", buttons "Sign out" / "Cancel".
- Spec correction (my call): `/users/me` returns only `userId`, so the flyout header shows the app name only, no e-mail.

## Review Focus

- Cancel on the confirmation: token kept, no navigation.
- `RemoveAccessTokenAsync` throws: error alert, stay signed in, no navigation.
- `RemoveAccessTokenAsync` returns `false` (no token stored): still navigate to login.
- Double tap on Sign out: second call ignored while one is running.
- Back to login then log in again: Home shows Categories and the flyout again.

---

### Task 1: SignOutViewModel

**Files:**
- Create: `Services/IShellHost.cs`, `ViewModels/SignOutViewModel.cs`
- Modify: `tests/InventoryMobile.Tests/InventoryMobile.Tests.csproj` (add `Compile Include` links for both files)
- Test: `tests/InventoryMobile.Tests/SignOutViewModelTests.cs`

**Interfaces:**
- Produces:
  - `public interface IShellHost { Task<bool> ConfirmAsync(string title, string message, string accept, string cancel); Task AlertAsync(string title, string message, string cancel); Task GoToLoginAsync(); }` (namespace `InventoryMobile.Services`)
  - `public sealed partial class SignOutViewModel : BaseViewModel` with ctor `(ISessionService sessionService, IShellHost shellHost)` and `[RelayCommand] Task SignOutAsync()` (generates `SignOutCommand`).

- [ ] **Step 1: Write failing tests** in `SignOutViewModelTests.cs` with fakes for `ISessionService` (records removes, can throw/return false) and `IShellHost` (scripted confirm answer, records alerts and `GoToLoginAsync` calls). Test names and assertions:
  - `SignOutAsync_Confirmed_RemovesTokenThenGoesToLogin`: remove called once, login called once, no alerts.
  - `SignOutAsync_Cancelled_KeepsSessionAndStaysPut`: remove 0, login 0. Confirm received exactly ("Sign out", "Are you sure you want to sign out?", "Sign out", "Cancel").
  - `SignOutAsync_RemoveThrows_ShowsErrorAndDoesNotNavigate`: one alert titled "Sign out" with message "Unable to sign out. Please try again.", login 0, `IsBusy` false.
  - `SignOutAsync_NoStoredToken_StillGoesToLogin`: remove returns false, login 1.
  - `SignOutAsync_WhileRunning_SecondCallIgnored`: confirm blocked on a `TaskCompletionSource`; start two calls, release; remove called once.
- [ ] **Step 2: Run** `cd tests/InventoryMobile.Tests && dotnet test --filter SignOutViewModelTests`. Expected: FAIL (types not defined).
- [ ] **Step 3: Implement** `IShellHost` and `SignOutViewModel` per the Interfaces block. Flow: return if `IsBusy`; set `IsBusy`; confirm; if confirmed, `RemoveAccessTokenAsync()` in try/catch (catch -> `AlertAsync`, return), then `GoToLoginAsync()`; `IsBusy = false` in `finally`. Link both source files in the test csproj.
- [ ] **Step 4: Run** the same filter, then the full suite (`dotnet test`). Expected: all PASS (27 existing plus 5 new).
- [ ] **Step 5: Commit** `feat: add sign out view model` (only after user authorizes commits).

### Task 2: Flyout, Categories title and wiring

**Files:**
- Create: `Services/ShellHost.cs`
- Modify: `AppShell.xaml`, `AppShell.xaml.cs`, `App.xaml.cs`, `MauiProgram.cs`, `Views/HomePage.xaml` (remove the blue header Grid, adjust `RowDefinitions`), `ViewModels/HomeViewModel.cs:33` (`Title = "Categories"`), `tests/.../HomeViewModelEditTests.cs` only if a test asserts the old title.

**Interfaces:**
- Consumes: `IShellHost`, `SignOutViewModel` from Task 1.
- Produces: `internal sealed class ShellHost : IShellHost` using `Shell.Current.DisplayAlertAsync` and `Shell.Current.GoToAsync("//LoginPage")` (same API style as `LoginViewModel`).

- [ ] **Step 1: Implement** `ShellHost` and register `IShellHost -> ShellHost` (singleton) and `SignOutViewModel` (transient) in `MauiProgram.cs`.
- [ ] **Step 2: AppShell.** Constructor becomes `AppShell(SignOutViewModel signOut)` and sets `BindingContext = signOut`. In `App.CreateWindow` resolve it via `IPlatformApplication.Current!.Services.GetRequiredService<AppShell>()` and register `AppShell` as a singleton. In XAML: `FlyoutBehavior="Flyout"` on the Shell; `Shell.FlyoutBehavior="Disabled"` on the Login `ShellContent`; Login keeps `NavBarIsVisible="False"`; Home `ShellContent` drops `NavBarIsVisible="False"` and gets `Title="Categories"`. Flyout: `FlyoutHeader` with the text "Inventory"; the Home item is the only menu entry; `FlyoutFooter` holds a `Button` with text "Sign out" bound to `SignOutCommand` and `IsEnabled` bound to `IsNotBusy`.
- [ ] **Step 3: HomePage.** Delete the blue header Grid, move the content grid to row 0, keep the in-page "Categories" section label. Set `Title="Categories"` on the page.
- [ ] **Step 4: Build** using the same Mac Catalyst and iOS Simulator commands recorded in `~/Documents/startInventory.md`. Expected: 0 errors. Then `dotnet test` in the tests project. Expected: all PASS.
- [ ] **Step 5: Manual check** (user): login shows no hamburger and no nav bar; after login the bar reads "Categories" with ☰; Sign out -> confirm -> login screen, then log in again works; Cancel keeps you on Categories; check iPhone drawer and Mac/iPad layout.
- [ ] **Step 6: Commit** `feat: add flyout menu with Categories title and sign out` (after authorization).

### Task 3: Docs

**Files:** Modify `README.md` (features section), `~/Documents/startInventory.md` (flow, test count, resume point).

- [ ] **Step 1:** Describe the flyout and Sign out flow, update the test count (32 if all green).
- [ ] **Step 2: Commit** `docs: describe flyout menu and sign out` (README only; `startInventory.md` is outside git).
