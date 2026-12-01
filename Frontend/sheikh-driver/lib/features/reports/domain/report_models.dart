import '../../../core/l10n/l10n.dart';

class FleetReportColumn {
  const FleetReportColumn({
    required this.key,
    required this.label,
    required this.format,
  });

  final String key;
  final String label;
  final String format;

  factory FleetReportColumn.fromJson(Map<String, dynamic> json) {
    return FleetReportColumn(
      key: json['key'] as String? ?? '',
      label: json['label'] as String? ?? '',
      format: json['format'] as String? ?? 'text',
    );
  }
}

class FleetReportRow {
  const FleetReportRow({
    required this.key,
    required this.label,
    required this.count,
    required this.totalValue,
    required this.fields,
  });

  final String key;
  final String label;
  final int count;
  final double totalValue;
  final Map<String, dynamic> fields;

  factory FleetReportRow.fromJson(Map<String, dynamic> json) {
    final rawFields = json['fields'];
    final fields = <String, dynamic>{};
    if (rawFields is Map) {
      rawFields.forEach((k, v) => fields[k.toString()] = v);
    }
    return FleetReportRow(
      key: json['key'] as String? ?? '',
      label: json['label'] as String? ?? '',
      count: json['count'] as int? ?? 0,
      totalValue: (json['totalValue'] as num? ?? 0)
              .toDouble(),
      fields: fields,
    );
  }
}

class FleetReport {
  const FleetReport({
    required this.reportType,
    required this.title,
    required this.columns,
    required this.rows,
    required this.totalValue,
    this.summary = const {},
  });

  final String reportType;
  final String title;
  final List<FleetReportColumn> columns;
  final List<FleetReportRow> rows;
  final double totalValue;
  final Map<String, dynamic> summary;

  factory FleetReport.fromJson(Map<String, dynamic> json) {
    final cols = json['columns'];
    final rows = json['rows'];
    final summaryRaw = json['summary'];
    final summary = <String, dynamic>{};
    if (summaryRaw is Map) {
      summaryRaw.forEach((k, v) => summary[k.toString()] = v);
    }
    return FleetReport(
      reportType: json['reportType'] as String? ?? '',
      title: json['title'] as String? ?? L10n.current.report,
      columns: cols is List
          ? cols
              .whereType<Map<dynamic, dynamic>>()
              .map((e) =>
                  FleetReportColumn.fromJson(Map<String, dynamic>.from(e)))
              .toList()
          : const [],
      rows: rows is List
          ? rows
              .whereType<Map<dynamic, dynamic>>()
              .map((e) => FleetReportRow.fromJson(Map<String, dynamic>.from(e)))
              .toList()
          : const [],
      totalValue: (json['totalValue'] as num? ?? 0)
              .toDouble(),
      summary: summary,
    );
  }

  static const empty = FleetReport(
    reportType: '',
    title: 'Report', // const placeholder; real reports carry a title
    columns: [],
    rows: [],
    totalValue: 0,
  );
}

class ReportTypeOption {
  const ReportTypeOption(this.id, this.label);
  final String id;
  final String label;
}

/// Sprint 4 curated set — mirrors fleet-reports reportType values.
const fleetReportTypeOptions = [
  ReportTypeOption('fuel', 'Fuel'),
  ReportTypeOption('vehicle', 'Vehicles'),
  ReportTypeOption('driver', 'Drivers'),
  ReportTypeOption('trip', 'Trips'),
  ReportTypeOption('maintenance', 'Maintenance'),
  ReportTypeOption('alert', 'Alerts'),
  ReportTypeOption('mileage', 'Mileage'),
  ReportTypeOption('idle', 'Idle'),
  ReportTypeOption('geofence', 'Geofence'),
];
