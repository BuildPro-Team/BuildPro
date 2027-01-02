import '../../images/record_image.dart';

import 'dart:async';

import 'package:flutter/material.dart';

import '../../../shared/theme/build_pro_tokens.dart';
import '../../../shared/widgets/bp_language.dart';
import '../../../shared/widgets/bp_theme_button.dart';
import '../../../shared/widgets/bp_widgets.dart';
import '../../../core/l10n/app_language.dart';
import '../application/auth_controller.dart';
import '../data/auth_models.dart';

class AuthenticationGate extends StatefulWidget {
  const AuthenticationGate({
    super.key,
    required this.controller,
    this.authenticatedBuilder,
  });
  final AuthController controller;
  final Widget Function(BuildContext, CurrentSession)? authenticatedBuilder;
  @override
  State<AuthenticationGate> createState() => _AuthenticationGateState();
}

class _AuthenticationGateState extends State<AuthenticationGate>
    with WidgetsBindingObserver {
  Timer? _expiry;
  bool _obscured = false;
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    widget.controller.addListener(_changed);
    unawaited(widget.controller.restore());
  }

  void _changed() {
    _expiry?.cancel();
    final session = widget.controller.current;
    if (session != null) {
      final deadline = session.idleExpiresAt.isBefore(session.absoluteExpiresAt)
          ? session.idleExpiresAt
          : session.absoluteExpiresAt;
      final delay = deadline.difference(DateTime.now().toUtc());
      // A local clock can be ahead of the server. Never turn that into a polling loop.
      if (delay > Duration.zero) {
        _expiry = Timer(delay, () => unawaited(widget.controller.restore()));
      }
    }
    if (mounted) setState(() {});
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (!mounted) return;
    if (state != AppLifecycleState.resumed) widget.controller.suspend();
    setState(() => _obscured = state != AppLifecycleState.resumed);
    if (state == AppLifecycleState.resumed &&
        widget.controller.status == AuthStatus.authenticated) {
      unawaited(widget.controller.restore());
    }
  }

  @override
  void dispose() {
    _expiry?.cancel();
    widget.controller.removeListener(_changed);
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final auth = widget.controller;
    if (!_obscured &&
        auth.status == AuthStatus.authenticated &&
        widget.authenticatedBuilder != null) {
      return KeyedSubtree(
        key: ValueKey(auth.generation),
        child: widget.authenticatedBuilder!(context, auth.current!),
      );
    }
    return Scaffold(
      appBar: AppBar(
        title: Text(context.tr('BuildPro')),
        actions: [
          const BpThemeButton(),
          const BpLanguageButton(),
          if (auth.status == AuthStatus.authenticated && !_obscured)
            TextButton(
              onPressed: auth.pending ? null : () => unawaited(auth.logout()),
              child: Text(
                context.tr('Sign out'),
                style: TextStyle(color: Colors.white),
              ),
            ),
        ],
      ),
      body: SafeArea(
        child: _obscured || auth.status == AuthStatus.checking
            ? Center(
                child: Semantics(
                  label: 'Checking your session',
                  child: const CircularProgressIndicator(),
                ),
              )
            : auth.status == AuthStatus.authenticated
            ? AccountView(session: auth.current!, onCheck: auth.restore)
            : auth.status == AuthStatus.unavailable
            ? _UnavailableView(auth: auth)
            : LoginForm(auth: auth),
      ),
    );
  }
}

class _UnavailableView extends StatelessWidget {
  const _UnavailableView({required this.auth});
  final AuthController auth;
  @override
  Widget build(BuildContext context) => Center(
    child: SingleChildScrollView(
      padding: const EdgeInsets.all(24),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            context.tr('We couldn’t confirm your session'),
            style: Theme.of(context).textTheme.titleLarge,
          ),
          const SizedBox(height: 16),
          Semantics(
            liveRegion: true,
            child: Text(auth.message ?? 'Please try again.'),
          ),
          const SizedBox(height: 12),
          Text(
            context.tr(
              'Your saved sign-in has been kept. Try again when you’re connected.',
            ),
          ),
          const SizedBox(height: 24),
          FilledButton(
            onPressed: auth.restore,
            child: Text(context.tr('Try again')),
          ),
          TextButton(
            onPressed: auth.logout,
            child: Text(context.tr('Sign out on this device')),
          ),
        ],
      ),
    ),
  );
}

class LoginForm extends StatefulWidget {
  const LoginForm({super.key, required this.auth});
  final AuthController auth;
  @override
  State<LoginForm> createState() => _LoginFormState();
}

class _LoginFormState extends State<LoginForm> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  final _passwordFocus = FocusNode();
  bool _visible = false;
  Timer? _retryTimer;
  int _remaining = 0;
  @override
  void initState() {
    super.initState();
    widget.auth.addListener(_updateRetry);
    _updateRetry();
  }

  void _updateRetry() {
    _retryTimer?.cancel();
    void tick() {
      final end = widget.auth.retryAt;
      final remaining = end == null
          ? 0
          : (end.difference(DateTime.now()).inMilliseconds / 1000).ceil().clamp(
              0,
              3600,
            );
      if (mounted && remaining != _remaining) {
        setState(() => _remaining = remaining);
      }
    }

    tick();
    if (_remaining > 0) {
      _retryTimer = Timer.periodic(const Duration(seconds: 1), (_) => tick());
    }
  }

  @override
  void dispose() {
    widget.auth.removeListener(_updateRetry);
    _retryTimer?.cancel();
    _email.dispose();
    _password.dispose();
    _passwordFocus.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (widget.auth.pending ||
        _remaining > 0 ||
        !(_form.currentState?.validate() ?? false)) {
      return;
    }
    FocusScope.of(context).unfocus();
    final success = await widget.auth.login(_email.text, _password.text);
    if (mounted && success) _password.clear();
  }

  @override
  Widget build(BuildContext context) {
    final auth = widget.auth;
    return SingleChildScrollView(
      child: Column(
        children: [
          const _SignInHero(),
          Padding(
            padding: const EdgeInsets.fromLTRB(20, 24, 20, 24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 440),
              child: AutofillGroup(
                onDisposeAction: AutofillContextAction.cancel,
                child: Form(
                  key: _form,
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Text(
                        context.tr('Welcome back'),
                        style: Theme.of(context).textTheme.labelSmall,
                      ),
                      const SizedBox(height: 12),
                      Text(
                        context.tr('Sign in to BuildPro'),
                        style: Theme.of(context).textTheme.headlineMedium,
                      ),
                      const SizedBox(height: 12),
                      Text(
                        context.tr(
                          'Use the account provided by your organization.',
                        ),
                      ),
                      const SizedBox(height: 24),
                      if (auth.message != null)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 16),
                          child: Semantics(
                            liveRegion: true,
                            child: Text(
                              auth.message!,
                              style: TextStyle(
                                color: Theme.of(context).colorScheme.error,
                              ),
                            ),
                          ),
                        ),
                      if (auth.storageBlocked)
                        OutlinedButton(
                          onPressed: auth.pending ? null : auth.logout,
                          child: Text(
                            context.tr('Retry removing saved sign-in'),
                          ),
                        ),
                      TextFormField(
                        controller: _email,
                        enabled: !auth.pending && !auth.storageBlocked,
                        decoration: InputDecoration(
                          labelText: context.tr('Email address'),
                          border: OutlineInputBorder(),
                        ),
                        keyboardType: TextInputType.emailAddress,
                        textInputAction: TextInputAction.next,
                        autofillHints: const [AutofillHints.username],
                        autocorrect: false,
                        enableSuggestions: false,
                        maxLength: 254,
                        validator: emailError,
                        onFieldSubmitted: (_) => _passwordFocus.requestFocus(),
                      ),
                      const SizedBox(height: 16),
                      TextFormField(
                        controller: _password,
                        focusNode: _passwordFocus,
                        enabled: !auth.pending && !auth.storageBlocked,
                        obscureText: !_visible,
                        decoration: InputDecoration(
                          labelText: context.tr('Password'),
                          border: const OutlineInputBorder(),
                          suffixIcon: IconButton(
                            tooltip: _visible
                                ? 'Hide password'
                                : 'Show password',
                            onPressed: auth.pending
                                ? null
                                : () => setState(() => _visible = !_visible),
                            icon: Icon(
                              _visible
                                  ? Icons.visibility_off_outlined
                                  : Icons.visibility_outlined,
                            ),
                          ),
                        ),
                        textInputAction: TextInputAction.done,
                        autofillHints: const [AutofillHints.password],
                        autocorrect: false,
                        enableSuggestions: false,
                        maxLength: 1024,
                        validator: passwordError,
                        onFieldSubmitted: (_) => unawaited(_submit()),
                      ),
                      const SizedBox(height: 24),
                      FilledButton(
                        onPressed:
                            auth.pending ||
                                auth.storageBlocked ||
                                _remaining > 0
                            ? null
                            : _submit,
                        child: Padding(
                          padding: const EdgeInsets.all(12),
                          child: Text(
                            auth.pending
                                ? context.tr('Please wait…')
                                : _remaining > 0
                                ? context.tr('Try again in {seconds}s', {
                                    'seconds': _remaining,
                                  })
                                : context.tr('Sign in'),
                          ),
                        ),
                      ),
                      const SizedBox(height: 24),
                      Text(
                        context.tr(
                          'Need access or help with your account? Contact your organization’s administrator.',
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _SignInHero extends StatelessWidget {
  const _SignInHero();
  @override
  Widget build(BuildContext context) => SizedBox(
    height: 220,
    width: double.infinity,
    child: Stack(
      fit: StackFit.expand,
      children: [
        const BpPhoto(BpPhotos.signIn, icon: Icons.construction_outlined),
        DecoratedBox(
          decoration: BoxDecoration(
            gradient: LinearGradient(
              begin: Alignment.topCenter,
              end: Alignment.bottomCenter,
              colors: [
                BpColors.brand.withValues(alpha: 0.35),
                BpColors.brand.withValues(alpha: 0.95),
              ],
            ),
          ),
        ),
        Padding(
          padding: const EdgeInsets.all(BpSpace.xl),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const BpIllustrativeTag(),
              const Spacer(),
              Row(
                children: [
                  Container(
                    width: 40,
                    height: 40,
                    decoration: BoxDecoration(
                      color: BpColors.accent,
                      borderRadius: BorderRadius.circular(BpRadius.sm),
                    ),
                    child: const Icon(Icons.domain, color: BpColors.brand),
                  ),
                  const SizedBox(width: BpSpace.md),
                  Expanded(
                    child: Text(
                      context.tr(
                        'Construction procurement, from site to supplier',
                      ),
                      style: TextStyle(
                        color: Colors.white,
                        fontSize: 17,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                ],
              ),
            ],
          ),
        ),
      ],
    ),
  );
}

class AccountView extends StatelessWidget {
  const AccountView({
    super.key,
    required this.session,
    required this.onCheck,
    this.onDashboard,
    this.onProjects,
    this.onMaterialCatalog,
    this.onSupplierCatalog,
    this.onSupplierDirectory,
    this.onRfqInvitations,
    this.onPurchaseOrders,
    this.onDeliveries,
    this.onMessages,
    this.onNotifications,
  });
  final CurrentSession session;
  final Future<void> Function() onCheck;
  final VoidCallback? onDashboard;
  final VoidCallback? onProjects;
  final VoidCallback? onMaterialCatalog;
  final VoidCallback? onSupplierCatalog;
  final VoidCallback? onSupplierDirectory;
  final VoidCallback? onRfqInvitations;
  final VoidCallback? onPurchaseOrders;
  final VoidCallback? onDeliveries;
  final VoidCallback? onMessages;
  final VoidCallback? onNotifications;
  static const _roleNames = {
    'MANAGER': 'Manager',
    'SITE_ENGINEER': 'Site Engineer',
    'PROCUREMENT_OFFICER': 'Procurement Officer',
    'SUPPLIER': 'Supplier',
    'SYSTEM_ADMINISTRATOR': 'System Administrator',
  };
  @override
  Widget build(BuildContext context) {
    final role = _primaryRole(session.roles);
    final actions = <(IconData, String, VoidCallback?)>[
      (Icons.space_dashboard_outlined, 'Dashboard', onDashboard),
      (Icons.apartment_outlined, 'Projects', onProjects),
      (Icons.request_quote_outlined, 'RFQ Invitations', onRfqInvitations),
      (Icons.receipt_long_outlined, 'Purchase orders', onPurchaseOrders),
      (Icons.local_shipping_outlined, 'Deliveries', onDeliveries),
      (Icons.inventory_2_outlined, 'Material Catalog', onMaterialCatalog),
      (Icons.storefront_outlined, 'Supplier Catalog', onSupplierCatalog),
      (Icons.travel_explore_outlined, 'Find Suppliers', onSupplierDirectory),
      (Icons.notifications_outlined, 'Notifications', onNotifications),
      (Icons.forum_outlined, 'Messages', onMessages),
    ].where((action) => action.$3 != null).toList();
    return SingleChildScrollView(
      padding: const EdgeInsets.all(BpSpace.lg),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          BpHero(
            photo: BpPhotos.forRole(role),
            eyebrow: 'Your account',
            title: context.tr('Welcome, {name}', {'name': session.fullName}),
            subtitle: 'You’re signed in to BuildPro.',
            children: [
              const SizedBox(height: BpSpace.md),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: session.roles
                    .map(
                      (role) => Chip(
                        label: Text(
                          context.tr(_roleNames[role] ?? 'Assigned role'),
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    )
                    .toList(),
              ),
            ],
          ),
          const SizedBox(height: BpSpace.lg),
          RecordImage(
            kind: 'avatars',
            id: session.id,
            label: 'Profile image',
            edit: true,
            width: 72,
            height: 72,
          ),
          RecordImage(
            kind: 'organizations',
            id: session.organizationId,
            label: 'Organization logo',
            width: 72,
            height: 72,
          ),
          Card(
            margin: EdgeInsets.zero,
            child: Padding(
              padding: const EdgeInsets.all(BpSpace.lg),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    context.tr('Account access'),
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: BpSpace.sm),
                  BpStatusPill(
                    session.organizationId == null
                        ? 'Platform account'
                        : 'Organization account',
                    tone: BpTone.info,
                  ),
                  const SizedBox(height: BpSpace.md),
                  Text(
                    context.tr(
                      'Your available actions depend on your role and access to each project or resource. Business modules will appear here as they become available.',
                    ),
                  ),
                  const SizedBox(height: BpSpace.md),
                  Row(
                    children: [
                      Icon(Icons.translate, color: context.bpColors.secondary),
                      const SizedBox(width: BpSpace.sm),
                      Expanded(child: Text(context.tr('Language'))),
                      const BpLanguageButton(),
                    ],
                  ),
                  const SizedBox(height: BpSpace.sm),
                  OutlinedButton.icon(
                    onPressed: onCheck,
                    icon: const Icon(Icons.verified_user_outlined),
                    label: Text(context.tr('Check session')),
                  ),
                ],
              ),
            ),
          ),
          if (actions.isNotEmpty) ...[
            const BpSectionHeader(
              'Workspace',
              subtitle: 'Destinations available to your roles.',
            ),
            for (final action in actions)
              Padding(
                padding: const EdgeInsets.only(bottom: BpSpace.sm),
                child: BpQuickAction(
                  icon: action.$1,
                  label: action.$2,
                  onTap: action.$3!,
                ),
              ),
          ],
        ],
      ),
    );
  }

  static String _primaryRole(List<String> roles) => const [
    'MANAGER',
    'PROCUREMENT_OFFICER',
    'SITE_ENGINEER',
    'SUPPLIER',
  ].firstWhere(roles.contains, orElse: () => 'SYSTEM_ADMINISTRATOR');
}
