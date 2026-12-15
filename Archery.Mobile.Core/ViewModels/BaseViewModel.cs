using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Archery.Mobile.Core.ViewModels;

/// <summary>
/// Shared busy/error plumbing. Every API call goes through <see cref="RunAsync"/> so that the
/// app has exactly one place where a failure becomes a message a user can act on.
/// </summary>
public abstract partial class BaseViewModel(ILogger logger) : ObservableObject
{
    protected ILogger Logger { get; } = logger;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(HasNoError))]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    public bool IsNotBusy => !IsBusy;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>For views that show content only when there is nothing to report.</summary>
    public bool HasNoError => !HasError;

    /// <summary>Called when the page appears; override to load data.</summary>
    public virtual Task OnAppearingAsync(CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>
    /// Runs an API operation, mapping every failure onto <see cref="ErrorMessage"/> and
    /// guaranteeing <see cref="IsBusy"/> is reset. Returns false when the operation failed.
    /// </summary>
    protected async Task<bool> RunAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default)
    {
        if (IsBusy)
        {
            return false;
        }

        ErrorMessage = null;
        IsBusy = true;

        try
        {
            await operation(ct);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            ErrorMessage = MessageFor(ex);
            return false;
        }
        finally
        {
            IsBusy = false;
            IsRefreshing = false;
        }
    }

    /// <summary>What to tell the user about a failed call; network and unexpected failures are logged.</summary>
    private string MessageFor(Exception exception)
    {
        // ArcheryApiException derives from HttpRequestException, so it has to come first; the compiler
        // rejects the switch if the general case is moved above it.
        switch (exception)
        {
            case ArcheryApiException { IsUnauthorized: true }:
                return "Your session has expired. Please sign in again.";
            case ArcheryApiException api:
                return api.Error.Summary;
            case TaskCanceledException:
                // Not the caller's cancellation: HttpClient surfaces its own timeout this way.
                return "The server took too long to respond.";
            case HttpRequestException network:
                LogNetworkFailure(Logger, network);
                return "Cannot reach the server. Check your connection and try again.";
            default:
                LogUnexpectedFailure(Logger, exception);
                return "Something went wrong.";
        }
    }

    /// <summary>Replaces what a list on screen shows.</summary>
    protected static void Show<T>(ObservableCollection<T> list, IEnumerable<T> items)
    {
        list.Clear();
        foreach (var item in items)
        {
            list.Add(item);
        }
    }

    /// <summary>True when the search box is empty, or when one of the texts contains its trimmed text, in any case.</summary>
    protected static bool MatchesSearch(string? search, params string?[] texts)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        var term = search.Trim();
        return texts.Any(text => text?.Contains(term, StringComparison.OrdinalIgnoreCase) == true);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Network failure calling the API")]
    static partial void LogNetworkFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unexpected failure")]
    static partial void LogUnexpectedFailure(ILogger logger, Exception exception);
}
