import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/material_requests/data/material_request_models.dart';
import 'package:buildpro_mobile/features/material_requests/presentation/material_request_screens.dart';
import 'package:buildpro_mobile/shared/widgets/bp_widgets.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;

/// Observes one deliberate write. Diagnostics contain only counts, statuses and
/// allowlisted codes. Paths and revision values are used privately for matching.
class MaterialRequestMutationTrace {
  MaterialRequestMutationTrace(
    this._method,
    this._path,
    this._expectedRevision,
  );

  final String _method;
  final String _path;
  final String? _expectedRevision;
  String? _responseRevision;
  int mutations = 0;
  int intended = 0;
  int? status;
  String? errorCode;
  bool? revisionSentAsExpected;
  bool transportFailed = false;
  bool finished = false;

  bool matchesReadBack(VersionedMaterialRequest detail) =>
      _responseRevision == detail.etag;

  Map<String, Object?> get diagnostics => {
    'dispatched': intended > 0,
    'mutations': mutations,
    'intendedMutations': intended,
    'httpStatus': status,
    'safeErrorCode': errorCode,
    'revisionSentAsExpected': revisionSentAsExpected,
    'transportFailed': transportFailed,
    'responseCompleted': finished,
  };
}

/// Uses the existing authenticated transport to decode errors; passes requests
/// and streamed responses through without buffering, altering or retrying them.
class MaterialRequestTracingAuthApi extends MobileAuthApi {
  MaterialRequestTracingAuthApi({
    required super.baseUrl,
    required http.Client client,
    required MaterialRequestMutationTrace? Function() active,
  }) : _active = active,
       super(client: _TracingClient(client, active));

  final MaterialRequestMutationTrace? Function() _active;

  @override
  Future<ResourceResponse> resource(
    String secret,
    String path, {
    String method = 'GET',
    Map<String, Object?>? body,
    String? ifMatch,
    required RequestCancellation cancellation,
  }) async {
    final active = _active();
    final trace =
        active != null && method == active._method && path == active._path
        ? active
        : null;
    try {
      final response = await super.resource(
        secret,
        path,
        method: method,
        body: body,
        ifMatch: ifMatch,
        cancellation: cancellation,
      );
      trace?._responseRevision = response.etag;
      return response;
    } on ResourceFailure catch (failure) {
      if (const {
        'MATERIAL_REQUEST_VERSION_CONFLICT',
        'MATERIAL_REQUEST_INVALID_TRANSITION',
        'RESOURCE_NOT_FOUND',
        'ACCESS_DENIED',
      }.contains(failure.code)) {
        trace?.errorCode = failure.code;
      }
      rethrow;
    } finally {
      trace?.finished = true;
    }
  }
}

class _TracingClient extends http.BaseClient {
  _TracingClient(this._client, this._active);

  final http.Client _client;
  final MaterialRequestMutationTrace? Function() _active;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    final trace = _active();
    if (trace == null ||
        !const {'POST', 'PUT', 'PATCH', 'DELETE'}.contains(request.method)) {
      return _client.send(request);
    }
    trace.mutations++;
    if (request.method != trace._method ||
        request.url.path != '/api/v1${trace._path}') {
      return _client.send(request);
    }

    trace.intended++;
    trace.revisionSentAsExpected =
        request.headers['if-match'] == trace._expectedRevision;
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

Finder inMaterialRequestDetail(Finder matching) =>
    find.descendant(of: materialRequestDetailList(), matching: matching);

Finder materialRequestNotice(String text) =>
    inMaterialRequestDetail(find.textContaining(text));

// The editor card can still render the previous operation's message. The
// current success notice belongs to the closed editor's detail view.
Finder materialRequestSuccessNotice(String text) => inMaterialRequestDetail(
  find.byElementPredicate((element) {
    final widget = element.widget;
    return widget is Text &&
        widget.data == text &&
        element.findAncestorWidgetOfExactType<Card>() == null;
  }, description: 'detail feedback "$text"'),
);

Finder materialRequestItemRow(String name) =>
    inMaterialRequestDetail(find.widgetWithText(ListTile, name));

Finder _detailScrollables() => inMaterialRequestDetail(find.byType(Scrollable));

Future<void> revealMaterialRequestTarget(
  WidgetTester tester,
  Finder target, {
  required Future<void> Function() settle,
}) async {
  final scrollable = _detailScrollables().first;
  if (target.evaluate().isEmpty) {
    final position = tester.state<ScrollableState>(scrollable).position;
    position.jumpTo(position.minScrollExtent);
    await settle();
    if (target.evaluate().isEmpty) {
      await tester.scrollUntilVisible(
        target,
        170,
        scrollable: scrollable,
        maxScrolls: 12,
      );
    }
  }
  expect(target, findsOneWidget);
  await tester.ensureVisible(target);
  await settle();
  expect(target.hitTestable(), findsOneWidget);
}

Map<String, Object?> materialRequestUiDiagnostics(
  WidgetTester tester,
  String? noticeText,
) {
  try {
    final scrollable = _detailScrollables().evaluate().firstOrNull;
    final state = scrollable == null
        ? null
        : (scrollable as StatefulElement).state as ScrollableState;
    final notice = noticeText == null
        ? null
        : materialRequestNotice(noticeText);
    return {
      'editorBuilt': inMaterialRequestDetail(
        find.text('Specification (optional)'),
      ).evaluate().isNotEmpty,
      'loadingBuilt': inMaterialRequestDetail(find.text('Saving…'))
          .evaluate()
          .isNotEmpty,
      'inputFocused': inMaterialRequestDetail(find.byType(EditableText))
          .evaluate()
          .any(
            (element) => (element.widget as EditableText).focusNode.hasFocus,
          ),
      'keyboardInset':
          (tester.view.viewInsets.bottom / tester.view.devicePixelRatio)
              .round(),
      'scrollOffset': state?.position.pixels.round(),
      'noticeBuilt': notice?.evaluate().isNotEmpty,
      'noticeVisible': notice?.hitTestable().evaluate().isNotEmpty,
    };
  } catch (_) {
    // Diagnostic capture also runs in finally. Keep failure details private
    // and leave the operation's original exception intact.
    return const {'uiDiagnosticsUnavailable': true};
  }
}

Future<void> revealMaterialRequestSuccess(
  WidgetTester tester,
  MaterialRequestItem item,
  String message, {
  required Future<void> Function(bool Function()) waitFor,
  required Future<void> Function() settle,
  bool readOnly = false,
  String? removedItem,
}) async {
  final row = materialRequestItemRow(item.materialName);
  final extra = item.specification == null ? '' : '\n${item.specification}';
  final quantity = find.descendant(
    of: row,
    matching: find.text('${item.requestedQuantity} ${item.unit}$extra'),
  );
  // A response can arrive before the widget applies it or the keyboard closes.
  // Look for the exact new row before accepting any notice.
  final notice = materialRequestSuccessNotice(message);
  final position = tester
      .state<ScrollableState>(_detailScrollables().first)
      .position;
  position.jumpTo(position.minScrollExtent);
  await waitFor(() => notice.evaluate().length == 1);
  await revealMaterialRequestTarget(tester, row, settle: settle);
  expect(quantity, findsOneWidget);
  expect(find.byType(AlertDialog), findsNothing);
  expect(inMaterialRequestDetail(find.byType(TextField)), findsNothing);
  if (removedItem != null) {
    expect(materialRequestItemRow(removedItem), findsNothing);
  }

  if (readOnly) {
    expect(find.byTooltip('Edit ${item.materialName}'), findsNothing);
    expect(find.byTooltip('Remove ${item.materialName}'), findsNothing);
    await revealMaterialRequestTarget(
      tester,
      inMaterialRequestDetail(find.widgetWithText(ListTile, 'Linked Task')),
      settle: settle,
    );
    expect(find.text('Submit for approval'), findsNothing);
    expect(find.text('Add item'), findsNothing);
    await revealMaterialRequestTarget(
      tester,
      materialRequestNotice(
        'This request is pending approval and its content is read-only.',
      ),
      settle: settle,
    );
    final pendingStatus = inMaterialRequestDetail(
      find.widgetWithText(BpStatusPill, 'Pending approval'),
    );
    await revealMaterialRequestTarget(tester, pendingStatus, settle: settle);
  } else {
    await revealMaterialRequestTarget(
      tester,
      inMaterialRequestDetail(find.widgetWithText(OutlinedButton, 'Add item')),
      settle: settle,
    );
  }
  // Only the exact notice for this operation can satisfy the final assertion.
  await revealMaterialRequestTarget(tester, notice, settle: settle);
}

Future<void> revealMaterialRequestConflict(
  WidgetTester tester,
  String date,
  String quantity, {
  required Future<void> Function(bool Function()) waitFor,
  required Future<void> Function() settle,
}) async {
  final list = materialRequestDetailList();
  final dateTile = inMaterialRequestDetail(
    find.widgetWithText(ListTile, 'Required date'),
  );
  await revealMaterialRequestTarget(tester, dateTile, settle: settle);
  final dateLabel = MaterialLocalizations.of(tester.element(list))
      .formatShortDate(parseRequiredDate(date));
  // The conflict notice signals rejection. The rendered date signals that the
  // asynchronous refresh applied the new aggregate to the editor's screen.
  await waitFor(
    () =>
        find
            .descendant(of: dateTile, matching: find.text(dateLabel))
            .evaluate()
            .length ==
        1,
  );
  await revealMaterialRequestTarget(
    tester,
    materialRequestNotice('Your unsaved input is kept'),
    settle: settle,
  );
  final field = inMaterialRequestDetail(
    find.widgetWithText(TextField, 'Quantity in kg'),
  );
  await revealMaterialRequestTarget(tester, field, settle: settle);
  expect(tester.widget<TextField>(field).controller?.text, quantity);
}

typedef MaterialRequestItemState = (
  String,
  String,
  String,
  String,
  String,
  String?,
);

MaterialRequestItemState materialRequestItemState(MaterialRequestItem item) => (
  item.id,
  item.materialId,
  item.materialName,
  item.requestedQuantity,
  item.unit,
  item.specification,
);

Map<String, Object?> materialRequestState(MaterialRequest request) => {
  'id': request.id,
  'project': request.projectId,
  'owner': request.requestedByUserId,
  'status': request.status,
  'date': request.requiredDate,
  'task': request.taskId,
  'items': {
    for (final item in request.items) item.id: materialRequestItemState(item),
  },
};
