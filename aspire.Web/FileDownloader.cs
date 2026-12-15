using Microsoft.JSInterop;

namespace aspire.Web;

/// <summary>Saves a downloaded file to the browser via JS interop (Blazor Server has no direct client filesystem access).</summary>
public class FileDownloader(IJSRuntime js)
{
    /// <summary>
    /// Waits for an export call and saves the file it returns. Gives the error to show, or <c>null</c> when the
    /// export worked, also when it had no file to give.
    /// </summary>
    public async Task<ApiError?> DownloadAsync(Task<ExportedFile?> export)
    {
        switch (await export.TryAsync())
        {
            case Fetched<ExportedFile?>({ } file):
                await SaveAsync(file);
                return null;
            case ApiError error:
                return error;
            default:
                return null;
        }
    }

    public Task SaveAsync(ExportedFile file)
        => js.InvokeVoidAsync("fileDownload.saveFromBase64", file.FileName, file.ContentType, Convert.ToBase64String(file.Content)).AsTask();
}
