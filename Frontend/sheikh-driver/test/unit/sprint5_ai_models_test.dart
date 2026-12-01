import 'package:flutter_test/flutter_test.dart';
import 'package:sheikh_go_driver/features/ai/domain/ai_chat_models.dart';

void main() {
  test('AiChatTurnResponse parses vehicle cards (max 3) with Live/Stale/Offline', () {
    final now = DateTime.utc(2026, 11, 30, 11, 40);
    final r = AiChatTurnResponse.fromJson({
      'sessionId': 's',
      'answer': 'BWY 217 Pasrur mein khari hai.',
      'mode': 'mcp+llm',
      'usedLlm': true,
      'provider': 'DeepInfra',
      'cards': [
        {
          'kind': 'vehicle',
          'vehicleId': 2005,
          'plate': 'BWY 217',
          'status': 'Parked',
          'address': 'Pasrur, Punjab',
          'lastUpdateUtc': '2026-11-30T06:40:00Z',
          'actions': [],
        },
        {'vehicleId': 1, 'status': 'Moving', 'lastUpdateUtc': '2026-11-30T11:38:00'},
        {'vehicleId': 2, 'status': 'Idle', 'lastUpdateUtc': '2026-11-30T11:20:00Z'},
        {'vehicleId': 3, 'status': 'Idle'},
      ],
    });

    expect(r.cards, hasLength(3));
    final c = r.cards.first;
    expect(c.title, 'BWY 217');
    expect(c.status, 'Parked');
    expect(c.address, 'Pasrur, Punjab');
    expect(c.freshness(now), 'Offline');
    expect(r.cards[1].title, 'Vehicle 1');
    expect(r.cards[1].freshness(now), 'Live', reason: 'no Z = UTC from the API');
    expect(r.cards[2].freshness(now), 'Stale');
  });

  test('AiChatTurnResponse without cards keeps an empty list', () {
    final r = AiChatTurnResponse.fromJson({'sessionId': 's', 'answer': 'ok'});
    expect(r.cards, isEmpty);
  });

  test('AiChatTurnResponse parses gateway payload and pending confirm', () {
    final r = AiChatTurnResponse.fromJson({
      'sessionId': '11111111-1111-1111-1111-111111111111',
      'answer': 'Ready to assign driver 5 to booking 12.',
      'mode': 'tools_only',
      'usedLlm': false,
      'provider': 'Ollama',
      'model': 'mistral',
      'suggestedPrompts': ['Show offline vehicles'],
      'toolsUsed': ['AssignDriver', 'pending_confirm', 'llm_fallback'],
    });

    expect(r.sessionId, contains('1111'));
    expect(r.pendingConfirmation, isTrue);
    expect(r.displayTools, ['AssignDriver']);
    expect(r.suggestedPrompts, hasLength(1));
  });

  test('AiProviderHealth parses status strip fields', () {
    final h = AiProviderHealth.fromJson({
      'provider': 'Ollama',
      'model': 'mistral',
      'endpoint': 'http://127.0.0.1:11434',
      'configured': true,
      'reachable': false,
      'statusMessage': 'Cannot reach Ollama.',
    });
    expect(h.configured, isTrue);
    expect(h.reachable, isFalse);
  });

  test('AiChatSession and message parse history payloads', () {
    final s = AiChatSession.fromJson({
      'id': 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee',
      'title': 'Fleet health',
      'createdAt': '2026-07-21T10:00:00Z',
      'updatedAt': '2026-07-21T10:05:00Z',
      'messageCount': 4,
    });
    final m = AiChatMessage.fromJson({
      'role': 'assistant',
      'content': 'OK',
      'structuredPayload': '{"summary":{"total":1,"online":1}}',
      'toolUsed': 'get_fleet_status',
      'createdAt': '2026-07-21T10:01:00Z',
    });
    expect(s.messageCount, 4);
    expect(m.isAssistant, isTrue);
    expect(m.structuredPayload, isNotNull);
    expect(m.toolUsed, 'get_fleet_status');
  });

  test('AiVehicleCard reads model, driver and position for the card', () {
    final c = AiVehicleCard.fromJson({
      'kind': 'vehicle',
      'vehicleId': 2005,
      'plate': 'BWY 217',
      'name': 'Corolla',
      'status': 'Parked',
      'latitude': 32.26137,
      'longitude': 74.66131,
      'address': 'Pasrur, Punjab, Pakistan',
      'speedKmh': 0,
      'lastUpdateUtc': '2026-12-01T05:56:00Z',
      'model': 'Toyota Hiace 2022',
      'driverId': 41,
      'driverName': 'Ahmed Khan',
      'driverPhone': '0300-123 4567',
      'actions': [],
    });
    expect(c.subtitle, 'Toyota Hiace 2022');
    expect(c.place(1), 'Pasrur');
    expect(c.place(2), 'Pasrur, Punjab');
    expect(c.coordinatesLabel, '32.2614°N, 74.6613°E');
    expect(c.speedLabel, '0 km/h');
    expect(c.driverInitials, 'AK');
    expect(c.telUri.toString(), 'tel:03001234567');
    expect(c.externalMapUrl,
        'https://www.google.com/maps/search/?api=1&query=32.261370,74.661310');
  });

  test('AiVehicleCard without driver or position stays readable', () {
    final c = AiVehicleCard.fromJson({'vehicleId': 7, 'plate': 'LEB 1', 'name': 'Van', 'status': 'Offline'});
    expect(c.hasPosition, isFalse);
    expect(c.coordinatesLabel, '');
    expect(c.externalMapUrl, isNull);
    expect(c.subtitle, 'Van');
    expect(c.driverInitials, '');
    expect(c.telUri, isNull);
    expect(c.speedLabel, '—');
  });
}
