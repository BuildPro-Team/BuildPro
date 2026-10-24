namespace BuildPro.Application.Authentication;

public sealed class SessionPolicy
{
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(30);
    public TimeSpan AbsoluteLifetime { get; set; } = TimeSpan.FromHours(8);
    public TimeSpan ActivityWriteInterval { get; set; } = TimeSpan.FromMinutes(1);
    public int SourceAttempts { get; set; } = 20;
    public int AccountAttempts { get; set; } = 5;
    public int ConcurrentLogins { get; set; } = 4;
    public int MaximumPartitions { get; set; } = 10_000;

    public void Validate()
    {
        if (ActivityWriteInterval <= TimeSpan.Zero || IdleTimeout <= ActivityWriteInterval
            || AbsoluteLifetime < IdleTimeout || AbsoluteLifetime.TotalSeconds > int.MaxValue
            || new[] { IdleTimeout, AbsoluteLifetime, ActivityWriteInterval }.Any(x => x.Ticks % TimeSpan.TicksPerSecond != 0)
            || SourceAttempts < 1 || AccountAttempts < 1 || ConcurrentLogins < 1 || MaximumPartitions < 2)
            throw new InvalidOperationException("Invalid authentication policy.");
    }
}
