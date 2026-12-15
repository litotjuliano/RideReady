# Twilio WhatsApp Provider + Super Admin Settings Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add Twilio as a second WhatsApp provider and an owner-only Super Admin area whose Settings page switches between Facebook and Twilio, copies the Facebook templates to Twilio and shows their approval status.

**Architecture:** WhatsApp settings move from environment-only to one database row (secrets encrypted with ASP.NET Data Protection). The existing `IOptions<WhatsAppSettings>` is re-registered per request scope and filled from that row, so `NotificationService`, the retry job and all 28 existing test call sites keep their signatures. `IWhatsAppSender` is chosen per request from `WhatsAppSettings.Provider`. Super Admin is a separate cookie scheme + controller.

**Tech Stack:** ASP.NET Core 8 MVC, EF Core 8 (Npgsql; InMemory in tests), xunit, raw `HttpClient` for Twilio/Meta (no new package; the `Twilio` package already referenced is not used).

**Spec:** `docs/superpowers/specs/2026-12-15-twilio-whatsapp-super-admin-design.md` (deviation from the spec's "scoped `IWhatsAppSettingsProvider`": the per-scope `IOptions` override does the same job with far less churn; the spec leaves naming to the builder).

## Global Constraints

- `ActiveProvider` values are exactly `Facebook` and `Twilio`; default `Facebook`.
- `AccessToken` and `AuthToken` are stored encrypted, never rendered back to the page, never logged.
- Super Admin credentials come from `SuperAdmin__Username` / `SuperAdmin__Password`; if either is empty the area can never be signed into. Not linked from the public site or the normal admin header; reached at `/SuperAdmin`.
- Switch takes effect on the next message with no restart; no automatic fallback between providers.
- The database seeds once from the existing `WhatsAppSettings__*` env values with `ActiveProvider = Facebook`; afterwards the database wins.
- Saving an incomplete active provider is refused (Facebook needs ApiUrl, PhoneNumberId, AccessToken; Twilio needs AccountSid, AuthToken, FromNumber).
- Copy covers only `TemplateName` and `DriverDetailsTemplateName`, text-body templates only; re-run skips templates that already have a Twilio Content SID.
- All 428 existing tests stay green. Run tests with `dotnet test App/RideReady.csproj`.
- Twilio and Meta request shapes below come from memory of their APIs: confirm each against the current docs when implementing its task.

## Review Focus

- Data-protection keys lost or changed: decrypting stored secrets fails; the store must return empty tokens, not throw, and the Settings page must still open (Task 1).
- Tampered form post (`Provider=Other`, or a very long value): refused with a message, nothing saved (Task 5).
- `SuperAdmin__*` unset or empty, including an empty username/password submitted: never signs in (Task 4).
- A normal-admin cookie must not open `/SuperAdmin`; secrets must not appear in the page model on GET (Tasks 4, 5).
- Twilio API down or slow while opening Settings: page still renders with status "unavailable" (Task 7).

---

### Task 1: Settings storage with encrypted secrets

**Files:**
- Modify: `App/Services/WhatsAppSettings.cs` (add properties + constants)
- Create: `App/Models/WhatsAppProviderSetting.cs`, `App/Services/WhatsAppSettingsStore.cs`
- Modify: `App/Data/RideReadyDbContext.cs` (add `DbSet<WhatsAppProviderSetting> WhatsAppProviderSettings`)
- Create: migration via `dotnet ef migrations add AddWhatsAppProviderSettings --project App` (commit generated files)
- Test: `App/Tests/Services/WhatsAppSettingsStoreTests.cs`

**Interfaces:**
- Produces:
  - `WhatsAppSettings` gains `string Provider = "Facebook"`, `BusinessAccountId`, `TwilioAccountSid`, `TwilioAuthToken`, `TwilioFromNumber`, `TwilioTemplateContentSid`, `TwilioDriverDetailsContentSid` (all `string`, default empty), and `static class WhatsAppProviders { const string Facebook = "Facebook"; const string Twilio = "Twilio"; }`.
  - `WhatsAppProviderSetting` entity, `Id` always 1, one column per `WhatsAppSettings` property; the two tokens are stored as `AccessTokenProtected` / `TwilioAuthTokenProtected`; plus `UpdatedAt`.
  - `class WhatsAppSettingsStore(RideReadyDbContext context, IDataProtectionProvider protection)` with `Task<WhatsAppSettings?> LoadAsync()` (null when no row; tokens decrypted, empty string if decryption fails), `Task SaveAsync(WhatsAppSettings s)` (upsert row 1; an empty `AccessToken`/`TwilioAuthToken` keeps the stored one), `Task SeedIfEmptyAsync(WhatsAppSettings seed)` (inserts only when no row).

- [ ] **Step 1: Write failing tests** (InMemory context, `EphemeralDataProtectionProvider`): `SaveThenLoad_RoundTripsAllFields`; `Save_StoresTokensEncrypted` (raw `AccessTokenProtected` is non-empty and not equal to the plain token); `Save_WithBlankTokens_KeepsStoredTokens`; `SeedIfEmpty_InsertsOnce_SecondCallDoesNotOverwrite`; `Load_WithoutRow_ReturnsNull`; `Load_WhenKeysChanged_ReturnsEmptyTokensAndOtherFields` (save with one provider instance, load with a new `EphemeralDataProtectionProvider`).
- [ ] **Step 2:** Run `dotnet test App/RideReady.csproj --filter WhatsAppSettingsStoreTests`; expected: compile failure / FAIL.
- [ ] **Step 3:** Implement the properties, entity, `DbSet`, store (protector purpose `"RideReady.WhatsAppSettings"`; catch `CryptographicException` around `Unprotect`), then generate the migration.
- [ ] **Step 4:** Re-run the filter; expected: all PASS.
- [ ] **Step 5: Commit** `feat(whatsapp): store provider settings in the database with encrypted secrets`

### Task 2: Twilio sender and per-provider template names

**Files:**
- Create: `App/Services/TwilioWhatsAppSender.cs`, `App/Tests/Services/RecordingHttpHandler.cs`
- Modify: `App/Services/WhatsAppSettings.cs`, `App/Services/NotificationService.cs` (lines ~247-256)
- Test: `App/Tests/Services/TwilioWhatsAppSenderTests.cs`; extend `App/Tests/Services/NotificationServiceTests.cs`

**Interfaces:**
- Consumes: `WhatsAppSettings` from Task 1; `PhoneLinks.ToInternational(string)`; `WhatsAppCloudApiSender.ToTemplateParameter(string)` (internal static).
- Produces:
  - `class TwilioWhatsAppSender(HttpClient http, IOptions<WhatsAppSettings> settings) : IWhatsAppSender`.
  - `WhatsAppSettings.ActiveTemplate` and `ActiveDriverDetailsTemplate` (computed `string`): Facebook → `TemplateName` / `DriverDetailsTemplateName`; Twilio → `TwilioTemplateContentSid` / `TwilioDriverDetailsContentSid`.
  - Test helper `RecordingHttpHandler : HttpMessageHandler` with `List<(HttpRequestMessage Request, string Body)> Requests` and a constructor taking `Func<HttpRequestMessage, HttpResponseMessage>`.

- [ ] **Step 1: Write failing tests.** `TwilioWhatsAppSenderTests`: `SendAsync_WithoutContentSid_PostsBodyForm` (POST `https://api.twilio.com/2010-04-01/Accounts/{sid}/Messages.json`, Basic auth `sid:token`, form `From=whatsapp:+<digits>`, `To=whatsapp:+<digits>`, `Body=<message>`); `SendAsync_WithContentSid_PostsContentSidAndVariable1` (`ContentSid=HX..`, `ContentVariables={"1":"<single-line message>"}`, no `Body`); `SendTemplateAsync_UsesTemplateNameAsContentSidAndNumberedVariables` (variables `{"1":..,"2":..}`, blank value sent as `-`); `SendAsync_OnNon2xx_ThrowsWithResponseBody`; `From_AlreadyPrefixed_IsNotDoublePrefixed`. `NotificationServiceTests`: with `Provider = Twilio` and `TwilioDriverDetailsContentSid` empty, driver details go out as one line through `SendAsync`; with it set, through `SendTemplateAsync` using the Content SID.
- [ ] **Step 2:** Run both test classes; expected: FAIL.
- [ ] **Step 3:** Implement `TwilioWhatsAppSender` (form-encoded POST; same error style as `WhatsAppCloudApiSender.PostAsync`), the two computed properties, and switch `NotificationService` to `ActiveDriverDetailsTemplate` / `ActiveTemplate` where it now reads `DriverDetailsTemplateName` / `TemplateName`.
- [ ] **Step 4:** Run the whole suite; expected: PASS (428 + new).
- [ ] **Step 5: Commit** `feat(whatsapp): add the Twilio sender and pick template names per provider`

### Task 3: Live per-request settings and provider selection

**Files:**
- Create: `App/Services/WhatsAppServiceCollectionExtensions.cs`, `App/Services/DbWhatsAppSettingsSetup.cs`
- Modify: `App/Program.cs` (replace the WhatsApp registrations at lines ~57-62; add seeding after `MigrateAsync`)
- Test: `App/Tests/Services/WhatsAppProviderSelectionTests.cs`

**Interfaces:**
- Consumes: `WhatsAppSettingsStore`, `TwilioWhatsAppSender`, `WhatsAppCloudApiSender`.
- Produces: `IServiceCollection AddWhatsAppProviders(this IServiceCollection services, IConfiguration config)` registering: `Configure<WhatsAppSettings>(config.GetSection("WhatsAppSettings"))`; scoped `WhatsAppSettingsStore`; scoped `IConfigureOptions<WhatsAppSettings>` = `DbWhatsAppSettingsSetup` (copies every property from `store.LoadAsync()` when a row exists); `AddScoped<IOptions<WhatsAppSettings>>(sp => sp.GetRequiredService<IOptionsSnapshot<WhatsAppSettings>>())`; typed `HttpClient`s for both senders; scoped `IWhatsAppSender` returning the Twilio or Facebook sender by `Provider`.

- [ ] **Step 1: Write failing tests** (build a `ServiceCollection` with InMemory DB, `EphemeralDataProtectionProvider`, `AddWhatsAppProviders`): `NoRow_UsesConfigurationAndFacebookSender`; `RowWithTwilio_ResolvesTwilioSender`; `ChangingTheRow_TakesEffectInNextScopeWithoutRestart`; `OperatorPhoneFromRow_OverridesConfiguration`.
- [ ] **Step 2:** Run the filter; expected: FAIL.
- [ ] **Step 3:** Implement the extension (sync DB read in `DbWhatsAppSettingsSetup.Configure` with a `// shortcut: sync read, one tiny query per request; cache if it ever shows up in profiling` comment), call it from `Program.cs`, and after `MigrateAsync` seed: in a scope, `store.SeedIfEmptyAsync(scope.ServiceProvider.GetRequiredService<IOptions<WhatsAppSettings>>().Value)`.
- [ ] **Step 4:** Run the full suite; expected: PASS. Then run `run.bat`'s app (or `dotnet run`) and confirm `/health` is 200 and the new table exists with one seeded row.
- [ ] **Step 5: Commit** `feat(whatsapp): read settings from the database per request and pick the sender by provider`

### Task 4: Super Admin sign-in

**Files:**
- Create: `App/Services/SuperAdminCredentialsSettings.cs` (`Username`, `Password`), `App/Controllers/SuperAdminAuthController.cs`, `App/Controllers/SuperAdminController.cs` (for now only `Settings()` returning a placeholder view), `App/Views/SuperAdminAuth/Login.cshtml` (copy of `Views/AdminAuth/Login.cshtml`, heading "Super Admin"), `App/Views/SuperAdmin/Settings.cshtml` (placeholder)
- Modify: `App/Program.cs` (cookie scheme `SuperAdminAuth`, cookie name `RideReady.SuperAdminAuth`, `LoginPath=/SuperAdminAuth/Login`, `AccessDeniedPath` same; `Configure<SuperAdminCredentialsSettings>(GetSection("SuperAdmin"))`)
- Test: `App/Tests/Controllers/SuperAdminAuthControllerTests.cs`

**Interfaces:**
- Produces: `static bool SuperAdminAuthController.CredentialsMatch(SuperAdminCredentialsSettings c, string username, string password)` (internal; false when either configured value is empty; `CryptographicOperations.FixedTimeEquals` on UTF-8 bytes). `SuperAdminController` is `[Authorize(AuthenticationSchemes = "SuperAdminAuth")]`; `SuperAdminAuthController.Logout` carries the same attribute (same antiforgery reason as `AdminAuthController.Logout`). Login success redirects to `SuperAdmin/Settings`. Reuses `AdminLoginViewModel`.

- [ ] **Step 1: Write failing tests:** `CredentialsMatch_WithCorrectValues_IsTrue`; `..._WrongPassword_IsFalse`; `..._ConfiguredEmpty_IsFalseEvenForEmptyInput`; `..._OnlyUsernameConfigured_IsFalse`; attribute tests: `SuperAdminController_RequiresSuperAdminAuthScheme`, `Logout_RequiresSuperAdminAuthScheme`, and `AdminController_UsesAdminAuthScheme_NotSuperAdmin` (so an admin cookie cannot satisfy Super Admin).
- [ ] **Step 2:** Run the filter; expected: FAIL.
- [ ] **Step 3:** Implement controllers, views, scheme and settings registration following `AdminAuthController`.
- [ ] **Step 4:** Run the full suite; expected: PASS. Manually: `/SuperAdmin/Settings` redirects to `/SuperAdminAuth/Login`; normal admin login does not open it.
- [ ] **Step 5: Commit** `feat(admin): add the owner-only Super Admin sign-in`

### Task 5: Settings page (switch, save, test message)

**Files:**
- Create: `App/ViewModels/WhatsAppSettingsViewModel.cs`, `App/Services/WhatsAppSettingsValidator.cs`
- Modify: `App/Controllers/SuperAdminController.cs`, `App/Views/SuperAdmin/Settings.cshtml` (layout per the spec sketch: provider radios, Facebook and Twilio sections, shared operator phone, Save, test-message form), `App/Views/Shared` header partial for Super Admin with a Sign-out form (follow `Views/Admin/_AdminHeader.cshtml`)
- Test: `App/Tests/Controllers/SuperAdminControllerTests.cs`, `App/Tests/Services/WhatsAppSettingsValidatorTests.cs`

**Interfaces:**
- Consumes: `WhatsAppSettingsStore`, both concrete senders, `WhatsAppSettings`.
- Produces: `static IReadOnlyList<string> WhatsAppSettingsValidator.Validate(WhatsAppSettings merged)` (errors: unknown provider; missing required fields of the active provider; every field max 500 chars). `WhatsAppSettingsViewModel` = all `WhatsAppSettings` fields plus `bool HasAccessToken`, `bool HasAuthToken`; on GET both token inputs are empty. Controller: `Task<IActionResult> Settings()` (GET), `Task<IActionResult> Settings(WhatsAppSettingsViewModel m)` (POST, antiforgery), `Task<IActionResult> SendTest(string provider, string toPhone)` (POST, antiforgery). `SuperAdminController` constructor: `(WhatsAppSettingsStore store, WhatsAppCloudApiSender facebook, TwilioWhatsAppSender twilio)`; later tasks append parameters.

- [ ] **Step 1: Write failing tests.** Validator: `Facebook_MissingToken_Errors`, `Twilio_MissingSid_Errors`, `InactiveProviderIncomplete_IsAllowed`, `UnknownProvider_Errors`, `OverlongValue_Errors`. Controller (InMemory + store): `Get_NeverReturnsSecrets` (model tokens empty, `HasAccessToken` true); `Post_IncompleteActiveProvider_ModelStateError_NothingSaved`; `Post_BlankTokens_KeepsStoredTokens`; `Post_TamperedProvider_Refused`; `Post_Valid_SavesAndRedirectsWithSuccessMessage`; `SendTest_Twilio_PostsToTwilioWithSavedSettings` (RecordingHttpHandler) and `SendTest_ProviderError_ShowsErrorTextInTempData`; `SendTest_EmptyPhone_SendsNothing`.
- [ ] **Step 2:** Run the filters; expected: FAIL.
- [ ] **Step 3:** Implement. POST merges blank secrets from `store.LoadAsync()` before validating; errors added to `ModelState` and the form re-rendered; success uses `TempData["SuccessMessage"]` like `AdminController`.
- [ ] **Step 4:** Run the full suite; expected: PASS. Manually: switch provider, save, reload, confirm tokens never appear in page source.
- [ ] **Step 5: Commit** `feat(admin): Super Admin WhatsApp settings page with provider switch and test message`

### Task 6: Copy templates from Facebook

**Files:**
- Create: `App/Services/TemplateCopyService.cs`
- Modify: `App/Program.cs` (typed `HttpClient` registration), `App/Controllers/SuperAdminController.cs` (+ `ITemplateCopyService` ctor parameter, `CopyTemplates` POST), `App/Views/SuperAdmin/Settings.cshtml` (button + per-template result list)
- Test: `App/Tests/Services/TemplateCopyServiceTests.cs`, extend `SuperAdminControllerTests`

**Interfaces:**
- Produces: `record TemplateCopyResult(string Slot, string TemplateName, string Outcome, string Detail, string? ContentSid)` with `Slot` = `"Main"` | `"DriverDetails"` and `Outcome` = `"Copied"` | `"Created"` (created but approval request failed) | `"Skipped"` | `"NotCopied"`; `interface ITemplateCopyService { Task<IReadOnlyList<TemplateCopyResult>> CopyFromFacebookAsync(WhatsAppSettings s, CancellationToken ct = default); }`. Controller `CopyTemplates()` runs it with stored settings and saves returned SIDs into `TwilioTemplateContentSid` / `TwilioDriverDetailsContentSid`.
- Flow per configured Meta template name: skip when the matching Twilio SID is already set → `GET {ApiUrl}/{BusinessAccountId}/message_templates?name=<name>` with Bearer token; pick the `APPROVED` one in `TemplateLanguage`; `NotCopied` if missing, not approved, or it has HEADER/BUTTONS/FOOTER components → `POST https://content.twilio.com/v1/Content` (Basic auth; JSON `friendly_name`, `language`, `variables` with one sample per `{{n}}`, `types.twilio/text.body` = Meta body unchanged) → `POST https://content.twilio.com/v1/Content/{sid}/ApprovalRequests/whatsapp` (JSON `name` = lower-case with underscores, `category` from Meta). Missing `BusinessAccountId`, Facebook token, or Twilio SID/token → `NotCopied` with that reason.

- [ ] **Step 1: Write failing tests** (RecordingHttpHandler routing by URL): `Copy_ApprovedTextTemplate_CreatesAndSubmitsWithBodyUnchanged`; `Copy_ExistingSid_IsSkippedAndNoTwilioCall`; `Copy_TemplateNotApproved_NotCopiedWithReason`; `Copy_TemplateWithButtons_NotCopied`; `Copy_ApprovalSubmitFails_ReturnsCreatedWithSid`; `Copy_MetaError_NotCopiedWithProviderText`; `Copy_MissingBusinessAccountId_NotCopied`; `Copy_BothTemplates_ReturnsMainThenDriverDetails`. Controller: `CopyTemplates_SavesReturnedSidsAndKeepsOtherSettings`.
- [ ] **Step 2:** Run the filters; expected: FAIL.
- [ ] **Step 3:** Implement service, registration, action and result list on the page (each result shows outcome + detail).
- [ ] **Step 4:** Run the full suite; expected: PASS.
- [ ] **Step 5: Commit** `feat(admin): copy approved Facebook templates to Twilio`

### Task 7: Twilio approval status

**Files:**
- Create: `App/Services/TwilioApprovalStatusService.cs`
- Modify: `App/Program.cs`, `App/Controllers/SuperAdminController.cs` (GET loads statuses), `App/ViewModels/WhatsAppSettingsViewModel.cs` (+ `TwilioApprovalStatus MainStatus, DriverDetailsStatus`), `App/Views/SuperAdmin/Settings.cshtml` (badge + reason + Refresh link; warning beside Save when `Provider == Twilio` and a configured template is not `approved`)
- Test: `App/Tests/Services/TwilioApprovalStatusServiceTests.cs`, extend `SuperAdminControllerTests`

**Interfaces:**
- Produces: `record TwilioApprovalStatus(string Status, string? Reason)` with `Status` one of `received|pending|approved|rejected|paused|disabled|not-set|unavailable`; `interface ITwilioApprovalStatusService { Task<TwilioApprovalStatus> GetAsync(WhatsAppSettings s, string contentSid, CancellationToken ct = default); }` — `GET https://content.twilio.com/v1/Content/{sid}/ApprovalRequests`, reads `whatsapp.status` and `whatsapp.rejection_reason`; empty SID → `not-set`; any HTTP/timeout error → `unavailable` (never throws); 5-second timeout. Controller ctor gains `ITwilioApprovalStatusService`.

- [ ] **Step 1: Write failing tests:** `Get_Approved_ReturnsApproved`; `Get_Rejected_ReturnsReason`; `Get_EmptySid_NotSet_NoCall`; `Get_HttpError_Unavailable`; `Get_Timeout_Unavailable`; controller `Get_WhenStatusServiceUnavailable_StillReturnsView`.
- [ ] **Step 2:** Run the filters; expected: FAIL.
- [ ] **Step 3:** Implement service, registration, controller wiring and view bits.
- [ ] **Step 4:** Run the full suite; expected: PASS.
- [ ] **Step 5: Commit** `feat(admin): show Twilio template approval status`

### Task 8: Configuration, docs and end-to-end check

**Files:**
- Modify: `docker-compose.yml` (`SuperAdmin__Username: ${SUPERADMIN_USERNAME:-}`, `SuperAdmin__Password: ${SUPERADMIN_PASSWORD:-}`; add `SUPERADMIN_*` to the header comment), `docker-compose.local.yml` (`SuperAdmin__Username: superadmin`, `SuperAdmin__Password: ChangeMe123!`), `run.bat` (echo the Super Admin URL next to the admin line)

- [ ] **Step 1:** Make the edits above.
- [ ] **Step 2:** Run `dotnet build App/RideReady.csproj` and `dotnet test App/RideReady.csproj`; expected: 0 errors, all tests PASS (report the real count).
- [ ] **Step 3:** Run `run.bat`; verify `/health` 200, `/SuperAdminAuth/Login` signs in with the local credentials, Settings shows the seeded Facebook values with tokens hidden, saving Twilio with empty fields is refused, switching to Facebook and back persists. State plainly that Twilio and Meta live calls were not exercised.
- [ ] **Step 4: Commit** `chore(config): add Super Admin credentials to the compose files`
