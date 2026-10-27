import 'package:buildpro_mobile/features/status/presentation/status_screen.dart';
import 'package:flutter/material.dart';
import 'package:buildpro_mobile/core/network/health_service.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  testWidgets('shows the shared API as available after a successful check', (
    tester,
  ) async {
    await tester.pumpWidget(
      MaterialApp(
        home: StatusScreen(healthService: _SuccessfulHealthService()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Your mobile foundation is ready.'), findsOneWidget);
    expect(find.text('API AVAILABLE'), findsOneWidget);
    expect(find.text('BuildPro.Api v1'), findsOneWidget);
  });
}

class _SuccessfulHealthService implements HealthService {
  @override
  Future<ApiHealth> fetchHealth() async {
    return const ApiHealth(
      status: 'healthy',
      service: 'BuildPro.Api',
      apiVersion: 'v1',
    );
  }

  @override
  void close() {}
}
