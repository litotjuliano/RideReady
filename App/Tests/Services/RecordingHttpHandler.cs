using System.Net;

namespace RideReady.Tests.Services
{
    /// <summary>Records every request (with its body) and answers with whatever the supplied function returns.</summary>
    public class RecordingHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();

        public RecordingHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

        public RecordingHttpHandler(string responseBody = "{}", HttpStatusCode status = HttpStatusCode.OK)
            : this(_ => new HttpResponseMessage(status) { Content = new StringContent(responseBody) }) { }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request, body));
            return _respond(request);
        }
    }
}
