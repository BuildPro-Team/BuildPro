using BuildPro.Domain.Materials;

namespace BuildPro.Domain.MaterialRequests;

// MR-D01 vocabulary.
public enum MaterialRequestStatus { Draft, PendingApproval, ModificationRequested, Approved, Rejected }

public static class MaterialRequestStatusCodes
{
    public const string Draft = "DRAFT";
    public const string PendingApproval = "PENDING_APPROVAL";
    public const string ModificationRequested = "MODIFICATION_REQUESTED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public static readonly string[] All = [Draft, PendingApproval, ModificationRequested, Approved, Rejected];

    public static string ToCode(MaterialRequestStatus status) => status switch
    {
        MaterialRequestStatus.Draft => Draft,
        MaterialRequestStatus.PendingApproval => PendingApproval,
        MaterialRequestStatus.ModificationRequested => ModificationRequested,
        MaterialRequestStatus.Approved => Approved,
        MaterialRequestStatus.Rejected => Rejected,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    public static MaterialRequestStatus FromCode(string code) => code switch
    {
        Draft => MaterialRequestStatus.Draft,
        PendingApproval => MaterialRequestStatus.PendingApproval,
        ModificationRequested => MaterialRequestStatus.ModificationRequested,
        Approved => MaterialRequestStatus.Approved,
        Rejected => MaterialRequestStatus.Rejected,
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}

/// <summary>A command is not allowed in the request's current state (409).</summary>
public sealed class MaterialRequestStateException(string message) : InvalidOperationException(message);

/// <summary>The Material already has a line in this request (409).</summary>
public sealed class DuplicateMaterialRequestItemException() : InvalidOperationException("The Material is already requested.");

/// <summary>Submission requires at least one line (422).</summary>
public sealed class EmptyMaterialRequestException() : InvalidOperationException("At least one item is required.");

public sealed class MaterialRequest
{
    private readonly List<MaterialRequestItem> _items = [];

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? TaskId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public MaterialRequestStatus Status { get; private set; }
    public DateOnly? RequiredDate { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public IReadOnlyCollection<MaterialRequestItem> Items => _items.AsReadOnly();

    private MaterialRequest() { }

    public static MaterialRequest Create(Guid projectId, Guid requestedByUserId, DateOnly? requiredDate, TimeProvider clock)
    {
        if (projectId == Guid.Empty || requestedByUserId == Guid.Empty)
            throw new ArgumentException("Non-empty Project and requester identifiers are required.");
        ArgumentNullException.ThrowIfNull(clock);
        var now = clock.GetUtcNow().UtcDateTime;
        return new MaterialRequest
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            RequestedByUserId = requestedByUserId,
            Status = MaterialRequestStatus.Draft,
            RequiredDate = requiredDate,
            // PostgreSQL timestamps have microsecond precision; stable after round-trip.
            CreatedAt = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc)
        };
    }

    /// <summary>Only the owner may write; only DRAFT and MODIFICATION_REQUESTED are editable (MR-D04).</summary>
    public bool IsEditable => Status is MaterialRequestStatus.Draft or MaterialRequestStatus.ModificationRequested;

    public bool ChangeRequiredDate(DateOnly? requiredDate)
    {
        RequireEditable();
        if (RequiredDate == requiredDate) return false;
        RequiredDate = requiredDate;
        return true;
    }

    public void ChangeTask(Guid? taskId)
    {
        if (Status != MaterialRequestStatus.Draft)
            throw new MaterialRequestStateException("Task linkage is fixed after the first submission.");
        if (taskId == Guid.Empty) throw new ArgumentException("Invalid Task identity.");
        TaskId = taskId;
    }

    public MaterialRequestItem AddItem(Material material, RequestedQuantity quantity, string? specification)
    {
        ArgumentNullException.ThrowIfNull(material);
        RequireEditable();
        if (_items.Any(x => x.MaterialId == material.Id)) throw new DuplicateMaterialRequestItemException();
        var item = MaterialRequestItem.Create(Id, material, quantity, specification);
        _items.Add(item);
        return item;
    }

    public bool ChangeItem(Guid itemId, RequestedQuantity? quantity, bool changeSpecification, string? specification)
    {
        RequireEditable();
        return Item(itemId).Change(quantity, changeSpecification, specification);
    }

    public MaterialRequestItem RemoveItem(Guid itemId)
    {
        RequireEditable();
        var item = Item(itemId);
        _items.Remove(item);
        return item;
    }

    public void Submit()
    {
        RequireEditable();
        if (_items.Count == 0) throw new EmptyMaterialRequestException();
        Status = MaterialRequestStatus.PendingApproval;
    }

    /// <summary>Applies a Manager decision. The caller must authorize it and persist both changes atomically.</summary>
    public MaterialRequestDecision RecordDecision(MaterialRequestDecisionKind kind, Guid managerId, string? comments, TimeProvider clock)
    {
        if (Status != MaterialRequestStatus.PendingApproval)
            throw new MaterialRequestStateException("Only a request pending approval can receive a decision.");
        var nextStatus = kind switch
        {
            MaterialRequestDecisionKind.Approved => MaterialRequestStatus.Approved,
            MaterialRequestDecisionKind.Rejected => MaterialRequestStatus.Rejected,
            MaterialRequestDecisionKind.ModificationRequested => MaterialRequestStatus.ModificationRequested,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        var decision = new MaterialRequestDecision(Id, managerId, kind, comments, clock);
        Status = nextStatus;
        return decision;
    }

    private MaterialRequestItem Item(Guid itemId) =>
        _items.SingleOrDefault(x => x.Id == itemId) ?? throw new ArgumentException("The item does not belong to this request.", nameof(itemId));

    private void RequireEditable()
    {
        if (!IsEditable) throw new MaterialRequestStateException("The Material Request is not editable in its current state.");
    }
}
