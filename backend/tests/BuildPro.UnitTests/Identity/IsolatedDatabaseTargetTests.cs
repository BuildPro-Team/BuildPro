using BuildPro.Infrastructure.Persistence;

namespace BuildPro.UnitTests.Identity;

public sealed class IsolatedDatabaseTargetTests
{
    private const string Connection = "Host=127.0.0.1;Port=5432;Database=buildpro_test_fixture;Username=fixture_owner";
    private static readonly IsolatedDatabaseProof Proof = new("127.0.0.1", 5432, "buildpro_test_fixture", "fixture_owner", 42, 43);

    [Theory]
    [InlineData("Host=127.0.0.2")]
    [InlineData("Port=5433")]
    [InlineData("Database=buildpro_test_other")]
    [InlineData("Username=unapproved_role")]
    [InlineData("Host=127.0.0.1,127.0.0.2")]
    [InlineData("Options=-c role=unapproved_role")]
    [InlineData("No Reset On Close=true")]
    public void Connection_cannot_override_provisioned_target_or_session_identity(string overrideValue)
    {
        Assert.Throws<InvalidOperationException>(() => new IsolatedDatabaseTarget($"{Connection};{overrideValue}", Proof));
    }

    [Fact]
    public void Even_a_matching_proof_cannot_authorize_a_non_local_endpoint()
    {
        Assert.Throws<InvalidOperationException>(() => new IsolatedDatabaseTarget($"{Connection};Host=192.0.2.1",
            Proof with { Host = "192.0.2.1" }));
    }

    [Fact]
    public void Missing_or_incomplete_proof_fails_before_connecting()
    {
        Assert.Throws<InvalidOperationException>(() => IsolatedDatabaseTarget.ReadProof(null));
        Assert.Throws<InvalidOperationException>(() =>
            IsolatedDatabaseTarget.ReadProof(Path.Combine(Path.GetTempPath(), $"absent-{Guid.NewGuid():N}.json")));
        Assert.Throws<InvalidOperationException>(() => new IsolatedDatabaseTarget(Connection, Proof with { DatabaseOid = 0 }));
        Assert.Throws<InvalidOperationException>(() => new IsolatedDatabaseTarget(Connection, Proof with { SystemIdentifier = 0 }));
    }
}
