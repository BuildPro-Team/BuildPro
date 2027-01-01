namespace BuildPro.AccountProvisioning;

/// <summary>Operator console boundary. Implementations must never echo secret input.</summary>
internal interface IOperatorConsole
{
    bool IsInteractive { get; }
    void WriteLine(string text);
    void WriteError(string text);
    string? ReadLine();
    /// <summary>Reads one line without echoing typed characters. Returns null on end of input.</summary>
    char[]? ReadSecret();
}

internal sealed class SystemConsole : IOperatorConsole
{
    public bool IsInteractive => !Console.IsInputRedirected && Environment.UserInteractive;
    public void WriteLine(string text) => Console.Out.WriteLine(text);
    public void WriteError(string text) => Console.Error.WriteLine(text);
    public string? ReadLine() => Console.ReadLine();

    public char[]? ReadSecret()
    {
        var buffer = new List<char>(64);
        try
        {
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter) break;
                if (key.Key == ConsoleKey.Backspace)
                {
                    if (buffer.Count > 0) buffer.RemoveAt(buffer.Count - 1);
                    continue;
                }
                if (key.Key == ConsoleKey.Escape) return null;
                if (key.KeyChar != '\0') buffer.Add(key.KeyChar);
                if (buffer.Count > 4096) return null;
            }
            Console.Out.WriteLine();
            return [.. buffer];
        }
        finally
        {
            // Best effort: managed strings/lists can still leave copies until garbage collection.
            for (var i = 0; i < buffer.Count; i++) buffer[i] = '\0';
        }
    }
}

/// <summary>Masked, confirmed credential entry. Passwords never come from arguments, files or environment.</summary>
internal sealed class CredentialInput(IOperatorConsole console)
{
    public const int MaximumAttempts = 3;

    public void RequireInteractive()
    {
        if (!console.IsInteractive)
            throw ProvisioningFailure.Usage("interactive-console-required",
                "Credentials are accepted only through an interactive console; redirected input is refused.");
    }

    /// <summary>Reads a new account password twice, applies the policy and returns it for immediate hashing.</summary>
    public string ReadNewPassword(string? email, string? fullName)
    {
        RequireInteractive();
        for (var attempt = 1; attempt <= MaximumAttempts; attempt++)
        {
            console.WriteLine($"New account password ({PasswordPolicy.MinimumLength}-{PasswordPolicy.MaximumLength} characters, input hidden):");
            var first = console.ReadSecret();
            if (first is null) throw Cancelled();
            char[]? second = null;
            try
            {
                console.WriteLine("Confirm the new account password:");
                second = console.ReadSecret();
                if (second is null) throw Cancelled();
                if (!first.AsSpan().SequenceEqual(second))
                {
                    console.WriteError("The two entries did not match.");
                    continue;
                }
                var password = new string(first);
                var problem = PasswordPolicy.Problem(password, email, fullName);
                if (problem is null) return password;
                console.WriteError("Password rejected: " + problem);
            }
            finally
            {
                Array.Clear(first);
                if (second is not null) Array.Clear(second);
            }
        }
        throw ProvisioningFailure.Rejected("password-entry-failed", "No acceptable password was confirmed.");
    }

    /// <summary>Reads the operator's own database password once, without echo.</summary>
    public string ReadDatabasePassword(string login)
    {
        RequireInteractive();
        console.WriteLine($"Database password for approved operator login '{login}' (input hidden):");
        var secret = console.ReadSecret() ?? throw Cancelled();
        try
        {
            if (secret.Length == 0) throw ProvisioningFailure.Usage("database-password-required", "A database password is required.");
            return new string(secret);
        }
        finally
        {
            Array.Clear(secret);
        }
    }

    /// <summary>Requires the operator to retype an exact phrase (the approved target label) before any write.</summary>
    public void Confirm(string summary, string phrase)
    {
        RequireInteractive();
        console.WriteLine(summary);
        console.WriteLine($"Type the approved target label '{phrase}' to proceed, or anything else to cancel:");
        var answer = console.ReadLine();
        if (!string.Equals(answer?.Trim(), phrase, StringComparison.Ordinal))
            throw new ProvisioningFailure(ExitCode.Cancelled, "operator-cancelled", "The operator did not confirm the target; nothing was changed.");
    }

    private static ProvisioningFailure Cancelled() =>
        new(ExitCode.Cancelled, "input-cancelled", "Credential entry was cancelled; nothing was changed.");
}
