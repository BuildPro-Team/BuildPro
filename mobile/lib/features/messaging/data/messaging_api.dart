import '../../authentication/data/auth_models.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../project_management/data/project_models.dart';

const contextNames = {
  'PROJECT': 'Project',
  'RFQ': 'RFQ',
  'PO': 'Purchase order',
  'DELIVERY': 'Delivery',
};

bool canStartConversation(CurrentSession session) =>
    session.organizationId != null &&
    session.roles.any(
      (role) => const [
        'MANAGER',
        'PROCUREMENT_OFFICER',
        'SITE_ENGINEER',
      ].contains(role),
    );

bool canReadMessages(CurrentSession session) =>
    canStartConversation(session) ||
    (session.organizationId != null && session.roles.contains('SUPPLIER'));

bool validMessage(String value) =>
    value.length <= 2000 &&
    value.trim().isNotEmpty &&
    !value.codeUnits.any(
      (code) =>
          (code < 32 && code != 9 && code != 10 && code != 13) ||
          code >= 127 && code <= 159,
    );

class MessagingFailure extends ProjectFailure {
  const MessagingFailure({super.status, super.code});

  @override
  String get message => switch (code) {
    'MESSAGING_VALIDATION_FAILED' =>
      'Check the selected participants or message text before trying again.',
    'MESSAGE_ID_CONFLICT' => 'This send was already used for another message. Edit the draft and try again.',
    _ => switch (status) {
      401 => 'Your session has ended. Sign in again.',
      403 ||
      404 => 'This conversation or resource is unavailable to your account.',
      _ => 'The result could not be confirmed. Refresh before trying again.',
    },
  };
}

typedef MessagingContext = ({String type, String id, String title});
typedef Recipient = ({
  String id,
  String name,
  String organization,
  String? supplier,
});
typedef Conversation = ({
  String id,
  MessagingContext context,
  DateTime createdAt,
  List<String> participants,
});
typedef ChatMessage = ({String id, String sender, String content, DateTime at});
typedef History = ({
  Conversation conversation,
  List<ChatMessage> messages,
  String? older,
});
typedef RecipientPage = ({
  MessagingContext context,
  ProjectPage<Recipient> page,
});

List<T> _rows<T>(Object? value, T Function(Object?) parse) => value is List
    ? List<T>.unmodifiable(value.map(parse))
    : invalidProjectResponse();

MessagingContext _context(Object? value) {
  final row = object(value);
  final type = text(row['contextType']);
  if (!contextNames.containsKey(type)) invalidProjectResponse();
  return (type: type, id: uuid(row['resourceId']), title: text(row['title']));
}

Conversation _conversation(Object? value) {
  final row = object(value);
  return (
    id: uuid(row['conversationId']),
    context: _context(row['context']),
    createdAt: utcDate(row['createdAt']),
    participants: _rows(
      row['participants'],
      (value) => text(object(value)['fullName']),
    ),
  );
}

Recipient _recipient(Object? value) {
  final row = object(value);
  return (
    id: uuid(row['userId']),
    name: text(row['fullName']),
    organization: text(row['organizationName']),
    supplier: row['supplierOrganizationId'] == null
        ? null
        : uuid(row['supplierOrganizationId']),
  );
}

ChatMessage _message(Object? value) {
  final row = object(value);
  return (
    id: uuid(row['messageId']),
    sender: text(row['senderName']),
    content: text(row['content']),
    at: utcDate(row['sentAt']),
  );
}

class MessagingApi {
  const MessagingApi(this._request);
  final AuthenticatedRequest _request;

  Future<ProjectPage<Conversation>> list(
    int page,
    RequestCancellation cancel,
  ) => _call(
    '/conversations?page=$page',
    cancel,
    (json) => ProjectPage.fromJson(json, _conversation),
  );

  Future<RecipientPage> recipients(
    String type,
    String id,
    int page,
    RequestCancellation cancel,
  ) => _call(
    '/conversation-contexts/$type/${uuid(id)}/recipients?page=$page',
    cancel,
    (json) {
      final context = _context(object(json)['context']);
      if (context.type != type || context.id != uuid(id)) {
        invalidProjectResponse();
      }
      return (context: context, page: ProjectPage.fromJson(json, _recipient));
    },
  );

  Future<Conversation> create(
    String type,
    String id,
    List<String> participants,
    RequestCancellation cancel,
  ) => _call(
    '/conversations',
    cancel,
    (json) {
      final thread = _conversation(json);
      if (thread.context.type != type || thread.context.id != uuid(id)) {
        invalidProjectResponse();
      }
      return thread;
    },
    body: {
      'contextType': type,
      'resourceId': uuid(id),
      'participantIds': participants,
    },
  );

  Future<History> history(
    String id,
    String? before,
    RequestCancellation cancel,
  ) => _call(
    '/conversations/${uuid(id)}${before == null ? '' : '?beforeMessageId=${uuid(before)}'}',
    cancel,
    (json) {
      final row = object(json);
      final thread = _conversation(row['conversation']);
      if (thread.id != uuid(id)) invalidProjectResponse();
      return (
        conversation: thread,
        messages: _rows(row['messages'], _message),
        older: row['beforeMessageId'] == null
            ? null
            : uuid(row['beforeMessageId']),
      );
    },
  );

  Future<ChatMessage> send(
    String id,
    String content,
    String clientMessageId,
    RequestCancellation cancel,
  ) => _call(
    '/conversations/${uuid(id)}/messages',
    cancel,
    _message,
    body: {'content': content, 'clientMessageId': uuid(clientMessageId)},
  );

  Future<T> _call<T>(
    String url,
    RequestCancellation cancel,
    T Function(Object?) parse, {
    Map<String, Object?>? body,
  }) async {
    try {
      final response = await _request(
        url,
        method: body == null ? 'GET' : 'POST',
        body: body,
        cancellation: cancel,
      );
      cancel.check();
      return parse(response.data);
    } on ResourceFailure catch (failure) {
      throw MessagingFailure(status: failure.status, code: failure.code);
    } on RequestCancelled {
      rethrow;
    } on Object {
      throw const MessagingFailure(status: 503, code: 'INVALID_RESPONSE');
    }
  }
}
