using BuildPro.Api.Authentication;
using BuildPro.Api.MaterialRequests;
using BuildPro.Api.Projects;
using BuildPro.Api.Tasks;
using BuildPro.Application.Projects;
using BuildPro.Application.Tasks;
using BuildPro.Domain.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, TaskApi]
[Authorize(Roles = RoleCodes.Manager + "," + RoleCodes.SiteEngineer + "," + RoleCodes.ProcurementOfficer)]
[ProducesResponseType<ProblemDetails>(400), ProducesResponseType<ProblemDetails>(401), ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(503)]
public sealed class TasksController(ITaskStore store) : ControllerBase
{
    private const string Writers = RoleCodes.Manager + "," + RoleCodes.SiteEngineer;

    [HttpGet("api/v1/projects/{projectId:guid}/tasks"), SessionActivity]
    [ProducesResponseType<TaskPage>(200)]
    public Task<IActionResult> List(Guid projectId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        [FromQuery] string? status = null, CancellationToken ct = default) =>
        Handle(async () => Ok(await store.ListAsync(Actor, projectId, page, pageSize, status, ct)));

    [HttpGet("api/v1/tasks/{taskId:guid}"), SessionActivity]
    [ProducesResponseType<TaskView>(200)]
    public Task<IActionResult> Detail(Guid taskId, CancellationToken ct) =>
        Handle(async () => TaskResponse(await store.DetailAsync(Actor, taskId, ct)));

    [HttpPost("api/v1/projects/{projectId:guid}/tasks"), SessionActivity, Authorize(Roles = RoleCodes.Manager)]
    [TaskBody("title", "assignedToUserId", "dueDate", Required = ["title"])]
    [ProducesResponseType<TaskView>(201), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> Create(Guid projectId, [FromBody] TaskBodyDto input, CancellationToken ct) =>
        Handle(async () => TaskResponse(await store.SaveAsync(Actor, projectId, true, ReadInput(input, create: true), null, ct), create: true));

    [HttpPatch("api/v1/tasks/{taskId:guid}"), SessionActivity, Authorize(Roles = RoleCodes.Manager)]
    [TaskBody("title", "assignedToUserId", "dueDate", RequireAny = true)]
    [ProducesResponseType<TaskView>(200), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    [ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Update(Guid taskId, [FromBody] TaskBodyDto input, CancellationToken ct) =>
        Handle(async () => TaskResponse(await store.SaveAsync(Actor, taskId, false, ReadInput(input, create: false), IfMatch(), ct)));

    [HttpPost("api/v1/tasks/{taskId:guid}/start"), SessionActivity, Authorize(Roles = Writers)]
    [ProducesResponseType<TaskView>(200), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412)]
    [ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Start(Guid taskId, CancellationToken ct) => Advance(taskId, false, ct);

    [HttpPost("api/v1/tasks/{taskId:guid}/complete"), SessionActivity, Authorize(Roles = Writers)]
    [ProducesResponseType<TaskView>(200), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412)]
    [ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> Complete(Guid taskId, CancellationToken ct) => Advance(taskId, true, ct);

    [HttpGet("api/v1/tasks/{taskId:guid}/material-requirements"), SessionActivity]
    [ProducesResponseType<ProjectPage<TaskRequirementView>>(200)]
    public Task<IActionResult> Requirements(Guid taskId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25,
        CancellationToken ct = default) => Handle(async () => Ok(await store.RequirementsAsync(Actor, taskId, page, pageSize, ct)));

    [HttpPost("api/v1/tasks/{taskId:guid}/material-requirements"), SessionActivity, Authorize(Roles = Writers)]
    [TaskBody("materialId", "requiredQuantity", Required = ["materialId", "requiredQuantity"])]
    [ProducesResponseType<TaskRequirementView>(201), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public Task<IActionResult> AddRequirement(Guid taskId, [FromBody] NewTaskRequirementBody input, CancellationToken ct) =>
        Handle(async () =>
        {
            var value = await store.AddRequirementAsync(Actor, taskId, TaskInputRules.Id(input.MaterialId, "materialId"),
                TaskInputRules.Quantity(input.RequiredQuantity), ct);
            Response.Headers.ETag = value.Etag;
            return Created($"/api/v1/tasks/{taskId:D}/material-requirements", value);
        });

    [HttpPatch("api/v1/task-material-requirements/{requirementId:guid}"), SessionActivity, Authorize(Roles = Writers)]
    [TaskBody("requiredQuantity", Required = ["requiredQuantity"])]
    [ProducesResponseType<TaskRequirementView>(200), ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    [ProducesResponseType<ProblemDetails>(428)]
    public Task<IActionResult> ChangeRequirement(Guid requirementId, [FromBody] ChangeTaskRequirementBody input, CancellationToken ct) =>
        Handle(async () =>
        {
            var value = await store.ChangeRequirementAsync(Actor, requirementId, TaskInputRules.Quantity(input.RequiredQuantity),
                IfMatch(), ct);
            Response.Headers.ETag = value.Etag;
            return Ok(value);
        });

    private ProjectActor Actor => ProjectHttp.Actor(User);

    private TaskInput ReadInput(TaskBodyDto input, bool create)
    {
        var fields = MaterialRequestBodyAttribute.Present(HttpContext);
        return new(create || fields.Contains("title") ? TaskInputRules.Title(input.Title) : null,
            TaskInputRules.Assignee(input.AssignedToUserId), create || fields.Contains("assignedToUserId"),
            TaskInputRules.DueDate(input.DueDate), create || fields.Contains("dueDate"));
    }

    private string? IfMatch() => Request.Headers.TryGetValue("If-Match", out var values)
        ? values.Count == 1 ? values[0] ?? "" : "" : null;

    private Task<IActionResult> Advance(Guid id, bool complete, CancellationToken ct) => Handle(async () =>
    {
        if (await Request.Body.ReadAsync(new byte[1], ct) != 0) throw new TaskError(400, "TASK_INVALID_REQUEST");
        return TaskResponse(await store.AdvanceAsync(Actor, id, complete, IfMatch(), ct));
    });

    private IActionResult TaskResponse(TaskVersion value, bool create = false)
    {
        Response.Headers.ETag = value.Etag;
        return create ? Created($"/api/v1/tasks/{value.Value.TaskId:D}", value.Value) : Ok(value.Value);
    }

    private async Task<IActionResult> Handle(Func<Task<IActionResult>> operation)
    {
        try { return await operation(); }
        catch (TaskError error) { return TaskHttp.Problem(HttpContext, error.Status, error.Code, error.Field); }
    }
}
