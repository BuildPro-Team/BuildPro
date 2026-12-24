import '../theme/build_pro_tokens.dart';

/// Tone for persisted API status codes, shared by every screen that renders a status pill. Labels stay with their
/// features; only the visual tone is centralized here.
BpTone statusTone(String status) => switch (status) {
  'APPROVED' ||
  'ACTIVE' ||
  'ISSUED' ||
  'SUBMITTED' ||
  'COMPLETED' ||
  'DELIVERED' ||
  'AVAILABLE' ||
  'INVITED' => BpTone.success,
  'PENDING_APPROVAL' ||
  'IN_PROGRESS' ||
  'DISPATCHED' ||
  'PENDING' => BpTone.warning,
  'MODIFICATION_REQUESTED' => BpTone.accent,
  'REJECTED' ||
  'CANCELLED' ||
  'REVOKED' ||
  'INACTIVE' ||
  'UNAVAILABLE' => BpTone.error,
  _ => BpTone.neutral,
};

const taskLifecycle = ['NOT_STARTED', 'IN_PROGRESS', 'COMPLETED'];
const shipmentLifecycle = ['PREPARING', 'DISPATCHED', 'DELIVERED'];
