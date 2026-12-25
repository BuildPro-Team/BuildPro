namespace BuildPro.AccountProvisioning;

internal sealed record ParsedCommand(string Name, IReadOnlyDictionary<string, string> Options)
{
    public string Required(string option) => Options.TryGetValue(option, out var value) ? value
        : throw ProvisioningFailure.Usage("missing-option", $"{Name} requires --{option}.");
}

internal static class CommandLine
{
    private static readonly string[] Global = ["target-manifest", "manifest-sha256", "target"];

    private static readonly IReadOnlyDictionary<string, string[]> Commands = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["target verify"] = [],
        ["roles initialize"] = [],
        ["org create"] = ["name", "type"],
        ["user create"] = ["organization-id", "full-name", "email", "roles"],
        ["user set-roles"] = ["user-id", "expected-organization-id", "roles"],
        ["user suspend"] = ["user-id", "expected-organization-id"],
        ["user replace-password"] = ["user-id", "expected-organization-id"],
        ["audit reconcile"] = ["correlation-id", "resolution"]
    };

    // Credentials are accepted only through masked interactive input. These options are refused outright
    // (rather than reported as unknown) so an operator learns why, and nothing is echoed back.
    private static readonly string[] CredentialMarkers = ["password", "passwd", "pwd", "secret", "hash", "token", "connection", "credential", "key"];

    public const string Usage = """
        BuildPro pilot account provisioning (operator tool; see README.md before use)

          buildpro-provision <command> --target-manifest <absolute path> --manifest-sha256 <hex> --target <label> [options]

        Commands:
          target verify
          roles initialize       (separate role-catalog approval and login)
          org create             --name <name> --type construction|supplier
          user create            --organization-id <uuid> --full-name <name> --email <address> --roles <r1,r2>
          user set-roles         --user-id <uuid> --expected-organization-id <uuid> --roles <r1,r2>
          user suspend           --user-id <uuid> --expected-organization-id <uuid>
          user replace-password  --user-id <uuid> --expected-organization-id <uuid>
          audit reconcile        --correlation-id <uuid> --resolution applied|not-applied

        Roles: manager, procurement-officer, site-engineer (construction); supplier (supplier).
        Passwords are never accepted as arguments, files or environment variables; they are prompted for without echo.
        """;

    public static ParsedCommand Parse(IReadOnlyList<string> args)
    {
        if (args.Count < 2 || args[0].StartsWith('-') || args[1].StartsWith('-'))
            throw ProvisioningFailure.Usage("usage", Usage);
        var name = $"{args[0]} {args[1]}";
        if (!Commands.TryGetValue(name, out var specific))
            throw ProvisioningFailure.Usage("unknown-command", "Unknown command.\n" + Usage);

        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 2; i < args.Count; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal) || token.Length == 2)
                throw ProvisioningFailure.Usage("unexpected-argument", "Arguments must be --option value pairs.");
            var option = token[2..];
            var equals = option.IndexOf('=');
            if (equals >= 0) option = option[..equals];
            var lowered = option.ToLowerInvariant();
            if (CredentialMarkers.Any(m => lowered.Contains(m, StringComparison.Ordinal)))
                throw ProvisioningFailure.Usage("credential-argument-refused",
                    "Credentials and connection strings are never accepted as arguments. You will be prompted without echo.");
            if (equals >= 0)
                throw ProvisioningFailure.Usage("unexpected-argument", "Use '--option value', not '--option=value'.");
            if (!Global.Contains(option) && !specific.Contains(option))
                throw ProvisioningFailure.Usage("unknown-option", $"{name} received an unsupported option.");
            if (i + 1 >= args.Count || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw ProvisioningFailure.Usage("missing-value", $"--{option} requires a value.");
            if (!options.TryAdd(option, args[++i]))
                throw ProvisioningFailure.Usage("duplicate-option", $"--{option} may be given only once.");
        }

        foreach (var required in Global.Concat(specific))
            if (!options.ContainsKey(required))
                throw ProvisioningFailure.Usage("missing-option", $"{name} requires --{required}.");
        return new(name, options);
    }

    /// <summary>libpq/Npgsql environment defaults could silently supply credentials, endpoints or trust roots.</summary>
    public static void RejectDatabaseEnvironment(System.Collections.IDictionary environment)
    {
        foreach (var key in environment.Keys.OfType<string>())
            if (key.StartsWith("PG", StringComparison.OrdinalIgnoreCase) || key.StartsWith("NPGSQL", StringComparison.OrdinalIgnoreCase))
                throw ProvisioningFailure.Usage("database-environment",
                    "Unset PG*/NPGSQL* environment variables before running; database settings come only from the approved manifest.");
    }
}
