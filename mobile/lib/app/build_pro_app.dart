import 'package:buildpro_mobile/core/routing/app_routes.dart';
import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/authentication/presentation/auth_gate.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_theme.dart';
import 'package:flutter/material.dart';

class BuildProApp extends StatefulWidget {
  const BuildProApp({super.key, this.authController});
  final AuthController? authController;
  @override
  State<BuildProApp> createState() => _BuildProAppState();
}

class _BuildProAppState extends State<BuildProApp> {
  late final _auth =
      widget.authController ??
      AuthController(MobileAuthApi(), DeviceCredentialStore());
  @override
  void dispose() {
    if (widget.authController == null) _auth.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => MaterialApp(
    title: 'BuildPro',
    debugShowCheckedModeBanner: false,
    theme: BuildProTheme.light(),
    initialRoute: AppRoutes.home,
    // Every named destination resolves through the same auth gate. No unguarded
    // route can expose a previous account when Android back/deep-link navigation runs.
    onGenerateRoute: (settings) => MaterialPageRoute<void>(
      settings: settings,
      builder: (_) => AuthenticationGate(controller: _auth),
    ),
  );
}
