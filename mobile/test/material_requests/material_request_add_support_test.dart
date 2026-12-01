import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

import 'material_request_add_support.dart';

void main() {
  final itemUrl = Uri.https(
    'fixture.invalid',
    '/api/v1/material-requests/fixture-request/items',
  );
  const privateValue = 'synthetic-value-that-must-not-appear-in-diagnostics';

  test('records one item POST and numeric status without HTTP data', () async {
    final trace = MaterialRequestAddTrace('fixture-request');
    final client = MaterialRequestAddClient(
      MockClient((request) async {
        if (request.method == 'POST') {
          expect(request.headers['authorization'], 'Bearer $privateValue');
          expect(request.body, privateValue);
        }
        return http.Response(
          privateValue,
          201,
          headers: {'etag': privateValue},
        );
      }),
      () => trace,
    );
    addTearDown(client.close);

    await client.get(itemUrl);
    expect(trace.finished, isFalse);
    final response = await client.post(
      itemUrl,
      headers: {'authorization': 'Bearer $privateValue'},
      body: privateValue,
    );
    expect(response.body, privateValue);
    expect(response.headers['etag'], privateValue);
    expect(trace.diagnostics, {
      'dispatched': true,
      'mutations': 1,
      'itemPosts': 1,
      'httpStatus': 201,
      'transportFailed': false,
    });
    final diagnostic = jsonEncode(trace.diagnostics);
    expect(diagnostic, isNot(contains(privateValue)));
    expect(diagnostic, isNot(contains(itemUrl.host)));
    expect(diagnostic, isNot(contains(itemUrl.path)));
  });

  test(
    'reports a rejected status and an unrelated mutation separately',
    () async {
      final trace = MaterialRequestAddTrace('fixture-request');
      final client = MaterialRequestAddClient(
        MockClient((_) async => http.Response(privateValue, 412)),
        () => trace,
      );
      addTearDown(client.close);
      await client.patch(itemUrl);
      expect(trace.mutations, 1);
      expect(trace.finished, isFalse);
      await client.post(itemUrl);
      expect(trace.diagnostics, {
        'dispatched': true,
        'mutations': 2,
        'itemPosts': 1,
        'httpStatus': 412,
        'transportFailed': false,
      });
    },
  );

  test('records a transport failure without emitting an exception message or retrying', () async {
    final trace = MaterialRequestAddTrace('fixture-request');
    var sends = 0;
    final client = MaterialRequestAddClient(
      MockClient((_) async {
        sends++;
        throw http.ClientException(privateValue);
      }),
      () => trace,
    );
    addTearDown(client.close);
    await expectLater(
      client.post(itemUrl),
      throwsA(isA<http.ClientException>()),
    );
    expect(sends, 1);
    expect(trace.finished, isTrue);
    expect(trace.diagnostics, {
      'dispatched': true,
      'mutations': 1,
      'itemPosts': 1,
      'httpStatus': null,
      'transportFailed': true,
    });
    expect(jsonEncode(trace.diagnostics), isNot(contains(privateValue)));
  });
}
