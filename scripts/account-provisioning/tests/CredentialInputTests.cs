namespace BuildPro.AccountProvisioning.Tests;

public sealed class CredentialInputTests
{
    private const string Email = "alice.engineer@pilot.example";
    private const string Name = "Alice Engineer";

    [Fact]
    public void Accepts_a_confirmed_policy_compliant_password_without_echo()
    {
        var console = new FakeConsole().Secret(Manifests.GoodPassword).Secret(Manifests.GoodPassword);
        Assert.Equal(Manifests.GoodPassword, new CredentialInput(console).ReadNewPassword(Email, Name));
        Assert.DoesNotContain(Manifests.GoodPassword, console.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public void Retries_after_a_mismatch_or_policy_failure()
    {
        var console = new FakeConsole()
            .Secret(Manifests.GoodPassword).Secret(Manifests.GoodPassword + "x")
            .Secret("too-short-1").Secret("too-short-1")
            .Secret(Manifests.GoodPassword).Secret(Manifests.GoodPassword);
        Assert.Equal(Manifests.GoodPassword, new CredentialInput(console).ReadNewPassword(Email, Name));
        Assert.Equal(2, console.Errors.Count);
        Assert.DoesNotContain("too-short-1", console.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public void Gives_up_after_the_maximum_attempts()
    {
        const string rejectedPassword = "too-short-1";
        var console = new FakeConsole();
        for (var i = 0; i < CredentialInput.MaximumAttempts; i++)
            console.Secret(rejectedPassword).Secret(rejectedPassword);
        console.Secret(Manifests.GoodPassword).Secret(Manifests.GoodPassword);

        var failure = Assert.Throws<ProvisioningFailure>(() => new CredentialInput(console).ReadNewPassword(Email, Name));
        Assert.Equal("password-entry-failed", failure.Code);
        Assert.Equal(CredentialInput.MaximumAttempts * 2, console.SecretReads);
        Assert.Equal(CredentialInput.MaximumAttempts, console.Errors.Count);
        Assert.DoesNotContain(rejectedPassword, console.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain(rejectedPassword, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Escape_or_end_of_input_cancels()
    {
        var failure = Assert.Throws<ProvisioningFailure>(() => new CredentialInput(new FakeConsole().Secret(null)).ReadNewPassword(Email, Name));
        Assert.Equal(ExitCode.Cancelled, failure.ExitCode);
    }

    [Fact]
    public void Redirected_input_is_refused_before_any_prompt()
    {
        var console = new FakeConsole { IsInteractive = false };
        var input = new CredentialInput(console);
        Assert.Equal("interactive-console-required", Assert.Throws<ProvisioningFailure>(() => input.ReadNewPassword(Email, Name)).Code);
        Assert.Equal("interactive-console-required", Assert.Throws<ProvisioningFailure>(() => input.ReadDatabasePassword("x")).Code);
        Assert.Equal(0, console.SecretReads);
    }

    [Fact]
    public void Confirmation_requires_the_exact_target_label()
    {
        new CredentialInput(new FakeConsole().Line(Manifests.Label)).Confirm("summary", Manifests.Label);
        var failure = Assert.Throws<ProvisioningFailure>(() =>
            new CredentialInput(new FakeConsole().Line("yes")).Confirm("summary", Manifests.Label));
        Assert.Equal("operator-cancelled", failure.Code);
        Assert.Equal(ExitCode.Cancelled, failure.ExitCode);
    }

    [Fact]
    public void Empty_database_password_is_refused() =>
        Assert.Equal("database-password-required",
            Assert.Throws<ProvisioningFailure>(() => new CredentialInput(new FakeConsole().Secret("")).ReadDatabasePassword("login")).Code);
}
