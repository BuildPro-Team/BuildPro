import 'dart:async';

import 'package:flutter/widgets.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'strings_ar.dart';

/// Interface languages supported by the mobile app. Arabic switches the whole app to right-to-left.
const supportedAppLocales = [Locale('en'), Locale('ar')];

/// Stores the chosen interface language. Only the two-letter language code is stored; it is not sensitive, but the
/// existing secure storage is the app's only local persistence, so no new storage dependency is introduced.
abstract interface class LanguageStore {
  Future<String?> read();
  Future<void> write(String code);
}

class DeviceLanguageStore implements LanguageStore {
  DeviceLanguageStore([FlutterSecureStorage? storage])
    : _storage = storage ?? const FlutterSecureStorage();
  final FlutterSecureStorage _storage;
  static const _key = 'buildpro.language';
  @override
  Future<String?> read() => _storage.read(key: _key);
  @override
  Future<void> write(String code) => _storage.write(key: _key, value: code);
}

/// Current interface language. `null` follows the device language (Arabic devices get Arabic, others English).
class LanguageController extends ChangeNotifier {
  LanguageController(this._store);
  final LanguageStore _store;
  Locale? _locale;
  bool _selected = false;
  bool _disposed = false;
  Future<void> _writes = Future<void>.value();
  Locale? get locale => _locale;

  Future<void> restore() async {
    try {
      final code = await _store.read();
      if (_disposed || _selected) return;
      if (code == 'en' || code == 'ar') {
        _locale = Locale(code!);
        notifyListeners();
      }
    } catch (_) {
      // Preference storage is optional; the device language is used when it cannot be read.
    }
  }

  void select(Locale locale) {
    _selected = true;
    if (_locale == locale) return;
    _locale = locale;
    notifyListeners();
    _writes = _writes
        .then((_) => _store.write(locale.languageCode))
        .catchError((Object _) {});
    unawaited(_writes);
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}

/// Resolves the device locale to a supported interface language.
Locale resolveAppLocale(Locale? device, Iterable<Locale> supported) =>
    device?.languageCode == 'ar' ? const Locale('ar') : const Locale('en');

/// Makes the language controller available to the language selector.
class LanguageScope extends InheritedNotifier<LanguageController> {
  const LanguageScope({
    super.key,
    required LanguageController controller,
    required super.child,
  }) : super(notifier: controller);
  static LanguageController? maybeOf(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<LanguageScope>()?.notifier;
}

extension BpTranslate on BuildContext {
  bool get isArabic => Localizations.maybeLocaleOf(this)?.languageCode == 'ar';

  /// Interface text in the current language. Keys are the English text; unknown keys fall back to English.
  /// `{name}` placeholders are filled after lookup, so user and server values are never translated.
  String tr(String english, [Map<String, Object?> params = const {}]) {
    var text = isArabic ? (arabicStrings[english] ?? english) : english;
    params.forEach((key, value) => text = text.replaceAll('{$key}', '$value'));
    return text;
  }
}
