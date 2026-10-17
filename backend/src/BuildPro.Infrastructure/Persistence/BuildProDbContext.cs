using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Persistence;

public sealed class BuildProDbContext(DbContextOptions<BuildProDbContext> options)
    : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Entity mappings are intentionally deferred. The approved 30-entity logical
        // model must be reviewed for schema fidelity before the first migration.
    }
}
