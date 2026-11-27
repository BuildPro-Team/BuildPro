import 'dart:async';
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
import 'package:buildpro_mobile/features/supplier_catalog/data/supplier_models.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/io_client.dart';

typedef SupplierFixtureAccount = ({String email, String password});

const supplierFixtureRoles = [
  'supplier',
  'supplierTwo',
  'procurementOfficer',
  'manager',
];

Future<void> verifySupplierCatalog({
  required String origin,
  required List<int> ca,
  required Map<String, SupplierFixtureAccount> accounts,
  required CredentialStore Function(String namespace) openStore,
}) async {
  final identities = supplierFixtureRoles
      .map((role) => accounts[role]!)
      .toList();
  expect(
    identities.every(
          (account) =>
              RegExp(r'^[a-z0-9._+\-]+@buildpro\.test$')
                  .hasMatch(account.email) &&
              RegExp(r'^[A-Za-z0-9_-]{32,1024}$').hasMatch(account.password),
        ) &&
        identities.map((account) => account.email).toSet().length ==
            identities.length &&
        identities.map((account) => account.password).toSet().length ==
            identities.length,
    isTrue,
    reason: 'Expected distinct synthetic Supplier fixture accounts.',
  );

  final sessions = <_Session>{};
  final context = SecurityContext(withTrustedRoots: false)
    ..setTrustedCertificatesBytes(ca);
  _Session open(String namespace) {
    final session = _Session(origin, context, openStore(namespace));
    sessions.add(session);
    return session;
  }

  Future<void> login(_Session session, String role) async {
    final account = accounts[role]!;
    expect(
      await session.auth.login(account.email, account.password),
      isTrue,
      reason: 'Synthetic sign-in failed for the $role role.',
    );
    expect(session.auth.status, AuthStatus.authenticated);
  }

  Future<_Session> signIn(String role) async {
    final session = open(role);
    await login(session, role);
    return session;
  }

  final first = open('supplier');
  try {
    await first.auth.restore();
    expect(first.auth.status, AuthStatus.anonymous);
    await login(first, 'supplier');
    final subject = first.auth.current!.id;
    final ownerOrganization = first.auth.current!.organizationId;
    final issued = await first.store.read();
    expect(issued != null, isTrue, reason: 'Credential was not persisted.');

    // A fresh controller and storage adapter must restore the same session.
    sessions.remove(first);
    first.auth.dispose();
    final owner = open('supplier');
    await owner.auth.restore();
    expect(owner.auth.status, AuthStatus.authenticated);
    expect(owner.auth.current?.id, subject);
    expect(await owner.store.read() == issued, isTrue);

    final other = await signIn('supplierTwo');
    final buyer = await signIn('procurementOfficer');
    final manager = await signIn('manager');
    expect(ownerOrganization, isNotNull);
    expect(other.auth.current!.organizationId, isNot(ownerOrganization));
    expect(buyer.auth.current!.organizationId, isNot(ownerOrganization));

    expect(
      await owner.api.profile(RequestCancellation()),
      isNull,
      reason: 'Supplier acceptance requires a fresh fixture.',
    );
    final created = await owner.api.createProfile(
      'Native Fixture Original',
      RequestCancellation(),
    );
    expect(created.resource.active, isTrue);
    final current = (await owner.api.profile(RequestCancellation()))!;
    expect(current.revision.etag, created.revision.etag);

    final renamed = await owner.api.renameProfile(
      'Native Fixture Alpha',
      current.revision,
      RequestCancellation(),
    );
    _expectPatch(owner, '/api/v1/suppliers/me', current.revision);
    expect(renamed.resource.name, 'Native Fixture Alpha');
    expect(renamed.revision.etag, isNot(current.revision.etag));
    await expectLater(
      owner.api.renameProfile(
        'Stale fixture name',
        current.revision,
        RequestCancellation(),
      ),
      throwsA(_failure(412, 'SUPPLIER_VERSION_CONFLICT')),
    );
    _expectPatch(owner, '/api/v1/suppliers/me', current.revision);

    final second = await other.api.createProfile(
      'Native Fixture Beta',
      RequestCancellation(),
    );
    expect(second.resource.id, isNot(renamed.resource.id));

    final materialCatalog = HttpMaterialCatalogApi(
      AuthenticatedCatalogTransport(owner.auth.request),
    );
    final material = (await materialCatalog.getMaterials(
      MaterialQuery(pageSize: 1),
      CatalogCancellationSignal(),
    )).data.single;
    final createdListing = await owner.api.createListing(material.materialId, {
      'supplierProductCode': 'NATIVE-ONLY-SKU',
      'productDescription': 'Private fixture description',
      'availabilityStatus': 'AVAILABLE',
    }, RequestCancellation());
    expect(
      createdListing.resource.availability,
      SupplierAvailability.available,
    );
    final id = createdListing.resource.id;
    final listing = await owner.api.listing(id, RequestCancellation());
    expect(listing.revision.etag, createdListing.revision.etag);
    final edited = await owner.api.editListing(
      id,
      {
        'availabilityStatus': null,
        'productDescription': 'Edited private fixture description',
      },
      listing,
      RequestCancellation(),
    );
    _expectPatch(owner, '/api/v1/suppliers/me/materials/$id', listing.revision);
    expect(owner.client.lastMutation?.setsNullAvailability, isTrue);
    expect(edited.resource.availability, isNull);
    expect(edited.resource.sku, 'NATIVE-ONLY-SKU');
    expect(edited.resource.description, 'Edited private fixture description');
    expect(edited.revision.etag, isNot(listing.revision.etag));
    await expectLater(
      owner.api.editListing(
        id,
        {'availabilityStatus': 'UNAVAILABLE'},
        listing,
        RequestCancellation(),
      ),
      throwsA(_failure(412, 'SUPPLIER_VERSION_CONFLICT')),
    );
    await expectLater(
      other.api.listing(id, RequestCancellation()),
      throwsA(_failure(404, 'RESOURCE_NOT_FOUND')),
    );
    await expectLater(
      other.api.editListing(
        id,
        {'availabilityStatus': 'UNAVAILABLE'},
        edited,
        RequestCancellation(),
      ),
      throwsA(_failure(404, 'RESOURCE_NOT_FOUND')),
    );
    await expectLater(
      manager.api.directory(const SupplierQuery(), RequestCancellation()),
      throwsA(_failure(403)),
    );
    await expectLater(
      buyer.api.profile(RequestCancellation()),
      throwsA(_failure(403)),
    );
    await expectLater(
      owner.api.directory(const SupplierQuery(), RequestCancellation()),
      throwsA(_failure(403)),
    );

    const directory = SupplierQuery(search: 'native fixture', pageSize: 1);
    final firstPage = await buyer.api.directory(
      directory,
      RequestCancellation(),
    );
    final secondPage = await buyer.api.directory(
      directory.withPage(2),
      RequestCancellation(),
    );
    expect(firstPage.page.totalItems, 2);
    expect(firstPage.page.totalPages, 2);
    expect(firstPage.page.number, 1);
    expect(firstPage.data.single.id, renamed.resource.id);
    expect(secondPage.page.number, 2);
    expect(secondPage.data.single.id, second.resource.id);

    final unspecified = SupplierQuery(
      materialId: material.materialId,
      categoryId: material.materialCategoryId,
      availability: 'UNSPECIFIED',
    );
    final filtered = await buyer.api.directory(
      unspecified,
      RequestCancellation(),
    );
    expect(filtered.page.totalItems, 1);
    expect(filtered.data.single.id, renamed.resource.id);
    final available = await buyer.api.directory(
      SupplierQuery(materialId: material.materialId, availability: 'AVAILABLE'),
      RequestCancellation(),
    );
    expect(available.data, isEmpty);
    final direct = await buyer.api.buyerProfile(
      renamed.resource.id,
      RequestCancellation(),
    );
    expect(direct.name, renamed.resource.name);
    final visible = await buyer.api.buyerMaterials(
      renamed.resource.id,
      unspecified,
      RequestCancellation(),
    );
    expect(visible.data.single.materialId, material.materialId);
    expect(visible.data.single.availability, isNull);

    final inactive = await owner.api.setActive(
      false,
      renamed.revision,
      RequestCancellation(),
    );
    _expectLifecycle(owner, 'deactivate', renamed.revision);
    expect(inactive.resource.active, isFalse);
    await expectLater(
      owner.api.setActive(false, renamed.revision, RequestCancellation()),
      throwsA(_failure(409, 'SUPPLIER_VERSION_CONFLICT')),
    );
    await expectLater(
      buyer.api.buyerProfile(renamed.resource.id, RequestCancellation()),
      throwsA(_failure(404, 'RESOURCE_NOT_FOUND')),
    );
    final hidden = await buyer.api.directory(
      unspecified,
      RequestCancellation(),
    );
    expect(hidden.page.totalItems, 0);
    expect(
      (await owner.api.listing(id, RequestCancellation())).revision.etag,
      edited.revision.etag,
    );
    await expectLater(
      owner.api.editListing(
        id,
        {'availabilityStatus': 'UNAVAILABLE'},
        edited,
        RequestCancellation(),
      ),
      throwsA(_failure(409, 'SUPPLIER_INACTIVE')),
    );
    final reactivated = await owner.api.setActive(
      true,
      inactive.revision,
      RequestCancellation(),
    );
    _expectLifecycle(owner, 'activate', inactive.revision);
    expect(reactivated.resource.active, isTrue);
    final retained = await buyer.api.buyerMaterials(
      renamed.resource.id,
      unspecified,
      RequestCancellation(),
    );
    expect(retained.data.single.materialId, material.materialId);
    expect(retained.data.single.availability, isNull);

    final explicit = RequestCancellation();
    await _expectLateResponseDiscarded(
      owner,
      explicit,
      () async => explicit.cancel(),
    );
    expect(owner.auth.current?.id, subject);
    await _expectLateResponseDiscarded(owner, RequestCancellation(), () async {
      await owner.auth.logout();
      expect(await owner.store.read() == null, isTrue);
      expect(owner.auth.remoteLogoutUnconfirmed, isFalse);
      final replay = MobileAuthApi(
        baseUrl: origin,
        client: _FixtureClient(origin, context),
      );
      try {
        await expectLater(
          replay.me(issued!),
          throwsA(
            isA<AuthFailure>().having(
              (failure) => failure.status,
              'status',
              401,
            ),
          ),
        );
      } finally {
        replay.close();
      }
      await login(owner, 'procurementOfficer');
    });
    expect(owner.auth.current!.id, buyer.auth.current!.id);
    expect(owner.auth.current!.id, isNot(subject));
    final switched = await owner.api.directory(
      unspecified,
      RequestCancellation(),
    );
    expect(switched.data.single.id, reactivated.resource.id);
    await expectLater(
      owner.api.profile(RequestCancellation()),
      throwsA(_failure(403)),
    );
  } finally {
    for (final session in sessions) {
      try {
        await session.auth.logout();
      } finally {
        session.auth.dispose();
      }
    }
  }
}

Matcher _failure(int status, [String? code]) {
  final error = isA<ResourceFailure>().having(
    (failure) => failure.status,
    'status',
    status,
  );
  return code == null
      ? error
      : error.having((failure) => failure.code, 'code', code);
}

void _expectPatch(_Session owner, String path, SupplierRevision revision) {
  final mutation = owner.client.lastMutation!;
  expect(mutation.path, path);
  expect(mutation.method, 'PATCH');
  expect(mutation.ifMatch, matches(r'^"sc-v1\.[A-Za-z0-9_-]{43}"$'));
  expect(mutation.ifMatch, revision.etag);
}

void _expectLifecycle(
  _Session owner,
  String action,
  SupplierRevision revision,
) {
  final mutation = owner.client.lastMutation!;
  expect(mutation.path, '/api/v1/suppliers/me/$action');
  expect(mutation.method, 'POST');
  expect(mutation.ifMatch, isNull);
  expect(mutation.parent, matches(r'^sc-v1\.[A-Za-z0-9_-]{43}$'));
  expect('"${mutation.parent}"', revision.etag);
}

Future<void> _expectLateResponseDiscarded(
  _Session owner,
  RequestCancellation cancel,
  Future<void> Function() invalidate,
) async {
  final gate = _ResponseGate();
  owner.client.gate = gate;
  final prediction = expectLater(
    owner.api.profile(cancel),
    throwsA(isA<RequestCancelled>()),
  );
  try {
    await gate.arrived.future.timeout(const Duration(seconds: 8));
    await invalidate();
  } finally {
    gate.release.complete();
    await prediction;
  }
}

final class _Session {
  _Session(String origin, SecurityContext context, this.store)
    : client = _FixtureClient(origin, context) {
    auth = AuthController(
      MobileAuthApi(baseUrl: origin, client: client),
      store,
    );
    api = SupplierCatalogApi(auth.request);
  }

  final CredentialStore store;
  final _FixtureClient client;
  late final AuthController auth;
  late final SupplierCatalogApi api;
}

final class _ResponseGate {
  final arrived = Completer<void>();
  final release = Completer<void>();
}

// Observe wire semantics without recording Authorization, credentials or bodies.
final class _FixtureClient extends http.BaseClient {
  _FixtureClient(this.origin, SecurityContext context)
    : _http = IOClient(HttpClient(context: context));

  final IOClient _http;
  final String origin;
  _ResponseGate? gate;
  ({
    String path,
    String method,
    String? ifMatch,
    Object? parent,
    bool setsNullAvailability,
  })?
  lastMutation;

  @override
  Future<http.StreamedResponse> send(http.BaseRequest request) async {
    expect(request.url.origin, origin);
    expect(request.followRedirects, isFalse);
    expect(request.headers.containsKey('cookie'), isFalse);
    final path = request.url.path;
    final supplier = path.startsWith('/api/v1/suppliers');
    if (path == '/api/v1/auth/mobile/login') {
      expect(request.method, 'POST');
      expect(request.headers.containsKey('authorization'), isFalse);
    } else {
      expect(
        request.headers['authorization']?.startsWith('Bearer ') == true,
        isTrue,
      );
    }
    if (supplier) {
      expect(request.headers['cache-control'], 'no-store');
      if (request is http.Request && request.method != 'GET') {
        final data = jsonDecode(request.body) as Map<String, dynamic>;
        lastMutation = (
          path: path,
          method: request.method,
          ifMatch: request.headers['if-match'],
          parent: data['expectedSupplierRevision'],
          setsNullAvailability:
              data.containsKey('availabilityStatus') &&
              data['availabilityStatus'] == null,
        );
      }
    }
    final held = request.method == 'GET' && path == '/api/v1/suppliers/me'
        ? gate
        : null;
    if (held != null) gate = null;
    final response = await _http.send(request);
    if (supplier) {
      expect(
        response.headers['cache-control']?.contains('no-store') == true,
        isTrue,
      );
    }
    if (held != null) {
      // Buffer a real successful response before testing cancellation and session changes.
      final bytes = await response.stream.toBytes();
      expect(response.statusCode, 200);
      held.arrived.complete();
      await held.release.future;
      return http.StreamedResponse(
        Stream.value(bytes),
        response.statusCode,
        headers: response.headers,
      );
    }
    return response;
  }

  @override
  void close() => _http.close();
}
