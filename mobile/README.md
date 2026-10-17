# BuildPro Mobile

Android-first Flutter client foundation for BuildPro. It includes environment-specific API configuration, routing, theme, network/error handling, and a real status request to the shared ASP.NET Core API.

Android Emulator:

```powershell
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5090
```

Physical Android device on the same authorized LAN:

```powershell
flutter run --dart-define=API_BASE_URL=http://YOUR_COMPUTER_LAN_IP:5090
```

For a physical device, bind the API to an appropriate LAN interface only for the test session and allow the API port through the host firewall. Never expose PostgreSQL. Local cleartext HTTP is enabled only in the Android debug manifest; production/shared deployments require HTTPS.

Quality checks:

```powershell
flutter pub get
flutter analyze
flutter test
```
