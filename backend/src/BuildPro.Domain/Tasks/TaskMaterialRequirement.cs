using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;

namespace BuildPro.Domain.Tasks;

public sealed class TaskMaterialRequirement
{
    public Guid Id { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid MaterialId { get; private set; }
    public decimal RequiredQuantity { get; private set; }
    public string Unit { get; private set; } = null!;

    private TaskMaterialRequirement() { }

    public static TaskMaterialRequirement Create(ProjectTask task, Material material, RequestedQuantity quantity)
    {
        task.RequireMutable();
        return new TaskMaterialRequirement
        {
            Id = Guid.CreateVersion7(), TaskId = task.Id, MaterialId = material.Id, Unit = material.DefaultUnit,
            RequiredQuantity = RequestedQuantity.FromStored(quantity.Value).Value
        };
    }

    public void ChangeQuantity(ProjectTask task, RequestedQuantity quantity)
    {
        if (task.Id != TaskId) throw new ArgumentException("Requirement belongs to another Task.");
        task.RequireMutable();
        if (RequiredQuantity != quantity.Value)
            RequiredQuantity = RequestedQuantity.FromStored(quantity.Value).Value;
    }
}
