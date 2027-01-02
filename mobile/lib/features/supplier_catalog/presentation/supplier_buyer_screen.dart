import '../../images/record_image.dart';

import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/routing/app_routes.dart';
import '../../authentication/application/auth_controller.dart';
import '../../material_management/data/material_catalog_api.dart';
import '../../project_management/presentation/project_controls.dart';
import '../application/supplier_task.dart';
import '../data/supplier_catalog_api.dart';
import '../data/supplier_models.dart';
import 'supplier_controls.dart';
import '../../../shared/widgets/bp_status.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';
import '../../../core/l10n/app_language.dart';

class SupplierDirectoryScreen extends StatelessWidget {
  const SupplierDirectoryScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.catalog,
  });
  final AuthController auth;
  final SupplierCatalogApi api;
  final MaterialCatalogApi catalog;

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: auth,
    title: 'Find Suppliers',
    child: ListView(
      padding: const EdgeInsets.all(16),
      children: [
        Text(
          context.tr('Supplier directory'),
          style: Theme.of(context).textTheme.headlineSmall,
        ),
        const SizedBox(height: 12),
        SupplierPagedList<BuyerSupplier>(
          searchLabel: 'Search supplier names',
          empty: 'No suppliers match these filters.',
          catalog: catalog,
          load: api.directory,
          itemBuilder: (context, item) => Card(
            child: ListTile(
              leading: const CircleAvatar(
                backgroundColor: BpColors.brand,
                foregroundColor: BpColors.accent,
                child: Icon(Icons.storefront_outlined),
              ),
              title: Text(item.name),
              trailing: const Icon(Icons.chevron_right),
              onTap: () =>
                  Navigator.of(context)
                      .pushNamed('${AppRoutes.supplierDirectory}/${item.id}'),
            ),
          ),
        ),
      ],
    ),
  );
}

class SupplierBuyerDetailScreen extends StatefulWidget {
  const SupplierBuyerDetailScreen({
    super.key,
    required this.auth,
    required this.api,
    required this.catalog,
    required this.supplierId,
  });
  final AuthController auth;
  final SupplierCatalogApi api;
  final MaterialCatalogApi catalog;
  final String supplierId;

  @override
  State<SupplierBuyerDetailScreen> createState() =>
      _SupplierBuyerDetailScreenState();
}

class _SupplierBuyerDetailScreenState extends State<SupplierBuyerDetailScreen> {
  final _read = SupplierTask<BuyerSupplier>();

  @override
  void initState() {
    super.initState();
    _reload();
  }

  void _reload() => unawaited(
    _read.run((cancel) => widget.api.buyerProfile(widget.supplierId, cancel)),
  );

  @override
  void dispose() {
    _read.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ProjectFrame(
    auth: widget.auth,
    title: 'Supplier details',
    child: ListenableBuilder(
      listenable: _read,
      builder: (context, _) {
        if (_read.pending) {
          return const Center(
            child: CircularProgressIndicator(
              semanticsLabel: 'Loading supplier details',
            ),
          );
        }
        if (_read.error case final error?) {
          return Padding(
            padding: const EdgeInsets.all(16),
            child: SupplierProblem(error, onRetry: _reload),
          );
        }
        final supplier = _read.data;
        if (supplier == null) return const SizedBox.shrink();
        return ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Text(
              supplier.name,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            const SizedBox(height: BpSpace.xs),
            Text(
              context.tr(
                'Availability is the supplier’s indication, not a stock quantity or commercial commitment.',
              ),
            ),
            const SizedBox(height: 16),
            Text(
              context.tr('Supplier materials'),
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 12),
            SupplierPagedList<BuyerSupplierMaterial>(
              searchLabel: 'Search material names',
              empty: 'No supplier materials match these filters.',
              catalog: widget.catalog,
              load: (query, cancel) =>
                  widget.api.buyerMaterials(widget.supplierId, query, cancel),
              itemBuilder: (_, item) => Card(
                child: ListTile(
                  title: Text(item.name),
                  leading: RecordImage(
                    kind: 'supplier-products',
                    id: item.materialId,
                    supplierId: widget.supplierId,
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
                  subtitle: Wrap(
                    spacing: BpSpace.sm,
                    runSpacing: BpSpace.xs,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      Text('${item.categoryName} · ${item.unit}'),
                      BpStatusPill(
                        item.availability?.label ?? 'Unspecified',
                        tone: statusTone(item.availability?.code ?? ''),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ],
        );
      },
    ),
  );
}
