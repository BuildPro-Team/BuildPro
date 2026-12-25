import 'dart:async';
import 'dart:convert';

import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/images/record_image.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

const id = '11111111-2222-4333-8444-555555555555';
const pixel =
    'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGPwmHQBAALQAatHUDA8AAAAAElFTkSuQmCC';
const revision = '"image-fixture"';

Widget host(AuthenticatedRequest? request) => MaterialApp(
  home: ImageRequestScope(
    request: request,
    child: const Scaffold(
      body: RecordImage(
        kind: 'avatars',
        id: id,
        label: 'Profile image',
        edit: true,
        fallback: Text('Image fallback'),
      ),
    ),
  ),
);

void main() {
  testWidgets('uses the fallback when the image transport is disabled', (
    tester,
  ) async {
    await tester.pumpWidget(host(null));
    expect(find.text('Image fallback'), findsOneWidget);
    expect(find.text('Choose image'), findsNothing);
  });

  testWidgets(
    'loads image bytes and removes the image with the reviewed revision',
    (tester) async {
      final load = Completer<ResourceResponse>();
      String? removalRevision;
      await tester.pumpWidget(
        host((path, {method = 'GET', body, ifMatch, cancellation}) async {
          if (path.endsWith('/status')) return load.future;
          if (method == 'DELETE') {
            removalRevision = ifMatch;
            return const ResourceResponse({
              'hasImage': false,
              'canWrite': true,
              'revision': '"none"',
            }, null);
          }
          return ResourceResponse(base64Decode(pixel), revision);
        }),
      );
      expect(find.text('Image fallback'), findsOneWidget);
      load.complete(
        const ResourceResponse({
          'hasImage': true,
          'canWrite': true,
          'revision': revision,
        }, null),
      );
      await tester.pumpAndSettle();
      expect(find.byType(Image), findsOneWidget);
      await tester.tap(find.text('Remove image'));
      await tester.pumpAndSettle();
      expect(removalRevision, revision);
      expect(find.text('Image fallback'), findsOneWidget);
      expect(find.text('Choose image'), findsOneWidget);
    },
  );

  testWidgets('preserves fallback and hides edits when status is denied', (
    tester,
  ) async {
    await tester.pumpWidget(
      host((path, {method = 'GET', body, ifMatch, cancellation}) async {
        throw const ResourceFailure(status: 403);
      }),
    );
    await tester.pumpAndSettle();
    expect(find.text('Image fallback'), findsOneWidget);
    expect(find.text('Choose image'), findsNothing);
  });
}
