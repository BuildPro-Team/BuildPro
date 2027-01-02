import 'package:flutter/material.dart';

/// BuildPro architectural design tokens shared by the theme and the widget kit.
/// Feature screens read colors through the theme or these tokens, never as literals.
class BpColors {
  static const brand = Color(0xFF132C28);
  static const brandSecondary = Color(0xFF25473E);
  static const accent = Color(0xFFE6AE55);
  static const onBrandMuted = Color(0xFFC9D6D1);

  const BpColors._({
    this.primary = brand,
    this.onPrimary = Colors.white,
    this.secondary = brandSecondary,
    this.canvas = const Color(0xFFF4F5F2),
    this.surface = Colors.white,
    this.surfaceSubtle = const Color(0xFFEEF0EB),
    this.text = const Color(0xFF172B26),
    this.muted = const Color(0xFF55635E),
    this.outline = const Color(0xFFD9DED8),
    this.success = const Color(0xFF1E6B4B),
    this.successContainer = const Color(0xFFDDEFE5),
    this.warning = const Color(0xFF9D6E19),
    this.warningContainer = const Color(0xFFFBEFD6),
    this.error = const Color(0xFFBA1A1A),
    this.errorContainer = const Color(0xFFFFDAD6),
    this.infoContainer = const Color(0xFFE3ECE8),
    this.accentText = const Color(0xFF6E4A0E),
    this.accentContainer = const Color(0xFFF8E6C4),
  });

  static const light = BpColors._();
  static const dark = BpColors._(
    primary: Color(0xFFAED8C8),
    onPrimary: brand,
    secondary: Color(0xFFADDAC9),
    canvas: Color(0xFF111B18),
    surface: Color(0xFF1A2723),
    surfaceSubtle: Color(0xFF23322E),
    text: Color(0xFFE5EEE9),
    muted: Color(0xFFADBBB5),
    outline: Color(0xFF4E625A),
    success: Color(0xFF8ED4AA),
    successContainer: Color(0xFF233B2E),
    warning: Color(0xFFF1C477),
    warningContainer: Color(0xFF43341F),
    error: Color(0xFFFFB4A9),
    errorContainer: Color(0xFF482925),
    infoContainer: Color(0xFF243B36),
    accentText: Color(0xFFFFE4BD),
    accentContainer: Color(0xFF45341E),
  );

  final Color primary,
      onPrimary,
      secondary,
      canvas,
      surface,
      surfaceSubtle,
      text,
      muted,
      outline,
      success,
      successContainer,
      warning,
      warningContainer,
      error,
      errorContainer,
      infoContainer,
      accentText,
      accentContainer;
}

extension BpThemeColors on BuildContext {
  BpColors get bpColors => Theme.of(this).brightness == Brightness.dark
      ? BpColors.dark
      : BpColors.light;
}

class BpSpace {
  const BpSpace._();
  static const xs = 4.0;
  static const sm = 8.0;
  static const md = 12.0;
  static const lg = 16.0;
  static const xl = 20.0;
  static const xxl = 28.0;
}

class BpRadius {
  const BpRadius._();
  static const sm = 6.0;
  static const md = 10.0;
  static const lg = 16.0;
  static const full = 999.0;
}

/// Semantic tones used by status pills, notices and metric highlights.
enum BpTone { neutral, success, warning, error, info, accent }

extension BpToneColors on BpTone {
  Color foreground(BpColors colors) => switch (this) {
    BpTone.neutral => colors.muted,
    BpTone.success => colors.success,
    BpTone.warning => colors.warning,
    BpTone.error => colors.error,
    BpTone.info => colors.secondary,
    BpTone.accent => colors.accentText,
  };
  Color background(BpColors colors) => switch (this) {
    BpTone.neutral => colors.surfaceSubtle,
    BpTone.success => colors.successContainer,
    BpTone.warning => colors.warningContainer,
    BpTone.error => colors.errorContainer,
    BpTone.info => colors.infoContainer,
    BpTone.accent => colors.accentContainer,
  };
}
