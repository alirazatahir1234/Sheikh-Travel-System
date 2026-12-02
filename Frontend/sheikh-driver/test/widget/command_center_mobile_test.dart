import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/auth/data/auth_repository.dart';
import 'package:sheikh_go_driver/features/auth/domain/auth_models.dart';
import 'package:sheikh_go_driver/features/fleet/data/fleet_api.dart';
import 'package:sheikh_go_driver/features/fleet/domain/fleet_models.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/command_approvals_screen.dart';
import 'package:sheikh_go_driver/features/fleet/presentation/immobilise_confirm_dialog.dart';

FleetSession _approver({List<String> extra = const []}) => FleetSession(
      accessToken: 'token',
      refreshToken: 'refresh',
      userId: 7,
      tenantId: 1,
      displayName: 'Approver',
      roles: const [FleetRole.superAdmin],
      permissions: [
        FleetPermissions.gpsCommandView,
        FleetPermissions.gpsCommandApprove,
        ...extra,
      ],
      authMode: AuthMode.staff,
    );

class _FakeFleetApi extends FleetApi {
  _FakeFleetApi(this.items) : super(Dio());

  List<CommandActivityItem> items;
  final decisions = <(int, bool, String?)>[];

  @override
  Future<List<CommandActivityItem>> getCommandActivity({
    String? status,
    int pageSize = 50,
  }) async =>
      items.where((i) => status == null || i.status == status).toList();

  @override
  Future<void> approveDeviceCommand({
    required int commandId,
    bool approve = true,
    String? note,
  }) async {
    decisions.add((commandId, approve, note));
    items = items.where((i) => i.id != commandId).toList();
  }
}

CommandActivityItem _item(int id, {required String requestedBy}) =>
    CommandActivityItem.fromJson({
      'id': id,
      'commandType': 'engineStop',
      'label': 'Immobilise',
      'risk': 'Critical',
      'status': 'PendingApproval',
      'requestedAt': '2026-11-30T09:00:00Z',
      'plateNumber': 'LEA $id',
      'reason': 'Unpaid rental',
      'requestedBy': requestedBy,
      'requestedByName': 'User $requestedBy',
    });

void main() {
  group('Immobilise confirmation dialog', () {
    Future<ImmobiliseConfirmation?> open(WidgetTester tester) async {
      ImmobiliseConfirmation? result;
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () async {
                result = await showImmobiliseConfirmDialog(
                  context,
                  plate: 'LEA 1234',
                  willBeArmed: true,
                );
              },
              child: const Text('open'),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();
      return result;
    }

    testWidgets('stays disabled until a reason and the plate are given',
        (tester) async {
      await open(tester);
      FilledButton confirm() => tester.widget<FilledButton>(
            find.byKey(const ValueKey('immobilise-confirm')),
          );

      expect(find.text('Arm immobilise'), findsOneWidget);
      expect(confirm().onPressed, isNull);

      await tester.tap(find.byKey(const ValueKey('immobilise-reason-Unpaid rental')));
      await tester.pump();
      expect(confirm().onPressed, isNull);

      await tester.enterText(
        find.byKey(const ValueKey('immobilise-plate')),
        'LEA 1235',
      );
      await tester.pump();
      expect(confirm().onPressed, isNull);

      await tester.enterText(
        find.byKey(const ValueKey('immobilise-plate')),
        'lea 1234',
      );
      await tester.pump();
      expect(confirm().onPressed, isNotNull);
    });

    testWidgets('returns the reason and note', (tester) async {
      ImmobiliseConfirmation? result;
      await tester.pumpWidget(
        MaterialApp(
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () async {
                result = await showImmobiliseConfirmDialog(
                  context,
                  plate: 'LEA 1234',
                  willBeArmed: false,
                );
              },
              child: const Text('open'),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const ValueKey('immobilise-reason-Other')));
      await tester.pump();
      await tester.enterText(
        find.byKey(const ValueKey('immobilise-plate')),
        'LEA1234',
      );
      await tester.pump();
      final confirm = tester.widget<FilledButton>(
        find.byKey(const ValueKey('immobilise-confirm')),
      );
      expect(confirm.onPressed, isNull, reason: '"Other" needs a note');
      await tester.enterText(
        find.byKey(const ValueKey('immobilise-note')),
        'Customer stopped answering',
      );
      await tester.pump();
      await tester.tap(find.byKey(const ValueKey('immobilise-confirm')));
      await tester.pumpAndSettle();
      expect(result?.reason, 'Other');
      expect(result?.note, 'Customer stopped answering');
    });
  });

  group('Command approvals inbox', () {
    Future<_FakeFleetApi> pumpInbox(
      WidgetTester tester,
      List<CommandActivityItem> items, {
      FleetSession? session,
    }) async {
      final api = _FakeFleetApi(items);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            fleetSessionProvider.overrideWithValue(session ?? _approver()),
            fleetApiProvider.overrideWithValue(api),
          ],
          child: const MaterialApp(home: CommandApprovalsScreen()),
        ),
      );
      await tester.pump();
      await tester.pump();
      return api;
    }

    testWidgets('lists waiting commands; own requests cannot be approved',
        (tester) async {
      await pumpInbox(tester, [
        _item(1, requestedBy: '3'),
        _item(2, requestedBy: '7'),
      ]);

      expect(find.text('Immobilise · LEA 1'), findsOneWidget);
      expect(find.text('Immobilise · LEA 2'), findsOneWidget);
      FilledButton approve(int id) =>
          tester.widget<FilledButton>(find.byKey(ValueKey('approve-$id')));
      expect(approve(1).onPressed, isNotNull);
      expect(approve(2).onPressed, isNull);
      expect(
        find.text('You asked for this one, so another person must approve it.'),
        findsOneWidget,
      );
    });

    testWidgets('approve sends the note and removes the card', (tester) async {
      final api = await pumpInbox(tester, [_item(1, requestedBy: '3')]);

      await tester.tap(find.byKey(const ValueKey('approve-1')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('decision-note')),
        'Checked with finance',
      );
      await tester.tap(find.byKey(const ValueKey('decision-confirm')));
      await tester.pump();
      await tester.pump();

      expect(api.decisions, [(1, true, 'Checked with finance')]);
      expect(find.text('Immobilise · LEA 1'), findsNothing);
      expect(find.text('Nothing is waiting for approval.'), findsOneWidget);
    });

    testWidgets('without the approve permission nothing is listed',
        (tester) async {
      await pumpInbox(
        tester,
        [_item(1, requestedBy: '3')],
        session: const FleetSession(
          accessToken: 'token',
          refreshToken: 'refresh',
          userId: 7,
          tenantId: 1,
          displayName: 'Viewer',
          roles: [FleetRole.superAdmin],
          permissions: [FleetPermissions.gpsCommandView],
          authMode: AuthMode.staff,
        ),
      );
      expect(find.text('You cannot approve device commands.'), findsOneWidget);
      expect(find.byKey(const ValueKey('approve-1')), findsNothing);
    });
  });
}
