using BuildPro.Application.Authentication;

namespace BuildPro.UnitTests.Authentication;

public sealed class AuthenticationPolicyTests
{
    [Fact]
    public void Defaults_and_secret_encoding_are_bounded_and_not_predictable()
    {
        var policy = new SessionPolicy();
        policy.Validate();
        Assert.Equal(TimeSpan.FromMinutes(30), policy.IdleTimeout);
        Assert.Equal(TimeSpan.FromHours(8), policy.AbsoluteLifetime);
        Assert.Equal(TimeSpan.FromSeconds(60), policy.ActivityWriteInterval);
        var tokens = Enumerable.Range(0, 100).Select(_ => SessionSecret.Generate()).ToArray();
        Assert.Equal(100, tokens.Distinct().Count());
        foreach (var token in tokens)
        {
            Assert.True(token.Length == 43 && SessionSecret.TryDigest(token, out var digest) && digest.Length == 32);
            Assert.True(SessionSecret.TryDigest(token, out var first) && SessionSecret.TryDigest(token, out var second)
                && first.SequenceEqual(second));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bearer invalid")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa=")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab")]
    public void Noncanonical_or_malformed_secrets_are_rejected(string? input)
        => Assert.False(SessionSecret.TryDigest(input, out _));

    [Fact]
    public void Invalid_configuration_fails_before_serving_requests()
    {
        Assert.Throws<InvalidOperationException>(() => new SessionPolicy { IdleTimeout = TimeSpan.Zero }.Validate());
        Assert.Throws<InvalidOperationException>(() => new SessionPolicy { AbsoluteLifetime = TimeSpan.FromMinutes(1) }.Validate());
        Assert.Throws<InvalidOperationException>(() => new SessionPolicy { ActivityWriteInterval = TimeSpan.FromMinutes(30) }.Validate());
        Assert.Throws<InvalidOperationException>(() => new SessionPolicy { IdleTimeout = TimeSpan.FromSeconds(100.5) }.Validate());
        Assert.Throws<InvalidOperationException>(() => new SessionPolicy { ConcurrentLogins = 0 }.Validate());
    }

    [Fact]
    public void Both_routes_share_source_and_account_rolling_quotas()
    {
        var clock = new TestClock();
        var limiter = new LoginAttemptLimiter(new SessionPolicy(), clock);
        for (var i = 0; i < 5; i++) { using var admission = limiter.Begin("source"); limiter.Account("same-account"); }
        Assert.Equal(300, Assert.Throws<LoginRateLimitException>(() => limiter.Account("same-account")).RetryAfterSeconds);
        clock.Advance(TimeSpan.FromMinutes(5));
        limiter.Account("same-account");
        for (var i = 0; i < 20; i++) { using var admission = limiter.Begin("other-source"); }
        Assert.Throws<LoginRateLimitException>(() => limiter.Begin("other-source"));
        clock.Advance(TimeSpan.FromMinutes(1));
        using var next = limiter.Begin("other-source");
    }

    [Fact]
    public void Concurrency_is_released_on_failure_and_disposal_is_idempotent()
    {
        var limiter = new LoginAttemptLimiter(new SessionPolicy(), new TestClock());
        var held = Enumerable.Range(0, 4).Select(_ => limiter.Begin("source")).ToArray();
        Assert.Throws<LoginRateLimitException>(() => limiter.Begin("source"));
        held[0].Dispose(); held[0].Dispose();
        using var allowed = limiter.Begin("source");
        foreach (var lease in held) lease.Dispose();
    }

    [Fact]
    public void Partition_capacity_never_evicts_active_account_quotas()
    {
        var clock = new TestClock();
        var limiter = new LoginAttemptLimiter(new SessionPolicy { MaximumPartitions = 2, AccountAttempts = 1 }, clock);
        using var source = limiter.Begin("source");
        limiter.Account("account-a");
        Assert.Throws<LoginRateLimitException>(() => limiter.Account("account-b"));
        Assert.Throws<LoginRateLimitException>(() => limiter.Account("account-a"));
        clock.Advance(TimeSpan.FromMinutes(5));
        limiter.Account("account-b");
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 10, 24, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
    }
}
