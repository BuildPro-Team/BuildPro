import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

abstract interface class ThemeStore {
  Future<String?> read();
  Future<void> write(String mode);
}

class DeviceThemeStore implements ThemeStore {
  static const _storage = FlutterSecureStorage();
  static const _key = 'buildpro.theme';

  @override
  Future<String?> read() => _storage.read(key: _key);

  @override
  Future<void> write(String mode) => _storage.write(key: _key, value: mode);
}

class ThemePreference extends ChangeNotifier {
  ThemePreference(this._store);

  final ThemeStore _store;
  ThemeMode _mode = ThemeMode.light;
  bool _selected = false;
  bool _disposed = false;
  Future<void> _writes = Future<void>.value();

  ThemeMode get mode => _mode;

  Future<void> restore() async {
    try {
      final saved = await _store.read();
      if (_disposed || _selected) return;
      _update(switch (saved) {
        'dark' => ThemeMode.dark,
        'system' => ThemeMode.system,
        _ => ThemeMode.light,
      });
    } catch (_) {
      // Keep the default when the OS cannot read local preferences.
    }
  }

  void select(ThemeMode mode) {
    _selected = true;
    _update(mode);
    // Serialize rapid changes so the last choice is also the last stored value.
    _writes = _writes
        .then((_) => _store.write(mode.name))
        .catchError((Object _) {});
    unawaited(_writes);
  }

  void _update(ThemeMode mode) {
    if (_mode == mode) return;
    _mode = mode;
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}

class ThemePreferenceScope extends InheritedNotifier<ThemePreference> {
  const ThemePreferenceScope({
    super.key,
    required ThemePreference preference,
    required super.child,
  }) : super(notifier: preference);

  static ThemePreference? maybeOf(BuildContext context) => context
      .dependOnInheritedWidgetOfExactType<ThemePreferenceScope>()
      ?.notifier;
}
