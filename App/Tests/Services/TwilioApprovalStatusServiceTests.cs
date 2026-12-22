using System.Net;
using RideReady.Services;
using Xunit;

namespace RideReady.Tests.Services
{
    public class TwilioApprovalStatusServiceTests
    {
        private static WhatsAppSettings Settings() => new() { TwilioAccountSid = "ACabc", TwilioAuthToken = "tok" };

        private sealed class NeverRespondsHandler : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage();
            }
        }

        [Fact]
        public async Task Get_Approved_ReturnsApprovedAndCallsTheApprovalEndpoint()
        {
            var handler = new RecordingHttpHandler("{\"sid\":\"HX1\",\"whatsapp\":{\"status\":\"approved\",\"rejection_reason\":\"\"}}");
            var service = new TwilioApprovalStatusService(new HttpClient(handler));

            var status = await service.GetAsync(Settings(), "HX1");

            Assert.Equal("approved", status.Status);
            Assert.Equal("https://content.twilio.com/v1/Content/HX1/ApprovalRequests", handler.Requests.Single().Request.RequestUri!.ToString());
            Assert.Equal("Basic", handler.Requests.Single().Request.Headers.Authorization!.Scheme);
        }

        [Fact]
        public async Task Get_Rejected_ReturnsReason()
        {
            var handler = new RecordingHttpHandler("{\"whatsapp\":{\"status\":\"rejected\",\"rejection_reason\":\"INVALID_FORMAT\"}}");

            var status = await new TwilioApprovalStatusService(new HttpClient(handler)).GetAsync(Settings(), "HX1");

            Assert.Equal(("rejected", "INVALID_FORMAT"), (status.Status, status.Reason));
        }

        [Fact]
        public async Task Get_EmptySid_NotSet_NoCall()
        {
            var handler = new RecordingHttpHandler();

            var status = await new TwilioApprovalStatusService(new HttpClient(handler)).GetAsync(Settings(), " ");

            Assert.Equal("not-set", status.Status);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public async Task Get_HttpError_Unavailable()
        {
            var handler = new RecordingHttpHandler("{\"message\":\"Not found\"}", HttpStatusCode.NotFound);

            var status = await new TwilioApprovalStatusService(new HttpClient(handler)).GetAsync(Settings(), "HX1");

            Assert.Equal("unavailable", status.Status);
            Assert.Contains("Not found", status.Reason);
        }

        [Fact]
        public async Task Get_Timeout_Unavailable()
        {
            var service = new TwilioApprovalStatusService(new HttpClient(new NeverRespondsHandler()), TimeSpan.FromMilliseconds(100));

            var status = await service.GetAsync(Settings(), "HX1");

            Assert.Equal("unavailable", status.Status);
        }

        [Fact]
        public async Task Get_MissingTwilioCredentials_UnavailableWithoutCall()
        {
            var handler = new RecordingHttpHandler();

            var status = await new TwilioApprovalStatusService(new HttpClient(handler)).GetAsync(new WhatsAppSettings(), "HX1");

            Assert.Equal("unavailable", status.Status);
            Assert.Empty(handler.Requests);
        }
    }
}
