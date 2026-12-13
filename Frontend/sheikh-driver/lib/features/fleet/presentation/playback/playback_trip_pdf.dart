import 'dart:typed_data';

import 'package:intl/intl.dart';
import 'package:pdf/pdf.dart';
import 'package:pdf/widgets.dart' as pw;

import '../../../../core/time/tenant_time.dart';
import '../../domain/fleet_models.dart';
import 'playback_activity.dart';
import 'playback_helpers.dart';

/// One-page-or-more trip report: identity, KPIs, an activity breakdown, a
/// speed profile, and the stops and events with their times and places.
Future<Uint8List> buildTripReportPdf({
  required HistoryReplayBundle bundle,
  required String vehicleName,
  required String plate,
  required List<TripStop> stops,
  required List<TripEvent> events,
  required double overspeedKmh,
}) async {
  final points = effectivePlaybackPoints(bundle);
  final stats = PlaybackStats.fromBundle(bundle);
  final minutes = activityMinutes(points, overspeedKmh: overspeedKmh);
  final dt = DateFormat('dd MMM yyyy, h:mm a');
  final t = DateFormat('h:mm a');
  String at(DateTime d) => t.format(TenantTime.inZone(d));

  const teal = PdfColor.fromInt(0xFF0E4B52);
  const muted = PdfColor.fromInt(0xFF64748B);
  final from = points.isEmpty ? null : points.first.timestamp;
  final to = points.isEmpty ? null : points.last.timestamp;

  pw.Widget kpi(String label, String value) => pw.Expanded(
        child: pw.Container(
          padding: const pw.EdgeInsets.all(8),
          decoration: pw.BoxDecoration(
            border: pw.Border.all(color: PdfColors.grey300),
            borderRadius: pw.BorderRadius.circular(6),
          ),
          child: pw.Column(
            crossAxisAlignment: pw.CrossAxisAlignment.start,
            children: [
              pw.Text(value,
                  style: pw.TextStyle(
                      fontSize: 13, fontWeight: pw.FontWeight.bold)),
              pw.Text(label,
                  style: const pw.TextStyle(fontSize: 8, color: muted)),
            ],
          ),
        ),
      );

  final doc =
      pw.Document(title: 'Trip report · $vehicleName', author: 'SheikhGo');
  doc.addPage(
    pw.MultiPage(
      pageFormat: PdfPageFormat.a4,
      margin: const pw.EdgeInsets.all(32),
      header: (_) => pw.Row(
        mainAxisAlignment: pw.MainAxisAlignment.spaceBetween,
        children: [
          pw.Text('SheikhGo · Trip report',
              style: pw.TextStyle(color: teal, fontWeight: pw.FontWeight.bold)),
          pw.Text(DateFormat('dd MMM yyyy').format(DateTime.now()),
              style: const pw.TextStyle(fontSize: 9, color: muted)),
        ],
      ),
      footer: (c) => pw.Align(
        alignment: pw.Alignment.centerRight,
        child: pw.Text('Page ${c.pageNumber} of ${c.pagesCount}',
            style: const pw.TextStyle(fontSize: 8, color: muted)),
      ),
      build: (_) => [
        pw.SizedBox(height: 8),
        pw.Text(vehicleName,
            style: pw.TextStyle(fontSize: 20, fontWeight: pw.FontWeight.bold)),
        if (plate.isNotEmpty)
          pw.Text(plate, style: const pw.TextStyle(color: muted)),
        if (from != null && to != null)
          pw.Text(
            '${dt.format(TenantTime.inZone(from))} to ${t.format(TenantTime.inZone(to))}',
            style: const pw.TextStyle(fontSize: 10),
          ),
        pw.SizedBox(height: 14),
        pw.Row(children: [
          kpi('Distance', formatDistanceKm(stats.distanceKm)),
          pw.SizedBox(width: 6),
          kpi('Driving', formatDurationMinutes(stats.drivingMinutes)),
          pw.SizedBox(width: 6),
          kpi('Idle', formatDurationMinutes(minutes[PlaybackActivity.idle]!)),
          pw.SizedBox(width: 6),
          kpi('Max speed', '${stats.maxSpeedKmh.toStringAsFixed(0)} km/h'),
          pw.SizedBox(width: 6),
          kpi('Stops', '${stops.length}'),
        ]),
        pw.SizedBox(height: 14),
        pw.Text('Speed profile (limit ${overspeedKmh.toStringAsFixed(0)} km/h)',
            style: pw.TextStyle(fontWeight: pw.FontWeight.bold, fontSize: 11)),
        pw.SizedBox(height: 6),
        if (points.length >= 2)
          pw.SizedBox(
            height: 90,
            child: pw.Chart(
              grid: pw.CartesianGrid(
                xAxis: pw.FixedAxis([0, 0.25, 0.5, 0.75, 1],
                    buildLabel: (v) => pw.Text(
                          at(from!.add(Duration(
                              milliseconds:
                                  (to!.difference(from).inMilliseconds * v)
                                      .round()))),
                          style: const pw.TextStyle(fontSize: 7),
                        )),
                yAxis: pw.FixedAxis(
                  _yTicks(stats.maxSpeedKmh, overspeedKmh),
                  divisions: true,
                  buildLabel: (v) => pw.Text('${v.toInt()}',
                      style: const pw.TextStyle(fontSize: 7)),
                ),
              ),
              datasets: [
                pw.LineDataSet(
                  drawPoints: false,
                  isCurved: false,
                  color: teal,
                  data: _speedSeries(points),
                ),
              ],
            ),
          ),
        pw.SizedBox(height: 14),
        pw.Text('Time by activity',
            style: pw.TextStyle(fontWeight: pw.FontWeight.bold, fontSize: 11)),
        pw.SizedBox(height: 4),
        pw.TableHelper.fromTextArray(
          headers: ['Activity', 'Time'],
          data: [
            for (final a in PlaybackActivity.values)
              [playbackActivityLabel(a), formatDurationMinutes(minutes[a]!)],
          ],
          cellStyle: const pw.TextStyle(fontSize: 9),
          headerStyle:
              pw.TextStyle(fontSize: 9, fontWeight: pw.FontWeight.bold),
        ),
        if (stops.isNotEmpty) ...[
          pw.SizedBox(height: 14),
          pw.Text('Stops (${stops.length})',
              style:
                  pw.TextStyle(fontWeight: pw.FontWeight.bold, fontSize: 11)),
          pw.SizedBox(height: 4),
          pw.TableHelper.fromTextArray(
            headers: ['From', 'To', 'Duration', 'Place'],
            data: [
              for (final s in stops)
                [
                  at(s.startTime),
                  at(s.endTime),
                  formatDurationMinutesCompact(s.durationMinutes),
                  (s.address ?? '').trim().isEmpty
                      ? '${s.latitude.toStringAsFixed(5)}, ${s.longitude.toStringAsFixed(5)}'
                      : s.address!.trim(),
                ],
            ],
            cellStyle: const pw.TextStyle(fontSize: 8),
            headerStyle:
                pw.TextStyle(fontSize: 9, fontWeight: pw.FontWeight.bold),
            columnWidths: {3: const pw.FlexColumnWidth(3)},
          ),
        ],
        if (events.isNotEmpty) ...[
          pw.SizedBox(height: 14),
          pw.Text('Events (${events.length})',
              style:
                  pw.TextStyle(fontWeight: pw.FontWeight.bold, fontSize: 11)),
          pw.SizedBox(height: 4),
          pw.TableHelper.fromTextArray(
            headers: ['Time', 'Event', 'Speed', 'Place'],
            data: [
              for (final e in events)
                [
                  at(e.time),
                  (e.label ?? '').trim().isEmpty ? e.type : e.label!.trim(),
                  e.speedKmh == null
                      ? '-'
                      : '${e.speedKmh!.toStringAsFixed(0)} km/h',
                  (e.address ?? '').trim(),
                ],
            ],
            cellStyle: const pw.TextStyle(fontSize: 8),
            headerStyle:
                pw.TextStyle(fontSize: 9, fontWeight: pw.FontWeight.bold),
            columnWidths: {
              1: const pw.FlexColumnWidth(2),
              3: const pw.FlexColumnWidth(3)
            },
          ),
        ],
      ],
    ),
  );
  return doc.save();
}

List<num> _yTicks(double max, double limit) {
  final top = ((max > limit ? max : limit) / 20).ceil() * 20;
  return [for (var v = 0; v <= top; v += 20) v];
}

/// Time-normalised (0..1) speed series, thinned to ~200 points.
List<pw.PointChartValue> _speedSeries(List<HistoryReplayPoint> points) {
  final t0 = points.first.timestamp;
  final total = points.last.timestamp.difference(t0).inMilliseconds;
  if (total <= 0) return const [];
  final step = (points.length / 200).ceil().clamp(1, points.length);
  return [
    for (var i = 0; i < points.length; i += step)
      pw.PointChartValue(
        points[i].timestamp.difference(t0).inMilliseconds / total,
        points[i].speedKmh,
      ),
  ];
}
