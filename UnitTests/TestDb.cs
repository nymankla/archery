using System.Text;
using Archery.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UnitTests;

internal static class TestDb
{
    private static DbContextOptions<ArcheryDbContext> Options() =>
        new DbContextOptionsBuilder<ArcheryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

    public static ArcheryDbContext Create() => new(Options());

    /// <summary>
    /// The in-memory provider enforces no constraints, so this stands in for PostgreSQL rejecting a
    /// save: seed as usual, then set <see cref="FailingDb.FailWith"/> before calling the service.
    /// </summary>
    public static FailingDb CreateFailing() => new(Options());

    public static FormFile Csv(string content, string fileName = "upload.csv")
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", fileName);
    }

    public sealed class FailingDb(DbContextOptions<ArcheryDbContext> options) : ArcheryDbContext(options)
    {
        public string? FailWith { get; set; }

        public string? ConstraintName { get; set; }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
            => FailWith is null
                ? base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken)
                : throw new DbUpdateException(
                    "Save rejected.",
                    new PostgresException("Rejected.", "ERROR", "ERROR", FailWith, constraintName: ConstraintName));
    }
}
