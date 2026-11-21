using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BuildPro.Infrastructure.Persistence.MaterialRequests;

// Explicit registration keeps this draft mapping outside the runtime model until the shared migration lands.
internal static class MaterialRequestDecisionMapping
{
    internal static void Configure(EntityTypeBuilder<MaterialRequestDecision> builder)
    {
        builder.ToTable("material_request_decisions", table =>
        {
            table.HasCheckConstraint("ck_material_request_decisions_id",
                "uuid_extract_version(material_request_decision_id) IS NOT DISTINCT FROM 7");
            table.HasCheckConstraint("ck_material_request_decisions_decision",
                "decision IN ('APPROVED', 'REJECTED', 'MODIFICATION_REQUESTED')");
        });
        builder.HasKey(x => x.Id).HasName("pk_material_request_decisions");
        builder.Property(x => x.Id).HasColumnName("material_request_decision_id").ValueGeneratedNever();
        builder.Property(x => x.MaterialRequestId).HasColumnName("material_request_id")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.DecidedByUserId).HasColumnName("decided_by_user_id")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.Kind).HasColumnName("decision").HasMaxLength(32)
            .HasConversion(x => ToCode(x), x => FromCode(x))
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.Comments).HasColumnName("comments").HasColumnType("text")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
        builder.Property(x => x.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp with time zone")
            .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);

        builder.HasOne<MaterialRequest>().WithMany().HasForeignKey(x => x.MaterialRequestId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_request_decisions_requests");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.DecidedByUserId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_material_request_decisions_users");
        builder.HasIndex(x => new { x.MaterialRequestId, x.DecidedAt, x.Id })
            .IsDescending(false, true, true).HasDatabaseName("ix_material_request_decisions_history");
        builder.HasIndex(x => x.DecidedByUserId).HasDatabaseName("ix_material_request_decisions_user_id");
    }

    private static string ToCode(MaterialRequestDecisionKind kind) => kind switch
    {
        MaterialRequestDecisionKind.Approved => MaterialRequestStatusCodes.Approved,
        MaterialRequestDecisionKind.Rejected => MaterialRequestStatusCodes.Rejected,
        MaterialRequestDecisionKind.ModificationRequested => MaterialRequestStatusCodes.ModificationRequested,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static MaterialRequestDecisionKind FromCode(string code) => code switch
    {
        MaterialRequestStatusCodes.Approved => MaterialRequestDecisionKind.Approved,
        MaterialRequestStatusCodes.Rejected => MaterialRequestDecisionKind.Rejected,
        MaterialRequestStatusCodes.ModificationRequested => MaterialRequestDecisionKind.ModificationRequested,
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}
