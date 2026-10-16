namespace BuildPro.Api.Contracts;

public sealed record HealthResponse(
    string Status,
    string Service,
    string ApiVersion,
    DateTimeOffset TimestampUtc);
