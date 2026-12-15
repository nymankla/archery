using Microsoft.Extensions.DependencyInjection;

namespace aspire.Web.Tests;

public class FileDownloaderTests : WebTest
{
    private FileDownloader Downloader => Services.GetRequiredService<FileDownloader>();

    [Fact]
    public async Task ExportedFile_IsSavedInTheBrowser()
    {
        AllowDownloads();

        var error = await Downloader.DownloadAsync(Task.FromResult<ExportedFile?>(
            new ExportedFile("members.csv", "text/csv", [1, 2, 3])));

        Assert.Null(error);
        Assert.Equal([("members.csv", Convert.ToBase64String([1, 2, 3]))], SavedFiles);
    }

    [Fact]
    public async Task NoFile_SavesNothingAndIsNoError()
    {
        AllowDownloads();

        Assert.Null(await Downloader.DownloadAsync(Task.FromResult<ExportedFile?>(null)));
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public async Task FailedExport_GivesTheErrorAndSavesNothing()
    {
        var failure = new ApiError(400, ["Export is turned off."]);

        var error = await Downloader.DownloadAsync(Task.FromException<ExportedFile?>(new ArcheryApiException(failure)));

        Assert.Same(failure, error);
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public async Task ClosedBrowser_IsNoError()
    {
        JSInterop.SetupVoid("fileDownload.saveFromBase64", _ => true)
            .SetException(new Microsoft.JSInterop.JSDisconnectedException("The circuit is gone."));

        var error = await Downloader.DownloadAsync(Task.FromResult<ExportedFile?>(
            new ExportedFile("members.csv", "text/csv", [1, 2, 3])));

        Assert.Null(error);
    }
}
