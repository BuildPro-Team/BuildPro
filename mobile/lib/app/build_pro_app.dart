import 'package:buildpro_mobile/core/network/health_service.dart';
import 'package:buildpro_mobile/core/routing/app_routes.dart';
import 'package:buildpro_mobile/features/status/presentation/status_screen.dart';
import 'package:buildpro_mobile/shared/theme/build_pro_theme.dart';
import 'package:flutter/material.dart';

class BuildProApp extends StatefulWidget {
  const BuildProApp({super.key, this.healthService});

  final HealthService? healthService;

  @override
  State<BuildProApp> createState() => _BuildProAppState();
}

class _BuildProAppState extends State<BuildProApp> {
  late final HealthService _healthService =
      widget.healthService ?? BuildProApiClient();

  @override
  void dispose() {
    if (widget.healthService == null) {
      _healthService.close();
    }
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'BuildPro',
      debugShowCheckedModeBanner: false,
      theme: BuildProTheme.light(),
      initialRoute: AppRoutes.home,
      routes: {
        AppRoutes.home: (_) => StatusScreen(healthService: _healthService),
      },
    );
  }
}
