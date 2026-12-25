using System.Collections;
using BuildPro.AccountProvisioning;

// Deliberate one-shot operator tool for a separately approved pilot database. Never invoked by API startup.
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // Let the running step finish its rollback and audit outcome instead of terminating mid-commit.
    e.Cancel = true;
    cancellation.Cancel();
};
return await ProvisioningApp.RunAsync(args, new SystemConsole(), TimeProvider.System, OperatorIdentity.Current(),
    Environment.GetEnvironmentVariables(), cancellation.Token);

namespace BuildPro.AccountProvisioning
{
    internal static class ProvisioningApp
    {
        /// <summary>Operator audit records must stay on the approved D: data volume.</summary>
        public const string RequiredAuditVolume = @"D:\";

        public static async Task<int> RunAsync(IReadOnlyList<string> args, IOperatorConsole console, TimeProvider clock,
            string operatorAccount, IDictionary environment, CancellationToken ct)
        {
            if (args is ["help"] or ["--help"] or ["-h"])
            {
                console.WriteLine(CommandLine.Usage);
                return (int)ExitCode.Success;
            }
            try
            {
                CommandLine.RejectDatabaseEnvironment(environment);
                var command = CommandLine.Parse(args);
                if (!OperatingSystem.IsWindows())
                    throw ProvisioningFailure.Usage("unsupported-platform",
                        "This tool runs only on the approved Windows operator workstation (audit volume D:).");

                var manifest = PilotTargetPolicy.Load(command.Required("target-manifest"), command.Required("manifest-sha256"));
                PilotTargetPolicy.Validate(manifest, command.Required("target"), operatorAccount, clock.GetUtcNow(), command.Name);
                var operation = Bind(command, ct); // All argument validation happens before any prompt or connection.

                using var audit = new OperatorAuditLog(manifest.AuditDirectory, RequiredAuditVolume, clock);
                audit.Open();
                if (command.Name is not ("audit reconcile" or "target verify")) audit.RequireNoUnresolvedIntents();

                var input = new CredentialInput(console);
                input.RequireInteractive();
                var target = new PilotDatabaseTarget(manifest, input.ReadDatabasePassword(manifest.OperatorLogin), clock);
                var verified = await target.VerifyAsync(ct);
                console.WriteLine($"Verified target '{verified.TargetLabel}': database OID {verified.DatabaseOid}, system identifier "
                    + $"{verified.SystemIdentifier}, schema {verified.SchemaVersion}, login {verified.OperatorLogin}, operator {operatorAccount}.");
                if (operation is null)
                {
                    var pending = audit.UnresolvedIntents().Count;
                    if (pending > 0) console.WriteError($"warning: {pending} unresolved audit intent(s) must be reconciled before changes.");
                    return (int)ExitCode.Success;
                }

                var commands = new ProvisioningCommands(target.CreateContext, new BuildPro.Infrastructure.Identity.PasswordHashingService(),
                    clock, audit, new AuditContext(operatorAccount, verified), input);
                var result = await operation(commands);
                console.WriteLine(result is null ? "reconciled." : $"succeeded: correlation {result.CorrelationId}"
                    + (result.OrganizationId is { } o ? $"; organization {o}" : "")
                    + (result.UserId is { } u ? $"; user {u}" : "")
                    + (command.Name.StartsWith("user ", StringComparison.Ordinal) && command.Name != "user create"
                        ? $"; active sessions revoked {result.RevokedSessions}" : ""));
                return (int)ExitCode.Success;
            }
            catch (Exception exception)
            {
                var failure = FailureSanitizer.Sanitize(exception);
                console.WriteError($"error {failure.Code}: {failure.Message}");
                return (int)failure.ExitCode;
            }
        }

        /// <summary>Validates every command argument and returns the operation, or null for 'target verify'.</summary>
        internal static Func<ProvisioningCommands, Task<CommandResult?>>? Bind(ParsedCommand command, CancellationToken ct)
        {
            switch (command.Name)
            {
                case "target verify":
                    return null;
                case "roles initialize":
                    return async c => await c.InitializeBusinessRolesAsync(ct);
                case "org create":
                {
                    var name = ProvisioningRules.RequiredName(command.Required("name"), "--name");
                    var type = ProvisioningRules.ParseOrganizationType(command.Required("type"));
                    return async c => await c.CreateOrganizationAsync(name, type, ct);
                }
                case "user create":
                {
                    var organization = ProvisioningRules.RequiredId(command.Required("organization-id"), "--organization-id");
                    var fullName = ProvisioningRules.RequiredName(command.Required("full-name"), "--full-name");
                    var email = ProvisioningRules.RequiredEmail(command.Required("email"));
                    var roles = ProvisioningRules.ParseRoles(command.Required("roles"));
                    return async c => await c.CreateUserAsync(organization, fullName, email, roles, ct);
                }
                case "user set-roles":
                {
                    var (user, organization) = UserTarget(command);
                    var roles = ProvisioningRules.ParseRoles(command.Required("roles"));
                    return async c => await c.SetRolesAsync(user, organization, roles, ct);
                }
                case "user suspend":
                {
                    var (user, organization) = UserTarget(command);
                    return async c => await c.SuspendAsync(user, organization, ct);
                }
                case "user replace-password":
                {
                    var (user, organization) = UserTarget(command);
                    return async c => await c.ReplacePasswordAsync(user, organization, ct);
                }
                case "audit reconcile":
                {
                    var correlation = ProvisioningRules.RequiredId(command.Required("correlation-id"), "--correlation-id");
                    var applied = command.Required("resolution") switch
                    {
                        "applied" => true,
                        "not-applied" => false,
                        _ => throw ProvisioningFailure.Usage("invalid-resolution", "--resolution must be 'applied' or 'not-applied'.")
                    };
                    return async c =>
                    {
                        await c.ReconcileAsync(correlation, applied, ct);
                        return null;
                    };
                }
                default:
                    throw ProvisioningFailure.Usage("unknown-command", CommandLine.Usage);
            }
        }

        private static (Guid User, Guid Organization) UserTarget(ParsedCommand command) => (
            ProvisioningRules.RequiredId(command.Required("user-id"), "--user-id"),
            ProvisioningRules.RequiredId(command.Required("expected-organization-id"), "--expected-organization-id"));
    }
}
