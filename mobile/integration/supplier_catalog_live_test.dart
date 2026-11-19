import 'dart:convert';
import 'dart:io';

import 'package:buildpro_mobile/features/authentication/application/auth_controller.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_api.dart';
import 'package:buildpro_mobile/features/authentication/data/auth_models.dart';
import 'package:buildpro_mobile/features/authentication/data/authenticated_transport.dart';
import 'package:buildpro_mobile/features/authentication/data/credential_store.dart';
import 'package:buildpro_mobile/features/material_management/data/authenticated_catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/catalog_transport.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_api.dart';
import 'package:buildpro_mobile/features/material_management/data/material_catalog_query.dart';
import 'package:buildpro_mobile/features/supplier_catalog/data/supplier_catalog_api.dart';
import 'package:buildpro_mobile/features/supplier_catalog/data/supplier_input.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/io_client.dart';

class _FixtureStore implements CredentialStore {
  String? _secret;
  @override
  Future<String?> read() async => _secret;
  @override
  Future<void> write(String value) async {
    _secret = value;
  }

  @override
  Future<void> delete() async {
    _secret = null;
  }
}

class _FixtureClient extends http.BaseClient {
  _FixtureClient(String ca)
    : _http = IOClient(
        HttpClient(
          context: SecurityContext(withTrustedRoots: false)
            ..setTrustedCertificates(ca),
        ),
      );
  final IOClient _http;
  int supplierRequests = 0;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    expect(request.url.origin, 'https://127.0.0.1:55518');
    if (request.url.path.startsWith('/api/v1/suppliers')) {
      supplierRequests++;
      expect(
        request.headers['authorization']?.startsWith('Bearer ') == true,
        isTrue,
      );
      expect(request.headers.containsKey('cookie'), isFalse);
      expect(request.headers['cache-control'], 'no-store');
      expect(request.followRedirects, isFalse);
    }
    final response = await _http.send(request);
    if (request.url.path.startsWith('/api/v1/suppliers')) {
      expect(
        response.headers['cache-control']?.contains('no-store') == true,
        isTrue,
      );
    }
    return response;
  }

  @override
  void close() => _http.close();
}

typedef _Session = ({
  AuthController auth,
  SupplierCatalogApi api,
  _FixtureClient client,
  _FixtureStore store,
});

void main() {
  test('host Flutter uses trusted HTTPS bearer for Supplier writes, scope and logout', () async {
    final file = Platform.environment['BUILDPRO_LIVE_FIXTURE_FILE'];
    final ca = Platform.environment['BUILDPRO_LIVE_CA_FILE'];
    if (file == null || ca == null) {
      fail('Set explicit disposable fixture and CA paths.');
    }
    expect((await File(file).stat()).mode & 0x3f, 0);
    final fixture =
        jsonDecode(await File(file).readAsString()) as Map<String, dynamic>;
    expect(fixture['disposableDatabase'], 'buildpro_test_clients18');
    final accounts = fixture['accounts'] as Map<String, dynamic>;

    Future<_Session> session(String type) async {
      final account = accounts[type] as Map<String, dynamic>;
      final email = account['email'] as String;
      final password = account['password'] as String;
      expect(email.endsWith('@buildpro.test') && password.length >= 32, isTrue);
      final client = _FixtureClient(ca);
      final store = _FixtureStore();
      final auth = AuthController(
        MobileAuthApi(baseUrl: 'https://127.0.0.1:55518', client: client),
        store,
      );
      addTearDown(auth.dispose);
      expect(
        await auth.login(email, password),
        isTrue,
        reason: 'Synthetic sign-in failed.',
      );
      return (
        auth: auth,
        api: SupplierCatalogApi(auth.request),
        client: client,
        store: store,
      );
    }

    final owner = await session('supplier');
    final otherOwner = await session('supplierTwo');
    final buyer = await session('procurementOfficer');
    final manager = await session('manager');
    final current =
        await owner.api.profile(RequestCancellation()) ??
        await owner.api.createProfile(
          'Flutter fixture supplier',
          RequestCancellation(),
        );
    final renamed = await owner.api.renameProfile(
      current.resource.name == 'Flutter HTTPS supplier'
          ? 'Flutter HTTPS supplier two'
          : 'Flutter HTTPS supplier',
      current.revision,
      RequestCancellation(),
    );
    await expectLater(
      owner.api.renameProfile(
        'Stale fixture name',
        current.revision,
        RequestCancellation(),
      ),
      throwsA(
        isA<ResourceFailure>().having((error) => error.status, 'status', 412),
      ),
    );
    final active = renamed.resource.active
        ? renamed
        : await owner.api.setActive(
            true,
            renamed.revision,
            RequestCancellation(),
          );
    final catalog = HttpMaterialCatalogApi(
      AuthenticatedCatalogTransport(owner.auth.request),
    );
    final materials = await catalog.getMaterials(
      MaterialQuery(pageSize: 3),
      CatalogCancellationSignal(),
    );
    final id = materials.data.last.materialId;
    final entries = await owner.api.listings(
      SupplierQuery(materialId: id),
      RequestCancellation(),
    );
    final item = entries.data.isEmpty
        ? await owner.api.createListing(id, {
            'supplierProductCode': 'FLUTTER-FIXTURE',
            'availabilityStatus': 'AVAILABLE',
          }, RequestCancellation())
        : await owner.api.listing(
            entries.data.single.id,
            RequestCancellation(),
          );
    final update = await owner.api.editListing(
      item.resource.id,
      {
        'availabilityStatus': item.resource.availability == null
            ? 'UNAVAILABLE'
            : null,
      },
      item,
      RequestCancellation(),
    );
    if (await otherOwner.api.profile(RequestCancellation()) == null) {
      await otherOwner.api.createProfile(
        'Flutter second fixture supplier',
        RequestCancellation(),
      );
    }
    await expectLater(
      otherOwner.api.listing(item.resource.id, RequestCancellation()),
      throwsA(
        isA<ResourceFailure>().having((error) => error.status, 'status', 404),
      ),
    );
    await expectLater(
      manager.api.directory(const SupplierQuery(), RequestCancellation()),
      throwsA(
        isA<ResourceFailure>().having((error) => error.status, 'status', 403),
      ),
    );

    final visible = await buyer.api.buyerMaterials(
      active.resource.id,
      SupplierQuery(materialId: id),
      RequestCancellation(),
    );
    expect(visible.data.single.availability, update.resource.availability);
    final inactive = await owner.api.setActive(
      false,
      active.revision,
      RequestCancellation(),
    );
    await expectLater(
      buyer.api.buyerProfile(active.resource.id, RequestCancellation()),
      throwsA(
        isA<ResourceFailure>().having((error) => error.status, 'status', 404),
      ),
    );
    expect(
      (await owner.api.listings(
        SupplierQuery(materialId: id),
        RequestCancellation(),
      )).data.single.id,
      item.resource.id,
    );
    expect(
      (await owner.api.setActive(
        true,
        inactive.revision,
        RequestCancellation(),
      )).resource.active,
      isTrue,
    );
    final secret = await owner.store.read();
    expect(secret != null, isTrue);
    await owner.auth.logout();
    expect(await owner.store.read(), isNull);
    final replay = MobileAuthApi(
      baseUrl: 'https://127.0.0.1:55518',
      client: _FixtureClient(ca),
    );
    addTearDown(replay.close);
    await expectLater(
      replay.me(secret!),
      throwsA(
        isA<AuthFailure>().having((error) => error.status, 'status', 401),
      ),
    );
    expect(owner.client.supplierRequests > 5, isTrue);
  });
}
