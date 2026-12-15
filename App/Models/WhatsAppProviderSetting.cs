namespace RideReady.Models
{
    /// <summary>The single (Id = 1) row holding the WhatsApp provider settings edited from Super Admin. Tokens are stored encrypted.</summary>
    public class WhatsAppProviderSetting
    {
        public int Id { get; set; } = 1;
        public string ActiveProvider { get; set; } = "Facebook";

        public string ApiUrl { get; set; } = string.Empty;
        public string PhoneNumberId { get; set; } = string.Empty;
        public string BusinessAccountId { get; set; } = string.Empty;
        public string AccessTokenProtected { get; set; } = string.Empty;
        public string TemplateName { get; set; } = string.Empty;
        public string TemplateLanguage { get; set; } = "en";
        public string DriverDetailsTemplateName { get; set; } = string.Empty;

        public string TwilioAccountSid { get; set; } = string.Empty;
        public string TwilioAuthTokenProtected { get; set; } = string.Empty;
        public string TwilioFromNumber { get; set; } = string.Empty;
        public string TwilioTemplateContentSid { get; set; } = string.Empty;
        public string TwilioDriverDetailsContentSid { get; set; } = string.Empty;

        public string OperatorPhone { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
