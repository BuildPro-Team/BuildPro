import 'dart:async';

import 'package:flutter/material.dart';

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
        title: const Text('BuildPro'),
        actions: [
          if (auth.status == AuthStatus.authenticated && !_obscured)
            TextButton(
              onPressed: auth.pending ? null : () => unawaited(auth.logout()),
              child: const Text(
                'Sign out',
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
            'We couldn’t confirm your session',
            style: Theme.of(context).textTheme.titleLarge,
          ),
          const SizedBox(height: 16),
          Semantics(
            liveRegion: true,
            child: Text(auth.message ?? 'Please try again.'),
          ),
          const SizedBox(height: 12),
          const Text(
            'Your saved sign-in has been kept. Try again when you’re connected.',
          ),
          const SizedBox(height: 24),
          FilledButton(onPressed: auth.restore, child: const Text('Try again')),
          TextButton(
            onPressed: auth.logout,
            child: const Text('Sign out on this device'),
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
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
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
                    'Welcome back',
                    style: Theme.of(context).textTheme.labelSmall,
                  ),
                  const SizedBox(height: 12),
                  Text(
                    'Sign in to BuildPro',
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  const SizedBox(height: 12),
                  const Text('Use the account provided by your organization.'),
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
                      child: const Text('Retry removing saved sign-in'),
                    ),
                  TextFormField(
                    controller: _email,
                    enabled: !auth.pending && !auth.storageBlocked,
                    decoration: const InputDecoration(
                      labelText: 'Email address',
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
                      labelText: 'Password',
                      border: const OutlineInputBorder(),
                      suffixIcon: IconButton(
                        tooltip: _visible ? 'Hide password' : 'Show password',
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
                        auth.pending || auth.storageBlocked || _remaining > 0
                        ? null
                        : _submit,
                    child: Padding(
                      padding: const EdgeInsets.all(12),
                      child: Text(
                        auth.pending
                            ? 'Please wait…'
                            : _remaining > 0
                            ? 'Try again in ${_remaining}s'
                            : 'Sign in',
                      ),
                    ),
                  ),
                  const SizedBox(height: 24),
                  const Text(
                    'Need access or help with your account? Contact your organization’s administrator.',
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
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
  Widget build(BuildContext context) => SingleChildScrollView(
    padding: const EdgeInsets.all(24),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text('Your account', style: Theme.of(context).textTheme.labelSmall),
        const SizedBox(height: 12),
        Text(
          'Welcome, ${session.fullName}',
          style: Theme.of(context).textTheme.headlineMedium,
        ),
        const SizedBox(height: 12),
        const Text('You’re signed in to BuildPro.'),
        const SizedBox(height: 24),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Account access',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 12),
                Text(
                  session.organizationId == null
                      ? 'Platform account'
                      : 'Organization account',
                ),
                const SizedBox(height: 16),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: session.roles
                      .map(
                        (role) => Chip(
                          label: Text(
                            _roleNames[role] ?? 'Assigned role',
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                      )
                      .toList(),
                ),
                const SizedBox(height: 16),
                const Text(
                  'Your available actions depend on your role and access to each project or resource. Business modules will appear here as they become available.',
                ),
                const SizedBox(height: 16),
                OutlinedButton(
                  onPressed: onCheck,
                  child: const Text('Check session'),
                ),
                if (onDashboard != null)
                  FilledButton.tonal(
                    onPressed: onDashboard,
                    child: const Text('Dashboard'),
                  ),
                if (onProjects != null)
                  FilledButton(
                    onPressed: onProjects,
                    child: const Text('Projects'),
                  ),
                if (onMaterialCatalog != null)
                  FilledButton.tonal(
                    onPressed: onMaterialCatalog,
                    child: const Text('Material Catalog'),
                  ),
                if (onSupplierCatalog != null)
                  FilledButton.tonal(
                    onPressed: onSupplierCatalog,
                    child: const Text('Supplier Catalog'),
                  ),
                if (onNotifications != null)
                  FilledButton.tonal(
                    onPressed: onNotifications,
                    child: const Text('Notifications'),
                  ),
                if (onMessages != null)
                  FilledButton.tonal(
                    onPressed: onMessages,
                    child: const Text('Messages'),
                  ),
                if (onDeliveries != null)
                  FilledButton.tonal(
                    onPressed: onDeliveries,
                    child: const Text('Deliveries'),
                  ),
                if (onPurchaseOrders != null)
                  FilledButton.tonal(
                    onPressed: onPurchaseOrders,
                    child: const Text('Purchase orders'),
                  ),
                if (onRfqInvitations != null)
                  FilledButton.tonal(
                    onPressed: onRfqInvitations,
                    child: const Text('RFQ Invitations'),
                  ),
                if (onSupplierDirectory != null)
                  FilledButton.tonal(
                    onPressed: onSupplierDirectory,
                    child: const Text('Find Suppliers'),
                  ),
              ],
            ),
          ),
        ),
      ],
    ),
  );
}
