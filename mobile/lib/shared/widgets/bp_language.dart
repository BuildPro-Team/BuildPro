import 'package:flutter/material.dart';

import '../../core/l10n/app_language.dart';

/// Language switch for app bars: shows the language it switches to, in that language, for recognisability.
class BpLanguageButton extends StatelessWidget {
  const BpLanguageButton({super.key});
  @override
  Widget build(BuildContext context) {
    final controller = LanguageScope.maybeOf(context);
    if (controller == null) return const SizedBox.shrink();
    final arabic = context.isArabic;
    return IconButton(
      tooltip: arabic ? 'English' : 'العربية',
      onPressed: () => controller.select(Locale(arabic ? 'en' : 'ar')),
      icon: const Icon(Icons.translate),
    );
  }
}
