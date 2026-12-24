import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/auth_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../application/material_catalog_controller.dart';
import '../data/material_catalog_api.dart';
import 'material_catalog_workspace.dart';

CatalogSessionSnapshot catalogSession(CurrentSession session, int generation) =>
    CatalogSessionSnapshot(
      phase: CatalogSessionPhase.authenticated,
      generation: generation,
      identityId: session.id,
      roles: session.roles.toSet(),
    );

bool canBrowseMaterialCatalog(CurrentSession session) =>
    catalogSession(session, 0).canBrowse;

final class AuthenticatedMaterialCatalog extends StatefulWidget {
  const AuthenticatedMaterialCatalog({
    super.key,
    required this.auth,
    required this.api,
  });

  final AuthController auth;
  final MaterialCatalogApi api;

  @override
  State<AuthenticatedMaterialCatalog> createState() =>
      _AuthenticatedMaterialCatalogState();
}

final class _AuthenticatedMaterialCatalogState
    extends State<AuthenticatedMaterialCatalog> {
  late final MaterialCatalogController _controller;

  @override
  void initState() {
    super.initState();
    final session = widget.auth.current;
    _controller = MaterialCatalogController(
      api: widget.api,
      session: session == null
          ? CatalogSessionSnapshot(
              phase: CatalogSessionPhase.anonymous,
              generation: widget.auth.generation,
            )
          : catalogSession(session, widget.auth.generation),
    );
    widget.auth.addListener(_sessionChanged);
  }

  void _sessionChanged() {
    final session = widget.auth.current;
    _controller.updateSession(
      session == null
          ? CatalogSessionSnapshot(
              phase: widget.auth.status == AuthStatus.checking
                  ? CatalogSessionPhase.resumeVerification
                  : CatalogSessionPhase.anonymous,
              generation: widget.auth.generation,
            )
          : catalogSession(session, widget.auth.generation),
    );
  }

  @override
  void dispose() {
    widget.auth.removeListener(_sessionChanged);
    _controller.workspaceLost();
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => MaterialCatalogWorkspace(
    controller: _controller,
    frameBuilder: (child, confirmLeave) => ProjectFrame(
      auth: widget.auth,
      title: 'Material Catalog',
      confirmLeave: confirmLeave,
      child: child,
    ),
  );
}
