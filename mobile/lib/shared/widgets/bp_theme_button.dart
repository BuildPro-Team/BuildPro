import 'package:flutter/material.dart';

import '../../core/l10n/app_language.dart';
import '../theme/theme_preference.dart';

class BpThemeButton extends StatelessWidget {
  const BpThemeButton({super.key});

  @override
  Widget build(BuildContext context) {
    final preference = ThemePreferenceScope.maybeOf(context);
    if (preference == null) return const SizedBox.shrink();
    return PopupMenuButton<ThemeMode>(
      tooltip: context.tr('Theme'),
      icon: Icon(switch (preference.mode) {
        ThemeMode.light => Icons.light_mode_outlined,
        ThemeMode.dark => Icons.dark_mode_outlined,
        ThemeMode.system => Icons.brightness_auto_outlined,
      }),
      onSelected: preference.select,
      itemBuilder: (context) => [
        for (final (mode, label) in [
          (ThemeMode.light, context.tr('Light')),
          (ThemeMode.dark, context.tr('Dark')),
          (ThemeMode.system, context.tr('System')),
        ])
          CheckedPopupMenuItem(
            value: mode,
            checked: preference.mode == mode,
            child: Text(label),
          ),
      ],
    );
  }
}
