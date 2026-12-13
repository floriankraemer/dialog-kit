using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Tests.Ai.Fakes;

/// <summary>Captured outgoing request.</summary>
public sealed record SentRequest(HttpMethod Method, Uri? Uri, IReadOnlyDictionary<string, string> Headers, string Body);

/// <summary>Fake transport: returns a canned response and records what was sent. Never touches the network.</summary>
public sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage> _respond;
    public List<SentRequest> Sent { get; } = new();
    public SentRequest Last => Sent[^1];

    public FakeHandler(HttpStatusCode status, string body, string contentType = "application/json")
        : this(() => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, contentType) }) { }

    public FakeHandler(Func<HttpResponseMessage> respond) => _respond = respond;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in request.Headers) headers[h.Key] = string.Join(",", h.Value);
        if (request.Content != null)
            foreach (var h in request.Content.Headers) headers[h.Key] = string.Join(",", h.Value);
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Sent.Add(new SentRequest(request.Method, request.RequestUri, headers, body));
        return _respond();
    }

    public HttpClient Client() => new(this);
}
