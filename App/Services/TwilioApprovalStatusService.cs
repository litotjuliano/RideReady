using System.Text.Json;

namespace RideReady.Services
{
    /// <param name="Status">received, pending, approved, rejected, paused, disabled, not-set (no Content SID) or unavailable (could not ask Twilio).</param>
    public record TwilioApprovalStatus(string Status, string? Reason);

    public interface ITwilioApprovalStatusService
    {
        /// <summary>The WhatsApp approval status of a Twilio Content template. Never throws: a failure is reported as "unavailable".</summary>
        Task<TwilioApprovalStatus> GetAsync(WhatsAppSettings settings, string contentSid, CancellationToken ct = default);
    }

    public class TwilioApprovalStatusService : ITwilioApprovalStatusService
    {
        private readonly HttpClient _http;
        private readonly TimeSpan _timeout;

        public TwilioApprovalStatusService(HttpClient http, TimeSpan? timeout = null)
        {
            _http = http;
            _timeout = timeout ?? TimeSpan.FromSeconds(5);
        }

        public async Task<TwilioApprovalStatus> GetAsync(WhatsAppSettings s, string contentSid, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(contentSid)) return new("not-set", null);
            if (string.IsNullOrWhiteSpace(s.TwilioAccountSid) || string.IsNullOrWhiteSpace(s.TwilioAuthToken))
                return new("unavailable", "Save the Twilio Account SID and Auth token first.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_timeout);
            try
            {
                using var request = TemplateCopyService.TwilioRequest(HttpMethod.Get,
                    $"https://content.twilio.com/v1/Content/{Uri.EscapeDataString(contentSid)}/ApprovalRequests", s);
                using var response = await _http.SendAsync(request, timeout.Token);
                var body = await response.Content.ReadAsStringAsync(timeout.Token);
                if (!response.IsSuccessStatusCode) return new("unavailable", $"Twilio said ({(int)response.StatusCode}): {body}");

                using var json = JsonDocument.Parse(body);
                var whatsapp = json.RootElement.GetProperty("whatsapp");
                var reason = whatsapp.TryGetProperty("rejection_reason", out var r) ? r.GetString() : null;
                return new(whatsapp.GetProperty("status").GetString() ?? "unavailable", string.IsNullOrWhiteSpace(reason) ? null : reason);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                return new("unavailable", ex is OperationCanceledException ? "Twilio did not answer in time." : ex.Message);
            }
        }
    }
}
