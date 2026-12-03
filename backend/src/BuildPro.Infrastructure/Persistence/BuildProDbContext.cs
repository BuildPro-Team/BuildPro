using System.Data;
using BuildPro.Domain.Identity;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Tasks;
using BuildPro.Domain.Suppliers;
using BuildPro.Domain.Rfqs;
using BuildPro.Domain.Quotations;
using BuildPro.Domain.PurchaseOrders;
using BuildPro.Domain.Deliveries;
using BuildPro.Domain.Messaging;
using BuildPro.Infrastructure.Authentication;
using BuildPro.Infrastructure.Persistence.Identity;
using BuildPro.Infrastructure.Persistence.MaterialRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace BuildPro.Infrastructure.Persistence;

public sealed partial class BuildProDbContext(DbContextOptions<BuildProDbContext> options)
    : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AuthenticationSession> AuthenticationSessions => Set<AuthenticationSession>();
    public DbSet<MaterialCategory> MaterialCategories => Set<MaterialCategory>();
    public DbSet<Material> Materials => Set<Material>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<ProjectTask> Tasks => Set<ProjectTask>();
    public DbSet<TaskMaterialRequirement> TaskMaterialRequirements => Set<TaskMaterialRequirement>();
    public DbSet<MaterialRequest> MaterialRequests => Set<MaterialRequest>();
    public DbSet<MaterialRequestItem> MaterialRequestItems => Set<MaterialRequestItem>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<SupplierMaterial> SupplierMaterials => Set<SupplierMaterial>();

    public DbSet<Rfq> Rfqs => Set<Rfq>();
    public DbSet<RfqItem> RfqItems => Set<RfqItem>();
    public DbSet<RfqItemSource> RfqItemSources => Set<RfqItemSource>();
    public DbSet<RfqInvitation> RfqInvitations => Set<RfqInvitation>();

    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<QuotationItem> QuotationItems => Set<QuotationItem>();

    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<DeliveryItem> DeliveryItems => Set<DeliveryItem>();
    public DbSet<DeliveryDiscrepancy> DeliveryDiscrepancies => Set<DeliveryDiscrepancy>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();

    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationParticipant> ConversationParticipants => Set<ConversationParticipant>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BuildProDbContext).Assembly);
        MaterialRequestDecisionMapping.Configure(modelBuilder.Entity<MaterialRequestDecision>());
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
        => SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var changes = ChangeTracker.Entries()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if (changes.Length == 0) return 0;

        foreach (var entry in changes)
        {
            foreach (var property in entry.Properties.Where(x => x.Metadata.ClrType == typeof(DateTime)))
                if (property.CurrentValue is DateTime time && time.Kind != DateTimeKind.Utc)
                    throw new InvalidOperationException("Identity timestamps must be UTC.");
            if (entry.Entity is Role && entry.State == EntityState.Modified
                && entry.Property(nameof(Role.Code)).IsModified)
                throw new InvalidOperationException("Role codes are immutable.");
            if (entry.Entity is User user && entry.State is EntityState.Added or EntityState.Modified)
                _ = PasswordHash.FromEncoded(user.PasswordHash);
            if (entry.Entity is AuthenticationSession && entry.State != EntityState.Added)
                throw new InvalidOperationException("Session mutations require the guarded session store.");
        }

        // Lock affected existing accounts before changing their organization or assignments.
        // All supported identity writes use READ COMMITTED so validation sees prior commits after acquiring locks.
        var userIds = changes.Select(x => x.Entity switch
        {
            User user => user.Id,
            UserRole assignment => assignment.UserId,
            _ => Guid.Empty
        }).Where(x => x != Guid.Empty).Distinct().Order().ToArray();
        var ownedTransaction = Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false) : null;
        var transaction = Database.CurrentTransaction!;
        var savepoint = "identity_" + Guid.NewGuid().ToString("N");
        var savepointCreated = false;
        try
        {
            if (transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted)
                throw new InvalidOperationException("Identity persistence requires a READ COMMITTED transaction.");
            await transaction.CreateSavepointAsync(savepoint, cancellationToken).ConfigureAwait(false);
            savepointCreated = true;
            var revokeUsers = await LockIdentityChangesAsync(changes, userIds, cancellationToken);

            foreach (var entry in changes.Where(x => x.Entity is User
                && (x.State == EntityState.Added || x.State == EntityState.Modified
                    && x.Property(nameof(User.Email)).IsModified)))
            {
                var email = (string)entry.Property(nameof(User.Email)).CurrentValue!;
                // Use the same server-side lower/btrim and database collation as the CHECK constraint.
                var canonical = await Database.SqlQuery<string>(
                    $"SELECT lower(btrim({email}, {EmailNormalization.TrimCharacters})) AS \"Value\"")
                    .SingleAsync(cancellationToken).ConfigureAwait(false);
                entry.Property(nameof(User.Email)).CurrentValue = canonical;
            }

            var count = await base.SaveChangesAsync(false, cancellationToken).ConfigureAwait(false);
            await RevokeIdentitySessionsAsync(revokeUsers, cancellationToken);
            if (await Users.AsNoTracking().AnyAsync(x => userIds.Contains(x.Id) && x.OrganizationId == null
                && !x.Roles.Any(r => r.Role.Code == RoleCodes.SystemAdministrator), cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("An organization-less user must have an explicit System Administrator role.");

            await transaction.ReleaseSavepointAsync(savepoint, cancellationToken).ConfigureAwait(false);
            if (ownedTransaction is not null) await ownedTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (acceptAllChangesOnSuccess) ChangeTracker.AcceptAllChanges();
            return count;
        }
        catch
        {
            if (ownedTransaction is not null) await ownedTransaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            else if (savepointCreated && transaction.SupportsSavepoints)
                await transaction.RollbackToSavepointAsync(savepoint, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        finally
        {
            if (ownedTransaction is not null) await ownedTransaction.DisposeAsync().ConfigureAwait(false);
        }
    }
}
