using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RideReady.Services
{
    /// <param name="Slot">"Main" or "DriverDetails".</param>
    /// <param name="Outcome">"Copied", "Created" (created in Twilio but the approval request failed), "Skipped" or "NotCopied".</param>
    public record TemplateCopyResult(string Slot, string TemplateName, string Outcome, string Detail, string? ContentSid);

    public interface ITemplateCopyService
    {
        /// <summary>Copies the approved Meta templates the app uses (main and driver-details) into Twilio and asks WhatsApp to approve them.</summary>
        Task<IReadOnlyList<TemplateCopyResult>> CopyFromFacebookAsync(WhatsAppSettings settings, CancellationToken ct = default);
    }

    public class TemplateCopyService : ITemplateCopyService
    {
        private const string TwilioContentUrl = "https://content.twilio.com/v1/Content";
        private readonly HttpClient _http;

        public TemplateCopyService(HttpClient http) => _http = http;

        public async Task<IReadOnlyList<TemplateCopyResult>> CopyFromFacebookAsync(WhatsAppSettings s, CancellationToken ct = default)
        {
            var results = new List<TemplateCopyResult>();
            if (!string.IsNullOrWhiteSpace(s.TemplateName))
                results.Add(await CopyOneAsync("Main", s.TemplateName, s.TwilioTemplateContentSid, s, ct));
            if (!string.IsNullOrWhiteSpace(s.DriverDetailsTemplateName))
                results.Add(await CopyOneAsync("DriverDetails", s.DriverDetailsTemplateName, s.TwilioDriverDetailsContentSid, s, ct));
            return results;
        }

        private async Task<TemplateCopyResult> CopyOneAsync(string slot, string name, string existingSid, WhatsAppSettings s, CancellationToken ct)
        {
            TemplateCopyResult NotCopied(string detail) => new(slot, name, "NotCopied", detail, null);

            if (!string.IsNullOrWhiteSpace(existingSid))
                return new(slot, name, "Skipped", "Already has a Twilio Content SID. Clear it first to copy again.", existingSid);
            if (string.IsNullOrWhiteSpace(s.BusinessAccountId) || string.IsNullOrWhiteSpace(s.AccessToken) || string.IsNullOrWhiteSpace(s.ApiUrl))
                return NotCopied("Save the Facebook API URL, access token and Business Account ID first.");
            if (string.IsNullOrWhiteSpace(s.TwilioAccountSid) || string.IsNullOrWhiteSpace(s.TwilioAuthToken))
                return NotCopied("Save the Twilio Account SID and Auth token first.");

            try
            {
                // 1. Read the approved template from Meta.
                var language = string.IsNullOrWhiteSpace(s.TemplateLanguage) ? "en" : s.TemplateLanguage;
                var metaUrl = $"{s.ApiUrl}/{s.BusinessAccountId}/message_templates?name={Uri.EscapeDataString(name)}&fields=name,language,status,category,components";
                using var metaRequest = new HttpRequestMessage(HttpMethod.Get, metaUrl);
                metaRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.AccessToken);
                using var metaResponse = await _http.SendAsync(metaRequest, ct);
                var metaBody = await metaResponse.Content.ReadAsStringAsync(ct);
                if (!metaResponse.IsSuccessStatusCode) return NotCopied($"Facebook said ({(int)metaResponse.StatusCode}): {metaBody}");

                using var meta = JsonDocument.Parse(metaBody);
                var template = meta.RootElement.TryGetProperty("data", out var data)
                    ? data.EnumerateArray().FirstOrDefault(t => t.GetProperty("name").GetString() == name && t.GetProperty("language").GetString() == language)
                    : default;
                if (template.ValueKind != JsonValueKind.Object) return NotCopied($"No template named '{name}' in language '{language}' was found on Facebook.");

                var status = template.GetProperty("status").GetString();
                if (status != "APPROVED") return NotCopied($"Facebook has not approved this template yet (status {status}).");

                string? bodyText = null;
                foreach (var component in template.GetProperty("components").EnumerateArray())
                {
                    var type = component.GetProperty("type").GetString();
                    if (type == "BODY") bodyText = component.GetProperty("text").GetString();
                    else return NotCopied($"Only templates with just a text body can be copied; this one also has {type}.");
                }
                if (string.IsNullOrEmpty(bodyText)) return NotCopied("The Facebook template has no text body.");
                var category = template.TryGetProperty("category", out var cat) ? cat.GetString() ?? "UTILITY" : "UTILITY";

                // 2. Create the same text in Twilio. Sample values are required for approval review.
                var variables = Regex.Matches(bodyText, @"\{\{(\d+)\}\}").Select(m => m.Groups[1].Value).Distinct()
                    .ToDictionary(n => n, n => $"Sample {n}");
                using var create = TwilioRequest(HttpMethod.Post, TwilioContentUrl, s, new
                {
                    friendly_name = name,
                    language,
                    variables,
                    types = new Dictionary<string, object> { ["twilio/text"] = new { body = bodyText } },
                });
                using var createResponse = await _http.SendAsync(create, ct);
                var createBody = await createResponse.Content.ReadAsStringAsync(ct);
                if (!createResponse.IsSuccessStatusCode) return NotCopied($"Twilio said ({(int)createResponse.StatusCode}): {createBody}");
                using var created = JsonDocument.Parse(createBody);
                var sid = created.RootElement.GetProperty("sid").GetString()!;

                // 3. Ask WhatsApp (through Twilio) to approve it.
                using var approve = TwilioRequest(HttpMethod.Post, $"{TwilioContentUrl}/{sid}/ApprovalRequests/whatsapp", s, new
                {
                    name = Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9_]", "_"),
                    category,
                });
                using var approveResponse = await _http.SendAsync(approve, ct);
                if (!approveResponse.IsSuccessStatusCode)
                {
                    var approveBody = await approveResponse.Content.ReadAsStringAsync(ct);
                    return new(slot, name, "Created", $"Created in Twilio, but the approval request failed ({(int)approveResponse.StatusCode}): {approveBody}", sid);
                }

                return new(slot, name, "Copied", "Created in Twilio and sent to WhatsApp for approval.", sid);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return NotCopied($"Could not finish: {ex.Message}");
            }
        }

        internal static HttpRequestMessage TwilioRequest(HttpMethod method, string url, WhatsAppSettings s, object? json = null)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{s.TwilioAccountSid}:{s.TwilioAuthToken}")));
            if (json != null) request.Content = JsonContent.Create(json);
            return request;
        }
    }
}
