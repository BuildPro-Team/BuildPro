using BuildPro.Application.MaterialRequests;
using BuildPro.Domain.MaterialRequests;

namespace BuildPro.Infrastructure.MaterialRequests;

// Commands and queries build views and revisions through the same code, so a tag returned by a
// write is byte-identical to the tag a subsequent read of the same committed state returns.
internal static class MaterialRequestSnapshot
{
    internal sealed record HeaderRow(Guid Id, Guid ProjectId, Guid RequestedByUserId, string RequestedByName,
        MaterialRequestStatus Status, DateOnly? RequiredDate, DateTime CreatedAt, uint Xmin, Guid? TaskId);

    internal sealed record ItemRow(Guid Id, Guid MaterialId, string MaterialName, decimal Quantity, string Unit, string? Specification, uint Xmin);

    public static VersionedMaterialRequest Build(HeaderRow header, IEnumerable<ItemRow> rows)
    {
        var items = rows.OrderBy(x => x.Id).Select(x => new MaterialRequestRevision.ItemVersion(
            new MaterialRequestItemView(x.Id, x.MaterialId, x.MaterialName, RequestedQuantity.FromStored(x.Quantity).ToString(),
                x.Unit, x.Specification), x.Xmin)).ToArray();
        var view = new MaterialRequestView(header.Id, header.ProjectId, header.RequestedByUserId, header.RequestedByName,
            MaterialRequestStatusCodes.ToCode(header.Status), header.RequiredDate, header.CreatedAt, items.Select(x => x.Item).ToArray(), header.TaskId);
        return new(view, MaterialRequestRevision.For(view, header.Xmin, items));
    }
}
