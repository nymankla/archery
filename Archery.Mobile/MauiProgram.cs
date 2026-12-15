using System.Globalization;
using System.Reflection;
using Archery.Mobile.Auth;
using Archery.Mobile.Configuration;
using Archery.Mobile.Core.ViewModels;
using Archery.Mobile.Services;
using Archery.Mobile.Views;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Archery.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();

        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        using var settings = OpenSettings();
        builder.Configuration.AddJsonStream(settings);
        UseCulture(builder.Configuration["Locale"] ?? "sv-SE");

        AddServices(builder.Services, builder.Configuration);
        AddPages(builder.Services);

#if DEBUG
        builder.Logging.AddDebug();
        builder.Logging.SetMinimumLevel(LogLevel.Debug);
#endif

        return builder.Build();
    }

    /// <summary>
    /// Endpoints are embedded in the assembly: there is no appsettings.json on disk inside an APK, and MAUI has no
    /// Aspire service discovery to resolve "https://apiservice".
    /// </summary>
    /// <remarks>
    /// NOT READY TO SHIP: this is the only settings file, so a Release build still points at the development stack
    /// on 10.0.2.2. Before any package leaves this machine, add an appsettings.Production.json with the real HTTPS
    /// endpoints and select between the two here with #if DEBUG. Release also drops the cleartext exemption, so a
    /// Release build aimed at an http endpoint will simply fail to connect rather than silently misbehave.
    /// </remarks>
    private static Stream OpenSettings()
        => Assembly.GetExecutingAssembly().GetManifestResourceStream("Archery.Mobile.appsettings.json")
            ?? throw new InvalidOperationException(
                "Embedded appsettings.json is missing; check the EmbeddedResource LogicalName.");

    /// <summary>
    /// Both server-side services force sv-SE. Matching it here keeps dates and the decimal separator consistent with
    /// the web app. Setting only DefaultThreadCurrent* is not enough: the UI thread is already running by this point.
    /// </summary>
    private static void UseCulture(string name)
    {
        var culture = new CultureInfo(name);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    private static void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ArcheryOptions>(configuration);

        // --- auth ---
        services.AddSingleton<ISecureTokenStore, SecureStorageTokenStore>();
        services.AddSingleton<ArcheryAuthService>();
        services.AddSingleton<IAuthService>(sp => sp.GetRequiredService<ArcheryAuthService>());
        // The same instance also feeds tokens to the shared client.
        services.AddSingleton<IArcheryTokenProvider>(sp => sp.GetRequiredService<ArcheryAuthService>());

        // --- api ---
        services.AddHttpClient<IArcheryApiClient, ArcheryApiClient>((sp, http) =>
        {
            var options = sp.GetRequiredService<IOptions<ArcheryOptions>>().Value;
            http.BaseAddress = new Uri(options.Api.BaseUrl);
            http.Timeout = TimeSpan.FromSeconds(30);
        });

        // --- platform services ---
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddSingleton<IDialogService, MauiDialogService>();
        services.AddSingleton<IConnectivityService, MauiConnectivityService>();
    }

    /// <summary>
    /// Transient: on an online-only app a cached view model means stale data after navigating away and back.
    /// </summary>
    private static void AddPages(IServiceCollection services)
    {
        services.AddSingleton<AppShell>();
        AddPage<LoginPage, LoginViewModel>(services);
        AddPage<DashboardPage, DashboardViewModel>(services);
        AddPage<MembersPage, MembersViewModel>(services);
        AddPage<MemberDetailPage, MemberDetailViewModel>(services);
        AddPage<MemberEditPage, MemberEditViewModel>(services);
        AddPage<TrainingAttendancePage, TrainingAttendanceViewModel>(services);
        AddPage<TrainingHistoryPage, TrainingHistoryViewModel>(services);
        AddPage<CompetitionsPage, CompetitionsViewModel>(services);
        AddPage<CompetitionDetailPage, CompetitionDetailViewModel>(services);
        AddPage<CompetitionEditPage, CompetitionEditViewModel>(services);
        AddPage<ParticipantRegisterPage, ParticipantRegisterViewModel>(services);
        AddPage<ResultEditPage, ResultEditViewModel>(services);
        AddPage<ExternalParticipantsPage, ExternalParticipantsViewModel>(services);
        AddPage<ExternalParticipantEditPage, ExternalParticipantEditViewModel>(services);
    }

    private static void AddPage<TPage, TViewModel>(IServiceCollection services)
        where TPage : class
        where TViewModel : class
    {
        services.AddTransient<TPage>();
        services.AddTransient<TViewModel>();
    }
}
