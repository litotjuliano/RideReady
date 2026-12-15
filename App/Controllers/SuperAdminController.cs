using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RideReady.Services;
using RideReady.ViewModels;

namespace RideReady.Controllers
{
    [Authorize(AuthenticationSchemes = "SuperAdminAuth")]
    public class SuperAdminController : Controller
    {
        private readonly WhatsAppSettingsStore _store;
        private readonly WhatsAppCloudApiSender _facebook;
        private readonly TwilioWhatsAppSender _twilio;
        private readonly ITemplateCopyService _templateCopy;

        public SuperAdminController(WhatsAppSettingsStore store, WhatsAppCloudApiSender facebook, TwilioWhatsAppSender twilio, ITemplateCopyService templateCopy)
        {
            _store = store;
            _facebook = facebook;
            _twilio = twilio;
            _templateCopy = templateCopy;
        }

        public IActionResult Index() => RedirectToAction(nameof(Settings));

        [HttpGet]
        public async Task<IActionResult> Settings()
        {
            var model = WhatsAppSettingsViewModel.From(await _store.LoadAsync() ?? new WhatsAppSettings());
            if (TempData["CopyResults"] is string json)
            {
                model.CopyResults = System.Text.Json.JsonSerializer.Deserialize<List<TemplateCopyResult>>(json) ?? new();
            }
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CopyTemplates()
        {
            var saved = await _store.LoadAsync() ?? new WhatsAppSettings();
            var results = await _templateCopy.CopyFromFacebookAsync(saved);

            foreach (var result in results.Where(r => r.ContentSid != null && r.Outcome is "Copied" or "Created"))
            {
                if (result.Slot == "Main") saved.TwilioTemplateContentSid = result.ContentSid!;
                else saved.TwilioDriverDetailsContentSid = result.ContentSid!;
            }

            await _store.SaveAsync(saved);
            TempData["CopyResults"] = System.Text.Json.JsonSerializer.Serialize(results);
            return RedirectToAction(nameof(Settings));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(WhatsAppSettingsViewModel model)
        {
            var saved = await _store.LoadAsync() ?? new WhatsAppSettings();
            var merged = model.ToSettings();
            // A blank token field means "keep the saved one".
            if (merged.AccessToken.Length == 0) merged.AccessToken = saved.AccessToken;
            if (merged.TwilioAuthToken.Length == 0) merged.TwilioAuthToken = saved.TwilioAuthToken;

            var errors = WhatsAppSettingsValidator.Validate(merged);
            if (errors.Count > 0)
            {
                foreach (var error in errors) ModelState.AddModelError(string.Empty, error);
                model.AccessToken = model.TwilioAuthToken = string.Empty;
                model.HasAccessToken = saved.AccessToken.Length > 0;
                model.HasAuthToken = saved.TwilioAuthToken.Length > 0;
                return View(model);
            }

            await _store.SaveAsync(merged);
            TempData["SuccessMessage"] = $"Settings saved. WhatsApp now sends through {merged.Provider}.";
            return RedirectToAction(nameof(Settings));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendTest(string provider, string toPhone)
        {
            if (string.IsNullOrWhiteSpace(toPhone) || (provider != WhatsAppProviders.Facebook && provider != WhatsAppProviders.Twilio))
            {
                TempData["ErrorMessage"] = "Choose a provider and enter the phone number to send the test to.";
                return RedirectToAction(nameof(Settings));
            }

            try
            {
                var sender = provider == WhatsAppProviders.Twilio ? (IWhatsAppSender)_twilio : _facebook;
                await sender.SendAsync(toPhone, "RideReady test message: WhatsApp is working.");
                TempData["SuccessMessage"] = $"Test message sent through {provider}.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = $"The test message through {provider} failed: {ex.Message}";
            }

            return RedirectToAction(nameof(Settings));
        }
    }
}
