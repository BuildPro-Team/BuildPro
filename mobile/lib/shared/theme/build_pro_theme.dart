import 'package:flutter/material.dart';

import 'build_pro_tokens.dart';

/// BuildPro architectural Material 3 theme. Every screen inherits its colors, shapes, inputs, buttons, cards,
/// navigation and dialogs from here, so features restyle without per-screen color literals.
/// The Web fonts (Radio Canada Big, Manrope, Geist Mono) are only available as WOFF2, which Flutter cannot load,
/// so the platform font is used with matching weights and a tabular-figure style for numbers.
class BuildProTheme {
  const BuildProTheme._();

  static const numeric = TextStyle(
    fontFeatures: [FontFeature.tabularFigures()],
    letterSpacing: 0.2,
  );

  static ThemeData light() => _build(BpColors.light, Brightness.light);
  static ThemeData dark() => _build(BpColors.dark, Brightness.dark);

  static ThemeData _build(BpColors colors, Brightness brightness) {
    final scheme = ColorScheme.fromSeed(
      seedColor: BpColors.brand,
      brightness: brightness,
      primary: colors.primary,
      onPrimary: colors.onPrimary,
      primaryContainer: colors.infoContainer,
      onPrimaryContainer: brightness == Brightness.light
          ? BpColors.brand
          : colors.text,
      secondary: colors.secondary,
      onSecondary: colors.onPrimary,
      secondaryContainer: colors.accentContainer,
      onSecondaryContainer: colors.text,
      tertiary: BpColors.accent,
      onTertiary: BpColors.brand,
      error: colors.error,
      onError: colors.onPrimary,
      errorContainer: colors.errorContainer,
      onErrorContainer: brightness == Brightness.dark ? colors.text : null,
      surface: colors.surface,
      onSurface: colors.text,
      onSurfaceVariant: colors.muted,
      outline: colors.outline,
      outlineVariant: colors.outline,
      surfaceContainerLowest: colors.surface,
      surfaceContainerLow: colors.canvas,
      surfaceContainer: colors.surfaceSubtle,
      surfaceContainerHigh: colors.surfaceSubtle,
    );
    final shape = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(BpRadius.md),
    );
    final base = TextTheme(
      displaySmall: TextStyle(
        color: colors.text,
        fontSize: 32,
        height: 1.12,
        fontWeight: FontWeight.w700,
        letterSpacing: -0.8,
      ),
      headlineMedium: TextStyle(
        color: colors.text,
        fontSize: 28,
        height: 1.15,
        fontWeight: FontWeight.w700,
        letterSpacing: -0.6,
      ),
      headlineSmall: TextStyle(
        color: colors.text,
        fontSize: 24,
        height: 1.2,
        fontWeight: FontWeight.w700,
        letterSpacing: -0.4,
      ),
      titleLarge: TextStyle(
        color: colors.text,
        fontSize: 20,
        height: 1.25,
        fontWeight: FontWeight.w700,
        letterSpacing: -0.2,
      ),
      titleMedium: TextStyle(
        color: colors.text,
        fontSize: 16,
        height: 1.3,
        fontWeight: FontWeight.w600,
      ),
      titleSmall: TextStyle(
        color: colors.text,
        fontSize: 14,
        height: 1.3,
        fontWeight: FontWeight.w600,
      ),
      bodyLarge: TextStyle(color: colors.text, fontSize: 16, height: 1.5),
      bodyMedium: TextStyle(color: colors.text, fontSize: 14, height: 1.5),
      bodySmall: TextStyle(color: colors.muted, fontSize: 12.5, height: 1.45),
      labelLarge: TextStyle(
        fontSize: 14,
        fontWeight: FontWeight.w600,
        letterSpacing: 0.1,
      ),
      labelMedium: TextStyle(
        color: colors.muted,
        fontSize: 12,
        fontWeight: FontWeight.w600,
        letterSpacing: 0.3,
      ),
      labelSmall: TextStyle(
        color: colors.muted,
        fontSize: 11,
        fontWeight: FontWeight.w700,
        letterSpacing: 1.1,
      ),
    );
    // Merge with the platform typography so component styles (buttons, app bar) carry the platform font family.
    final text = ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      textTheme: base,
    ).textTheme;
    final buttonShape = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(BpRadius.sm),
    );
    return ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      scaffoldBackgroundColor: colors.canvas,
      textTheme: text,
      visualDensity: VisualDensity.standard,
      materialTapTargetSize: MaterialTapTargetSize.padded,
      appBarTheme:
          const AppBarTheme(
            backgroundColor: BpColors.brand,
            foregroundColor: Colors.white,
            surfaceTintColor: Colors.transparent,
            centerTitle: false,
            elevation: 0,
          ).copyWith(
            titleTextStyle: text.titleMedium?.copyWith(
              color: Colors.white,
              fontSize: 18,
              fontWeight: FontWeight.w700,
              letterSpacing: -0.2,
            ),
          ),
      cardTheme: CardThemeData(
        color: colors.surface,
        surfaceTintColor: Colors.transparent,
        elevation: 0,
        margin: const EdgeInsets.only(bottom: BpSpace.md),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(BpRadius.lg),
          side: BorderSide(color: colors.outline),
        ),
      ),
      listTileTheme: ListTileThemeData(
        shape: shape,
        iconColor: colors.secondary,
        titleTextStyle: text.titleSmall,
        subtitleTextStyle: text.bodySmall,
        minVerticalPadding: 10,
      ),
      dividerTheme: DividerThemeData(color: colors.outline, space: 1),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: colors.surface,
        contentPadding: const EdgeInsets.symmetric(
          horizontal: 14,
          vertical: 14,
        ),
        labelStyle: TextStyle(color: colors.muted),
        floatingLabelStyle: TextStyle(
          color: colors.secondary,
          fontWeight: FontWeight.w600,
        ),
        border: OutlineInputBorder(
          borderRadius: BorderRadius.circular(BpRadius.sm),
          borderSide: BorderSide(color: colors.outline),
        ),
        enabledBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(BpRadius.sm),
          borderSide: BorderSide(color: colors.outline),
        ),
        focusedBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(BpRadius.sm),
          borderSide: BorderSide(color: colors.primary, width: 1.6),
        ),
        errorBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(BpRadius.sm),
          borderSide: BorderSide(color: colors.error),
        ),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: colors.primary,
          foregroundColor: colors.onPrimary,
          disabledBackgroundColor: colors.surfaceSubtle,
          minimumSize: const Size(48, 48),
          padding: const EdgeInsets.symmetric(horizontal: 18),
          shape: buttonShape,
          textStyle: text.labelLarge,
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          foregroundColor: colors.primary,
          minimumSize: const Size(48, 48),
          padding: const EdgeInsets.symmetric(horizontal: 16),
          side: BorderSide(color: colors.outline),
          backgroundColor: colors.surface,
          shape: buttonShape,
          textStyle: text.labelLarge,
        ),
      ),
      textButtonTheme: TextButtonThemeData(
        style: TextButton.styleFrom(
          foregroundColor: colors.secondary,
          minimumSize: const Size(48, 48),
          shape: buttonShape,
          textStyle: text.labelLarge,
        ),
      ),
      iconButtonTheme: IconButtonThemeData(
        style: IconButton.styleFrom(minimumSize: const Size(48, 48)),
      ),
      chipTheme: ChipThemeData(
        backgroundColor: colors.surfaceSubtle,
        selectedColor: colors.primary,
        secondarySelectedColor: colors.primary,
        labelStyle: text.labelLarge?.copyWith(color: colors.text, fontSize: 13),
        secondaryLabelStyle: text.labelLarge?.copyWith(
          color: colors.onPrimary,
          fontSize: 13,
        ),
        checkmarkColor: colors.onPrimary,
        side: BorderSide(color: colors.outline),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(BpRadius.full),
        ),
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: colors.surface,
        surfaceTintColor: Colors.transparent,
        indicatorColor: colors.accentContainer,
        height: 68,
        elevation: 0,
        labelTextStyle: WidgetStateProperty.resolveWith(
          (states) => text.labelMedium?.copyWith(
            fontSize: 12,
            fontWeight: states.contains(WidgetState.selected)
                ? FontWeight.w700
                : FontWeight.w500,
            color: states.contains(WidgetState.selected)
                ? (brightness == Brightness.light
                      ? colors.primary
                      : colors.accentText)
                : colors.muted,
          ),
        ),
        iconTheme: WidgetStateProperty.resolveWith(
          (states) => IconThemeData(
            color: states.contains(WidgetState.selected)
                ? (brightness == Brightness.light
                      ? colors.primary
                      : colors.accentText)
                : colors.muted,
          ),
        ),
      ),
      dialogTheme: DialogThemeData(
        backgroundColor: colors.surface,
        surfaceTintColor: Colors.transparent,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(BpRadius.lg),
        ),
        titleTextStyle: text.titleLarge,
      ),
      bottomSheetTheme: BottomSheetThemeData(
        backgroundColor: colors.surface,
        surfaceTintColor: Colors.transparent,
        showDragHandle: true,
        shape: const RoundedRectangleBorder(
          borderRadius: BorderRadius.vertical(
            top: Radius.circular(BpRadius.lg),
          ),
        ),
      ),
      snackBarTheme: SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        backgroundColor: BpColors.brand,
        contentTextStyle: const TextStyle(color: Colors.white),
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(BpRadius.md),
        ),
      ),
      progressIndicatorTheme: ProgressIndicatorThemeData(
        color: colors.secondary,
        linearTrackColor: colors.surfaceSubtle,
      ),
      segmentedButtonTheme: SegmentedButtonThemeData(
        style: SegmentedButton.styleFrom(
          selectedBackgroundColor: colors.primary,
          selectedForegroundColor: colors.onPrimary,
          side: BorderSide(color: colors.outline),
        ),
      ),
      checkboxTheme: CheckboxThemeData(
        checkColor: WidgetStatePropertyAll(colors.onPrimary),
        fillColor: WidgetStateProperty.resolveWith(
          (states) =>
              states.contains(WidgetState.selected) ? colors.primary : null,
        ),
      ),
      switchTheme: SwitchThemeData(
        thumbColor: WidgetStateProperty.resolveWith(
          (states) =>
              states.contains(WidgetState.selected) ? BpColors.accent : null,
        ),
        trackColor: WidgetStateProperty.resolveWith(
          (states) =>
              states.contains(WidgetState.selected) ? colors.primary : null,
        ),
      ),
      pageTransitionsTheme: const PageTransitionsTheme(),
    );
  }
}
