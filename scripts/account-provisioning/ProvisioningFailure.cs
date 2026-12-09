using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.AccountProvisioning;

internal enum ExitCode
{
    Success = 0,
    Unexpected = 1,
    Usage = 2,
    Rejected = 3,
    TargetRejected = 4,
    AuditFailure = 5,
    ReconciliationRequired = 6,
    Cancelled = 7
}

/// <summary>
/// The only failure type whose text reaches the console or the audit log. Codes and messages are fixed
/// strings chosen by this tool, never derived from exception text, SQL, parameters or user input.
/// </summary>
internal sealed class ProvisioningFailure(ExitCode exitCode, string code, string message) : Exception(message)
{
    public ExitCode ExitCode { get; } = exitCode;
    public string Code { get; } = code;

    public static ProvisioningFailure Usage(string code, string message) => new(ExitCode.Usage, code, message);
    public static ProvisioningFailure Rejected(string code, string message) => new(ExitCode.Rejected, code, message);
    public static ProvisioningFailure Target(string code, string message) => new(ExitCode.TargetRejected, code, message);
    public static ProvisioningFailure Audit(string code, string message) => new(ExitCode.AuditFailure, code, message);
}

internal static class FailureSanitizer
{
    private const string UniqueViolation = "23505";
    private const string ForeignKeyViolation = "23503";
    private const string CheckViolation = "23514";
    private const string SerializationFailure = "40001";
    private const string DeadlockDetected = "40P01";
    private const string InsufficientPrivilege = "42501";

    /// <summary>Maps any exception to a fixed, credential-free failure. Exception messages are never copied.</summary>
    public static ProvisioningFailure Sanitize(Exception exception) => exception switch
    {
        ProvisioningFailure failure => failure,
        OperationCanceledException => new(ExitCode.Cancelled, "cancelled", "The operation was cancelled; no outcome is assumed."),
        DbUpdateConcurrencyException => ProvisioningFailure.Rejected("concurrent-change",
            "The account changed concurrently. Review its current state before retrying."),
        DbUpdateException { InnerException: PostgresException postgres } => FromPostgres(postgres),
        PostgresException postgres => FromPostgres(postgres),
        NpgsqlException or DbException or TimeoutException or DbUpdateException
            or InvalidOperationException { InnerException: DbException or TimeoutException }
            => ProvisioningFailure.Target("database-unavailable",
                "The approved database could not be reached or did not complete the request."),
        // BuildProDbContext signals invariant violations and lock-plan races with this type; its text is not reused.
        InvalidOperationException => ProvisioningFailure.Rejected("identity-invariant",
            "An identity rule rejected the change or it raced with another change. Review the current state before retrying."),
        ArgumentException => ProvisioningFailure.Rejected("domain-validation", "A BuildPro domain rule rejected a supplied value."),
        _ => new(ExitCode.Unexpected, "unexpected-failure", $"Unexpected failure ({exception.GetType().Name}).")
    };

    private static ProvisioningFailure FromPostgres(PostgresException postgres) => postgres.SqlState switch
    {
        UniqueViolation when postgres.ConstraintName == "ux_users_email" => ProvisioningFailure.Rejected(
            "duplicate-email", "An account with the same canonical email address already exists."),
        UniqueViolation when postgres.ConstraintName == "pk_user_roles" => ProvisioningFailure.Rejected(
            "concurrent-change", "Role assignments changed concurrently. Review the account before retrying."),
        UniqueViolation => ProvisioningFailure.Rejected("duplicate-value", "A unique database rule rejected the change."),
        ForeignKeyViolation => ProvisioningFailure.Rejected("missing-reference", "A referenced record no longer exists."),
        CheckViolation => ProvisioningFailure.Rejected("domain-validation", "A database rule rejected the supplied value."),
        SerializationFailure or DeadlockDetected => ProvisioningFailure.Rejected("concurrent-change",
            "The change conflicted with concurrent work and was rolled back. Review before retrying."),
        InsufficientPrivilege => ProvisioningFailure.Target("insufficient-privilege",
            "The operator login lacks a privilege required for this operation."),
        _ => ProvisioningFailure.Target("database-error", $"The database rejected the request (SQLSTATE class {Class(postgres.SqlState)}).")
    };

    private static string Class(string state) => state.Length >= 2 && state[..2].All(char.IsAsciiLetterOrDigit) ? state[..2] : "??";
}
