using Archery.Data;
using Microsoft.EntityFrameworkCore;

namespace Tests;

/// <summary>Guards the development data: the tests write rows and never clean up.</summary>
public class TestAppHostTests(TestAppHost host)
{
    [Fact]
    public void ContainersShareNothingWithTheDevelopmentOnes()
    {
        var containers = host.App.Services.GetRequiredService<DistributedApplicationModel>().Resources
            .OfType<ContainerResource>()
            .ToList();

        Assert.Contains(containers, c => c.Name == "postgres");
        Assert.All(containers, container =>
        {
            Assert.DoesNotContain(container.Annotations, a => a is ContainerNameAnnotation);
            Assert.DoesNotContain(container.Annotations.OfType<ContainerMountAnnotation>(), m => m.Type == ContainerMountType.Volume);
        });
    }

    // Checked on the running server, since how Aspire marks a container as reusable has changed before.
    [Fact]
    public async Task TheDatabaseWasCreatedForThisRun()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = new ArcheryDbContext(new DbContextOptionsBuilder<ArcheryDbContext>()
            .UseNpgsql(await host.GetMigratedDatabaseAsync(ct)).Options);

        // The system identifier starts with the time the data directory was created.
        var ageInSeconds = await db.Database
            .SqlQuery<long>($"SELECT extract(epoch FROM now())::bigint - (system_identifier >> 32) AS \"Value\" FROM pg_control_system()")
            .SingleAsync(ct);

        Assert.InRange(ageInSeconds, 0, (long)host.Age.TotalSeconds + 1);
    }
}
