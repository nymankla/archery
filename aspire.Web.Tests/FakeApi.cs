using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace aspire.Web.Tests;

/// <summary>
/// Stands in for the API behind the real <see cref="ArcheryApiClient"/>. Requests are written "VERB /path?query". A GET
/// nobody planned for throws, so a page that loads something new can't slip through; other verbs succeed unless told to fail.
/// </summary>
public sealed class FakeApi : HttpMessageHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, Func<HttpResponseMessage>> _responses = [];
    private readonly Dictionary<string, Task> _held = [];
    private readonly HashSet<string> _hanging = [];

    public List<(string Request, string Body)> Calls { get; } = [];

    /// <summary>The bearer token on the latest request.</summary>
    public string? LastToken { get; private set; }

    public void Returns(string url, object? value) =>
        _responses[$"GET {url}"] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: Json) };

    public void ReturnsFile(string url, string fileName, byte[] content) => _responses[$"GET {url}"] = () =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        response.Content.Headers.ContentType = new("text/csv");
        response.Content.Headers.ContentDisposition = new("attachment") { FileName = fileName };
        return response;
    };

    public void Answers(string request, object value) =>
        _responses[request] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(value, options: Json) };

    public void Fails(string request, params string[] errors) =>
        _responses[request] = () => new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { errors }) };

    public void IsMissing(string url) => _responses[$"GET {url}"] = () => new HttpResponseMessage(HttpStatusCode.NotFound);

    /// <summary>Fails the request the way a stopped server does: without any answer.</summary>
    public void IsUnreachable(string url) => _responses[$"GET {url}"] = () => throw new HttpRequestException("Connection refused");

    /// <summary>Never answers, the way a server does that accepted the connection and then stalled.</summary>
    public void Hangs(string url) => _hanging.Add($"GET {url}");

    /// <summary>Keeps the request waiting until the returned source completes.</summary>
    public TaskCompletionSource Hold(string request)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _held[request] = gate.Task;
        return gate;
    }

    public int Count(string request) => Calls.Count(c => c.Request == request);

    /// <summary>The body of the only call made with this verb and URL.</summary>
    public T Sent<T>(string request) =>
        JsonSerializer.Deserialize<T>(Assert.Single(Calls, c => c.Request == request).Body, Json)!;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = $"{request.Method} {request.RequestUri!.PathAndQuery}";
        LastToken = request.Headers.Authorization?.Parameter;
        Calls.Add((key, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));

        if (_held.TryGetValue(key, out var gate))
        {
            await gate;
        }

        if (_hanging.Contains(key))
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (_responses.TryGetValue(key, out var respond))
        {
            return respond();
        }

        return request.Method == HttpMethod.Get
            ? throw new InvalidOperationException($"No response set up for {key}.")
            : new HttpResponseMessage(HttpStatusCode.NoContent);
    }
}
