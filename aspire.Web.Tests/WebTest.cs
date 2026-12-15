using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace aspire.Web.Tests;

/// <summary>
/// Renders components against the real <see cref="ArcheryApiClient"/> on top of a <see cref="FakeApi"/>, in the culture
/// the app runs in.
/// </summary>
public abstract class WebTest : BunitContext
{
    protected WebTest()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("sv-SE");
        Services.AddSingleton(new ArcheryApiClient(
            new HttpClient(Api) { BaseAddress = new Uri("https://apiservice") }, new NoToken()));
        Services.AddSingleton<FileDownloader>();
        Services.AddSingleton<IHttpClientFactory>(Sheets);
    }

    protected FakeApi Api { get; } = new();

    /// <summary>What ImportPanel gets when it fetches a Google Sheet.</summary>
    protected FakeSheets Sheets { get; } = new();

    /// <summary>The files the page has handed to the browser to save, as (name, base64 content).</summary>
    protected IEnumerable<(string? Name, string? Content)> SavedFiles =>
        JSInterop.Invocations["fileDownload.saveFromBase64"].Select(i => ((string?)i.Arguments[0], (string?)i.Arguments[2]));

    protected void AllowDownloads() =>
        JSInterop.SetupVoid("fileDownload.saveFromBase64", _ => true).SetVoidResult();

    private sealed class NoToken : IArcheryTokenProvider
    {
        public ValueTask<string?> GetAccessTokenAsync(CancellationToken ct = default) => ValueTask.FromResult<string?>(null);
    }
}

public sealed class FakeSheets : HttpMessageHandler, IHttpClientFactory
{
    public Uri? Requested { get; private set; }

    public string? Csv { get; set; }

    public HttpClient CreateClient(string name)
    {
        Assert.Equal("external", name);
        return new HttpClient(this, disposeHandler: false);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requested = request.RequestUri;
        return Task.FromResult(Csv is null
            ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            : new HttpResponseMessage { Content = new StringContent(Csv) });
    }
}
