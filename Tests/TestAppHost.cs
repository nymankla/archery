using System.Diagnostics;
using Aspire.Hosting;
using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.Logging;
using Tests;

[assembly: AssemblyFixture(typeof(TestAppHost))]

namespace Tests;

/// <summary>
/// The real AppHost, started once for all integration tests, on containers of its own. They start empty and are
/// removed with the app, so the tests never touch the development database or Keycloak.
/// </summary>
public sealed class TestAppHost : IAsyncLifetime
{
    // Starting builds the projects, creates the containers and imports the Keycloak realm.
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(3);

    private readonly Stopwatch sinceStart = Stopwatch.StartNew();
    private DistributedApplication? app;

    public DistributedApplication App => app ?? throw new InvalidOperationException("The app has not started.");

    /// <summary>How long ago this test run began. Nothing the tests use may be older.</summary>
    public TimeSpan Age => sinceStart.Elapsed;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.aspire_AppHost>(ct);
        appHost.Services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Warning);
            // Override the logging filters from the app's configuration
            logging.AddFilter(appHost.Environment.ApplicationName, LogLevel.Warning);
            logging.AddFilter("Aspire.", LogLevel.Warning);
        });
        appHost.Services.ConfigureHttpClientDefaults(clientBuilder => clientBuilder.AddStandardResilienceHandler());

        foreach (var container in appHost.Resources.OfType<ContainerResource>())
        {
            MakeTemporary(appHost.CreateResourceBuilder(container));
        }

        // The testing builder runs without the dashboard but still hands every project an OTLP
        // endpoint. Exporters then retry against nothing on shutdown, which held the migrations
        // worker — and so the API waiting on it — for ~20s. No dashboard, no export.
        foreach (var project in appHost.Resources.OfType<DotnetProjectResource>())
        {
            project.Annotations.Add(new EnvironmentCallbackAnnotation(
                context => context.EnvironmentVariables.Remove("OTEL_EXPORTER_OTLP_ENDPOINT")));
        }

        app = await appHost.BuildAsync(ct).WaitAsync(DefaultTimeout, ct);
        await app.StartAsync(ct).WaitAsync(DefaultTimeout, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (app is not null)
        {
            await app.DisposeAsync();
        }
    }

    /// <summary>The connection string, once the migrations worker has created the schema.</summary>
    public async Task<string> GetMigratedDatabaseAsync(CancellationToken ct)
    {
        await App.ResourceNotifications
            .WaitForResourceAsync("migrations", KnownResourceStates.Finished, ct)
            .WaitAsync(DefaultTimeout, ct);
        return await App.GetConnectionStringAsync("db", ct)
            ?? throw new InvalidOperationException("Connection string for 'db' was not resolved.");
    }

    /// <summary>Drops what ties a container to the development one: its name, its data volume, its lifetime and its ports.</summary>
    private static void MakeTemporary(IResourceBuilder<ContainerResource> container)
    {
        container.WithLifetime(ContainerLifetime.Session);

        var annotations = container.Resource.Annotations;
        var shared = annotations
            .Where(a => a is ContainerNameAnnotation or ContainerMountAnnotation { Type: ContainerMountType.Volume })
            .ToList();
        foreach (var annotation in shared)
        {
            annotations.Remove(annotation);
        }

        foreach (var endpoint in annotations.OfType<EndpointAnnotation>())
        {
            endpoint.Port = null;
        }
    }
}
