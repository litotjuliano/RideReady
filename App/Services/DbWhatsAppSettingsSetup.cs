using Microsoft.Extensions.Options;

namespace RideReady.Services
{
    /// <summary>Overlays the settings saved in the database (if any) on top of what configuration provided.</summary>
    public class DbWhatsAppSettingsSetup : IConfigureOptions<WhatsAppSettings>
    {
        private readonly WhatsAppSettingsStore _store;

        public DbWhatsAppSettingsSetup(WhatsAppSettingsStore store) => _store = store;

        public void Configure(WhatsAppSettings options)
        {
            // shortcut: sync read, one tiny query per request scope; cache it if it ever shows up in profiling
            var saved = _store.LoadAsync().GetAwaiter().GetResult();
            if (saved == null) return;

            options.Provider = saved.Provider;
            options.ApiUrl = saved.ApiUrl;
            options.PhoneNumberId = saved.PhoneNumberId;
            options.BusinessAccountId = saved.BusinessAccountId;
            options.AccessToken = saved.AccessToken;
            options.TemplateName = saved.TemplateName;
            options.TemplateLanguage = saved.TemplateLanguage;
            options.DriverDetailsTemplateName = saved.DriverDetailsTemplateName;
            options.OperatorPhone = saved.OperatorPhone;
            options.TwilioAccountSid = saved.TwilioAccountSid;
            options.TwilioAuthToken = saved.TwilioAuthToken;
            options.TwilioFromNumber = saved.TwilioFromNumber;
            options.TwilioTemplateContentSid = saved.TwilioTemplateContentSid;
            options.TwilioDriverDetailsContentSid = saved.TwilioDriverDetailsContentSid;
        }
    }
}
