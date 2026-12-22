using System.Net;
using System.Text;
using System.Web;
using Microsoft.Extensions.Options;
using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Services
{
    public class TwilioWhatsAppSenderTests
    {
        private static (TwilioWhatsAppSender Sender, RecordingHttpHandler Handler) Create(
            string contentSid = "", string from = "+60123456789", string responseBody = "{\"sid\":\"SM1\"}", HttpStatusCode status = HttpStatusCode.Created)
        {
            var handler = new RecordingHttpHandler(responseBody, status);
            var settings = Options.Create(new WhatsAppSettings
            {
                Provider = WhatsAppProviders.Twilio,
                TwilioAccountSid = "ACtest",
                TwilioAuthToken = "secret",
                TwilioFromNumber = from,
                TwilioTemplateContentSid = contentSid,
            });
            return (new TwilioWhatsAppSender(new HttpClient(handler), settings), handler);
        }

        private static Dictionary<string, string> Form(string body) =>
            body.Split('&').Select(p => p.Split('=', 2))
                .ToDictionary(p => HttpUtility.UrlDecode(p[0]), p => HttpUtility.UrlDecode(p[1]));

        [Fact]
        public async Task SendAsync_WithoutContentSid_PostsBodyForm()
        {
            var (sender, handler) = Create();

            await sender.SendAsync("012-345 6789", "Hello there");

            var (request, body) = Assert.Single(handler.Requests);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https://api.twilio.com/2010-04-01/Accounts/ACtest/Messages.json", request.RequestUri!.ToString());
            Assert.Equal("Basic", request.Headers.Authorization!.Scheme);
            Assert.Equal("ACtest:secret", Encoding.UTF8.GetString(Convert.FromBase64String(request.Headers.Authorization.Parameter!)));
            var form = Form(body);
            Assert.Equal("whatsapp:+60123456789", form["From"]);
            Assert.Equal("whatsapp:+60123456789", form["To"]);
            Assert.Equal("Hello there", form["Body"]);
            Assert.False(form.ContainsKey("ContentSid"));
        }

        [Fact]
        public async Task SendAsync_WithContentSid_PostsContentSidAndVariable1()
        {
            var (sender, handler) = Create(contentSid: "HX111");

            await sender.SendAsync("0123456789", "Line one\nLine two");

            var form = Form(handler.Requests.Single().Body);
            Assert.Equal("HX111", form["ContentSid"]);
            Assert.Equal("{\"1\":\"Line one Line two\"}", form["ContentVariables"]);
            Assert.False(form.ContainsKey("Body"));
        }

        [Fact]
        public async Task SendTemplateAsync_UsesTemplateNameAsContentSidAndNumberedVariables()
        {
            var (sender, handler) = Create();

            await sender.SendTemplateAsync("0123456789", "HX222", new[] { "RR-1", "", "Richard" });

            var form = Form(handler.Requests.Single().Body);
            Assert.Equal("HX222", form["ContentSid"]);
            Assert.Equal("{\"1\":\"RR-1\",\"2\":\"-\",\"3\":\"Richard\"}", form["ContentVariables"]);
        }

        [Fact]
        public async Task SendAsync_OnNon2xx_ThrowsWithResponseBody()
        {
            var (sender, _) = Create(responseBody: "{\"message\":\"Invalid From\"}", status: HttpStatusCode.BadRequest);

            var ex = await Assert.ThrowsAsync<HttpRequestException>(() => sender.SendAsync("0123456789", "Hi"));

            Assert.Contains("Invalid From", ex.Message);
            Assert.Contains("400", ex.Message);
        }

        [Fact]
        public async Task From_AlreadyPrefixed_IsNotDoublePrefixed()
        {
            var (sender, handler) = Create(from: "whatsapp:+60123456789");

            await sender.SendAsync("0123456789", "Hi");

            Assert.Equal("whatsapp:+60123456789", Form(handler.Requests.Single().Body)["From"]);
        }
    }
}
