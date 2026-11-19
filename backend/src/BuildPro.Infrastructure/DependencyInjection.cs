using BuildPro.Application.Authentication;
using BuildPro.Application.Identity;
using BuildPro.Application.Materials;
using BuildPro.Application.Projects;
using BuildPro.Application.Suppliers;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Health;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.Materials;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Suppliers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildPro.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string? connectionString)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHashingService, PasswordHashingService>();
        services.AddScoped<ISupplierCatalogStore, PostgresSupplierCatalogStore>();
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<IDatabaseConnectivityProbe, UnconfiguredDatabaseConnectivityProbe>();
            services.AddScoped<IAuthenticationStore, UnavailableAuthenticationStore>();
            services.AddScoped<IMaterialCatalogStore, UnavailableMaterialCatalogStore>();
            services.AddScoped<IProjectStore, UnavailableProjectStore>();
            services.AddScoped<IProjectQueries, UnavailableProjectStore>();
            return services;
        }

        services.AddDbContextFactory<BuildProDbContext>(options =>
            options.UseNpgsql(connectionString));
        services.AddSingleton<IDatabaseConnectivityProbe, DatabaseConnectivityProbe>();
        services.AddScoped<ISessionClock, PostgresSessionClock>();
        services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();
        services.AddScoped<IMaterialCatalogStore, PostgresMaterialCatalogStore>();
        services.AddScoped<IProjectStore, PostgresProjectStore>();
        services.AddScoped<IProjectQueries, PostgresProjectQueries>();

        return services;
    }
}
