# Twilio as a second WhatsApp provider + Super Admin settings

Date: 2026-12-15 · Status: awaiting approval

## Intent
WhatsApp today goes directly through Meta's Cloud API, configured only by environment variables (read once at startup). The owner finds Twilio easier to get approved and set up, and wants it as a **second option** they can switch to from a private dashboard, without editing the server or restarting. Not a failover: the owner chooses one active provider.

## Goals
- Twilio WhatsApp sender alongside the existing Meta sender; same `IWhatsAppSender` contract (`SendAsync`, `SendTemplateAsync`).
- Super Admin area for the owner only: separate login and cookie, unreachable with the normal admin login.
- Settings > WhatsApp page: pick Facebook or Twilio, edit each provider's fields, shared operator phone, "Send test message".
- Switch takes effect on the next message, no restart.
- **Copy templates from Facebook:** one button reads the two approved Meta templates in use and creates matching Twilio templates, so both providers send the same wording. The Twilio approval status of each is shown on the page.
- Existing Facebook setup keeps working untouched after deploy.

## Non-goals / anti-goals
- No automatic fallback between providers.
- No other template management (no editing, deleting or listing of arbitrary templates); only the two templates the app uses are copied.
- No other settings (email, maps, pricing, calendar) in the dashboard now. The area is built so they can be added later.
- No multi-user Super Admin, roles or password reset: one owner credential from the environment.
- Must not leak secrets: tokens never rendered back to the page or written to logs.
- Anti-goal: a switch that silently stops messages. A provider that is selected but incomplete must be refused at save.

## Constraints (from the code)
- `NotificationService` reads `WhatsAppSettings` (`OperatorPhone`, `TemplateName`, `DriverDetailsTemplateName`) from `IOptions` at construction; `NotificationRetryJob` and tests use `IWhatsAppSender`. Both must see live values.
- Data Protection keys persist at `DataProtection:KeysPath` (Program.cs). Encryption of secrets uses them. If the keys are lost, stored secrets can't be decrypted and must be re-entered.
- A WhatsApp number normally belongs to one provider at a time, so Twilio needs its own sender number (or the current number moved, which would stop the direct Meta setup). Customers will see a different sender number per provider. Registering the Twilio sender (a one-time Facebook login inside Twilio's console) is done by the owner outside the app.
- Meta templates are referenced by name; Twilio templates by Content SID with numbered variables. Twilio plain text (no template) only delivers inside the 24-hour window, same as Meta.
- 428 existing tests must stay green; migrations auto-apply on startup.

## Approaches considered
- **A. Database settings + separate Super Admin login (chosen).** Settings table, encrypted secrets, per-message sender choice.
- B. Only the active-provider flag in the database, credentials stay in the environment. Less code, but Twilio credentials still edited on the server. Rejected: not what the owner asked for.
- C. Settings file written by the dashboard. Needs a volume, secrets in plain text, lost on redeploy. Rejected.

## Design

**Storage.** New table `WhatsAppProviderSettings` (single row): `ActiveProvider` (`Facebook` | `Twilio`), Facebook fields (`ApiUrl`, `PhoneNumberId`, `AccessToken`, `BusinessAccountId` (WABA ID, used only to read templates), `TemplateName`, `TemplateLanguage`, `DriverDetailsTemplateName`), Twilio fields (`AccountSid`, `AuthToken`, `FromNumber`, `TemplateContentSid`, `DriverDetailsContentSid`), shared `OperatorPhone`, `UpdatedAt`. Approval status is not stored: it is fetched live from Twilio when the page opens or the owner presses Refresh. `AccessToken` and `AuthToken` are stored encrypted with `IDataProtector`. New EF migration.

**First run.** If the table is empty, seed one row from the current `WhatsAppSettings` configuration with `ActiveProvider = Facebook`. After that the database is the source of truth; the environment values only seed.

**Reading settings.** A scoped `IWhatsAppSettingsProvider` returns the current decrypted row per request (small query; no cache, so a switch is instant). `NotificationService` takes the operator phone and template names from it instead of `IOptions<WhatsAppSettings>`.

**Sending.** `WhatsAppCloudApiSender` (renamed role: Facebook sender) reads its settings from the provider instead of `IOptions`. New `TwilioWhatsAppSender`: `POST https://api.twilio.com/2010-04-01/Accounts/{sid}/Messages.json`, basic auth (SID : token), form fields `From=whatsapp:<from>`, `To=whatsapp:<intl phone>` (reusing `PhoneLinks.ToInternational`), then either `Body` (no template set) or `ContentSid` + `ContentVariables` (`{"1":"..."}`) when a Content SID is set. Non-2xx throws like the Facebook sender so the existing log-and-retry flow is unchanged. `IWhatsAppSender` is registered as a small dispatcher that reads `ActiveProvider` and delegates.

**Copy templates from Facebook.** New `ITemplateCopyService`. Button "Copy templates from Facebook" on the Twilio section (needs Facebook `BusinessAccountId` + token saved first; the token must have the `whatsapp_business_management` permission).
1. For each of `TemplateName` and `DriverDetailsTemplateName` that is set: `GET {ApiUrl}/{BusinessAccountId}/message_templates?name=<name>`; take the APPROVED template in the configured language and read its BODY text, variable count and category.
2. Create the Twilio content template: `POST https://content.twilio.com/v1/Content` with a friendly name equal to the Meta name, the same language, variables `{"1":..,"2":..}` and a `twilio/text` body = the Meta body, unchanged so the variables sit in the same places.
3. Submit it for WhatsApp approval: `POST https://content.twilio.com/v1/Content/{sid}/ApprovalRequests/whatsapp` with the same name (lower-cased, underscores) and category.
4. Save the returned Content SIDs into `TemplateContentSid` / `DriverDetailsContentSid`.

Re-running is safe: if a Content SID is already saved for a template, it is skipped and reported (no duplicates); the owner clears the field to copy again. Each step reports success or the provider's error text on the page; a failure leaves earlier steps' results saved. Meta templates that are missing, not approved, or use buttons/media/header are reported as "not copied" with the reason (only text-body templates are supported).

**Approval status.** Under each Twilio Content SID the page shows the WhatsApp status from `GET https://content.twilio.com/v1/Content/{sid}/ApprovalRequests` (received / pending / approved / rejected, plus the rejection reason) with a Refresh button. Sending a template that is not yet approved is not blocked by the app (Twilio rejects it and the error shows as for any failed send); the page shows a warning next to Save when the active provider is Twilio and a configured template is not approved.

**Super Admin.** New cookie scheme `SuperAdminAuth`, `SuperAdminAuthController` (login/logout) and `SuperAdminController` (`[Authorize(AuthenticationSchemes="SuperAdminAuth")]`). Credentials from `SuperAdmin__Username` / `SuperAdmin__Password`. If either is empty, the login always fails (area is disabled), never open. Constant-time comparison; same anti-forgery pattern as `AdminAuthController`. Not linked from the public site or the normal admin header; reached by URL `/SuperAdmin`. Add `SUPERADMIN_*` to `docker-compose.yml`, `docker-compose.local.yml` and `run.bat`'s `.env`.

**Settings page.** Radio for provider; both provider sections always editable. Secret inputs show a "saved" placeholder and are left unchanged when blank. Save validates the selected provider's required fields (Facebook: URL, phone number ID, token; Twilio: SID, token, from number) and refuses to save an incomplete active provider. "Send test message" sends a short text through the chosen provider to a phone number typed in, and shows the success or the provider's error. Clear confirmation and error messages via `TempData`, like the existing admin pages.

## Left to the builder
Exact view layout and styling (follow existing admin views), column lengths, naming of the dispatcher/provider classes, and test structure (fake `HttpMessageHandler` already exists for sender tests).

## Tests (minimum)
Twilio sender: request shape for body vs Content SID, error throws. Dispatcher picks the active provider. Settings save: secret kept when blank, incomplete active provider refused, secrets stored encrypted. Template copy and status: fake handlers for Meta and Twilio. Copy creates and submits each template with the body unchanged and saves the SIDs; an existing SID is skipped; a non-approved or non-text Meta template is reported, not copied. Status maps Twilio's response including the rejection reason.
Super Admin: unauthenticated redirected, normal admin cookie rejected, empty configured credentials never log in. Existing tests updated for the settings-provider constructor change.

## Calls I made (please check)
- One owner login from the environment, URL not linked anywhere.
- Test-message button included (not requested).
- Database seeds from the environment once, then the dashboard wins; changing `WHATSAPP_*` env vars later will not override it.
- Operator phone is shared by both providers.
- Copy covers only the two templates the app uses, and only plain-text-body templates.
- Twilio approval status is read live, not stored. Sending is not blocked while a template is pending.
- The Twilio and Meta API request shapes above are from my knowledge of their APIs; I will confirm them against current docs while building.
