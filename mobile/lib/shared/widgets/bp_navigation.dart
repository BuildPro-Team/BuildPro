import 'package:flutter/material.dart';

import '../../core/l10n/app_language.dart';
import '../../core/l10n/strings_ar.dart';
import 'bp_language.dart';

/// Short tab form of a destination label when the language has one (bottom-bar space is narrow).
String _tabLabel(BuildContext context, String label) => context.isArabic
    ? (arabicStrings['$label tab'] ?? context.tr(label))
    : label;

/// One navigation destination. `matches` decides which route names belong to it (for the selected state).
class BpDestination {
  const BpDestination({
    required this.label,
    required this.icon,
    required this.route,
    this.prefixes = const [],
  });
  final String label;
  final IconData icon;
  final String route;
  final List<String> prefixes;

  bool matches(String path) => path == route || prefixes.any(path.startsWith);
}

/// Role-aware destinations for the signed-in session. The app computes them from the same permission helpers the
/// router uses, so navigation never offers a screen the router would refuse; the server still authorizes every call.
class BpNavigationScope extends InheritedWidget {
  const BpNavigationScope({
    super.key,
    required this.primary,
    required this.more,
    required this.onSignOut,
    required super.child,
  });
  final List<BpDestination> primary;
  final List<BpDestination> more;
  final VoidCallback onSignOut;

  /// Whether `path` is one of the scope's top-level destination routes (other than the account hub).
  bool isTopLevel(String path) =>
      path != '/' &&
      [...primary, ...more].any((destination) => destination.route == path);

  static BpNavigationScope? maybeOf(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<BpNavigationScope>();

  @override
  bool updateShouldNotify(BpNavigationScope oldWidget) =>
      oldWidget.primary != primary || oldWidget.more != more;
}

/// Bottom navigation bar with a "More" sheet for less frequent destinations.
class BpBottomNavigation extends StatelessWidget {
  const BpBottomNavigation({
    super.key,
    required this.scope,
    required this.path,
  });
  final BpNavigationScope scope;
  final String path;

  @override
  Widget build(BuildContext context) {
    final items = scope.primary;
    final moreSelected = scope.more.any(
      (destination) => destination.matches(path),
    );
    var selected = items.indexWhere((destination) => destination.matches(path));
    if (selected < 0 && moreSelected) selected = items.length;
    return NavigationBar(
      selectedIndex: selected < 0 ? items.length : selected,
      labelBehavior: NavigationDestinationLabelBehavior.alwaysShow,
      onDestinationSelected: (index) {
        if (index == items.length) {
          _openMore(context);
          return;
        }
        final destination = items[index];
        if (destination.matches(path) && path == destination.route) return;
        Navigator.of(context)
            .pushNamedAndRemoveUntil(destination.route, (route) => false);
      },
      destinations: [
        for (final destination in items)
          NavigationDestination(
            icon: Icon(destination.icon),
            label: _tabLabel(context, destination.label),
            tooltip: context.tr(destination.label),
          ),
        NavigationDestination(
          icon: const Icon(Icons.menu),
          label: context.tr('More'),
          tooltip: context.tr('More destinations'),
        ),
      ],
    );
  }

  void _openMore(BuildContext context) {
    final navigator = Navigator.of(context);
    showModalBottomSheet<void>(
      context: context,
      useRootNavigator: false,
      isScrollControlled: true,
      builder: (sheet) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.only(bottom: 12),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(20, 0, 20, 8),
                child: Text(
                  sheet.tr('More'),
                  style: Theme.of(sheet).textTheme.titleLarge,
                ),
              ),
              for (final destination in scope.more)
                ListTile(
                  leading: Icon(destination.icon),
                  title: Text(sheet.tr(destination.label)),
                  selected: destination.matches(path),
                  onTap: () {
                    Navigator.of(sheet).pop();
                    navigator.pushNamedAndRemoveUntil(
                      destination.route,
                      (route) => false,
                    );
                  },
                ),
              const Divider(),
              ListTile(
                leading: const Icon(Icons.translate),
                title: Text(sheet.tr('Language')),
                trailing: const BpLanguageButton(),
              ),
              ListTile(
                leading: const Icon(Icons.logout),
                title: Text(sheet.tr('Sign out of BuildPro')),
                onTap: () {
                  Navigator.of(sheet).pop();
                  scope.onSignOut();
                },
              ),
            ],
          ),
        ),
      ),
    );
  }
}
