using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RideReady.ViewModels;

namespace RideReady.Services
{
    /// <summary>Sends WhatsApp messages through Twilio's Messages API (plain text, or a Content template by its HX... SID).</summary>
    public class TwilioWhatsAppSender : IWhatsAppSender
    {
        private readonly HttpClient _httpClient;
        private readonly WhatsAppSettings _settings;

        public TwilioWhatsAppSender(HttpClient httpClient, IOptions<WhatsAppSettings> settings)
        {
            _httpClient = httpClient;
            _settings = settings.Value;
        }

        public Task SendAsync(string toPhone, string message)
        {
            if (string.IsNullOrWhiteSpace(_settings.TwilioTemplateContentSid))
            {
                return PostAsync(toPhone, new Dictionary<string, string> { ["Body"] = message });
            }

            return SendContentAsync(toPhone, _settings.TwilioTemplateContentSid, new[] { message });
        }

        /// <summary>On Twilio the "template name" is the Content SID (HX...).</summary>
        public Task SendTemplateAsync(string toPhone, string templateName, IReadOnlyList<string> parameters) =>
            SendContentAsync(toPhone, templateName, parameters);

        private Task SendContentAsync(string toPhone, string contentSid, IReadOnlyList<string> parameters)
        {
            // Same rules as Meta: one line, no empty variable.
            var variables = new Dictionary<string, string>();
            for (var i = 0; i < parameters.Count; i++)
            {
                var text = WhatsAppCloudApiSender.ToTemplateParameter(parameters[i]);
                variables[(i + 1).ToString()] = text.Length > 0 ? text : "-";
            }

            return PostAsync(toPhone, new Dictionary<string, string>
            {
                ["ContentSid"] = contentSid,
                ["ContentVariables"] = JsonSerializer.Serialize(variables),
            });
        }

        private async Task PostAsync(string toPhone, Dictionary<string, string> fields)
        {
            fields["From"] = ToWhatsApp(_settings.TwilioFromNumber);
            fields["To"] = ToWhatsApp(toPhone);

            var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://api.twilio.com/2010-04-01/Accounts/{_settings.TwilioAccountSid}/Messages.json")
            {
                Content = new FormUrlEncodedContent(fields)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.TwilioAccountSid}:{_settings.TwilioAuthToken}")));

            var response = await _httpClient.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException(
                    $"Twilio WhatsApp request failed ({(int)response.StatusCode} {response.StatusCode}): {body}");
            }
        }

        /// <summary>"whatsapp:+60123456789" from any phone format, including one that already has the prefix.</summary>
        private static string ToWhatsApp(string phone) => "whatsapp:+" + PhoneLinks.ToInternational(phone);
    }
}
