import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/core/offline/offline_models.dart';
import 'package:sheikh_go_driver/core/offline/offline_sync_service.dart';

OfflineOperation _inspection(
        Map<String, dynamic> payload, List<String> files) =>
    OfflineOperation(
      id: 'op-1',
      type: OfflineOpType.inspectionSubmit,
      payload: payload,
      createdAt: DateTime.utc(2026, 12, 1),
      filePaths: files,
    );

void main() {
  group('classifyReplayResponse', () {
    test('2xx with success:true is synced', () {
      expect(
        classifyReplayResponse(status: 200, body: {'success': true, 'data': 5}),
        ReplayVerdict.synced,
      );
    });

    test('2xx without an envelope is synced (legacy payloads)', () {
      expect(classifyReplayResponse(status: 204, body: null),
          ReplayVerdict.synced);
    });

    test('HTTP 200 with success:false is a rejection, not a sync', () {
      expect(
        classifyReplayResponse(
          status: 200,
          body: {'success': false, 'message': 'Vehicle is not assigned to you'},
        ),
        ReplayVerdict.rejected,
      );
    });

    test('a transition refusal is a rejection, not "already applied"', () {
      expect(
        classifyReplayResponse(
          status: 400,
          body: {
            'success': false,
            'message': 'Action Complete is not allowed from status Cancelled.',
          },
        ),
        ReplayVerdict.rejected,
      );
      expect(
        classifyReplayResponse(
          status: 409,
          body: {'message': 'Cannot transition from Cancelled to Completed.'},
        ),
        ReplayVerdict.rejected,
      );
    });

    test('an explicit "already" answer counts as applied', () {
      expect(
        classifyReplayResponse(
          status: 200,
          body: {
            'success': false,
            'message': 'Already checked in for today.',
            'code': 'ATTENDANCE_DUPLICATE_CHECKIN',
          },
        ),
        ReplayVerdict.alreadyApplied,
      );
      expect(
        classifyReplayResponse(
          status: 409,
          body: {'message': 'Payment already settled for this trip.'},
        ),
        ReplayVerdict.alreadyApplied,
      );
    });

    test('server errors are retried', () {
      expect(classifyReplayResponse(status: 503, body: 'down'),
          ReplayVerdict.retry);
    });

    test('the rejection message comes from the envelope', () {
      expect(
        replayRejectionMessage({'success': false, 'message': 'Too old'}),
        'Too old',
      );
      expect(replayRejectionMessage(null, fallback: 'x'), 'x');
    });
  });

  group('inspectionReplayPhotoPaths', () {
    test('each photo once and never the signature', () {
      final op = _inspection(
        {
          'photoPaths': ['/d/a.jpg', '/d/b.jpg'],
          'signaturePath': '/d/123_sig.png',
        },
        ['/d/a.jpg', '/d/b.jpg', '/d/123_sig.png'],
      );
      expect(inspectionReplayPhotoPaths(op), ['/d/a.jpg', '/d/b.jpg']);
    });

    test('older items without photoPaths fall back to filePaths', () {
      final op = _inspection(
        {'signaturePath': '/d/s.png'},
        ['/d/a.jpg', '/d/a.jpg', '/d/s.png', '/d/signature.png'],
      );
      expect(inspectionReplayPhotoPaths(op), ['/d/a.jpg']);
    });

    test('capped at 8 like the online submit', () {
      final photos = List.generate(12, (i) => '/d/$i.jpg');
      final op = _inspection({'photoPaths': photos}, photos);
      expect(inspectionReplayPhotoPaths(op), hasLength(8));
    });
  });

  test('online try and replay share one idempotency key', () {
    expect(idempotencyHeaders('k1'), {
      'Idempotency-Key': 'k1',
      'X-Client-Op-Id': 'k1',
    });
  });
}
