using BuildPro.Domain.Rfqs;

namespace BuildPro.Application.Rfqs;

public sealed class ApprovedRfqSource
{
    public required Guid MaterialRequestItemId { get; init; }
    public required Guid MaterialRequestId { get; init; }
    public required Guid MaterialId { get; init; }
    public required decimal Quantity { get; init; }
    public required string Unit { get; init; }
    public DateOnly? DeliveryDate { get; init; }
    public string? Specification { get; init; }
}

public sealed record RfqDraftLines(IReadOnlyList<RfqItem> Items, IReadOnlyList<RfqItemSource> Sources);

public static class RfqSourcing
{
    public static RfqDraftLines Consolidate(Guid rfqId, IReadOnlyList<RfqSourceSelection> selections,
        IReadOnlyDictionary<Guid, ApprovedRfqSource> approved)
    {
        if (selections.Any(s => !approved.TryGetValue(s.MaterialRequestItemId, out var source) || s.Quantity.Value > source.Quantity))
            throw RfqError.Invalid("sources");

        var items = new List<RfqItem>();
        var sources = new List<RfqItemSource>();
        foreach (var group in selections.GroupBy(s =>
        {
            var source = approved[s.MaterialRequestItemId];
            return (source.MaterialId, source.Unit, source.DeliveryDate, source.Specification);
        }))
        {
            var key = group.Key;
            var total = group.Sum(s => s.Quantity.Value);
            if (total >= 1_000_000_000_000_000m) throw RfqError.Invalid("sources");
            var item = new RfqItem(rfqId, key.MaterialId, total, key.Unit, key.DeliveryDate, key.Specification);
            items.Add(item);
            sources.AddRange(group.Select(s => new RfqItemSource(item.Id, s.MaterialRequestItemId, s.Quantity)));
        }
        return new(items, sources);
    }

    // The caller must read approved and effective quantities after taking the common demand locks.
    public static void ValidateIssue(IReadOnlyCollection<RfqItem> items, IReadOnlyCollection<RfqItemSource> sources,
        IReadOnlyDictionary<Guid, ApprovedRfqSource> approved, IReadOnlyDictionary<Guid, decimal> effective)
    {
        if (sources.Any(s => !approved.ContainsKey(s.MaterialRequestItemId)))
            throw RfqError.Conflict("RFQ_SOURCE_CONFLICT");

        foreach (var group in sources.GroupBy(s => s.MaterialRequestItemId))
            if (group.Sum(s => s.AllocatedQuantity) + effective.GetValueOrDefault(group.Key) > approved[group.Key].Quantity)
                throw RfqError.Conflict("RFQ_ALLOCATION_CONFLICT");

        var perItem = sources.ToLookup(s => s.RfqItemId);
        foreach (var item in items)
        {
            var links = perItem[item.Id];
            if (links.Sum(s => s.AllocatedQuantity) != item.RequestedQuantity ||
                links.Any(s => !Matches(approved[s.MaterialRequestItemId], item)))
                throw RfqError.Conflict("RFQ_SOURCE_CONFLICT");
        }
    }

    private static bool Matches(ApprovedRfqSource source, RfqItem item) =>
        source.MaterialId == item.MaterialId && source.Unit == item.Unit
        && source.DeliveryDate == item.RequiredDeliveryDate && source.Specification == item.Specification;
}
