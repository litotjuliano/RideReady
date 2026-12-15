using System.Net;
using System.Text.Json;
using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Services
{
    public class TemplateCopyServiceTests
    {
        private static WhatsAppSettings Settings(Action<WhatsAppSettings>? edit = null)
        {
            var s = new WhatsAppSettings
            {
                Provider = WhatsAppProviders.Twilio,
                ApiUrl = "https://graph.facebook.com/v18.0",
                BusinessAccountId = "WABA9",
                AccessToken = "meta-token",
                TemplateName = "booking_update",
                TemplateLanguage = "en",
                TwilioAccountSid = "ACabc",
                TwilioAuthToken = "twilio-token",
            };
            edit?.Invoke(s);
            return s;
        }

        private static string MetaList(params (string Name, string Lang, string Status, string Category, string[] ComponentTypes)[] templates) =>
            JsonSerializer.Serialize(new
            {
                data = templates.Select(t => new
                {
                    name = t.Name, language = t.Lang, status = t.Status, category = t.Category,
                    components = t.ComponentTypes.Select(type => type == "BODY"
                        ? (object)new { type, text = "Update on your booking: {{1}}" }
                        : new { type, text = "x" }).ToArray()
                })
            });

        private static (TemplateCopyService Service, RecordingHttpHandler Handler) Create(
            string metaBody, HttpStatusCode metaStatus = HttpStatusCode.OK, HttpStatusCode twilioApprovalStatus = HttpStatusCode.Created)
        {
            var handler = new RecordingHttpHandler(request =>
            {
                var uri = request.RequestUri!;
                if (uri.Host == "graph.facebook.com")
                    return new HttpResponseMessage(metaStatus) { Content = new StringContent(metaBody) };
                if (uri.AbsolutePath.EndsWith("/ApprovalRequests/whatsapp"))
                    return new HttpResponseMessage(twilioApprovalStatus) { Content = new StringContent("{\"whatsapp\":{\"status\":\"received\"}}") };
                return new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent("{\"sid\":\"HXnew1\"}") };
            });
            return (new TemplateCopyService(new HttpClient(handler)), handler);
        }

        private static readonly string[] TextOnly = { "BODY" };

        [Fact]
        public async Task Copy_ApprovedTextTemplate_CreatesAndSubmitsWithBodyUnchanged()
        {
            var (service, handler) = Create(MetaList(("booking_update", "en", "APPROVED", "UTILITY", TextOnly)));

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings()));

            Assert.Equal(("Main", "booking_update", "Copied", "HXnew1"), (result.Slot, result.TemplateName, result.Outcome, result.ContentSid));
            var meta = handler.Requests.First();
            Assert.StartsWith("https://graph.facebook.com/v18.0/WABA9/message_templates?name=booking_update", meta.Request.RequestUri!.ToString());
            Assert.Equal("Bearer meta-token", meta.Request.Headers.Authorization!.ToString());
            var create = handler.Requests.Single(r => r.Request.RequestUri!.Host == "content.twilio.com" && !r.Request.RequestUri.AbsolutePath.Contains("Approval"));
            Assert.Equal("Basic", create.Request.Headers.Authorization!.Scheme);
            using var created = JsonDocument.Parse(create.Body);
            Assert.Equal("booking_update", created.RootElement.GetProperty("friendly_name").GetString());
            Assert.Equal("en", created.RootElement.GetProperty("language").GetString());
            Assert.Equal("Update on your booking: {{1}}", created.RootElement.GetProperty("types").GetProperty("twilio/text").GetProperty("body").GetString());
            Assert.True(created.RootElement.GetProperty("variables").TryGetProperty("1", out _));
            var approval = handler.Requests.Single(r => r.Request.RequestUri!.AbsolutePath == "/v1/Content/HXnew1/ApprovalRequests/whatsapp");
            using var submitted = JsonDocument.Parse(approval.Body);
            Assert.Equal("booking_update", submitted.RootElement.GetProperty("name").GetString());
            Assert.Equal("UTILITY", submitted.RootElement.GetProperty("category").GetString());
        }

        [Fact]
        public async Task Copy_ExistingSid_IsSkippedAndNoTwilioCall()
        {
            var (service, handler) = Create(MetaList(("booking_update", "en", "APPROVED", "UTILITY", TextOnly)));

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings(s => s.TwilioTemplateContentSid = "HXold")));

            Assert.Equal("Skipped", result.Outcome);
            Assert.Equal("HXold", result.ContentSid);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public async Task Copy_TemplateNotApproved_NotCopiedWithReason()
        {
            var (service, handler) = Create(MetaList(("booking_update", "en", "PENDING", "UTILITY", TextOnly)));

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings()));

            Assert.Equal("NotCopied", result.Outcome);
            Assert.Contains("approved", result.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(handler.Requests, r => r.Request.RequestUri!.Host == "content.twilio.com");
        }

        [Fact]
        public async Task Copy_TemplateWithButtons_NotCopied()
        {
            var (service, _) = Create(MetaList(("booking_update", "en", "APPROVED", "UTILITY", new[] { "BODY", "BUTTONS" })));

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings()));

            Assert.Equal("NotCopied", result.Outcome);
            Assert.Contains("BUTTONS", result.Detail);
        }

        [Fact]
        public async Task Copy_ApprovalSubmitFails_ReturnsCreatedWithSid()
        {
            var (service, _) = Create(MetaList(("booking_update", "en", "APPROVED", "UTILITY", TextOnly)), twilioApprovalStatus: HttpStatusCode.BadRequest);

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings()));

            Assert.Equal("Created", result.Outcome);
            Assert.Equal("HXnew1", result.ContentSid);
        }

        [Fact]
        public async Task Copy_MetaError_NotCopiedWithProviderText()
        {
            var (service, _) = Create("{\"error\":{\"message\":\"Invalid OAuth access token\"}}", HttpStatusCode.Unauthorized);

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings()));

            Assert.Equal("NotCopied", result.Outcome);
            Assert.Contains("Invalid OAuth access token", result.Detail);
        }

        [Fact]
        public async Task Copy_MissingBusinessAccountId_NotCopied()
        {
            var (service, handler) = Create("{}");

            var result = Assert.Single(await service.CopyFromFacebookAsync(Settings(s => s.BusinessAccountId = "")));

            Assert.Equal("NotCopied", result.Outcome);
            Assert.Contains("Business Account ID", result.Detail);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public async Task Copy_BothTemplates_ReturnsMainThenDriverDetails()
        {
            var (service, _) = Create(MetaList(
                ("booking_update", "en", "APPROVED", "UTILITY", TextOnly),
                ("driver_details", "en", "APPROVED", "UTILITY", TextOnly)));

            var results = await service.CopyFromFacebookAsync(Settings(s => s.DriverDetailsTemplateName = "driver_details"));

            Assert.Equal(new[] { ("Main", "booking_update"), ("DriverDetails", "driver_details") }, results.Select(r => (r.Slot, r.TemplateName)));
            Assert.All(results, r => Assert.Equal("Copied", r.Outcome));
        }
    }
}
