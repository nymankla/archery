using Archery.Mobile.Core.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Archery.Mobile.Core.ViewModels;

public sealed partial class LoginViewModel(
    IAuthService auth,
    INavigationService navigation,
    ILogger<LoginViewModel> logger) : BaseViewModel(logger)
{
    /// <summary>True while the stored session is being checked, so the page can hide its button.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRestoring))]
    public partial bool IsRestoring { get; set; }

    public bool IsNotRestoring => !IsRestoring;

    public override async Task OnAppearingAsync(CancellationToken ct = default)
    {
        Title = "Archery Club";
        IsRestoring = true;
        try
        {
            if (await auth.TryRestoreSessionAsync(ct))
            {
                await navigation.GoToRootAsync(Routes.Dashboard);
            }
        }
        catch (Exception ex)
        {
            // A broken store must never block the sign-in button; the user can just sign in again.
            LogRestoreFailed(Logger, ex);
        }
        finally
        {
            IsRestoring = false;
        }
    }

    [RelayCommand]
    private async Task SignInAsync(CancellationToken ct)
    {
        ErrorMessage = null;
        IsBusy = true;
        try
        {
            if (await auth.SignInAsync(ct))
            {
                await navigation.GoToRootAsync(Routes.Dashboard);
            }
            else
            {
                ErrorMessage = "Sign-in was cancelled.";
            }
        }
        catch (Exception ex)
        {
            LogSignInFailed(Logger, ex);
            ErrorMessage = SignInFailureMessage(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Diagnosing an OIDC failure from a generic message means guessing; on a device the
    // logger output is not readily visible either. Debug builds show the real reason.
#if DEBUG
    private static string SignInFailureMessage(Exception ex) => $"Could not sign in: {ex.Message}";
#else
    private static string SignInFailureMessage(Exception ex) =>
        "Could not sign in. Check that the server is reachable and try again.";
#endif

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not restore the stored session")]
    static partial void LogRestoreFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Sign-in failed")]
    static partial void LogSignInFailed(ILogger logger, Exception exception);
}
