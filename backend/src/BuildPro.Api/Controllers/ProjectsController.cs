using BuildPro.Api.Authentication;
using BuildPro.Api.Projects;
using BuildPro.Application.Projects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildPro.Api.Controllers;

[ApiController, ProjectApi]
[Authorize(Policy = ProjectAuthorization.Read)]
[Route("api/v1/projects")]
[ProducesResponseType<ProblemDetails>(400)]
[ProducesResponseType<ProblemDetails>(401)]
[ProducesResponseType<ProblemDetails>(403)]
[ProducesResponseType<ProblemDetails>(503)]
public sealed class ProjectsController(ProjectService projects) : ControllerBase
{
    [HttpGet, SessionActivity]
    [ProducesResponseType<ProjectPageResponse<ProjectResponse>>(200)]
    public async Task<ActionResult<ProjectPageResponse<ProjectResponse>>> List(
        [FromQuery] string? search = null, [FromQuery] string? status = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ProjectService.DefaultPageSize,
        [FromQuery] string? sort = "name", [FromQuery] string? direction = "asc", CancellationToken ct = default)
    {
        var error = ProjectHttp.SortError(sort, direction, false, Request);
        if (error is not null) return ProjectHttp.Error<ProjectPageResponse<ProjectResponse>>(this, error);
        var result = await projects.ListAsync(ProjectHttp.Actor(User), new(search, page, pageSize, direction == "desc", status), ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectPageResponse<ProjectResponse>>(this, result.Error!);
        return new ProjectPageResponse<ProjectResponse>(result.Value!.Data.Select(ProjectResponse.From).ToArray(), result.Value.Page);
    }

    [HttpGet("{projectId}"), SessionActivity]
    [ProducesResponseType<ProjectResponse>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<ProjectResponse>> Detail(Guid projectId, CancellationToken ct)
    {
        var result = await projects.DetailAsync(ProjectHttp.Actor(User), projectId, ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectResponse>(this, result.Error!);
        ProjectHttp.ETag(Response, result.Value!.Revision);
        return ProjectResponse.From(result.Value.Value);
    }

    [HttpPost, SessionActivity, ProjectBody("name")]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType<ProjectResponse>(201)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public async Task<ActionResult<ProjectResponse>> Create([FromBody] ProjectNameRequest? request, CancellationToken ct)
    {
        var result = await projects.CreateAsync(ProjectHttp.Actor(User), request?.Name, ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectResponse>(this, result.Error!);
        var project = result.Value!.Project;
        ProjectHttp.ETag(Response, project.Revision);
        return Created($"/api/v1/projects/{project.Value.ProjectId}", ProjectResponse.From(project.Value));
    }

    [HttpPatch("{projectId}"), SessionActivity, ProjectBody("name")]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType<ProjectResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415)]
    [ProducesResponseType<ProblemDetails>(422), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult<ProjectResponse>> Rename(Guid projectId, [FromBody] ProjectNameRequest? request, CancellationToken ct)
    {
        var condition = ProjectHttp.IfMatch(Request, "p-v1");
        if (condition.Error is not null) return condition.Error;
        var result = await projects.RenameAsync(ProjectHttp.Actor(User), projectId, condition.Revision!, request?.Name, ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectResponse>(this, result.Error!);
        ProjectHttp.ETag(Response, result.Value!.Project.Revision);
        return ProjectResponse.From(result.Value.Project.Value);
    }

    [HttpPost("{projectId}/complete"), SessionActivity, ProjectBody("expectedProjectRevision")]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType<ProjectResponse>(200), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public async Task<ActionResult<ProjectResponse>> Complete(Guid projectId, [FromBody] CompleteProjectRequest? request, CancellationToken ct)
    {
        var result = await projects.CompleteAsync(ProjectHttp.Actor(User), projectId, request?.ExpectedProjectRevision, ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectResponse>(this, result.Error!, completion: true);
        ProjectHttp.ETag(Response, result.Value!.Project.Revision);
        return ProjectResponse.From(result.Value.Project.Value);
    }

    [HttpGet("{projectId}/members"), SessionActivity]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType<ProjectPageResponse<ProjectMemberResponse>>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<ProjectPageResponse<ProjectMemberResponse>>> Members(Guid projectId,
        [FromQuery] string? search = null, [FromQuery] int page = 1, [FromQuery] int pageSize = ProjectService.DefaultPageSize,
        [FromQuery] string? sort = "fullName", [FromQuery] string? direction = "asc", CancellationToken ct = default)
    {
        var error = ProjectHttp.SortError(sort, direction, true, Request);
        if (error is not null) return ProjectHttp.Error<ProjectPageResponse<ProjectMemberResponse>>(this, error);
        var result = await projects.MembersAsync(ProjectHttp.Actor(User), projectId, new(search, page, pageSize, direction == "desc"), ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectPageResponse<ProjectMemberResponse>>(this, result.Error!);
        return new ProjectPageResponse<ProjectMemberResponse>(result.Value!.Data.Select(ProjectMemberResponse.From).ToArray(), result.Value.Page);
    }

    [HttpGet("{projectId}/eligible-members"), SessionActivity]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType<ProjectPageResponse<EligibleProjectUserResponse>>(200), ProducesResponseType<ProblemDetails>(404)]
    public async Task<ActionResult<ProjectPageResponse<EligibleProjectUserResponse>>> Eligible(Guid projectId,
        [FromQuery] string? search = null, [FromQuery] int page = 1, [FromQuery] int pageSize = ProjectService.DefaultPageSize,
        [FromQuery] string? sort = "fullName", [FromQuery] string? direction = "asc", CancellationToken ct = default)
    {
        var error = ProjectHttp.SortError(sort, direction, true, Request);
        if (error is not null) return ProjectHttp.Error<ProjectPageResponse<EligibleProjectUserResponse>>(this, error);
        var result = await projects.EligibleAsync(ProjectHttp.Actor(User), projectId, new(search, page, pageSize, direction == "desc"), ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectPageResponse<EligibleProjectUserResponse>>(this, result.Error!);
        return new ProjectPageResponse<EligibleProjectUserResponse>(result.Value!.Data.Select(EligibleProjectUserResponse.From).ToArray(), result.Value.Page);
    }

    [HttpPost("{projectId}/members"), SessionActivity, ProjectBody("userId")]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType<ProjectMemberResponse>(201), ProducesResponseType<ProblemDetails>(404), ProducesResponseType<ProblemDetails>(409)]
    [ProducesResponseType<ProblemDetails>(413), ProducesResponseType<ProblemDetails>(415), ProducesResponseType<ProblemDetails>(422)]
    public async Task<ActionResult<ProjectMemberResponse>> AddMember(Guid projectId, [FromBody] AddProjectMemberRequest? request, CancellationToken ct)
    {
        var result = await projects.AddMemberAsync(ProjectHttp.Actor(User), projectId, request?.UserId, ct);
        if (!result.IsSuccess) return ProjectHttp.Error<ProjectMemberResponse>(this, result.Error!);
        var member = result.Value!.Member!;
        ProjectHttp.ETag(Response, member.Revision);
        return Created($"/api/v1/projects/{projectId}/members/{member.Value.UserId}", ProjectMemberResponse.From(member));
    }

    [HttpDelete("{projectId}/members/{userId}"), SessionActivity]
    [Authorize(Policy = ProjectAuthorization.Manage)]
    [ProducesResponseType(204), ProducesResponseType<ProblemDetails>(404)]
    [ProducesResponseType<ProblemDetails>(409), ProducesResponseType<ProblemDetails>(412), ProducesResponseType<ProblemDetails>(428)]
    public async Task<ActionResult> RemoveMember(Guid projectId, Guid userId, CancellationToken ct)
    {
        if (await Request.Body.ReadAsync(new byte[1], ct) != 0)
            return ProjectHttp.Problem(HttpContext, 400, "PROJECT_INVALID_REQUEST");
        var condition = ProjectHttp.IfMatch(Request, "pm-v1");
        if (condition.Error is not null) return condition.Error;
        var result = await projects.RemoveMemberAsync(ProjectHttp.Actor(User), projectId, userId, condition.Revision!, ct);
        if (!result.IsSuccess) return ProjectHttp.Error<object>(this, result.Error!).Result!;
        return NoContent();
    }
}
