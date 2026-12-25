using BuildPro.Application.Images;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace BuildPro.IntegrationTests.Identity;

// Historical migration scenarios seed and read the original schema. The normal
// context still owns every migration call and checks the current model.
internal sealed class BeforeImageKeys(IsolatedDatabaseTarget target) : IDbContextFactory<BuildProDbContext>
{
    public BuildProDbContext CreateDbContext() => CreateContext();

    internal BuildProDbContext CreateContext(params IInterceptor[] interceptors)
    {
        using var guarded = target.CreateContext(interceptors);
        return new BuildProDbContext(Options((DbContextOptions<BuildProDbContext>)guarded.GetService<IDbContextOptions>()));
    }

    internal static DbContextOptions<BuildProDbContext> Options(DbContextOptions<BuildProDbContext> guarded) =>
        new DbContextOptionsBuilder<BuildProDbContext>(guarded).ReplaceService<IModelCustomizer, PriorModel>().Options;

    private sealed class PriorModel(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);
            foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(entity => entity.FindProperty(ImageLimits.KeyProperty) is not null))
                modelBuilder.Entity(entity.ClrType).Ignore(ImageLimits.KeyProperty);
        }
    }
}
