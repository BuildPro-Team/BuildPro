class AuthFailure implements Exception {
  const AuthFailure(this.message, {this.status = 0, this.retryAfter});
  final String message;
  final int status;
  final int? retryAfter;
  @override
  String toString() => 'Authentication request failed ($status).';
}

class CurrentSession {
  const CurrentSession({
    required this.id,
    required this.fullName,
    required this.organizationId,
    required this.roles,
    required this.absoluteExpiresAt,
    required this.idleExpiresAt,
  });
  final String id;
  final String fullName;
  final String? organizationId;
  final List<String> roles;
  final DateTime absoluteExpiresAt;
  final DateTime idleExpiresAt;
  factory CurrentSession.fromJson(Map<String, dynamic> body) {
    try {
      final user = body['user'] as Map<String, dynamic>;
      final session = body['session'] as Map<String, dynamic>;
      return CurrentSession(
        id: user['id'] as String,
        fullName: user['fullName'] as String,
        organizationId: user['organizationId'] as String?,
        roles: List<String>.unmodifiable(user['roles'] as List),
        absoluteExpiresAt: DateTime.parse(
          session['absoluteExpiresAtUtc'] as String,
        ).toUtc(),
        idleExpiresAt: DateTime.parse(session['idleExpiresAtUtc'] as String)
            .toUtc(),
      );
    } catch (_) {
      throw const AuthFailure(
        'BuildPro returned an invalid session response.',
        status: 503,
      );
    }
  }
}

class MobileLogin {
  const MobileLogin(this.secret, this.current);
  final String secret;
  final CurrentSession current;
  @override
  String toString() => 'MobileLogin';
}

String? emailError(String? value) {
  if (value == null ||
      value.trim().isEmpty ||
      value.length > 254 ||
      !RegExp(r'^[^\s@]+@[^\s@]+$').hasMatch(value.trim())) {
    return 'Enter a valid email address (up to 254 characters).';
  }
  return null;
}

String? passwordError(String? value) =>
    value == null || value.isEmpty || value.length > 1024
    ? 'Enter your password (up to 1024 characters).'
    : null;
