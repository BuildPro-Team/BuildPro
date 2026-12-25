using BuildPro.Application.Admin;
using BuildPro.Infrastructure.Admin;
using BuildPro.Application.Images;
using BuildPro.Infrastructure.Images;
using Microsoft.Extensions.Logging;
using BuildPro.Application.Authentication;
using BuildPro.Application.Tasks;
using BuildPro.Infrastructure.Tasks;
using BuildPro.Application.Dashboards;
using BuildPro.Application.Identity;
using BuildPro.Application.MaterialRequests;
using BuildPro.Application.Materials;
using BuildPro.Application.Projects;
using BuildPro.Application.Suppliers;
using BuildPro.Application.Rfqs;
using BuildPro.Application.Quotations;
using BuildPro.Application.PurchaseOrders;
using BuildPro.Application.Deliveries;
using BuildPro.Application.Messaging;
using BuildPro.Application.Notifications;
using BuildPro.Infrastructure.Notifications;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Dashboards;
using BuildPro.Infrastructure.Health;
using BuildPro.Infrastructure.Identity;
using BuildPro.Infrastructure.MaterialRequests;
using BuildPro.Infrastructure.Materials;
using BuildPro.Infrastructure.Persistence;
using BuildPro.Infrastructure.Projects;
using BuildPro.Infrastructure.Suppliers;
using BuildPro.Infrastructure.Rfqs;
using BuildPro.Infrastructure.Quotations;
using BuildPro.Infrastructure.PurchaseOrders;
using BuildPro.Infrastructure.Deliveries;
using BuildPro.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BuildPro.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddRecordImages(this IServiceCollection services, string? root, string appRoot)
    {
        services.AddSingleton<IPrivateImageStorage>(provider => new PrivateImageStorage(root, appRoot,
            provider.GetRequiredService<ILogger<PrivateImageStorage>>()));
        services.AddScoped<IImageRecords, PostgresImageRecords>();
        services.AddScoped<RecordImages>();
        return services;
    }

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string? connectionString)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAdminQueries, PostgresAdminQueries>();
        services.AddScoped<IAdminCommands, PostgresAdminCommands>();
        services.AddSingleton<IPasswordHashingService, PasswordHashingService>();
        services.AddScoped<ISupplierCatalogStore, PostgresSupplierCatalogStore>();
        services.AddScoped<IDashboardQueries, PostgresDashboardQueries>();
        services.AddScoped<ITaskStore, PostgresTaskStore>();
        services.AddScoped<IRfqStore, PostgresRfqStore>();
        services.AddScoped<IQuotationStore, PostgresQuotationStore>();
        services.AddScoped<IMessagingStore, PostgresMessagingStore>();
        services.AddScoped<INotificationStore, PostgresNotificationStore>();
        services.AddScoped<IDeliveryStore, PostgresDeliveryStore>();
        services.AddScoped<IPurchaseOrderStore, PostgresPurchaseOrderStore>();
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<IDatabaseConnectivityProbe, UnconfiguredDatabaseConnectivityProbe>();
            services.AddScoped<IAuthenticationStore, UnavailableAuthenticationStore>();
            services.AddScoped<IMaterialCatalogStore, UnavailableMaterialCatalogStore>();
            services.AddScoped<IProjectStore, UnavailableProjectStore>();
            services.AddScoped<IProjectQueries, UnavailableProjectStore>();
            services.AddScoped<IMaterialRequestStore, UnavailableMaterialRequestStore>();
            services.AddScoped<IMaterialRequestQueries, UnavailableMaterialRequestStore>();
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
        services.AddScoped<IMaterialRequestStore, PostgresMaterialRequestStore>();
        services.AddScoped<IMaterialRequestQueries, PostgresMaterialRequestQueries>();

        return services;
    }
}
