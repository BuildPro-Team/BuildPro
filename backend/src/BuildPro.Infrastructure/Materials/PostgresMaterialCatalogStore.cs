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

    public async Task<MaterialCatalogResult<MaterialView>> GetMaterialAsync(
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
                select new MaterialView(row.Id, row.MaterialCategoryId, category.Name,
                    row.Name, row.DefaultUnit, row.Specification))
                .SingleOrDefaultAsync(cancellationToken);

            return material is null
                ? Failure<MaterialView>(MaterialCatalogErrorKind.NotFound,
                    MaterialCatalogErrorCodes.ResourceNotFound)
                : MaterialCatalogResult<MaterialView>.Success(material);
        }
        catch (Exception exception) when (IsUnavailable(exception))
        {
            return Unavailable<MaterialView>();
        }
    }

    public async Task<MaterialCatalogResult<MaterialCategoryView>> CreateCategoryAsync(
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
                    return Forbidden<MaterialCategoryView>();
                }

                db.MaterialCategories.Add(category);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return MaterialCatalogResult<MaterialCategoryView>.Success(
                    new MaterialCategoryView(category.Id, category.Name));
            }
            catch (DbUpdateException exception) when (IsUnique(exception, "ux_material_categories_name_normalized"))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failure<MaterialCategoryView>(MaterialCatalogErrorKind.Conflict,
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
            return Unavailable<MaterialCategoryView>();
        }
    }

    public async Task<MaterialCatalogResult<MaterialView>> CreateMaterialAsync(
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
                    return Forbidden<MaterialView>();
                }

                var category = await db.Database.SqlQuery<CategoryLock>($"""
                    SELECT material_category_id AS "MaterialCategoryId", name AS "Name"
                    FROM material_categories
                    WHERE material_category_id = {material.MaterialCategoryId}
                    FOR KEY SHARE
                    """).SingleOrDefaultAsync(cancellationToken);
                if (category is null)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    return Failure<MaterialView>(MaterialCatalogErrorKind.Validation,
                        MaterialCatalogErrorCodes.CategoryInvalid,
                        "materialCategoryId",
                        "The selected material category does not exist.");
                }

                db.Materials.Add(material);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return MaterialCatalogResult<MaterialView>.Success(new MaterialView(
                    material.Id,
                    material.MaterialCategoryId,
                    category.Name,
                    material.Name,
                    material.DefaultUnit,
                    material.Specification));
            }
            catch (DbUpdateException exception) when (IsUnique(exception, "ux_materials_category_name_normalized"))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failure<MaterialView>(MaterialCatalogErrorKind.Conflict,
                    MaterialCatalogErrorCodes.MaterialNameConflict,
                    "name",
                    "A material with this name already exists in the selected category.");
            }
            catch (DbUpdateException exception) when (IsForeignKey(exception, "fk_materials_material_categories"))
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return Failure<MaterialView>(MaterialCatalogErrorKind.Validation,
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
            return Unavailable<MaterialView>();
        }
    }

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

    private sealed record CategoryLock(Guid MaterialCategoryId, string Name);

    private sealed record ActorState(
        Guid? OrganizationId,
        UserStatus Status,
        OrganizationStatus? OrganizationStatus,
        string[] Roles);
}
