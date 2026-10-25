using BuildPro.Infrastructure.Health;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Application.Identity;
using BuildPro.Infrastructure.Identity;
using BuildPro.Application.Authentication;
using BuildPro.Infrastructure.Authentication;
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
            services.AddScoped<IAuthenticationStore, UnavailableAuthenticationStore>();
            return services;
        }

        services.AddDbContextFactory<BuildProDbContext>(options =>
            options.UseNpgsql(connectionString));
        services.AddSingleton<IDatabaseConnectivityProbe, DatabaseConnectivityProbe>();
        services.AddScoped<ISessionClock, PostgresSessionClock>();
        services.AddScoped<IAuthenticationStore, PostgresAuthenticationStore>();

        return services;
    }
}
