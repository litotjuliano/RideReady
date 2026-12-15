using RideReady.Services;

namespace RideReady.ViewModels
{
    /// <summary>The Super Admin WhatsApp settings form. Token inputs are always empty when shown; blank on save means "keep the saved one".</summary>
    public class WhatsAppSettingsViewModel
    {
        public string Provider { get; set; } = WhatsAppProviders.Facebook;
        public string OperatorPhone { get; set; } = string.Empty;

        public string ApiUrl { get; set; } = string.Empty;
        public string PhoneNumberId { get; set; } = string.Empty;
        public string BusinessAccountId { get; set; } = string.Empty;
        public string AccessToken { get; set; } = string.Empty;
        public string TemplateName { get; set; } = string.Empty;
        public string TemplateLanguage { get; set; } = "en";
        public string DriverDetailsTemplateName { get; set; } = string.Empty;

        public string TwilioAccountSid { get; set; } = string.Empty;
        public string TwilioAuthToken { get; set; } = string.Empty;
        public string TwilioFromNumber { get; set; } = string.Empty;
        public string TwilioTemplateContentSid { get; set; } = string.Empty;
        public string TwilioDriverDetailsContentSid { get; set; } = string.Empty;

        /// <summary>A token is already saved (shown as "saved", never the value).</summary>
        public bool HasAccessToken { get; set; }
        public bool HasAuthToken { get; set; }

        /// <summary>What the last "Copy templates from Facebook" did, one entry per template.</summary>
        public IReadOnlyList<TemplateCopyResult> CopyResults { get; set; } = new List<TemplateCopyResult>();

        public TwilioApprovalStatus MainStatus { get; set; } = new("not-set", null);
        public TwilioApprovalStatus DriverDetailsStatus { get; set; } = new("not-set", null);

        /// <summary>Twilio is the active provider but a template is still waiting for, or failed, WhatsApp approval.</summary>
        public bool ShowApprovalWarning => Provider == WhatsAppProviders.Twilio
            && (NotApproved(MainStatus) || NotApproved(DriverDetailsStatus));

        private static bool NotApproved(TwilioApprovalStatus s) => s.Status is "received" or "pending" or "rejected" or "paused" or "disabled";

        /// <summary>The page model for the saved settings: tokens are left out, only whether they exist is kept.</summary>
        public static WhatsAppSettingsViewModel From(WhatsAppSettings s) => new()
        {
            Provider = s.Provider,
            OperatorPhone = s.OperatorPhone,
            ApiUrl = s.ApiUrl,
            PhoneNumberId = s.PhoneNumberId,
            BusinessAccountId = s.BusinessAccountId,
            HasAccessToken = s.AccessToken.Length > 0,
            TemplateName = s.TemplateName,
            TemplateLanguage = s.TemplateLanguage,
            DriverDetailsTemplateName = s.DriverDetailsTemplateName,
            TwilioAccountSid = s.TwilioAccountSid,
            HasAuthToken = s.TwilioAuthToken.Length > 0,
            TwilioFromNumber = s.TwilioFromNumber,
            TwilioTemplateContentSid = s.TwilioTemplateContentSid,
            TwilioDriverDetailsContentSid = s.TwilioDriverDetailsContentSid,
        };

        public WhatsAppSettings ToSettings() => new()
        {
            Provider = Provider ?? string.Empty,
            OperatorPhone = OperatorPhone ?? string.Empty,
            ApiUrl = ApiUrl ?? string.Empty,
            PhoneNumberId = PhoneNumberId ?? string.Empty,
            BusinessAccountId = BusinessAccountId ?? string.Empty,
            AccessToken = AccessToken ?? string.Empty,
            TemplateName = TemplateName ?? string.Empty,
            TemplateLanguage = TemplateLanguage ?? string.Empty,
            DriverDetailsTemplateName = DriverDetailsTemplateName ?? string.Empty,
            TwilioAccountSid = TwilioAccountSid ?? string.Empty,
            TwilioAuthToken = TwilioAuthToken ?? string.Empty,
            TwilioFromNumber = TwilioFromNumber ?? string.Empty,
            TwilioTemplateContentSid = TwilioTemplateContentSid ?? string.Empty,
            TwilioDriverDetailsContentSid = TwilioDriverDetailsContentSid ?? string.Empty,
        };
    }
}
