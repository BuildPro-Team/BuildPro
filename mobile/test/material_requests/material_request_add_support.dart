import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:buildpro_mobile/features/material_requests/presentation/material_request_screens.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;

/// Test-only observation of one deliberate add, without retaining HTTP data.
class MaterialRequestAddTrace {
  MaterialRequestAddTrace(String requestId)
    : _itemPath = '/api/v1/material-requests/$requestId/items';

  final String _itemPath;
  int mutations = 0;
  int itemPosts = 0;
  int? status;
  bool transportFailed = false;

  bool get finished => status != null || transportFailed;

  Map<String, Object?> get diagnostics => {
    'dispatched': itemPosts > 0,
    'mutations': mutations,
    'itemPosts': itemPosts,
    'httpStatus': status,
    'transportFailed': transportFailed,
  };
}

/// Pass the request and streamed response through unchanged, including aborts.
class MaterialRequestAddClient extends http.BaseClient {
  MaterialRequestAddClient(this._client, this._active);

  final http.Client _client;
  final MaterialRequestAddTrace? Function() _active;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    final trace = _active();
    if (trace == null ||
        !const {'POST', 'PUT', 'PATCH', 'DELETE'}.contains(request.method)) {
      return _client.send(request);
    }
    trace.mutations++;
    if (request.method != 'POST' || request.url.path != trace._itemPath) {
      return _client.send(request);
    }

    trace.itemPosts++;
    try {
      final response = await _client.send(request);
      trace.status = response.statusCode;
      return response;
    } catch (_) {
      trace.transportFailed = true;
      rethrow;
    }
  }

  @override
  void close() => _client.close();
}

Finder materialRequestDetailList() => find.descendant(
  of: find.byType(MaterialRequestDetailScreen),
  matching: find.byType(ListView),
);

Finder _inDetail(Finder matching) =>
    find.descendant(of: materialRequestDetailList(), matching: matching);

Finder materialRequestAddedNotice() => _inDetail(find.text('Item added.'));

Finder _detailScrollable() => _inDetail(find.byType(Scrollable)).first;

Map<String, Object?> materialRequestAddUiDiagnostics(WidgetTester tester) {
  final scrollable = _detailScrollable().evaluate().firstOrNull;
  final scrollOffset = scrollable == null
      ? null
      : (scrollable as StatefulElement).state as ScrollableState;
  final notice = materialRequestAddedNotice();
  return {
    'editorBuilt': _inDetail(find.text('Choose another Material'))
        .evaluate()
        .isNotEmpty,
    'loadingBuilt': _inDetail(find.text('Saving…')).evaluate().isNotEmpty,
    'inputFocused': _inDetail(find.byType(EditableText))
        .evaluate()
        .any((element) => (element.widget as EditableText).focusNode.hasFocus),
    'keyboardInset':
        (tester.view.viewInsets.bottom / tester.view.devicePixelRatio).round(),
    'scrollOffset': scrollOffset?.position.pixels.round(),
    'noticeBuilt': notice.evaluate().isNotEmpty,
    'noticeVisible': notice.hitTestable().evaluate().isNotEmpty,
  };
}

/// Only a newly persisted item row and the closed editor can satisfy the wait.
/// The old notice can also occur inside the editor while another item is added.
Future<void> revealMaterialRequestAddedNotice(
  WidgetTester tester,
  MaterialRequestItem newItem, {
  required Future<void> Function(bool Function()) waitFor,
}) async {
  final scrollable = tester.state<ScrollableState>(_detailScrollable());
  scrollable.position.jumpTo(scrollable.position.minScrollExtent);
  final row = _inDetail(find.widgetWithText(ListTile, newItem.materialName));
  final extra = newItem.specification == null
      ? ''
      : '\n${newItem.specification}';
  final quantity = find.descendant(
    of: row,
    matching: find.text('${newItem.requestedQuantity} ${newItem.unit}$extra'),
  );
  final addControl = _inDetail(find.widgetWithText(OutlinedButton, 'Add item'));
  final notice = materialRequestAddedNotice();
  await waitFor(
    () =>
        quantity.evaluate().length == 1 &&
        addControl.evaluate().length == 1 &&
        notice.hitTestable().evaluate().length == 1,
  );
  expect(row, findsOneWidget);
  expect(quantity, findsOneWidget);
  expect(_inDetail(find.text('Choose another Material')), findsNothing);
  expect(notice.hitTestable(), findsOneWidget);
}
