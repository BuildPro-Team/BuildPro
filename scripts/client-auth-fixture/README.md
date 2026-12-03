# Native Supplier Catalog acceptance

Run the Supplier suite from the head of [Flutter PR #57](https://github.com/BuildPro-Team/BuildPro/pull/57) in an isolated Linux GitHub Actions job. Use the same PostgreSQL service and emulator setup as the existing Material Catalog Android job in [CI](../../.github/workflows/ci.yml). Start a fresh fixture for each Supplier run because the test creates profiles and a retained listing.

1. Use the workflow's Flutter 3.47.7 and .NET 10 toolchains. Install Android Platform-Tools, Emulator, the `system-images;android-35;google_apis;x86_64` image, `platforms;android-36`, `build-tools;36.0.0`, and `ndk;28.2.13676358`. Install Android command-line tools if using `sdkmanager` and `avdmanager`. The host needs KVM access, and `emulator-5554` must be online, fully booted, and running API 35.
2. Use a fresh `postgres:18` service with database `buildpro_test_clients18`, owner `buildpro_test`, and host port `127.0.0.1:55418`. Pass the job service ID to `start.py` as `BUILDPRO_POSTGRES_SERVICE_ID`, using the existing CI step. The script verifies the fixture, creates synthetic users and a disposable CA, checks the server certificate for `10.0.2.2`, and writes private Dart defines.
3. From the checkout root, run the following command with the emulator running. The runner requires a completed Flutter test and a zero exit status.

   ```sh
   BUILDPRO_ANDROID_SUITE=supplier \
   BUILDPRO_E2E_DEFINES="$RUNNER_TEMP/buildpro-clients18/defines.json" \
   python3 -B scripts/client-auth-fixture/run_android.py
   ```

4. Run `python3 scripts/client-auth-fixture/stop.py` in the job's always-run cleanup step. Keep the runner's redacted output and record the commit, emulator API, HTTPS and Keystore result in [Issue #33](https://github.com/BuildPro-Team/BuildPro/issues/33).

The native entry point uses Flutter's real Android secure-storage plugin for login, credential restoration and deletion. The host entry point runs the same Supplier API assertions over real HTTPS with an in-memory store. Record host and Android results separately. Keep the disposable CA private to the test client and retain hostname verification. Keep fixture files and APKs out of published artifacts because test builds contain synthetic fixture credentials.
