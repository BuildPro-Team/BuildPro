import '../../images/record_image.dart';

import 'dart:async';

import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../material_management/data/material_catalog_api.dart';
import '../../material_management/data/material_catalog_models.dart';
import '../../project_management/presentation/project_controls.dart';
import '../application/supplier_task.dart';
import '../data/supplier_catalog_api.dart';
import '../data/supplier_input.dart';
import '../data/supplier_models.dart';
import 'supplier_controls.dart';
import 'supplier_listing_editor.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/widgets/bp_status.dart';
import '../../../core/l10n/app_language.dart';

class SupplierOwnerScreen extends StatefulWidget {
  const SupplierOwnerScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.catalog,
  });
  final AuthController auth;
  final SupplierCatalogApi api;
  final MaterialCatalogApi catalog;

  @override
  State<SupplierOwnerScreen> createState() => _SupplierOwnerScreenState();
}

class _SupplierOwnerScreenState extends State<SupplierOwnerScreen> {
  final _name = TextEditingController();
  final _profileRead = SupplierTask<VersionedSupplier<OwnSupplier>?>();
  final _write = SupplierTask<VersionedSupplier<OwnSupplier>>();
  VersionedSupplier<OwnSupplier>? _profile;
  bool _ready = false;
  bool _dirty = false;
  bool _needsRefresh = false;
  String? _notice;
  int _refreshListings = 0;

  @override
  void initState() {
    super.initState();
    _loadProfile();
  }

  void _install(
    VersionedSupplier<OwnSupplier>? profile, {
    String? notice,
    bool preserve = true,
  }) {
    if (!mounted) return;
    if (!preserve || !_dirty) {
      _dirty = false;
      _name.text = profile?.resource.name ?? '';
    }
    setState(() {
      _profile = profile;
      _ready = true;
      _needsRefresh = false;
      _notice = notice;
    });
  }

  void _loadProfile() {
    unawaited(
      _profileRead.run(
        widget.api.profile,
        onSuccess: (value) => _install(value),
      ),
    );
  }

  Future<void> _recover(Object error, RequestCancellation cancel) async {
    if (!supplierNeedsRefresh(error)) return;
    setState(() => _needsRefresh = true);
    try {
      final latest = await widget.api.profile(cancel);
      cancel.check();
      _install(
        latest,
        notice: 'Profile refreshed. Review your changes before saving again.',
      );
    } catch (_) {
      // Keep the form and block another write until a read succeeds.
    }
  }

  void _saveName() {
    final profile = _profile;
    final name = _name.text;
    FocusScope.of(context).unfocus();
    unawaited(
      _write.run(
        (cancel) => profile == null
            ? widget.api.createProfile(name, cancel)
            : widget.api.renameProfile(name, profile.revision, cancel),
        replacePending: false,
        onFailure: _recover,
        onSuccess: (value) => _install(
          value,
          preserve: false,
          notice: profile == null
              ? 'Supplier profile created.'
              : 'Display name saved.',
        ),
      ),
    );
  }

  Future<void> _changeActive(VersionedSupplier<OwnSupplier> profile) async {
    final next = !profile.resource.active;
    final confirmed = await confirmProjectAction(
      context,
      title: next
          ? 'Activate supplier profile?'
          : 'Deactivate supplier profile?',
      message: next
          ? 'Your retained listings will be visible to eligible buyers.'
          : 'Buyers will no longer see this profile. Your listings will be retained.',
      confirm: next ? 'Activate' : 'Deactivate',
    );
    if (!mounted || !confirmed) return;
    await _write.run(
      (cancel) => widget.api.setActive(next, profile.revision, cancel),
      replacePending: false,
      onFailure: _recover,
      onSuccess: (value) => _install(
        value,
        notice: next ? 'Profile activated.' : 'Profile deactivated.',
      ),
    );
  }

  Future<CatalogPage<NamedSupplierListing>> _loadListings(
    SupplierQuery query,
    RequestCancellation cancel,
  ) async {
    final page = await widget.api.listings(query, cancel);
    final named = await Future.wait(
      page.data.map((listing) async {
        var label = 'Material name unavailable';
        try {
          final material = await runCatalogLookup(
            cancel,
            (local) => widget.catalog.getMaterial(listing.materialId, local),
          );
          label = material.value.name;
        } catch (_) {
          cancel.check();
        }
        return (listing: listing, materialName: label);
      }),
    );
    return CatalogPage(data: named, page: page.page);
  }

  Future<void> _openEditor([NamedSupplierListing? item]) async {
    final result = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => SupplierListingEditor(
          auth: widget.auth,
          api: widget.api,
          catalog: widget.catalog,
          item: item,
        ),
      ),
    );
    if (!mounted) return;
    if (result == true) setState(() => _refreshListings++);
    _loadProfile();
  }

  @override
  void dispose() {
    _name.dispose();
    _profileRead.dispose();
    _write.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Supplier Catalog',
    child: ListenableBuilder(
      listenable: Listenable.merge([_profileRead, _write]),
      builder: (context, _) {
        if (!_ready) {
          if (_profileRead.error case final error?) {
            return Padding(
              padding: const EdgeInsets.all(16),
              child: SupplierProblem(error, onRetry: _loadProfile),
            );
          }
          return const Center(
            child: CircularProgressIndicator(
              semanticsLabel: 'Loading supplier profile',
            ),
          );
        }
        final profile = _profile;
        final active = profile?.resource.active ?? false;
        final canWrite =
            !_needsRefresh &&
            !_write.pending &&
            !_profileRead.pending &&
            _profileRead.error == null;
        return ListView(
          padding: const EdgeInsets.all(16),
          children: [
            const BpEyebrow('Supplier profile'),
            const SizedBox(height: 8),
            Text(
              context.tr(
                profile == null
                    ? 'Create your supplier profile'
                    : 'Your supplier profile',
              ),
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 12),
            BpSection(
              title: 'Identity',
              subtitle:
                  'The display name buyers see in the supplier directory.',
              children: [
                const SizedBox(height: 4),
                TextField(
                  controller: _name,
                  enabled: !_write.pending,
                  decoration: InputDecoration(
                    labelText: context.tr('Supplier display name'),
                    prefixIcon: const Icon(Icons.storefront_outlined),
                    errorText: supplierFieldError(_write.error, 'companyName'),
                    border: const OutlineInputBorder(),
                    errorMaxLines: 3,
                  ),
                  onChanged: (_) => _dirty = true,
                  onSubmitted: canWrite ? (_) => _saveName() : null,
                ),
                const SizedBox(height: 12),
                BpFormActions(
                  primary: FilledButton(
                    onPressed: canWrite ? _saveName : null,
                    child: Text(
                      context.tr(
                        profile == null
                            ? 'Create profile'
                            : 'Save display name',
                      ),
                    ),
                  ),
                  secondary: [
                    if (_needsRefresh || _profileRead.error != null)
                      OutlinedButton(
                        onPressed: _write.pending || _profileRead.pending
                            ? null
                            : _loadProfile,
                        child: Text(context.tr('Refresh profile')),
                      ),
                  ],
                ),
              ],
            ),
            if (profile != null)
              BpSection(
                title: 'Lifecycle',
                subtitle: active
                    ? 'Buyers can discover you and your listings; you can add and edit listings.'
                    : 'Your listings are retained and hidden from buyers. Activate your profile to change listings.',
                trailing: BpStatusPill(
                  active ? 'Active' : 'Inactive',
                  tone: active ? BpTone.success : BpTone.warning,
                ),
                children: [
                  const SizedBox(height: 4),
                  Align(
                    alignment: AlignmentDirectional.centerStart,
                    child: OutlinedButton.icon(
                      onPressed: canWrite ? () => _changeActive(profile) : null,
                      icon: Icon(
                        active
                            ? Icons.pause_circle_outline
                            : Icons.play_circle_outline,
                      ),
                      label: Text(
                        context.tr(
                          active ? 'Deactivate profile' : 'Activate profile',
                        ),
                      ),
                    ),
                  ),
                ],
              ),
            if (_write.pending || _profileRead.pending)
              const LinearProgressIndicator(
                semanticsLabel: 'Updating supplier profile',
              ),
            if (_write.error case final error?) SupplierProblem(error),
            if (_profileRead.error case final error?) SupplierProblem(error),
            if (_notice case final notice?) ProjectNotice(notice),
            if (profile != null) ...[
              const BpSectionHeader(
                'Your material listings',
                subtitle: 'Availability is your indication to buyers, not a stock quantity.',
              ),
              if (active && !_needsRefresh)
                Align(
                  alignment: Alignment.centerLeft,
                  child: FilledButton.tonal(
                    onPressed: canWrite ? () => _openEditor() : null,
                    child: Text(context.tr('Add listing')),
                  ),
                ),
              const SizedBox(height: 12),
              SupplierPagedList<NamedSupplierListing>(
                searchLabel: 'Search materials or supplier SKUs',
                empty: 'No supplier listings match these filters.',
                catalog: widget.catalog,
                load: _loadListings,
                refresh: _refreshListings,
                itemBuilder: (_, item) => Card(
                  child: ListTile(
                    leading: RecordImage(
                      kind: 'supplier-products',
                      id: item.listing.id,
                      label: 'Product image',
                      width: 44,
                      height: 44,
                      fallback: ClipRRect(
                        borderRadius: BorderRadius.circular(BpRadius.sm),
                        child: const SizedBox.square(
                          dimension: 44,
                          child: BpPlate(icon: Icons.inventory_2_outlined),
                        ),
                      ),
                    ),
                    title: Text(item.materialName),
                    subtitle: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        const SizedBox(height: BpSpace.xs),
                        BpStatusPill(
                          item.listing.availability?.label ?? 'Unspecified',
                          tone: statusTone(
                            item.listing.availability?.code ?? '',
                          ),
                        ),
                        if (item.listing.sku case final sku?)
                          Text(context.tr('SKU {sku}', {'sku': sku})),
                        if (item.listing.description case final description?)
                          Text(description),
                      ],
                    ),
                    trailing: active && !_needsRefresh
                        ? IconButton(
                            tooltip: context.tr(
                              'Edit listing: {materialName}',
                              {'materialName': item.materialName},
                            ),
                            onPressed: canWrite
                                ? () => _openEditor(item)
                                : null,
                            icon: const Icon(Icons.edit_outlined),
                          )
                        : null,
                  ),
                ),
              ),
            ],
          ],
        );
      },
    ),
  );
}
