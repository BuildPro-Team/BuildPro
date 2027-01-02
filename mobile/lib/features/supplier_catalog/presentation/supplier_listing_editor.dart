import '../../images/record_image.dart';

import 'dart:async';

import 'package:flutter/material.dart';

import '../../authentication/application/auth_controller.dart';
import '../../authentication/data/authenticated_transport.dart';
import '../../material_management/data/material_catalog_api.dart';
import '../../project_management/presentation/project_controls.dart';
import '../application/supplier_task.dart';
import '../data/supplier_catalog_api.dart';
import '../data/supplier_input.dart';
import '../data/supplier_models.dart';
import 'supplier_controls.dart';
import '../../../core/l10n/app_language.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';

typedef _ListingRefresh = ({
  VersionedSupplier<OwnSupplierListing>? listing,
  bool active,
  bool exists,
});

class SupplierListingEditor extends StatefulWidget {
  const SupplierListingEditor({
    super.key,
    required this.auth,
    required this.api,
    required this.catalog,
    this.item,
  });
  final AuthController auth;
  final SupplierCatalogApi api;
  final MaterialCatalogApi catalog;
  final NamedSupplierListing? item;

  @override
  State<SupplierListingEditor> createState() => _SupplierListingEditorState();
}

class _SupplierListingEditorState extends State<SupplierListingEditor> {
  final _sku = TextEditingController();
  final _description = TextEditingController();
  final _read = SupplierTask<_ListingRefresh>();
  final _write = SupplierTask<VersionedSupplier<OwnSupplierListing>>();
  final _touched = <String>{};
  VersionedSupplier<OwnSupplierListing>? _listing;
  CatalogChoice? _material;
  String _availability = '';
  bool _ready = false;
  bool _active = true;
  bool _needsRefresh = false;
  bool _exists = false;
  String? _notice;

  @override
  void initState() {
    super.initState();
    if (widget.item == null) {
      _ready = true;
    } else {
      _reload();
    }
  }

  Future<_ListingRefresh> _readLatest(RequestCancellation cancel) async {
    final profile = await widget.api.profile(cancel);
    final id = widget.item?.listing.id;
    final listing = id == null ? null : await widget.api.listing(id, cancel);
    final material = _material;
    final exists =
        id == null &&
        material != null &&
        (await widget.api.listings(
          SupplierQuery(materialId: material.id),
          cancel,
        )).data.isNotEmpty;
    return (
      listing: listing,
      active: profile?.resource.active ?? false,
      exists: exists,
    );
  }

  void _install(_ListingRefresh result, {bool refreshed = false}) {
    if (!mounted) return;
    final listing = result.listing?.resource;
    if (listing != null) {
      if (!_touched.contains('supplierProductCode')) {
        _sku.text = listing.sku ?? '';
      }
      if (!_touched.contains('productDescription')) {
        _description.text = listing.description ?? '';
      }
      if (!_touched.contains('availabilityStatus')) {
        _availability = listing.availability?.code ?? '';
      }
    }
    setState(() {
      _listing = result.listing;
      _active = result.active;
      _ready = true;
      _needsRefresh = false;
      _exists = result.exists;
      _notice = refreshed
          ? 'Listing refreshed. Review your draft before saving again.'
          : null;
    });
  }

  void _reload() {
    final refreshed = _ready;
    unawaited(
      _read.run(
        _readLatest,
        onSuccess: (value) => _install(value, refreshed: refreshed),
      ),
    );
  }

  Future<void> _recover(Object error, RequestCancellation cancel) async {
    if (!supplierNeedsRefresh(error)) return;
    setState(() => _needsRefresh = true);
    try {
      final result = await _readLatest(cancel);
      cancel.check();
      _install(result, refreshed: true);
    } catch (_) {
      // A successful trusted reread is required before enabling deliberate retry.
    }
  }

  void _save() {
    FocusScope.of(context).unfocus();
    final current = _listing;
    final draft = {
      if (_touched.contains('supplierProductCode'))
        'supplierProductCode': _sku.text,
      if (_touched.contains('productDescription'))
        'productDescription': _description.text,
      if (_touched.contains('availabilityStatus'))
        'availabilityStatus': _availability.isEmpty ? null : _availability,
    };
    unawaited(
      _write.run(
        (cancel) => current == null
            ? widget.api.createListing(_material?.id, draft, cancel)
            : widget.api.editListing(
                current.resource.id,
                draft,
                current,
                cancel,
              ),
        replacePending: false,
        onFailure: _recover,
        onSuccess: (_) {
          if (mounted) Navigator.of(context).pop(true);
        },
      ),
    );
  }

  @override
  void dispose() {
    _sku.dispose();
    _description.dispose();
    _read.dispose();
    _write.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: widget.item == null ? 'Add listing' : 'Edit listing',
    child: ListenableBuilder(
      listenable: Listenable.merge([_read, _write]),
      builder: (context, _) {
        if (!_ready) {
          if (_read.error case final error?) {
            return Padding(
              padding: const EdgeInsets.all(16),
              child: SupplierProblem(error, onRetry: _reload),
            );
          }
          return const Center(
            child: CircularProgressIndicator(
              semanticsLabel: 'Loading listing details',
            ),
          );
        }
        final pending = _read.pending || _write.pending;
        final error = _write.error;
        return SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const BpEyebrow('Supplier catalog'),
              if (widget.item case final item?)
                RecordImage(
                  kind: 'supplier-products',
                  id: item.listing.id,
                  label: 'Product image',
                  edit: !pending,
                  onChanged: _reload,
                  width: double.infinity,
                ),
              const SizedBox(height: 8),
              BpSection(
                title: 'Catalog material',
                subtitle: 'Listings use the shared Catalog identity and unit.',
                children: [
                  if (widget.item case final item?)
                    Row(
                      children: [
                        ClipRRect(
                          borderRadius: BorderRadius.circular(BpRadius.sm),
                          child: const SizedBox.square(
                            dimension: 48,
                            child: BpPlate(icon: Icons.inventory_2_outlined),
                          ),
                        ),
                        const SizedBox(width: BpSpace.md),
                        Expanded(
                          child: Text(
                            item.materialName,
                            style: Theme.of(context).textTheme.titleLarge,
                          ),
                        ),
                      ],
                    )
                  else
                    CatalogChoiceButton(
                      value: _material,
                      catalog: widget.catalog,
                      required: true,
                      error: supplierFieldError(error, 'materialId'),
                      onChanged: pending
                          ? null
                          : (value) => setState(() {
                              _material = value;
                              _exists = false;
                            }),
                    ),
                ],
              ),
              BpSection(
                title: 'Listing details',
                subtitle: 'Availability tells buyers whether you can currently supply this material. It is not a stock level or a commercial commitment.',
                children: [
                  const SizedBox(height: 4),
                  TextField(
                    controller: _sku,
                    enabled: !pending,
                    decoration: InputDecoration(
                      labelText: context.tr('Supplier SKU (optional)'),
                      prefixIcon: const Icon(Icons.qr_code_2),
                      errorText: supplierFieldError(
                        error,
                        'supplierProductCode',
                      ),
                      errorMaxLines: 3,
                      border: const OutlineInputBorder(),
                    ),
                    onChanged: (_) => _touched.add('supplierProductCode'),
                  ),
                  const SizedBox(height: 12),
                  SupplierAvailabilityChoice(
                    value: _availability,
                    error: supplierFieldError(error, 'availabilityStatus'),
                    onChanged: pending
                        ? null
                        : (value) => setState(() {
                            _availability = value;
                            _touched.add('availabilityStatus');
                          }),
                  ),
                  const SizedBox(height: 12),
                  TextField(
                    controller: _description,
                    enabled: !pending,
                    minLines: 3,
                    maxLines: 6,
                    decoration: InputDecoration(
                      labelText: context.tr('Private description (optional)'),
                      errorText: supplierFieldError(
                        error,
                        'productDescription',
                      ),
                      errorMaxLines: 3,
                      border: const OutlineInputBorder(),
                    ),
                    onChanged: (_) => _touched.add('productDescription'),
                  ),
                ],
              ),
              if (pending)
                const LinearProgressIndicator(
                  semanticsLabel: 'Updating listing',
                ),
              if (error != null) SupplierProblem(error),
              if (_read.error case final failure?) SupplierProblem(failure),
              if (!_active)
                const ProjectNotice(
                  'Activate your profile to add or edit listings.',
                ),
              if (_exists)
                const ProjectNotice(
                  'A listing already exists for this material. Open it from your listings to make changes.',
                ),
              if (_notice case final notice?) ProjectNotice(notice),
              const SizedBox(height: 12),
              BpFormActions(
                primary: FilledButton(
                  onPressed: pending || _needsRefresh || !_active || _exists
                      ? null
                      : _save,
                  child: Text(context.tr('Save listing')),
                ),
                secondary: [
                  if (_needsRefresh || !_active)
                    OutlinedButton(
                      onPressed: pending ? null : _reload,
                      child: Text(context.tr('Refresh listing')),
                    ),
                  OutlinedButton(
                    onPressed: pending
                        ? null
                        : () => Navigator.of(context).pop(),
                    child: Text(context.tr('Cancel listing')),
                  ),
                ],
              ),
            ],
          ),
        );
      },
    ),
  );
}
