import 'dart:async';

import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../../project_management/application/project_controller.dart';
import '../../project_management/presentation/project_controls.dart';
import '../data/notification_api.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

class NotificationScreen extends StatefulWidget {
  const NotificationScreen({super.key, required this.auth, required this.api});
  final AuthController auth;
  final NotificationApi api;

  @override
  State<NotificationScreen> createState() => _NotificationScreenState();
}

class _NotificationScreenState extends State<NotificationScreen> {
  final _pages = <String?>[null];
  final _write = ProjectWrite();
  late final _read = ProjectRead<({NotificationPage page, int unread})>((
    cancel,
  ) async {
    final page = await widget.api.list(_pages.last, cancel);
    final unread = await widget.api.count(cancel);
    return (page: page, unread: unread);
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
    super.dispose();
  }

  void _move(void Function() change) {
    _write.clear();
    change();
    unawaited(_read.refresh());
  }

  Future<void> _markRead(String id) async {
    final result = await _write.run(
      (cancel) => widget.api.markRead(id, cancel),
    );
    if (mounted && result == true) await _read.refresh();
  }

  Future<void> _open(String id) async {
    final route = await _write.run((cancel) => widget.api.open(id, cancel));
    if (mounted && route != null) await Navigator.of(context).pushNamed(route);
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Notifications',
    child: AnimatedBuilder(
      animation: Listenable.merge([_read, _write]),
      builder: (context, _) => ListView(
        padding: const EdgeInsets.all(20),
        children: [
          if (_read.data case final data?)
            Semantics(
              liveRegion: true,
              child: Text(
                context.tr('{unread} unread', {'unread': data.unread}),
              ),
            ),
          OutlinedButton(
            onPressed: _write.pending
                ? null
                : () => _move(() => _pages.removeRange(1, _pages.length)),
            child: Text(context.tr('Refresh notifications')),
          ),
          if (_read.loading)
            const Center(
              child: CircularProgressIndicator(
                semanticsLabel: 'Loading notifications',
              ),
            ),
          if (_read.error case final error?) ...[
            ProjectNotice(error.message, error: true),
            TextButton(
              onPressed: _read.refresh,
              child: Text(context.tr('Try again')),
            ),
          ],
          if (_write.error case final error?)
            ProjectNotice(error.message, error: true),
          if (_read.data case final data?) ...[
            if (data.page.rows.isEmpty)
              const ProjectNotice('No notifications yet.'),
            for (final row in data.page.rows)
              Card(
                clipBehavior: Clip.antiAlias,
                child: DecoratedBox(
                  decoration: BoxDecoration(
                    border: BorderDirectional(
                      start: BorderSide(
                        color: row.isRead ? context.bpColors.outline : BpColors.accent,
                        width: 4,
                      ),
                    ),
                  ),
                  child: Padding(
                    padding: EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Icon(
                              row.isRead
                                  ? Icons.notifications_none
                                  : Icons.notifications_active_outlined,
                              color: row.isRead
                                  ? context.bpColors.muted
                                  : context.bpColors.warning,
                            ),
                            SizedBox(width: BpSpace.sm),
                            Expanded(
                              child: Text(
                                row.content,
                                style: Theme.of(context).textTheme.titleMedium,
                              ),
                            ),
                          ],
                        ),
                        Text(
                          '${row.isRead ? 'Read' : 'Unread'} · ${MaterialLocalizations.of(context).formatMediumDate(row.createdAt.toLocal())}',
                        ),
                        Wrap(
                          spacing: 8,
                          children: [
                            TextButton(
                              onPressed: _write.pending
                                  ? null
                                  : () => _open(row.id),
                              child: Text(context.tr('Open resource')),
                            ),
                            if (!row.isRead)
                              TextButton(
                                onPressed: _write.pending
                                    ? null
                                    : () => _markRead(row.id),
                                child: Text(context.tr('Mark as read')),
                              ),
                          ],
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            if (_pages.length > 1)
              OutlinedButton(
                onPressed: _write.pending
                    ? null
                    : () => _move(_pages.removeLast),
                child: Text(context.tr('Newer notifications')),
              ),
            if (data.page.nextCursor case final cursor?)
              OutlinedButton(
                onPressed: _write.pending
                    ? null
                    : () => _move(() => _pages.add(cursor)),
                child: Text(context.tr('Older notifications')),
              ),
          ],
        ],
      ),
    ),
  );
}
