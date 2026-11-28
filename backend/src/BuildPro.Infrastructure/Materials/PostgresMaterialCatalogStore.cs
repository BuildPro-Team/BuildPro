using System.Data;
using System.Data.Common;
using BuildPro.Application.Materials;
using BuildPro.Domain.Identity;
using BuildPro.Domain.Materials;
using BuildPro.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BuildPro.Infrastructure.Materials;

public sealed class PostgresMaterialCatalogStore(IDbContextFactory<BuildProDbContext> factory)
    : IMaterialCatalogStore
{
    public async Task<MaterialCatalogResult<PagedResult<MaterialCategoryView>>> GetCategoriesAsync(
        MaterialCategoryQuery query,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.RepeatableRead,
                cancellationToken);

            var categories = db.MaterialCategories.AsNoTracking();
            if (query.Search is not null)
            {
                var pattern = SearchPattern(query.Search);
                categories = categories.Where(category => EF.Functions.ILike(category.Name, pattern, "\\"));
            }

            var total = await categories.LongCountAsync(cancellationToken);
            var ordered = query.Descending
                ? categories.OrderByDescending(category => category.Name.ToLower()).ThenByDescending(category => category.Id)
                : categories.OrderBy(category => category.Name.ToLower()).ThenBy(category => category.Id);
            var data = await ordered.Skip(Offset(query.Page, query.PageSize)).Take(query.PageSize)
                .Select(category => new MaterialCategoryView(category.Id, category.Name))
                .ToArrayAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return MaterialCatalogResult<PagedResult<MaterialCategoryView>>.Success(
                new PagedResult<MaterialCategoryView>(data, Page(query.Page, query.PageSize, total)));
        }
        catch (Exception exception) when (IsUnavailable(exception))
        {
            return Unavailable<PagedResult<MaterialCategoryView>>();
        }
    }

    public async Task<MaterialCatalogResult<PagedResult<MaterialView>>> GetMaterialsAsync(
        MaterialQuery query,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.RepeatableRead,
                cancellationToken);

            var materialEntities = db.Materials.AsNoTracking();

            if (query.MaterialCategoryId is Guid categoryId)
            {
                materialEntities = materialEntities.Where(material => material.MaterialCategoryId == categoryId);
            }

            if (query.Search is not null)
            {
                var pattern = SearchPattern(query.Search);
                materialEntities = materialEntities.Where(material =>
                    EF.Functions.ILike(material.Name, pattern, "\\"));
            }

            var total = await materialEntities.LongCountAsync(cancellationToken);
            var materials =
                from material in materialEntities
                join category in db.MaterialCategories.AsNoTracking()
                    on material.MaterialCategoryId equals category.Id
                select new MaterialRow
                {
                    Id = material.Id,
                    MaterialCategoryId = material.MaterialCategoryId,
                    MaterialCategoryName = category.Name,
                    Name = material.Name,
                    DefaultUnit = material.DefaultUnit,
                    Specification = material.Specification
                };
            var ordered = OrderMaterials(materials, query.Sort, query.Descending);
            var data = await ordered.Skip(Offset(query.Page, query.PageSize)).Take(query.PageSize)
                .Select(material => new MaterialView(material.Id, material.MaterialCategoryId,
                    material.MaterialCategoryName, material.Name, material.DefaultUnit, material.Specification))
                .ToArrayAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return MaterialCatalogResult<PagedResult<MaterialView>>.Success(
                new PagedResult<MaterialView>(data, Page(query.Page, query.PageSize, total)));
        }
        catch (Exception exception) when (IsUnavailable(exception))
        {
            return Unavailable<PagedResult<MaterialView>>();
        }
    }

    public async Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> GetCategoryAsync(
        Guid categoryId, CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var row = await db.MaterialCategories.AsNoTracking().Where(x => x.Id == categoryId)
                .Select(x => new CategoryVersionRow(x.Id, x.Name, EF.Property<uint>(x, "xmin")))
                .SingleOrDefaultAsync(cancellationToken);
            if (row is null) return Failure<VersionedCatalogResource<MaterialCategoryView>>(MaterialCatalogErrorKind.NotFound, MaterialCatalogErrorCodes.ResourceNotFound);
            var view = new MaterialCategoryView(row.Id, row.Name);
            return MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Success(new(view, MaterialCatalogRevision.ForCategory(view, row.Xmin)));
        }
        catch (Exception exception) when (IsUnavailable(exception)) { return Unavailable<VersionedCatalogResource<MaterialCategoryView>>(); }
    }

    public async Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> GetMaterialAsync(
        Guid materialId,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            var material = await (
                from row in db.Materials.AsNoTracking()
                join category in db.MaterialCategories.AsNoTracking()
                    on row.MaterialCategoryId equals category.Id
                where row.Id == materialId
                select new MaterialVersionRow(row.Id, row.MaterialCategoryId, category.Name,
                    row.Name, row.DefaultUnit, row.Specification, EF.Property<uint>(row, "xmin"), EF.Property<uint>(category, "xmin")))
                .SingleOrDefaultAsync(cancellationToken);

            return material is null
                ? Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.NotFound,
                    MaterialCatalogErrorCodes.ResourceNotFound)
                : Versioned(material);
        }
        catch (Exception exception) when (IsUnavailable(exception))
        {
            return Unavailable<VersionedCatalogResource<MaterialView>>();
        }
    }

    public async Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> CreateCategoryAsync(
        MaterialCatalogActor actor,
        MaterialCategory category,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);
            try
            {
                if (!await CanManageAsync(db, actor, cancellationToken))
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return Forbidden<VersionedCatalogResource<MaterialCategoryView>>();
                }

                db.MaterialCategories.Add(category);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                var view = new MaterialCategoryView(category.Id, category.Name);
                return MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Success(
                    new(view, MaterialCatalogRevision.ForCategory(view, db.Entry(category).Property<uint>("xmin").CurrentValue)));
            }
            catch (DbUpdateException exception) when (IsUnique(exception, "ux_material_categories_name_normalized"))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failure<VersionedCatalogResource<MaterialCategoryView>>(MaterialCatalogErrorKind.Conflict,
                    MaterialCatalogErrorCodes.CategoryNameConflict,
                    "name",
                    "A category with this name already exists.");
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw;
            }
        }
        catch (Exception exception) when (IsUnavailable(exception))
        {
            return Unavailable<VersionedCatalogResource<MaterialCategoryView>>();
        }
    }

    public async Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> CreateMaterialAsync(
        MaterialCatalogActor actor,
        Material material,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);
            try
            {
                if (!await CanManageAsync(db, actor, cancellationToken))
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return Forbidden<VersionedCatalogResource<MaterialView>>();
                }

                var category = await db.Database.SqlQuery<CategoryLock>($"""
                    SELECT material_category_id AS "MaterialCategoryId", name AS "Name",
                           xmin::text::bigint AS "Xmin"
                    FROM material_categories
                    WHERE material_category_id = {material.MaterialCategoryId}
                    FOR KEY SHARE
                    """).SingleOrDefaultAsync(cancellationToken);
                if (category is null)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.Validation,
                        MaterialCatalogErrorCodes.CategoryInvalid,
                        "materialCategoryId",
                        "The selected material category does not exist.");
                }

                db.Materials.Add(material);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                var view = new MaterialView(
                    material.Id,
                    material.MaterialCategoryId,
                    category.Name,
                    material.Name,
                    material.DefaultUnit,
                    material.Specification);
                return MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Success(new(view,
                    MaterialCatalogRevision.ForMaterial(view, db.Entry(material).Property<uint>("xmin").CurrentValue,
                        checked((uint)category.Xmin))));
            }
            catch (DbUpdateException exception) when (IsUnique(exception, "ux_materials_category_name_normalized"))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.Conflict,
                    MaterialCatalogErrorCodes.MaterialNameConflict,
                    "name",
                    "A material with this name already exists in the selected category.");
            }
            catch (DbUpdateException exception) when (IsForeignKey(exception, "fk_materials_material_categories"))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.Validation,
                    MaterialCatalogErrorCodes.CategoryInvalid,
                    "materialCategoryId",
                    "The selected material category does not exist.");
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw;
            }
        }
        catch (Exception exception) when (IsUnavailable(exception))
        {
            return Unavailable<VersionedCatalogResource<MaterialView>>();
        }
    }

    public async Task<MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>> UpdateCategoryAsync(
        MaterialCatalogActor actor, Guid categoryId, string expectedRevision, MaterialCategoryUpdateCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (!await CanManageAsync(db, actor, cancellationToken)) return await Rollback(Forbidden<VersionedCatalogResource<MaterialCategoryView>>(), transaction);
                await db.Database.SqlQuery<Guid>($"SELECT material_category_id AS \"Value\" FROM material_categories WHERE material_category_id = {categoryId} FOR UPDATE").ToListAsync(cancellationToken);
                var category = await db.MaterialCategories.SingleOrDefaultAsync(x => x.Id == categoryId, cancellationToken);
                if (category is null) return await Rollback(Failure<VersionedCatalogResource<MaterialCategoryView>>(MaterialCatalogErrorKind.NotFound, MaterialCatalogErrorCodes.ResourceNotFound), transaction);
                var current = new MaterialCategoryView(category.Id, category.Name);
                if (!MaterialCatalogRevision.Matches(expectedRevision, MaterialCatalogRevision.ForCategory(current, db.Entry(category).Property<uint>("xmin").CurrentValue)))
                    return await Rollback(Failure<VersionedCatalogResource<MaterialCategoryView>>(MaterialCatalogErrorKind.PreconditionFailed, MaterialCatalogErrorCodes.PreconditionFailed), transaction);
                var categoryMaterials = await db.Database.SqlQuery<Guid>($"SELECT material_id AS \"Value\" FROM materials WHERE material_category_id = {categoryId} ORDER BY material_id FOR UPDATE").ToArrayAsync(cancellationToken);
                var mutation = command.Apply(category);
                if (!mutation.IsSuccess)
                    return await Rollback(MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Failure(mutation.Error!), transaction);
                var changed = mutation.Value;
                if (changed)
                {
                    var referenced = await GetMaterialReferenceStateAsync(db, categoryMaterials, cancellationToken);
                    var policy = MaterialCategoryUpdateCommand.EnforceReferencePolicy(changed, referenced);
                    if (!policy.IsSuccess)
                        return await Rollback(MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Failure(policy.Error!), transaction);
                }
                if (changed) await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                var view = new MaterialCategoryView(category.Id, category.Name);
                return MaterialCatalogResult<VersionedCatalogResource<MaterialCategoryView>>.Success(new(view, MaterialCatalogRevision.ForCategory(view, db.Entry(category).Property<uint>("xmin").CurrentValue)));
            }
            catch (DbUpdateException e) when (IsUnique(e, "ux_material_categories_name_normalized")) { await transaction.RollbackAsync(CancellationToken.None); return Failure<VersionedCatalogResource<MaterialCategoryView>>(MaterialCatalogErrorKind.Conflict, MaterialCatalogErrorCodes.CategoryNameConflict, "name", "A category with this name already exists."); }
        }
        catch (Exception e) when (IsUnavailable(e)) { return Unavailable<VersionedCatalogResource<MaterialCategoryView>>(); }
    }

    public async Task<MaterialCatalogResult<VersionedCatalogResource<MaterialView>>> UpdateMaterialAsync(
        MaterialCatalogActor actor, Guid materialId, string expectedRevision, MaterialUpdateCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (!await CanManageAsync(db, actor, cancellationToken)) return await Rollback(Forbidden<VersionedCatalogResource<MaterialView>>(), transaction);
                var pre = await db.Materials.AsNoTracking().Where(x => x.Id == materialId).Select(x => new { x.MaterialCategoryId }).SingleOrDefaultAsync(cancellationToken);
                if (pre is null) return await Rollback(Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.NotFound, MaterialCatalogErrorCodes.ResourceNotFound), transaction);
                var requested = command.ResolveMaterialCategoryId(pre.MaterialCategoryId);
                foreach (var id in new[] { pre.MaterialCategoryId, requested }.Distinct().Order())
                    if ((await db.Database.SqlQuery<Guid>($"SELECT material_category_id AS \"Value\" FROM material_categories WHERE material_category_id = {id} FOR UPDATE").ToListAsync(cancellationToken)).Count == 0)
                        return await Rollback(Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.Validation, MaterialCatalogErrorCodes.CategoryInvalid, "materialCategoryId", "The selected material category does not exist."), transaction);
                await db.Database.SqlQuery<Guid>($"SELECT material_id AS \"Value\" FROM materials WHERE material_id = {materialId} FOR UPDATE").ToListAsync(cancellationToken);
                var material = await db.Materials.SingleAsync(x => x.Id == materialId, cancellationToken);
                if (material.MaterialCategoryId != pre.MaterialCategoryId) return await Rollback(Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.PreconditionFailed, MaterialCatalogErrorCodes.PreconditionFailed), transaction);
                var category = await db.MaterialCategories.SingleAsync(x => x.Id == material.MaterialCategoryId, cancellationToken);
                var current = new MaterialView(material.Id, material.MaterialCategoryId, category.Name, material.Name, material.DefaultUnit, material.Specification);
                if (!MaterialCatalogRevision.Matches(expectedRevision, MaterialCatalogRevision.ForMaterial(current, db.Entry(material).Property<uint>("xmin").CurrentValue, db.Entry(category).Property<uint>("xmin").CurrentValue)))
                    return await Rollback(Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.PreconditionFailed, MaterialCatalogErrorCodes.PreconditionFailed), transaction);
                var mutation = command.Apply(material);
                if (!mutation.IsSuccess)
                    return await Rollback(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Failure(mutation.Error!), transaction);
                var changed = mutation.Value;
                if (changed)
                {
                    var referenced = await GetMaterialReferenceStateAsync(db, [materialId], cancellationToken);
                    var policy = MaterialUpdateCommand.EnforceReferencePolicy(changed, referenced);
                    if (!policy.IsSuccess)
                        return await Rollback(MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Failure(policy.Error!), transaction);
                }
                if (changed) await db.SaveChangesAsync(cancellationToken);
                var resultCategory = requested == category.Id ? category : await db.MaterialCategories.SingleAsync(x => x.Id == requested, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                var view = new MaterialView(material.Id, material.MaterialCategoryId, resultCategory.Name, material.Name, material.DefaultUnit, material.Specification);
                return MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Success(new(view, MaterialCatalogRevision.ForMaterial(view, db.Entry(material).Property<uint>("xmin").CurrentValue, db.Entry(resultCategory).Property<uint>("xmin").CurrentValue)));
            }
            catch (DbUpdateException e) when (IsUnique(e, "ux_materials_category_name_normalized")) { await transaction.RollbackAsync(CancellationToken.None); return Failure<VersionedCatalogResource<MaterialView>>(MaterialCatalogErrorKind.Conflict, MaterialCatalogErrorCodes.MaterialNameConflict, "name", "A material with this name already exists in the selected category."); }
        }
        catch (Exception e) when (IsUnavailable(e)) { return Unavailable<VersionedCatalogResource<MaterialView>>(); }
    }

    // Classify every inbound FK in one catalog snapshot. An unexpected FK, or a
    // present reference table without its exact FK, makes semantic writes unavailable.
    private static async Task<bool> GetMaterialReferenceStateAsync(
        BuildProDbContext db,
        Guid[] materialIds,
        CancellationToken cancellationToken)
    {
        var inbound = await db.Database.SqlQueryRaw<string>("""
            WITH expected(source_name, constraint_name) AS (
                VALUES ('supplier_materials', 'fk_supplier_materials_materials'),
                       ('material_request_items', 'fk_material_request_items_materials'),
                       ('rfq_items', 'fk_rfq_items_materials'),
                       ('task_material_requirements', 'fk_task_material_requirements_materials')
            ),
            inbound AS (
                SELECT CASE WHEN expected.source_name IS NOT NULL
                      AND source_schema.nspname = 'public'
                      AND fk.confdeltype = 'r' AND fk.confupdtype = 'a' AND fk.confmatchtype = 's'
                      AND fk.conenforced AND fk.convalidated AND NOT fk.condeferrable
                      AND fk.conkey = ARRAY(
                          SELECT attnum FROM pg_attribute
                          WHERE attrelid = source.oid AND attname = 'material_id'
                            AND attnum > 0 AND NOT attisdropped)
                      AND fk.confkey = ARRAY(
                          SELECT attnum FROM pg_attribute
                          WHERE attrelid = target.oid AND attname = 'material_id'
                            AND attnum > 0 AND NOT attisdropped)
                    THEN expected.source_name ELSE '' END AS source_name
                FROM pg_constraint fk
                JOIN pg_class target ON target.oid = fk.confrelid
                JOIN pg_namespace target_schema ON target_schema.oid = target.relnamespace
                JOIN pg_class source ON source.oid = fk.conrelid
                JOIN pg_namespace source_schema ON source_schema.oid = source.relnamespace
                LEFT JOIN expected ON expected.source_name = source.relname
                    AND expected.constraint_name = fk.conname
                WHERE fk.contype = 'f'
                  AND target_schema.nspname = 'public' AND target.relname = 'materials'
            )
            SELECT source_name AS "Value" FROM inbound
            UNION ALL
            SELECT '' FROM expected
            WHERE to_regclass('public.' || expected.source_name) IS NOT NULL
              AND NOT EXISTS (SELECT 1 FROM inbound WHERE inbound.source_name = expected.source_name)
            """).ToArrayAsync(cancellationToken);

        if (inbound.Contains("")) throw new UncoveredMaterialReferenceException();
        if (materialIds.Length == 0) return false;

        // Reference writers lock the target Material FOR KEY SHARE. The
        // Catalog holds FOR UPDATE, so committed reference state is stable here.
        if (inbound.Contains("supplier_materials") && await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM public.supplier_materials WHERE material_id = ANY({materialIds})) AS "Value"
                """).SingleAsync(cancellationToken))
            return true;

        if (inbound.Contains("rfq_items") && await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM public.rfq_items WHERE material_id = ANY({materialIds})) AS "Value"
                """).SingleAsync(cancellationToken))
            return true;

        if (inbound.Contains("task_material_requirements") && await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT 1 FROM public.task_material_requirements WHERE material_id = ANY({materialIds})) AS "Value"
                """).SingleAsync(cancellationToken))
            return true;

        return inbound.Contains("material_request_items") && await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM public.material_request_items WHERE material_id = ANY({materialIds})) AS "Value"
            """).SingleAsync(cancellationToken);
    }

    private static async Task<MaterialCatalogResult<T>> Rollback<T>(MaterialCatalogResult<T> result, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
    { await transaction.RollbackAsync(CancellationToken.None); return result; }

    private static async Task<bool> CanManageAsync(
        BuildProDbContext db,
        MaterialCatalogActor actor,
        CancellationToken cancellationToken)
    {
        if (actor.UserId == Guid.Empty)
        {
            return false;
        }

        if (actor.OrganizationId is Guid organizationId)
        {
            var organization = await db.Database.SqlQuery<Guid>($"""
                SELECT organization_id AS "Value"
                FROM organizations
                WHERE organization_id = {organizationId}
                FOR SHARE
                """).ToListAsync(cancellationToken);
            if (organization.Count != 1)
            {
                return false;
            }
        }

        var user = await db.Database.SqlQuery<Guid>($"""
            SELECT user_id AS "Value"
            FROM users
            WHERE user_id = {actor.UserId}
            FOR SHARE
            """).ToListAsync(cancellationToken);
        if (user.Count != 1)
        {
            return false;
        }

        var state = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == actor.UserId)
            .Select(candidate => new ActorState(
                candidate.OrganizationId,
                candidate.Status,
                candidate.OrganizationId == null
                    ? null
                    : db.Organizations.Where(organization => organization.Id == candidate.OrganizationId)
                        .Select(organization => (OrganizationStatus?)organization.Status)
                        .FirstOrDefault(),
                candidate.Roles.Select(assignment => assignment.Role.Code).ToArray()))
            .SingleOrDefaultAsync(cancellationToken);

        return state is not null
            && state.OrganizationId == actor.OrganizationId
            && state.Status == UserStatus.Active
            && (state.OrganizationId.HasValue
                ? state.OrganizationStatus == OrganizationStatus.Active
                : state.Roles.Contains(RoleCodes.SystemAdministrator))
            && state.Roles.Contains(RoleCodes.ProcurementOfficer);
    }

    private static IOrderedQueryable<MaterialRow> OrderMaterials(
        IQueryable<MaterialRow> materials,
        MaterialSortField sort,
        bool descending)
        => (sort, descending) switch
        {
            (MaterialSortField.CategoryName, true) => materials
                .OrderByDescending(material => material.MaterialCategoryName.ToLower())
                .ThenByDescending(material => material.Name.ToLower())
                .ThenByDescending(material => material.Id),
            (MaterialSortField.CategoryName, false) => materials
                .OrderBy(material => material.MaterialCategoryName.ToLower())
                .ThenBy(material => material.Name.ToLower())
                .ThenBy(material => material.Id),
            (_, true) => materials
                .OrderByDescending(material => material.Name.ToLower())
                .ThenByDescending(material => material.Id),
            _ => materials
                .OrderBy(material => material.Name.ToLower())
                .ThenBy(material => material.Id)
        };

    private static string SearchPattern(string search) => "%" + search
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal) + "%";

    private static int Offset(int page, int pageSize) => (page - 1) * pageSize;

    private static PageMetadata Page(int number, int size, long total)
        => new(number, size, total, total == 0 ? 0 : (total + size - 1) / size);

    private static bool IsUnique(DbUpdateException exception, string constraint)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: var name
        } && name == constraint;

    private static bool IsForeignKey(DbUpdateException exception, string constraint)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: var name
        } && name == constraint;

    private static bool IsUnavailable(Exception exception)
    {
        var candidate = exception is DbUpdateException { InnerException: not null }
            ? exception.InnerException
            : exception;
        if (candidate is UncoveredMaterialReferenceException)
        {
            return true;
        }

        if (candidate is TimeoutException or DbException and not PostgresException)
        {
            return true;
        }

        if (candidate is NpgsqlException and not PostgresException)
        {
            return true;
        }

        if (candidate is not PostgresException postgres)
        {
            return false;
        }

        return postgres.SqlState.StartsWith("08", StringComparison.Ordinal)
            || postgres.SqlState.StartsWith("53", StringComparison.Ordinal)
            || postgres.SqlState.StartsWith("54", StringComparison.Ordinal)
            || postgres.SqlState is PostgresErrorCodes.AdminShutdown
                or PostgresErrorCodes.CrashShutdown
                or PostgresErrorCodes.CannotConnectNow;
    }

    private static MaterialCatalogResult<T> Forbidden<T>()
        => Failure<T>(MaterialCatalogErrorKind.Forbidden, MaterialCatalogErrorCodes.AccessDenied);

    private static MaterialCatalogResult<T> Unavailable<T>()
        => Failure<T>(MaterialCatalogErrorKind.Unavailable, MaterialCatalogErrorCodes.Unavailable);

    private static MaterialCatalogResult<T> Failure<T>(
        MaterialCatalogErrorKind kind,
        string code,
        string? field = null,
        string? message = null)
        => MaterialCatalogResult<T>.Failure(new MaterialCatalogError(kind, code, field, message));

    private sealed class MaterialRow
    {
        public required Guid Id { get; init; }
        public required Guid MaterialCategoryId { get; init; }
        public required string MaterialCategoryName { get; init; }
        public required string Name { get; init; }
        public required string DefaultUnit { get; init; }
        public string? Specification { get; init; }
    }

    private static MaterialCatalogResult<VersionedCatalogResource<MaterialView>> Versioned(MaterialVersionRow row)
    {
        var view = new MaterialView(row.Id, row.MaterialCategoryId, row.MaterialCategoryName, row.Name, row.DefaultUnit, row.Specification);
        return MaterialCatalogResult<VersionedCatalogResource<MaterialView>>.Success(new(view,
            MaterialCatalogRevision.ForMaterial(view, row.Xmin, row.CategoryXmin)));
    }

    private sealed record CategoryLock(Guid MaterialCategoryId, string Name, long Xmin);
    private sealed record CategoryVersionRow(Guid Id, string Name, uint Xmin);
    private sealed record MaterialVersionRow(Guid Id, Guid MaterialCategoryId, string MaterialCategoryName,
        string Name, string DefaultUnit, string? Specification, uint Xmin, uint CategoryXmin);

    private sealed record ActorState(
        Guid? OrganizationId,
        UserStatus Status,
        OrganizationStatus? OrganizationStatus,
        string[] Roles);

    private sealed class UncoveredMaterialReferenceException()
        : Exception("A Material foreign key is not covered by an approved reference detector.");
}
