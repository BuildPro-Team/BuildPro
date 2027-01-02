import 'package:buildpro_mobile/core/config/api_config.dart';
import 'package:buildpro_mobile/core/errors/app_exception.dart';
import 'package:buildpro_mobile/core/network/health_service.dart';
import 'package:buildpro_mobile/shared/widgets/connection_status_card.dart';
import 'package:flutter/material.dart';

import '../../../core/l10n/app_language.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../shared/theme/build_pro_tokens.dart';

class StatusScreen extends StatefulWidget {
  const StatusScreen({super.key, required this.healthService});

  final HealthService healthService;

  @override
  State<StatusScreen> createState() => _StatusScreenState();
}

class _StatusScreenState extends State<StatusScreen> {
  ApiHealth? _health;
  String? _error;
  bool _loading = true;

  @override
  void initState() {
    super.initState();
    _checkHealth();
  }

  Future<void> _checkHealth() async {
    setState(() {
      _loading = true;
      _error = null;
    });

    try {
      final health = await widget.healthService.fetchHealth();
      if (!mounted) return;
      setState(() => _health = health);
    } on AppException catch (error) {
      if (!mounted) return;
      setState(() {
        _health = null;
        _error = error.message;
      });
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Text(context.tr('BuildPro')),
        actions: [
          Padding(
            padding: EdgeInsets.only(right: 20),
            child: Center(child: Text(context.tr('STEP 5'))),
          ),
        ],
      ),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.fromLTRB(20, 28, 20, 32),
          children: [
            const BpEyebrow('Construction procurement'),
            const SizedBox(height: 10),
            Text(
              context.tr('Your mobile foundation is ready.'),
              style: Theme.of(context).textTheme.headlineMedium,
            ),
            const SizedBox(height: 12),
            Text(
              context.tr(
                'This Android-first client connects to the same versioned API as the web application. Business workflows stay inactive until their contracts are approved.',
              ),
              style: Theme.of(context).textTheme.bodyLarge,
            ),
            const SizedBox(height: 28),
            ConnectionStatusCard(
              loading: _loading,
              available: _health != null,
              title: _health == null
                  ? 'Backend connection'
                  : '${_health!.service} ${_health!.apiVersion}',
              message: _loading
                  ? context.tr('Checking {address}', {
                      'address': ApiConfig.baseUrl,
                    })
                  : _error ?? 'The shared API responded successfully.',
              onRetry: _loading ? null : _checkHealth,
            ),
            const SizedBox(height: 18),
            const _ArchitectureCard(),
          ],
        ),
      ),
    );
  }
}

class _ArchitectureCard extends StatelessWidget {
  const _ArchitectureCard();

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(22),
      decoration: BoxDecoration(
        color: BpColors.brand,
        borderRadius: BorderRadius.circular(14),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            context.tr('ONE BACKEND'),
            style: TextStyle(
              color: BpColors.accent,
              fontSize: 11,
              fontWeight: FontWeight.w700,
              letterSpacing: 1.2,
            ),
          ),
          SizedBox(height: 12),
          Text(
            context.tr('Mobile → API v1 → PostgreSQL'),
            style: TextStyle(
              color: Colors.white,
              fontSize: 18,
              fontWeight: FontWeight.w700,
            ),
          ),
          SizedBox(height: 8),
          Text(
            context.tr(
              'The mobile app never connects directly to the database or owns procurement rules.',
            ),
            style: TextStyle(color: BpColors.onBrandMuted, height: 1.5),
          ),
        ],
      ),
    );
  }
}
