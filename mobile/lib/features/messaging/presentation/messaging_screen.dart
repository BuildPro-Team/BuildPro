import 'dart:async';
import 'dart:math';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/data/project_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../../rfqs/presentation/rfq_controls.dart';
import '../data/messaging_api.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

String _heading(MessagingContext context) =>
    '${contextNames[context.type]} · ${context.title}';

typedef _ScreenData = ({
  ProjectPage<Conversation>? threads,
  RecipientPage? recipients,
  History? history,
});

String _newMessageKey() {
  final random = Random.secure();
  final bytes = List.generate(16, (_) => random.nextInt(256));
  bytes[6] = (bytes[6] & 0x0f) | 0x40;
  bytes[8] = (bytes[8] & 0x3f) | 0x80;
  final hex = bytes
      .map((value) => value.toRadixString(16).padLeft(2, '0'))
      .join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-${hex.substring(12, 16)}-'
      '${hex.substring(16, 20)}-${hex.substring(20)}';
}

class MessagingScreen extends StatefulWidget {
  const MessagingScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.canCreate,
    this.conversationId,
    this.contextType,
    this.resourceId,
  });

  final AuthController auth;
  final MessagingApi api;
  final bool canCreate;
  final String? conversationId, contextType, resourceId;

  @override
  State<MessagingScreen> createState() => _MessagingScreenState();
}

class _MessagingScreenState extends State<MessagingScreen> {
  int _page = 1;
  String? _cursor;
  String? _inputError;
  String? _retryKey;
  String? _attemptedContent;
  final _selection = <String, Recipient>{};
  final _content = TextEditingController();
  final _write = ProjectWrite();

  late final _read = ProjectRead<_ScreenData>((cancel) async {
    try {
      if (widget.conversationId case final id?) {
        return (
          threads: null,
          recipients: null,
          history: await widget.api.history(id, _cursor, cancel),
        );
      }
      if (widget.contextType case final type?) {
        return (
          threads: null,
          recipients: await widget.api.recipients(
            type,
            widget.resourceId!,
            _page,
            cancel,
          ),
          history: null,
        );
      }
      return (
        threads: await widget.api.list(_page, cancel),
        recipients: null,
        history: null,
      );
    } on ProjectFailure catch (error) {
      if (mounted &&
          !cancel.isCancelled &&
          (error.denied || error.status == 401)) {
        _forget();
      }
      rethrow;
    }
  });

  @override
  void initState() {
    super.initState();
    unawaited(_read.refresh());
  }

  @override
  void dispose() {
    _read.dispose();
    _write.dispose();
    _content.dispose();
    super.dispose();
  }

  void _forget() {
    _selection.clear();
    _content.clear();
    _retryKey = null;
    _attemptedContent = null;
    _inputError = null;
  }

  bool _denyWrite() {
    if (_write.error case final error?
        when error.denied || error.status == 401) {
      _forget();
      _read.fail(error);
      return true;
    }
    return false;
  }

  Future<void> _create(MessagingContext context) async {
    final thread = await _write.run(
      (cancel) => widget.api.create(
        context.type,
        context.id,
        _selection.keys.toList(),
        cancel,
      ),
    );
    if (!mounted || _denyWrite() || thread == null) return;
    Navigator.of(this.context)
        .pushReplacementNamed(AppRoutes.conversation(thread.id));
  }

  Future<void> _send(Conversation thread) async {
    final text = _content.text;
    if (!validMessage(text)) {
      setState(
        () => _inputError = 'Enter a message of up to 2,000 characters.',
      );
      return;
    }
    if (_attemptedContent != text.trim()) {
      _attemptedContent = text.trim();
      _retryKey = _newMessageKey();
    }
    final id = _retryKey!;
    final message = await _write.run(
      (cancel) => widget.api.send(thread.id, text, id, cancel),
    );
    if (!mounted || _denyWrite() || message == null) return;
    _content.clear();
    _retryKey = null;
    _attemptedContent = null;
    await _latest();
  }

  Future<void> _latest() async {
    _cursor = null;
    await _read.refresh();
  }

  void _onPage(int page) {
    _page = page;
    unawaited(_read.refresh());
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: widget.conversationId != null
        ? 'Conversation'
        : widget.contextType != null
        ? 'New conversation'
        : 'Messages',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write, _content]),
      builder: (context, _) => ListView(
        padding: const EdgeInsets.all(20),
        children: [
          if (_read.loading)
            const Center(
              child: CircularProgressIndicator(
                semanticsLabel: 'Loading messages',
              ),
            ),
          if (_read.error case final error?) ...[
            ProjectNotice(error.message, error: true),
            OutlinedButton(
              onPressed: _read.refresh,
              child: Text(context.tr('Reload')),
            ),
          ],
          if (_read.data?.threads case final page?) ..._threads(page),
          if (_read.data?.recipients case final value?) ..._recipients(value),
          if (_read.data?.history case final history?) ..._history(history),
        ],
      ),
    ),
  );

  List<Widget> _threads(ProjectPage<Conversation> page) => [
    OutlinedButton(
      onPressed: _read.refresh,
      child: Text(context.tr('Refresh conversations')),
    ),
    if (widget.canCreate)
      TextButton(
        onPressed: () => Navigator.of(context).pushNamed(AppRoutes.projects),
        child: Text(context.tr('Start from a Project')),
      ),
    if (page.data.isEmpty) const ProjectNotice('No conversations yet.'),
    for (final thread in page.data)
      Card(
        child: ListTile(
          leading: const CircleAvatar(
            backgroundColor: BpColors.brand,
            foregroundColor: BpColors.accent,
            child: Icon(Icons.forum_outlined),
          ),
          title: Text(_heading(thread.context)),
          subtitle: Text(thread.participants.join(', ')),
          trailing: const Icon(Icons.chevron_right),
          onTap: () =>
              Navigator.of(context)
                  .pushNamed(AppRoutes.conversation(thread.id)),
        ),
      ),
    RfqPaging(number: page.number, pages: page.totalPages, onPage: _onPage),
  ];

  List<Widget> _recipients(RecipientPage value) {
    final supplier = _selection.values
        .where((recipient) => recipient.supplier != null)
        .firstOrNull
        ?.supplier;
    return [
      Text(
        _heading(value.context),
        style: Theme.of(context).textTheme.titleLarge,
      ),
      Text(
        context.tr(
          'Choose up to seven participants. Choose users from a single supplier organization when including a supplier.',
        ),
      ),
      if (_write.error case final error?) ...[
        ProjectNotice(error.message, error: true),
        OutlinedButton(
          onPressed: () {
            _selection.clear();
            _write.clear();
            unawaited(_read.refresh());
          },
          child: Text(context.tr('Refresh recipients')),
        ),
      ],
      for (final selected in _selection.values)
        TextButton(
          onPressed: _write.pending
              ? null
              : () => setState(() => _selection.remove(selected.id)),
          child: Text(context.tr('Remove {name}', {'name': selected.name})),
        ),
      if (value.page.data.isEmpty)
        const ProjectNotice('No eligible participants on this page.'),
      for (final recipient in value.page.data)
        CheckboxListTile(
          title: Text(recipient.name),
          subtitle: Text(recipient.organization),
          value: _selection.containsKey(recipient.id),
          onChanged:
              _write.pending ||
                  (!_selection.containsKey(recipient.id) &&
                      (_selection.length >= 7 ||
                          (supplier != null &&
                              recipient.supplier != null &&
                              supplier != recipient.supplier)))
              ? null
              : (selected) => setState(() {
                  if (selected == true) {
                    _selection[recipient.id] = recipient;
                  } else {
                    _selection.remove(recipient.id);
                  }
                }),
        ),
      RfqPaging(
        number: value.page.number,
        pages: value.page.totalPages,
        onPage: _onPage,
      ),
      FilledButton(
        onPressed: _selection.isEmpty || _write.pending
            ? null
            : () => _create(value.context),
        child: Text(context.tr('Create conversation')),
      ),
    ];
  }

  List<Widget> _history(History history) => [
    BpEyebrow('Conversation'),
    SizedBox(height: BpSpace.sm),
    Text(
      _heading(history.conversation.context),
      style: Theme.of(context).textTheme.titleLarge,
    ),
    Text(
      context.tr('Participants · {names}', {
        'names': history.conversation.participants.join(', '),
      }),
    ),
    OutlinedButton(
      onPressed: _write.pending ? null : _latest,
      child: Text(context.tr('Refresh messages')),
    ),
    if (history.older case final older?)
      OutlinedButton(
        onPressed: _write.pending
            ? null
            : () {
                _cursor = older;
                unawaited(_read.refresh());
              },
        child: Text(context.tr('Older messages')),
      ),
    if (history.messages.isEmpty) const ProjectNotice('No messages yet.'),
    for (final message in history.messages.reversed)
      Padding(
        padding: const EdgeInsets.only(bottom: BpSpace.sm),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            CircleAvatar(
              radius: 16,
              backgroundColor: context.bpColors.surfaceSubtle,
              foregroundColor: context.bpColors.secondary,
              child: ExcludeSemantics(
                child: Text(
                  message.sender.trim().isEmpty
                      ? '·'
                      : message.sender.trim().characters.first.toUpperCase(),
                ),
              ),
            ),
            const SizedBox(width: BpSpace.sm),
            Flexible(
              child: Container(
                padding: const EdgeInsets.all(BpSpace.md),
                decoration: BoxDecoration(
                  color: context.bpColors.surface,
                  border: Border.fromBorderSide(
                    BorderSide(color: context.bpColors.outline),
                  ),
                  borderRadius: const BorderRadiusDirectional.only(
                    topEnd: Radius.circular(BpRadius.lg),
                    bottomStart: Radius.circular(BpRadius.lg),
                    bottomEnd: Radius.circular(BpRadius.lg),
                  ),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      '${message.sender} · ${rfqDeadline(context, message.at)}',
                      style: Theme.of(context).textTheme.titleSmall,
                    ),
                    const SizedBox(height: BpSpace.xs),
                    Text(message.content),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    TextFormField(
      controller: _content,
      enabled: !_write.pending,
      minLines: 2,
      maxLines: 4,
      maxLength: 2000,
      keyboardType: TextInputType.multiline,
      decoration: InputDecoration(
        labelText: context.tr('Message'),
        errorText: _inputError,
      ),
      onChanged: (value) {
        if (value.trim() != _attemptedContent) {
          _attemptedContent = null;
          _retryKey = null;
        }
        if (_inputError != null) setState(() => _inputError = null);
      },
    ),
    if (_write.error case final error?)
      ProjectNotice(error.message, error: true),
    FilledButton.icon(
      onPressed: _write.pending || _content.text.trim().isEmpty
          ? null
          : () => _send(history.conversation),
      icon: const Icon(Icons.send),
      label: Text(context.tr('Send message')),
    ),
  ];
}
