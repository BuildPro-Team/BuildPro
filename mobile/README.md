# BuildPro Mobile

Android-first Flutter Authentication, Account, Project Management and Material Catalog client. One root AuthController owns trusted HTTPS opaque bearer transport and origin-bound Android protected storage; private navigation/data is discarded across session changes. See the [Flutter Project Knowledge Pack](../docs/implementation/PROJECT_MANAGEMENT_FLUTTER.md), [Flutter Material Catalog Knowledge Pack](../docs/implementation/MATERIAL_CATALOG_FLUTTER.md) and [Authentication evidence](../docs/implementation/AUTHENTICATION_CLIENTS.md).

Configure an authorized HTTPS API origin trusted by the Android runtime:

```sh
flutter run --dart-define=API_BASE_URL=https://api.example.test
```

Replace the example with the actual trusted origin. Android Emulator reaches a host listener through 10.0.2.2; its certificate must verify that hostname/IP and chain. Do not disable TLS, send credentials to the legacy public-health HTTP default or expose PostgreSQL. Native tests inject a disposable CA only into their test HTTP client; release code never imports test roots/credentials.

Pinned Flutter 3.47.7 / Dart 3.13.5 checks:

```sh
flutter pub get
dart format --output=none --set-exit-if-changed .
flutter analyze
flutter test
```

The CI Mobile jobs separately verify native secure storage, Authentication, Project workflows and Material Catalog workflows over real HTTPS/PostgreSQL on Android API 35. Widget tests are not native proof. The Catalog client supports SEC-08 browsing plus Procurement Officer create/edit with ETag/If-Match; it does not implement DELETE or SupplierMaterial. Task/procurement screens, offline synchronization and iOS delivery remain outside the current implementation. Manual physical-device UX verification is not claimed by automated CI.

## Host screenshot review

The opt-in widget harness produces English and Arabic review screenshots using
synthetic data. Use the pinned Flutter SDK above and a fresh output directory
outside the checkout. The captures and Latin-text audit are local review
artifacts. Automated Android tests and widget assertions provide separate
verification.

- Set `BP_FONT_DIR` to `bin/cache/artifacts/material_fonts` inside the pinned
  Flutter SDK. It supplies the three Roboto weights and Material Icons used
  by the harness.
- Set `BP_ARABIC_FONT` to the
  [pinned Noto Sans Arabic TTF](https://raw.githubusercontent.com/google/fonts/e5ee31305efa101c2cae65f44d9642df2c8f0b4d/ofl/notosansarabic/NotoSansArabic%5Bwdth%2Cwght%5D.ttf).
  The SHA-256 is `63111b5b2e074dd48cc67692e0a2726d86ee94c1c37fe8598257b7b4e87e869e`.
  See the [SIL Open Font License](https://github.com/google/fonts/blob/e5ee31305efa101c2cae65f44d9642df2c8f0b4d/ofl/notosansarabic/OFL.txt).
  Keep the downloaded font outside the repository.
- Set `BP_SCREENSHOT_DIR` to the output directory and run
  `flutter test test/screenshots/screens_capture_test.dart` from `mobile/`.
  The harness creates the directory and replaces its `latin-text-audit.txt`
  on each run. Leave `BP_SCREENSHOT_DIR` unset for ordinary widget tests.

Use the same host OS and pinned SDK for visual comparisons. Android renderings
and renderings from other host platforms can differ.

## Android release signing

Local launches use the standard debug build. To sign a distributable release, configure a dedicated owner-managed keystore through the ignored `android/key.properties` file with `storeFile` (absolute or relative to `android`), `storePassword`, `keyAlias`, and `keyPassword`. Release builds without that configuration produce unsigned artifacts. Keep the properties file and keystore private, and verify the release signing certificate before distribution. [Flutter Android signing documentation](https://docs.flutter.dev/deployment/android)
