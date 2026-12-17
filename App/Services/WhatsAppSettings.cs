namespace RideReady.Services
{
    public static class WhatsAppProviders
    {
        public const string Facebook = "Facebook";
        public const string Twilio = "Twilio";
    }

    public class WhatsAppSettings
    {
        /// <summary>Which provider sends messages: <see cref="WhatsAppProviders.Facebook"/> (Meta Cloud API) or <see cref="WhatsAppProviders.Twilio"/>.</summary>
        public string Provider { get; set; } = WhatsAppProviders.Facebook;

        /// <summary>WhatsApp Business Account id; only used to read the approved Meta templates when copying them to Twilio.</summary>
        public string BusinessAccountId { get; set; } = string.Empty;

        public string TwilioAccountSid { get; set; } = string.Empty;
        public string TwilioAuthToken { get; set; } = string.Empty;

        /// <summary>The Twilio WhatsApp sender number, e.g. "+60123456789" (a "whatsapp:" prefix is accepted).</summary>
        public string TwilioFromNumber { get; set; } = string.Empty;

        /// <summary>Twilio Content SID (HX...) of the template used for every message; same role as <see cref="TemplateName"/> on Facebook.</summary>
        public string TwilioTemplateContentSid { get; set; } = string.Empty;

        /// <summary>Twilio Content SID of the driver-details template; same role as <see cref="DriverDetailsTemplateName"/> on Facebook.</summary>
        public string TwilioDriverDetailsContentSid { get; set; } = string.Empty;

        /// <summary>The template used for every message on the active provider (Meta template name, or Twilio Content SID). Empty = plain text.</summary>
        public string ActiveTemplate => Provider == WhatsAppProviders.Twilio ? TwilioTemplateContentSid : TemplateName;

        /// <summary>The driver-details template on the active provider. Empty = the details go as one line.</summary>
        public string ActiveDriverDetailsTemplate => Provider == WhatsAppProviders.Twilio ? TwilioDriverDetailsContentSid : DriverDetailsTemplateName;

        public string ApiUrl { get; set; } = string.Empty;
        public string AccessToken { get; set; } = string.Empty;
        public string PhoneNumberId { get; set; } = string.Empty;
        public string OperatorPhone { get; set; } = string.Empty;

        /// <summary>
        /// Name of an approved WhatsApp message template with a single body variable ({{1}}).
        /// When set, every message is sent as that template with the message text as the variable, so it
        /// can reach recipients who haven't messaged the business in the last 24 hours. When empty, plain
        /// text is sent (only delivered inside the 24-hour customer-service window).
        /// </summary>
        public string TemplateName { get; set; } = string.Empty;

        /// <summary>Language code the template was approved in (e.g. "en", "en_US").</summary>
        public string TemplateLanguage { get; set; } = "en";

        /// <summary>
        /// Optional approved template for the driver-details message to the customer. It has one variable per detail
        /// (booking, driver, phone, vehicle, route, pick up, drop-off, passengers, fare) so the message arrives on separate lines.
        /// When empty, that message is sent through <see cref="TemplateName"/> as one line instead.
        /// </summary>
        public string DriverDetailsTemplateName { get; set; } = string.Empty;
    }
}
