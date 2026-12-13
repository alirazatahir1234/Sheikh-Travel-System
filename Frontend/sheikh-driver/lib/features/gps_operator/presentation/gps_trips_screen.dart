import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';
import '../../../core/api/api_response.dart';
import '../../../core/api/dio_client.dart';
import '../../../core/constants/app_theme.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_ui.dart';
import '../../../core/time/tenant_time.dart';
import '../../../core/l10n/l10n.dart';

class GpsTripSummary {
  const GpsTripSummary({
    required this.tripKey,
    required this.vehicleId,
    required this.vehicleName,
    this.startAt,
    this.endAt,
    this.distanceKm,
    this.maxSpeedKmh,
    this.avgSpeedKmh,
    this.durationMinutes,
  });

  final String tripKey;
  final int vehicleId;
  final String vehicleName;
  final DateTime? startAt;
  final DateTime? endAt;
  final double? distanceKm;
  final double? maxSpeedKmh;
  final double? avgSpeedKmh;
  final int? durationMinutes;

  factory GpsTripSummary.fromJson(Map<String, dynamic> json) {
    DateTime? parseDt(dynamic v) {
      if (v == null) return null;
      return DateTime.tryParse(v.toString());
    }

    return GpsTripSummary(
      tripKey: json['tripKey']?.toString() ?? json['id']?.toString() ?? '',
      vehicleId: (json['vehicleId'] as num?)?.toInt() ?? 0,
      vehicleName: json['vehicleName'] as String? ??
          json['plateNumber'] as String? ??
          L10n.current.vehicleIdLabel,
      startAt: parseDt(json['startAt'] ?? json['startTime']),
      endAt: parseDt(json['endAt'] ?? json['endTime']),
      distanceKm: (json['distanceKm'] as num?)?.toDouble(),
      maxSpeedKmh: (json['maxSpeedKmh'] as num?)?.toDouble(),
      avgSpeedKmh: (json['avgSpeedKmh'] as num?)?.toDouble(),
      durationMinutes: (json['durationMinutes'] as num?)?.toInt(),
    );
  }
}

/// GPS-centric trip list (distinct from ops/driver trips).
class GpsTripsScreen extends ConsumerStatefulWidget {
  const GpsTripsScreen({super.key});

  @override
  ConsumerState<GpsTripsScreen> createState() => _GpsTripsScreenState();
}

class _GpsTripsScreenState extends ConsumerState<GpsTripsScreen> {
  bool _loading = true;
  String? _error;
  List<GpsTripSummary> _trips = const [];
  String _range = 'today';

  @override
  void initState() {
    super.initState();
    unawaited(_load());
  }

  (DateTime, DateTime) _window() {
    final now = DateTime.now();
    switch (_range) {
      case 'yesterday':
        final start =
            TenantTime.dayBoundsUtc(now).$1.subtract(const Duration(days: 1));
        return (start, start.add(const Duration(days: 1)));
      case 'week':
        return (now.subtract(const Duration(days: 7)), now);
      case 'month':
        return (now.subtract(const Duration(days: 30)), now);
      case 'today':
      default:
        return (TenantTime.dayBoundsUtc(now).$1, now);
    }
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final (from, to) = _window();
      final dio = ref.read(dioProvider);
      final res = await dio.get<Map<String, dynamic>>(
        '/gps/trips',
        queryParameters: {
          'from': from.toUtc().toIso8601String(),
          'to': to.toUtc().toIso8601String(),
          'page': 1,
          'pageSize': 50,
        },
      );
      final items = ApiResponseParser.pagedItems(res.data);
      final fallback = ApiResponseParser.dataList(res.data);
      final rows = (items.isNotEmpty ? items : fallback)
          .map(GpsTripSummary.fromJson)
          .toList();
      if (mounted) setState(() => _trips = rows);
    } catch (e) {
      if (mounted) {
        setState(() => _error = ErrorHandler.message(e));
      }
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final df = DateFormat('dd MMM HH:mm');
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: Text(context.l10n.gpsTrips),
        actions: [
          IconButton(
            icon: const Icon(Icons.refresh_rounded),
            onPressed: _loading ? null : _load,
          ),
        ],
      ),
      body: Column(
        children: [
          SizedBox(
            height: 48,
            child: ListView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
              children: [
                for (final opt in [
                  ('today', context.l10n.today2),
                  ('yesterday', context.l10n.yesterday),
                  ('week', context.l10n.weekly),
                  ('month', context.l10n.monthly),
                ])
                  Padding(
                    padding: const EdgeInsetsDirectional.only(end: 8),
                    child: ChoiceChip(
                      label: Text(opt.$2),
                      selected: _range == opt.$1,
                      onSelected: (_) {
                        setState(() => _range = opt.$1);
                        unawaited(_load());
                      },
                    ),
                  ),
              ],
            ),
          ),
          Expanded(
            child: _loading
                ? const Center(child: SgBrandLoader())
                : _error != null
                    ? SgErrorView(message: _error!, onRetry: _load)
                    : _trips.isEmpty
                        ? SgEmptyState(
                            icon: Icons.route_outlined,
                            title: context.l10n.noGpsTripsInThisRange,
                            subtitle: context.l10n.selectAnotherDateRangeOrPull,
                          )
                        : RefreshIndicator(
                            onRefresh: _load,
                            child: ListView.separated(
                              padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                              itemCount: _trips.length,
                              separatorBuilder: (_, __) =>
                                  const SizedBox(height: 8),
                              itemBuilder: (context, i) {
                                final t = _trips[i];
                                return SgCard(
                                  onTap: t.vehicleId > 0 &&
                                          t.tripKey.trim().isNotEmpty
                                      ? () => context.push(
                                            Uri(
                                              path:
                                                  '/fleet/vehicles/${t.vehicleId}/history',
                                              queryParameters: {
                                                'tripKey': t.tripKey,
                                              },
                                            ).toString(),
                                          )
                                      : t.vehicleId > 0
                                          ? () => context.push(
                                                '/fleet/vehicles/${t.vehicleId}/history',
                                              )
                                          : null,
                                  child: Column(
                                    crossAxisAlignment:
                                        CrossAxisAlignment.start,
                                    children: [
                                      Text(
                                        t.vehicleName,
                                        style: const TextStyle(
                                          fontWeight: FontWeight.w700,
                                          fontSize: 15,
                                        ),
                                      ),
                                      const SizedBox(height: 4),
                                      Text(
                                        [
                                          if (t.startAt != null)
                                            df.format(
                                                TenantTime.inZone(t.startAt!)),
                                          if (t.endAt != null)
                                            '→ ${df.format(TenantTime.inZone(t.endAt!))}',
                                        ].join(' '),
                                        style: TextStyle(
                                          fontSize: 12,
                                          color: context.sg.textSecondary,
                                        ),
                                      ),
                                      const SizedBox(height: 8),
                                      Wrap(
                                        spacing: 12,
                                        children: [
                                          if (t.distanceKm != null)
                                            Text(
                                              context.l10n.km2(t.distanceKm!
                                                  .toStringAsFixed(1)),
                                              style: const TextStyle(
                                                  fontWeight: FontWeight.w600),
                                            ),
                                          if (t.durationMinutes != null)
                                            Text(context.l10n
                                                .min(t.durationMinutes ?? 0)),
                                          if (t.maxSpeedKmh != null)
                                            Text(
                                              context.l10n.maxKmH(t.maxSpeedKmh!
                                                  .toStringAsFixed(0)),
                                            ),
                                        ],
                                      ),
                                    ],
                                  ),
                                );
                              },
                            ),
                          ),
          ),
        ],
      ),
    );
  }
}
