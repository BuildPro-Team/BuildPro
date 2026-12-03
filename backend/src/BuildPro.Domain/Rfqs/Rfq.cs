using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;

namespace BuildPro.Domain.Rfqs;

public enum RfqStatus { Draft, Issued, Cancelled }
public enum RfqInvitationStatus { Pending, Invited, Revoked }

public sealed class Rfq
{
    public const int MaxTitleLength = 160;

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string Title { get; private set; } = null!;
    public string CurrencyCode { get; private set; } = null!;
    public RfqStatus Status { get; private set; }
    public DateTime SubmissionDeadline { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Rfq() { }

    public static Rfq Create(Guid projectId, Guid creatorId, RfqDraftTerms terms, DateTime now)
    {
        if (projectId == Guid.Empty || creatorId == Guid.Empty || now.Kind != DateTimeKind.Utc)
            throw new ArgumentException("An RFQ requires a Project, creator and UTC creation time.");

        var rfq = new Rfq
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            CreatedByUserId = creatorId,
            CreatedAt = now,
            Status = RfqStatus.Draft
        };
        rfq.UpdateDraft(terms, now);
        return rfq;
    }

    public void UpdateDraft(RfqDraftTerms terms, DateTime now)
    {
        if (Status != RfqStatus.Draft)
            throw new InvalidOperationException("Only a draft RFQ can be edited.");
        if (terms.SubmissionDeadline <= CreatedAt || terms.SubmissionDeadline <= now)
            throw new ArgumentException("The submission deadline must be in the future.", nameof(terms));

        Title = terms.Title;
        CurrencyCode = terms.CurrencyCode;
        SubmissionDeadline = terms.SubmissionDeadline;
    }

    public void Issue(DateTime now, IReadOnlyCollection<RfqItem> items, IReadOnlyCollection<RfqInvitation> invitations)
    {
        if (Status != RfqStatus.Draft || SubmissionDeadline <= now || items.Count == 0 || invitations.Count == 0
            || items.Any(item => item.RfqId != Id)
            || invitations.Any(invitation => invitation.RfqId != Id || invitation.Status != RfqInvitationStatus.Pending))
            throw new InvalidOperationException("The RFQ is not ready to issue.");

        foreach (var invitation in invitations) invitation.Issue(now);
        Status = RfqStatus.Issued;
    }

    public void Cancel(IReadOnlyCollection<RfqInvitation> invitations)
    {
        if (Status is not (RfqStatus.Draft or RfqStatus.Issued)
            || invitations.Any(invitation => invitation.RfqId != Id))
            throw new InvalidOperationException("The RFQ cannot be cancelled.");

        foreach (var invitation in invitations) invitation.Revoke();
        Status = RfqStatus.Cancelled;
    }
}

public sealed class RfqDraftTerms
{
    public string Title { get; }
    public string CurrencyCode { get; }
    public DateTime SubmissionDeadline { get; }

    public RfqDraftTerms(string title, string currencyCode, DateTime submissionDeadline)
    {
        Title = MaterialCatalogText.Required(title, Rfq.MaxTitleLength, nameof(title), rejectControls: true);
        if (!RfqCurrencies.Contains(currencyCode))
            throw new ArgumentException("Select a supported ISO 4217 currency.", nameof(currencyCode));
        if (submissionDeadline.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The submission deadline must be in UTC.", nameof(submissionDeadline));

        CurrencyCode = currencyCode;
        SubmissionDeadline = submissionDeadline;
    }
}

public sealed class RfqItem
{
    public Guid Id { get; private set; }
    public Guid RfqId { get; private set; }
    public Guid MaterialId { get; private set; }
    public decimal RequestedQuantity { get; private set; }
    public string Unit { get; private set; } = null!;
    public DateOnly? RequiredDeliveryDate { get; private set; }
    public string? Specification { get; private set; }

    private RfqItem() { }

    public RfqItem(Guid rfqId, Guid materialId, decimal total, string unit, DateOnly? deliveryDate, string? specification)
    {
        Id = Guid.CreateVersion7();
        RfqId = rfqId;
        MaterialId = materialId;
        RequestedQuantity = MaterialRequests.RequestedQuantity.FromStored(total).Value;
        Unit = unit;
        RequiredDeliveryDate = deliveryDate;
        Specification = specification;
    }
}

public sealed class RfqItemSource
{
    public Guid RfqItemId { get; private set; }
    public Guid MaterialRequestItemId { get; private set; }
    public decimal AllocatedQuantity { get; private set; }

    private RfqItemSource() { }

    public RfqItemSource(Guid rfqItemId, Guid requestItemId, RequestedQuantity quantity)
    {
        RfqItemId = rfqItemId;
        MaterialRequestItemId = requestItemId;
        AllocatedQuantity = RequestedQuantity.FromStored(quantity.Value).Value;
    }
}

public sealed class RfqInvitation
{
    public Guid RfqId { get; private set; }
    public Guid SupplierId { get; private set; }
    public DateTime InvitedAt { get; private set; }
    public RfqInvitationStatus Status { get; private set; }

    private RfqInvitation() { }

    public RfqInvitation(Guid rfqId, Guid supplierId, DateTime selectedAt)
    {
        RfqId = rfqId;
        SupplierId = supplierId;
        InvitedAt = selectedAt;
        Status = RfqInvitationStatus.Pending;
    }

    internal void Issue(DateTime now)
    {
        InvitedAt = now;
        Status = RfqInvitationStatus.Invited;
    }

    internal void Revoke() => Status = RfqInvitationStatus.Revoked;
}
