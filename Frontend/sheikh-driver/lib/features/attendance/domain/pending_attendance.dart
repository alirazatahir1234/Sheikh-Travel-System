import '../../../core/offline/offline_models.dart';
import 'attendance_model.dart';

/// Note on check-ins / check-outs saved on the phone and not yet sent.
const pendingAttendanceNote = 'Saved on this phone. Waiting to sync.';

/// Adds clock-ins / clock-outs still waiting in the offline outbox to the
/// history, so the clock card shows the driver as clocked in right after a
/// queued check-in instead of offering Clock in again. Refused items
/// (conflicts) are not shown as done.
List<AttendanceRecord> withPendingAttendance(
  List<AttendanceRecord> records,
  Iterable<OfflineOperation> ops,
) {
  final pending = ops
      .where((o) =>
          o.status != OfflineOpStatus.conflict &&
          (o.type == OfflineOpType.attendanceCheckIn ||
              o.type == OfflineOpType.attendanceCheckOut))
      .map(
        (o) => AttendanceRecord(
          id: 0,
          attendanceType: o.type == OfflineOpType.attendanceCheckIn
              ? 'CheckIn'
              : 'CheckOut',
          recordedAt: o.createdAt,
          latitude: (o.payload['latitude'] as num?)?.toDouble(),
          longitude: (o.payload['longitude'] as num?)?.toDouble(),
          notes: pendingAttendanceNote,
        ),
      );
  if (pending.isEmpty) return records;
  return [...records, ...pending]
    ..sort((a, b) => b.recordedAt.compareTo(a.recordedAt));
}
