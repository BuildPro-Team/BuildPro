using BuildPro.Application.Tasks;
using BuildPro.Domain.MaterialRequests;
using BuildPro.Domain.Materials;
using BuildPro.Domain.Tasks;
using Lifecycle = BuildPro.Domain.Tasks.TaskStatus;

namespace BuildPro.UnitTests.Tasks;

public sealed class TaskTests
{
    [Fact]
    public void Lifecycle_requires_current_assignee_and_freezes_metadata_and_requirements()
    {
        var person = Guid.NewGuid();
        var task = ProjectTask.Create(Guid.NewGuid(), "\u3000 Layout \u00a0", person, new(2022, 1, 2));
        Assert.Equal("Layout", task.Title);
        Assert.Equal("TASK_INVALID_TRANSITION", Assert.Throws<TaskStateException>(() => task.Advance(true, true)).Code);
        Assert.Equal("TASK_ASSIGNEE_REQUIRED", Assert.Throws<TaskStateException>(() => task.Advance(false, false)).Code);
        task.Advance(false, true);
        Assert.Equal("TASK_ASSIGNEE_REQUIRED", Assert.Throws<TaskStateException>(() => task.Change("Layout", null, null)).Code);
        Assert.Equal("TASK_ASSIGNEE_REQUIRED", Assert.Throws<TaskStateException>(() => task.Advance(true, false)).Code);
        var material = Material.Create(Guid.NewGuid(), "Sand", "kg", null);
        var line = TaskMaterialRequirement.Create(task, material, RequestedQuantity.FromStored(2.500m));
        Assert.Equal("kg", line.Unit);
        line.ChangeQuantity(task, RequestedQuantity.FromStored(2.5m));
        Assert.Equal("2.500", RequestedQuantity.FromStored(line.RequiredQuantity).ToString());
        task.Advance(true, true);
        Assert.Equal(Lifecycle.Completed, task.Status);
        Assert.Equal(person, task.AssignedToUserId);
        Assert.Equal("TASK_IMMUTABLE", Assert.Throws<TaskStateException>(() => line.ChangeQuantity(task, RequestedQuantity.FromStored(1m))).Code);
        Assert.Throws<TaskStateException>(() => task.Change("new title", person, null));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1.0000")]
    [InlineData("1000000000000000")]
    [InlineData("NaN")]
    [InlineData("1e1")]
    public void Quantities_have_one_exact_transport_grammar(string value) =>
        Assert.Equal(422, Assert.Throws<TaskError>(() => TaskInputRules.Quantity(value)).Status);

    [Fact]
    public void Tags_are_resource_bound_and_weak_tags_are_invalid()
    {
        var first = TaskTags.Create(TaskTags.Task, 12, new { Id = Guid.NewGuid() });
        var second = TaskTags.Create(TaskTags.Task, 12, new { Id = Guid.NewGuid() });
        TaskTags.Require(first, first, TaskTags.Task);
        Assert.Equal(412, Assert.Throws<TaskError>(() => TaskTags.Require(first, second, TaskTags.Task)).Status);
        Assert.Equal(400, Assert.Throws<TaskError>(() => TaskTags.Require("W/" + first, first, TaskTags.Task)).Status);
        Assert.Equal(428, Assert.Throws<TaskError>(() => TaskTags.Require(null, first, TaskTags.Task)).Status);
    }
}
