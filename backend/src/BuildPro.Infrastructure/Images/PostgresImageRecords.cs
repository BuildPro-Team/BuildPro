using System.Data;
using BuildPro.Application.Images;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Projects;
using BuildPro.Domain.Suppliers;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BuildPro.Infrastructure.Images;

internal sealed class PostgresImageRecords(IDbContextFactory<BuildProDbContext>? factory = null) : IImageRecords
{
    public async Task<ImageAccess?> AccessAsync(ImageActor actor, ImageTarget target, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var access = await ResolveAsync(db, actor, target, ct);
        return access is { } row ? new((string?)db.Entry(row.Entity).Property(ImageLimits.KeyProperty).CurrentValue, row.CanWrite) : null;
    }

    public async Task ReplaceAsync(ImageActor actor, ImageTarget target, string? expected, string? replacement, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (actor.OrganizationId is Guid organization)
            await db.Database.SqlQuery<Guid>($"SELECT organization_id AS \"Value\" FROM public.organizations WHERE organization_id = {organization} FOR SHARE").ToListAsync(ct);
        await db.Database.SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM public.users WHERE user_id = {actor.UserId} FOR UPDATE").ToListAsync(ct);
        if (target.Owner == ImageOwner.SupplierProduct)
            await db.Database.SqlQuery<Guid>($"SELECT s.supplier_id AS \"Value\" FROM public.suppliers s JOIN public.supplier_materials m ON s.supplier_id = m.supplier_id WHERE m.supplier_material_id = {target.Id} FOR SHARE OF s").ToListAsync(ct);
        await LockTargetAsync(db, target, ct);
        var row = await ResolveAsync(db, actor, target, ct) ?? throw ImageFailure.Missing();
        if (!row.CanWrite) throw ImageFailure.Forbidden();
        var property = db.Entry(row.Entity).Property(ImageLimits.KeyProperty);
        if ((string?)property.CurrentValue != expected) throw ImageFailure.Changed();
        property.CurrentValue = replacement;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private Task<BuildProDbContext> OpenAsync(CancellationToken ct) =>
        (factory ?? throw ImageFailure.Unavailable()).CreateDbContextAsync(ct);

    private static Task<List<Guid>> LockTargetAsync(BuildProDbContext db, ImageTarget target, CancellationToken ct)
    {
        // The avatar is the actor's own row, which is already locked.
        FormattableString? query = target.Owner switch
        {
            ImageOwner.Project => $"SELECT project_id AS \"Value\" FROM public.projects WHERE project_id = {target.Id} FOR UPDATE",
            ImageOwner.Material => $"SELECT material_id AS \"Value\" FROM public.materials WHERE material_id = {target.Id} FOR UPDATE",
            ImageOwner.SupplierProduct => $"SELECT supplier_material_id AS \"Value\" FROM public.supplier_materials WHERE supplier_material_id = {target.Id} FOR UPDATE",
            ImageOwner.Organization => $"SELECT organization_id AS \"Value\" FROM public.organizations WHERE organization_id = {target.Id} FOR UPDATE",
            _ => null
        };
        return query is null ? Task.FromResult(new List<Guid>()) : db.Database.SqlQuery<Guid>(query).ToListAsync(ct);
    }

    private sealed record ActorState(OrganizationType? Type, OrganizationStatus? Status, string[] Roles);
    private sealed record OwnedRow(object Entity, bool CanWrite);

    private static async Task<OwnedRow?> ResolveAsync(BuildProDbContext db, ImageActor actor, ImageTarget target, CancellationToken ct)
    {
        if (actor.UserId == Guid.Empty || target.Id == Guid.Empty) return null;
        var state = await db.Users.AsNoTracking().Where(u => u.Id == actor.UserId && u.OrganizationId == actor.OrganizationId && u.Status == UserStatus.Active)
            .Select(u => new ActorState(
                db.Organizations.Where(o => o.Id == u.OrganizationId).Select(o => (OrganizationType?)o.Type).FirstOrDefault(),
                db.Organizations.Where(o => o.Id == u.OrganizationId).Select(o => (OrganizationStatus?)o.Status).FirstOrDefault(),
                u.Roles.Select(r => r.Role.Code).ToArray())).SingleOrDefaultAsync(ct);
        if (state is null) return null;
        var admin = actor.OrganizationId is null && state.Roles.Contains(RoleCodes.SystemAdministrator);
        if (!admin && state.Status != OrganizationStatus.Active) return null;
        var construction = state.Type == OrganizationType.ConstructionCompany;
        var manager = construction && state.Roles.Contains(RoleCodes.Manager);
        var procurement = construction && state.Roles.Contains(RoleCodes.ProcurementOfficer);
        var engineer = construction && state.Roles.Contains(RoleCodes.SiteEngineer);
        var supplier = state.Type == OrganizationType.Supplier && state.Roles.Contains(RoleCodes.Supplier);

        switch (target.Owner)
        {
            case ImageOwner.Project when manager || procurement || engineer:
                var project = await db.Projects.SingleOrDefaultAsync(p => p.Id == target.Id && p.OrganizationId == actor.OrganizationId
                    && (manager || db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == actor.UserId)), ct);
                return project is null ? null : new(project, manager && project.Status == ProjectStatus.Active);
            case ImageOwner.Material when manager || procurement || engineer || supplier:
                return Row(await db.Materials.SingleOrDefaultAsync(m => m.Id == target.Id, ct), procurement);
            case ImageOwner.SupplierProduct when target.SupplierId is not null ? procurement : supplier || procurement:
                var listing = await (from item in db.SupplierMaterials
                                     join profile in db.Suppliers on item.SupplierId equals profile.Id
                                     join org in db.Organizations on profile.OrganizationId equals org.Id
                                     where (target.SupplierId == null ? item.Id == target.Id :
                                            item.SupplierId == target.SupplierId && item.MaterialId == target.Id)
                                         && (supplier && profile.OrganizationId == actor.OrganizationId
                                         || procurement && profile.Status == SupplierStatus.Active && org.Type == OrganizationType.Supplier
                                            && org.Status == OrganizationStatus.Active)
                                     select new { Entity = item, profile.Status }).SingleOrDefaultAsync(ct);
                return listing is null ? null : new(listing.Entity, supplier && target.SupplierId is null && listing.Status == SupplierStatus.Active);
            case ImageOwner.Organization when admin || target.Id == actor.OrganizationId:
                var organization = await db.Organizations.SingleOrDefaultAsync(o => o.Id == target.Id, ct);
                return Row(organization, admin);
            case ImageOwner.Avatar when admin || target.Id == actor.UserId || actor.OrganizationId is not null:
                var user = await db.Users.SingleOrDefaultAsync(u => u.Id == target.Id && (admin || u.Id == actor.UserId
                    || u.OrganizationId == actor.OrganizationId && u.Status == UserStatus.Active), ct);
                return Row(user, target.Id == actor.UserId);
            default:
                return null;
        }
    }

    private static OwnedRow? Row(object? entity, bool writable) => entity is null ? null : new(entity, writable);
}
