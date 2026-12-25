using BuildPro.Api.Admin;
using BuildPro.Api.Authentication;
using BuildPro.Api.Tasks;
using BuildPro.Api.Dashboards;
using BuildPro.Api.MaterialRequests;
using BuildPro.Api.Materials;
using BuildPro.Application.MaterialRequests;
using BuildPro.Api.Middleware;
using BuildPro.Api.Projects;
using BuildPro.Api.Suppliers;
using BuildPro.Api.Rfqs;
using BuildPro.Api.Quotations;
using BuildPro.Api.Deliveries;
using BuildPro.Api.Messaging;
using BuildPro.Api.Controllers;
using BuildPro.Api.Notifications;
using BuildPro.Application.Notifications;
using BuildPro.Application.Authentication;
using BuildPro.Application.Materials;
using BuildPro.Application.Projects;
using BuildPro.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);
// Request-start logs include raw query strings before rejection middleware can sanitize them.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

builder.Services.AddControllers()
    .ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new RecordImagePublicationGate()))
    .AddJsonOptions(options =>
    options.JsonSerializerOptions.AllowDuplicateProperties = false);
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    var defaultFactory = options.InvalidModelStateResponseFactory;
    options.InvalidModelStateResponseFactory = context =>
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<TaskApiAttribute>().Any())
            return TaskHttp.Problem(context.HttpContext, 400, "TASK_INVALID_REQUEST");
        var project = context.ActionDescriptor.EndpointMetadata.OfType<ProjectApiAttribute>().Any();
        var materialRequest = context.ActionDescriptor.EndpointMetadata.OfType<MaterialRequestApiAttribute>().Any();
        var rfq = context.ActionDescriptor.EndpointMetadata.OfType<RfqApiAttribute>().Any();
        var quotation = context.ActionDescriptor.EndpointMetadata.OfType<QuotationApiAttribute>().Any();
        var purchaseOrder = context.ActionDescriptor.EndpointMetadata.OfType<PurchaseOrderApiAttribute>().Any();
        var delivery = context.ActionDescriptor.EndpointMetadata.OfType<DeliveryApiAttribute>().Any();
        var messaging = context.ActionDescriptor.EndpointMetadata.OfType<MessagingApiAttribute>().Any();
        var notification = context.ActionDescriptor is Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor action &&
            action.ControllerTypeInfo.AsType() == typeof(NotificationsController);
        if (!notification && !project && !materialRequest && !rfq && !quotation && !purchaseOrder && !delivery && !messaging && !context.ActionDescriptor.EndpointMetadata.OfType<MaterialCatalogApiAttribute>().Any())
        {
            return defaultFactory(context);
        }

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "The request is invalid.",
            Extensions =
            {
                ["code"] = project ? "PROJECT_INVALID_REQUEST"
                    : materialRequest ? MaterialRequestCodes.InvalidRequest
                    : rfq ? "RFQ_INVALID_REQUEST"
                    : quotation ? "QUOTATION_INVALID_REQUEST"
                    : purchaseOrder ? "PO_INVALID_REQUEST"
                    : delivery ? "DELIVERY_INVALID_REQUEST"
                    : messaging ? "MESSAGING_INVALID_REQUEST"
                    : notification ? "NOTIFICATION_INVALID_REQUEST" : MaterialCatalogErrorCodes.InvalidRequest,
                ["requestId"] = context.HttpContext.TraceIdentifier
            }
        };
        return new BadRequestObjectResult(problem)
        {
            ContentTypes = { "application/problem+json" }
        };
    };
});
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<AdminOperationalEvents>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<MaterialCatalogOpenApiDocumentTransformer>();
    options.AddOperationTransformer<MaterialCatalogOpenApiOperationTransformer>();
    options.AddOperationTransformer<ProjectOpenApiOperationTransformer>();
    options.AddOperationTransformer<MaterialRequestOpenApiOperationTransformer>();
    options.AddOperationTransformer<SupplierOpenApi>();
    options.AddOperationTransformer<RfqOpenApi>();
    options.AddOperationTransformer<QuotationOpenApi>();
    options.AddOperationTransformer<DeliveryOpenApi>();
    options.AddOperationTransformer<MessagingOpenApi>();
    options.AddOperationTransformer<NotificationOpenApi>();
    options.AddOperationTransformer<DashboardOpenApi>();
    options.AddOperationTransformer<TaskOpenApi>();
    options.AddSchemaTransformer<ProjectOpenApiSchemaTransformer>();
    options.AddSchemaTransformer<MaterialRequestOpenApiSchemaTransformer>();
});
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("BuildPro"));
builder.Services.AddRecordImages(builder.Environment.IsEnvironment("Testing") ? builder.Configuration["ImageStorage:RootPath"] : null,
    builder.Environment.ContentRootPath);
var authenticationPolicy = new SessionPolicy();
builder.Configuration.GetSection("Authentication").Bind(authenticationPolicy);
authenticationPolicy.Validate();
builder.Services.AddSingleton(authenticationPolicy);
builder.Services.AddSingleton<LoginAttemptLimiter>();
builder.Services.AddSingleton<DummyPassword>();
builder.Services.AddScoped<BuildPro.Application.Authentication.AuthenticationService>();
builder.Services.AddScoped<MaterialCatalogService>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<MaterialRequestService>();
builder.Services.AddScoped<NotificationNavigation>();
builder.Services.AddAuthentication(AuthenticationHttp.Scheme)
    .AddScheme<AuthenticationSchemeOptions, OpaqueSessionHandler>(AuthenticationHttp.Scheme, _ => { });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    MaterialCatalogAuthorization.AddMaterialCatalogPolicies(options);
    ProjectAuthorization.AddProjectPolicies(options);
    MaterialRequestAuthorization.AddMaterialRequestPolicies(options);
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-buildpro-antiforgery";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
var keyPath = builder.Configuration["Authentication:DataProtectionKeyPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, ".buildpro", "authentication-keys");
if (OperatingSystem.IsWindows()) Directory.CreateDirectory(keyPath);
else Directory.CreateDirectory(keyPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
builder.Services.AddDataProtection().SetApplicationName("BuildPro.Authentication")
    .PersistKeysToFileSystem(new DirectoryInfo(keyPath));

const string developmentCorsPolicy = "DevelopmentCors";
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy(developmentCorsPolicy, policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous().WithMetadata(new IgnoreSessionAuthenticationAttribute());
    app.UseCors(developmentCorsPolicy);
}
app.UseRouting();
app.UseMiddleware<ProjectResponseMiddleware>();
app.UseMiddleware<MaterialRequestResponseMiddleware>();
app.UseMiddleware<SupplierResponseMiddleware>();
app.UseMiddleware<RfqResponseMiddleware>();
app.UseMiddleware<QuotationResponseMiddleware>();
app.UseMiddleware<AuthenticationBoundaryMiddleware>();
// Reject insecure authentication before any redirect can replay a credential-bearing write.
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
    app.UseHttpsRedirection();
app.UseAuthentication();
app.UseMiddleware<SessionCsrfMiddleware>();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
