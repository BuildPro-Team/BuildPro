import '../../authentication/data/authenticated_transport.dart';
import 'project_models.dart';

class ProjectApi {
  ProjectApi(this._request);
  final AuthenticatedRequest _request;
  String _id(String value) {
    if (!projectIdPattern.hasMatch(value)) {
      throw const ProjectFailure(status: 400, code: 'PROJECT_INVALID_REQUEST');
    }
    return value.toLowerCase();
  }

  Future<ResourceResponse> _call(
    String path, {
    String method = 'GET',
    Map<String, String>? body,
    String? ifMatch,
    RequestCancellation? cancellation,
  }) async {
    try {
      return await _request(
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
    } on RequestCancelled {
      rethrow;
    } on ResourceFailure catch (error) {
      throw ProjectFailure(
        status: error.status,
        code: error.code,
        fields: error.fields,
      );
    } catch (_) {
      throw const ProjectFailure();
    }
  }

  VersionedProject _version(ResourceResponse value, [String? id]) {
    final project = Project.fromJson(value.data);
    if (!strongProjectTag(value.etag) ||
        id != null && project.id != id.toLowerCase()) {
      invalidProjectResponse();
    }
    return VersionedProject(project, value.etag!);
  }

  void _tag(String etag) {
    if (!strongProjectTag(etag)) {
      throw const ProjectFailure(
        status: 428,
        code: 'PROJECT_PRECONDITION_REQUIRED',
      );
    }
  }

  Future<ProjectPage<Project>> list(
    ProjectQuery query,
    RequestCancellation cancellation,
  ) async => ProjectPage.fromJson(
    (await _call(
      '/projects?${query.encode()}',
      cancellation: cancellation,
    )).data,
    Project.fromJson,
  );
  Future<VersionedProject> detail(
    String id,
    RequestCancellation cancellation,
  ) async => _version(
    await _call('/projects/${_id(id)}', cancellation: cancellation),
    id,
  );
  Future<VersionedProject> create(
    String name,
    RequestCancellation cancellation,
  ) async => _version(
    await _call(
      '/projects',
      method: 'POST',
      body: {'name': name},
      cancellation: cancellation,
    ),
  );
  Future<VersionedProject> rename(
    String id,
    String name,
    String etag,
    RequestCancellation cancellation,
  ) async {
    _tag(etag);
    return _version(
      await _call(
        '/projects/${_id(id)}',
        method: 'PATCH',
        body: {'name': name},
        ifMatch: etag,
        cancellation: cancellation,
      ),
      id,
    );
  }

  Future<VersionedProject> complete(
    String id,
    String etag,
    RequestCancellation cancellation,
  ) async {
    _tag(etag);
    return _version(
      await _call(
        '/projects/${_id(id)}/complete',
        method: 'POST',
        body: {'expectedProjectRevision': etag.substring(1, etag.length - 1)},
        cancellation: cancellation,
      ),
      id,
    );
  }

  Future<ProjectPage<ProjectMember>> members(
    String id,
    ProjectQuery query,
    RequestCancellation cancellation,
  ) async => ProjectPage.fromJson(
    (await _call(
      '/projects/${_id(id)}/members?${query.encode(members: true)}',
      cancellation: cancellation,
    )).data,
    (value) => ProjectMember.fromJson(value, id),
  );
  Future<ProjectPage<EligibleProjectUser>> eligible(
    String id,
    ProjectQuery query,
    RequestCancellation cancellation,
  ) async => ProjectPage.fromJson(
    (await _call(
      '/projects/${_id(id)}/eligible-members?${query.encode(members: true)}',
      cancellation: cancellation,
    )).data,
    EligibleProjectUser.fromJson,
  );
  Future<ProjectMember> add(
    String id,
    String userId,
    RequestCancellation cancellation,
  ) async {
    final response = await _call(
      '/projects/${_id(id)}/members',
      method: 'POST',
      body: {'userId': _id(userId)},
      cancellation: cancellation,
    );
    final member = ProjectMember.fromJson(response.data, id);
    if (member.userId != userId.toLowerCase() || response.etag != member.etag) {
      invalidProjectResponse();
    }
    return member;
  }

  Future<void> remove(
    String id,
    ProjectMember member,
    RequestCancellation cancellation,
  ) async {
    if (member.projectId != id.toLowerCase() ||
        !strongProjectTag(member.etag, 'pm-v1')) {
      throw const ProjectFailure(
        status: 428,
        code: 'PROJECT_PRECONDITION_REQUIRED',
      );
    }
    final response = await _call(
      '/projects/${_id(id)}/members/${_id(member.userId)}',
      method: 'DELETE',
      ifMatch: member.etag,
      cancellation: cancellation,
    );
    if (response.data != null) invalidProjectResponse();
  }
}
