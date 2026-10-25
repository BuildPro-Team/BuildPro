using BuildPro.Application.Authentication;
using BuildPro.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Authentication;

public sealed class AuthenticationSessionConfiguration : IEntityTypeConfiguration<AuthenticationSession>
{
    public void Configure(EntityTypeBuilder<AuthenticationSession> builder)
    {
        builder.ToTable("authentication_sessions", table =>
        {
            table.HasCheckConstraint("ck_authentication_sessions_id", "session_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_authentication_sessions_digest", "octet_length(token_hash) = 32");
            table.HasCheckConstraint("ck_authentication_sessions_transport", "transport IN ('WEB_COOKIE', 'MOBILE_BEARER')");
            table.HasCheckConstraint("ck_authentication_sessions_lifetime", "idle_timeout_seconds > 0 AND idle_timeout_seconds <= EXTRACT(EPOCH FROM (absolute_expires_at - created_at)) AND absolute_expires_at > created_at AND last_activity_at >= created_at AND last_activity_at < absolute_expires_at AND (revoked_at IS NULL OR revoked_at >= created_at)");
        });
        builder.HasKey(x => x.Id).HasName("pk_authentication_sessions");
        builder.Property(x => x.Id).HasColumnName("session_id").ValueGeneratedNever();
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").IsRequired();
        builder.Property(x => x.Transport).HasColumnName("transport").HasMaxLength(32)
            .HasConversion(x => x == SessionTransport.WebCookie ? "WEB_COOKIE" : "MOBILE_BEARER",
                x => x == "WEB_COOKIE" ? SessionTransport.WebCookie : SessionTransport.MobileBearer);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.LastActivityAt).HasColumnName("last_activity_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.IdleTimeoutSeconds).HasColumnName("idle_timeout_seconds");
        builder.Property(x => x.AbsoluteExpiresAt).HasColumnName("absolute_expires_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.RevokedAt).HasColumnName("revoked_at").HasColumnType("timestamp with time zone");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_authentication_sessions_users");
        builder.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("ux_authentication_sessions_token_hash");
        builder.HasIndex(x => x.UserId).HasDatabaseName("ix_authentication_sessions_user_id");
        builder.HasIndex(x => x.AbsoluteExpiresAt).HasDatabaseName("ix_authentication_sessions_absolute_expires_at");
    }
}
