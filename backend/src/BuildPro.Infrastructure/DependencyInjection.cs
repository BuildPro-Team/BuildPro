using BuildPro.Infrastructure.Health;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Application.Identity;
using BuildPro.Infrastructure.Identity;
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
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<IDatabaseConnectivityProbe, UnconfiguredDatabaseConnectivityProbe>();
            return services;
        }

        services.AddDbContextFactory<BuildProDbContext>(options =>
            options.UseNpgsql(connectionString));
        services.AddSingleton<IDatabaseConnectivityProbe, DatabaseConnectivityProbe>();

        return services;
    }
}
