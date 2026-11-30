/// The answer to a driver's problem report (API: ReportIssueResultDto). The advice is fixed text from the server's
/// safety rules, never written by an AI model.
class ReportIssueResult {
  const ReportIssueResult({
    required this.requestId,
    required this.requestNumber,
    required this.plate,
    required this.severity,
    required this.adviceTitle,
    required this.adviceEnglish,
    required this.adviceUrdu,
    required this.facts,
  });

  final int requestId;
  final String requestNumber;
  final String plate;

  /// Critical | High | Medium | Low.
  final String severity;
  final String adviceTitle;
  final String adviceEnglish;
  final String adviceUrdu;
  final List<String> facts;

  bool get isUrgent => severity == 'Critical' || severity == 'High';

  factory ReportIssueResult.fromJson(Map<String, dynamic> json) => ReportIssueResult(
        requestId: (json['requestId'] as num?)?.toInt() ?? 0,
        requestNumber: json['requestNumber'] as String? ?? '',
        plate: json['plate'] as String? ?? '',
        severity: json['severity'] as String? ?? 'Medium',
        adviceTitle: json['adviceTitle'] as String? ?? '',
        adviceEnglish: json['adviceEnglish'] as String? ?? '',
        adviceUrdu: json['adviceUrdu'] as String? ?? '',
        facts: (json['facts'] as List? ?? const []).map((e) => e.toString()).toList(),
      );
}
