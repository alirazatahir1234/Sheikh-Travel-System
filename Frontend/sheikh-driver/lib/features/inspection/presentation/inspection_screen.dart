import 'dart:io';
import 'dart:ui' as ui;
import 'package:flutter/material.dart';
import '../../../core/errors/error_handler.dart';
import '../../../shared/widgets/sg_ui.dart';
import 'package:flutter/rendering.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';
import 'package:intl/intl.dart';
import '../../../core/constants/app_theme.dart';
import '../../../shared/widgets/sg_keyboard_fields.dart';
import '../data/inspection_api.dart';
import '../domain/inspection_models.dart';

final _templateProvider = FutureProvider.autoDispose<InspectionTemplate>(
  (ref) => ref.read(inspectionApiProvider).getTemplate(),
);

final _vehiclesProvider = FutureProvider.autoDispose<List<InspectionVehicle>>(
  (ref) => ref.read(inspectionApiProvider).getVehicles(),
);

final _historyProvider = FutureProvider.autoDispose<List<InspectionSummary>>(
  (ref) => ref.read(inspectionApiProvider).getHistory(),
);

class InspectionScreen extends ConsumerStatefulWidget {
  const InspectionScreen({super.key});

  @override
  ConsumerState<InspectionScreen> createState() => _InspectionScreenState();
}

class _InspectionScreenState extends ConsumerState<InspectionScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabs;

  @override
  void initState() {
    super.initState();
    _tabs = TabController(length: 2, vsync: this);
  }

  @override
  void dispose() {
    _tabs.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: context.sg.surface,
      appBar: AppBar(
        title: const Text('Vehicle Inspection'),
        bottom: TabBar(
          controller: _tabs,
          labelColor: AppColors.primary,
          unselectedLabelColor: context.sg.textSecondary,
          indicatorColor: AppColors.primary,
          tabs: const [
            Tab(text: 'New check'),
            Tab(text: 'History'),
          ],
        ),
      ),
      body: TabBarView(
        controller: _tabs,
        children: [
          _NewInspectionTab(
            onSubmitted: () {
              ref.invalidate(_historyProvider);
              _tabs.animateTo(1);
            },
          ),
          const _HistoryTab(),
        ],
      ),
    );
  }
}

class _NewInspectionTab extends ConsumerStatefulWidget {
  const _NewInspectionTab({required this.onSubmitted});
  final VoidCallback onSubmitted;

  @override
  ConsumerState<_NewInspectionTab> createState() => _NewInspectionTabState();
}

class _NewInspectionTabState extends ConsumerState<_NewInspectionTab> {
  final _odometerCtrl = TextEditingController();
  final _commentsCtrl = TextEditingController();
  final _sigKey = GlobalKey();
  final List<_StrokePoint?> _strokes = [];
  final List<File> _photos = [];
  final Map<String, InspectionResultItem> _results = {};
  int? _vehicleId;
  bool _busy = false;

  @override
  void dispose() {
    _odometerCtrl.dispose();
    _commentsCtrl.dispose();
    super.dispose();
  }

  /// Section label icons per Stitch Teal Velocity design.
  static const _sectionIcons = <String, IconData>{
    'Exterior & Glass': Icons.directions_car_outlined,
    'Cabin & Chauffeur Protocol': Icons.airline_seat_recline_extra_outlined,
    'Mechanical & Safety': Icons.build_outlined,
    'Compliance & Verification': Icons.verified_user_outlined,
    'General': Icons.checklist_rounded,
  };

  List<Widget> _buildGroupedChecklist(
    BuildContext context,
    InspectionTemplate template,
  ) {
    final groups = groupByCategory(template.items);
    final widgets = <Widget>[];
    var sectionIndex = 0;
    final sectionLabels = ['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H'];

    for (final entry in groups.entries) {
      final category = entry.key;
      final items = entry.value;
      final checked = items.where((i) =>
          _results[i.key]?.status == 'Pass').length;
      final label = sectionIndex < sectionLabels.length
          ? sectionLabels[sectionIndex]
          : '${sectionIndex + 1}';
      final icon = _sectionIcons[category] ?? Icons.checklist_rounded;

      // Section header
      widgets.add(
        Container(
          margin: EdgeInsets.only(bottom: 8, top: sectionIndex > 0 ? 12 : 0),
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
          decoration: BoxDecoration(
            color: AppColors.primary.withValues(alpha: 0.08),
            borderRadius: BorderRadius.circular(AppRadii.sm),
          ),
          child: Row(
            children: [
              Icon(icon, size: 18, color: AppColors.primary),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  '$label. $category',
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: FontWeight.w700,
                    color: context.sg.textPrimary,
                  ),
                ),
              ),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                decoration: BoxDecoration(
                  color: checked == items.length
                      ? AppColors.success.withValues(alpha: 0.15)
                      : AppColors.chipBg,
                  borderRadius: BorderRadius.circular(AppRadii.pill),
                ),
                child: Text(
                  '$checked / ${items.length} Checked',
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w700,
                    color: checked == items.length
                        ? AppColors.success
                        : context.sg.textSecondary,
                  ),
                ),
              ),
            ],
          ),
        ),
      );

      // Items in this section
      for (final item in items) {
        final result = _results[item.key]!;
        final isPassed = result.status == 'Pass';
        widgets.add(
          Card(
            margin: const EdgeInsets.only(bottom: 6),
            child: Padding(
              padding: const EdgeInsets.all(12),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Icon(
                        isPassed
                            ? Icons.check_box_rounded
                            : Icons.check_box_outline_blank_rounded,
                        color: isPassed
                            ? AppColors.success
                            : context.sg.textMuted,
                        size: 20,
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Text(
                          item.required ? '${item.label} *' : item.label,
                          style: const TextStyle(
                            fontWeight: FontWeight.w600,
                            fontSize: 14,
                          ),
                        ),
                      ),
                      // Status badge
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 8,
                          vertical: 3,
                        ),
                        decoration: BoxDecoration(
                          color: _statusBadgeColor(result.status)
                              .withValues(alpha: 0.12),
                          borderRadius: BorderRadius.circular(AppRadii.pill),
                        ),
                        child: Text(
                          result.status.toUpperCase(),
                          style: TextStyle(
                            fontSize: 10,
                            fontWeight: FontWeight.w700,
                            color: _statusBadgeColor(result.status),
                          ),
                        ),
                      ),
                    ],
                  ),
                  if (item.description != null) ...[
                    const SizedBox(height: 4),
                    Padding(
                      padding: const EdgeInsets.only(left: 28),
                      child: Text(
                        item.description!,
                        style: TextStyle(
                          fontSize: 12,
                          color: context.sg.textSecondary,
                        ),
                      ),
                    ),
                  ],
                  const SizedBox(height: 8),
                  SegmentedButton<String>(
                    segments: const [
                      ButtonSegment(value: 'Pass', label: Text('Pass')),
                      ButtonSegment(value: 'Warning', label: Text('Warn')),
                      ButtonSegment(value: 'Fail', label: Text('Fail')),
                    ],
                    selected: {result.status},
                    onSelectionChanged: (s) =>
                        setState(() => result.status = s.first),
                  ),
                ],
              ),
            ),
          ),
        );
      }
      sectionIndex++;
    }
    return widgets;
  }

  Color _statusBadgeColor(String status) => switch (status) {
        'Pass' => AppColors.success,
        'Warning' => AppColors.warning,
        'Fail' => AppColors.error,
        _ => AppColors.primary,
      };

  void _ensureResults(InspectionTemplate template) {
    for (final item in template.items) {
      _results.putIfAbsent(
        item.key,
        () => InspectionResultItem(key: item.key, status: 'Pass'),
      );
    }
  }

  Future<void> _pickPhoto(ImageSource source) async {
    final picker = ImagePicker();
    final x = await picker.pickImage(
      source: source,
      imageQuality: 70,
      maxWidth: 1600,
    );
    if (x == null) return;
    setState(() => _photos.add(File(x.path)));
  }

  Future<File?> _exportSignature() async {
    if (_strokes.whereType<_StrokePoint>().isEmpty) return null;
    final boundary =
        _sigKey.currentContext?.findRenderObject() as RenderRepaintBoundary?;
    if (boundary == null) return null;
    final image = await boundary.toImage(pixelRatio: 2);
    final bytes = await image.toByteData(format: ui.ImageByteFormat.png);
    if (bytes == null) return null;
    final dir = Directory.systemTemp;
    final file =
        File('${dir.path}/sig_${DateTime.now().millisecondsSinceEpoch}.png');
    await file.writeAsBytes(bytes.buffer.asUint8List());
    return file;
  }

  Future<void> _submit(InspectionTemplate template) async {
    if (_vehicleId == null) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Select a vehicle')),
      );
      return;
    }
    for (final item in template.items.where((i) => i.required)) {
      if (!_results.containsKey(item.key)) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Complete: ${item.label}')),
        );
        return;
      }
    }

    setState(() => _busy = true);
    try {
      final sig = await _exportSignature();
      final id = await ref.read(inspectionApiProvider).submit(
            vehicleId: _vehicleId!,
            templateId: template.id,
            results: _results.values.toList(),
            odometer: double.tryParse(_odometerCtrl.text.trim()),
            comments: _commentsCtrl.text.trim().isEmpty
                ? null
                : _commentsCtrl.text.trim(),
            photos: _photos,
            signature: sig,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(id == 0
              ? 'Inspection saved offline — will sync when online'
              : 'Inspection submitted'),
          backgroundColor: id == 0 ? AppColors.warning : AppColors.success,
        ),
      );
      setState(() {
        _photos.clear();
        _strokes.clear();
        _commentsCtrl.clear();
        _odometerCtrl.clear();
        for (final r in _results.values) {
          r.status = 'Pass';
          r.comment = null;
        }
      });
      widget.onSubmitted();
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ErrorHandler.message(e)), backgroundColor: AppColors.error),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final templateAsync = ref.watch(_templateProvider);
    final vehiclesAsync = ref.watch(_vehiclesProvider);

    return templateAsync.when(
      loading: () => const Center(child: SgBrandLoader()),
      error: (e, _) => SgErrorView(message: ErrorHandler.message(e)),
      data: (template) {
        _ensureResults(template);
        return ListView(
          padding: const EdgeInsets.all(16),
          children: [
            Text(template.name,
                style:
                    const TextStyle(fontWeight: FontWeight.w700, fontSize: 16)),
            if (template.description != null) ...[
              const SizedBox(height: 4),
              Text(template.description!,
                  style:
                      TextStyle(color: context.sg.textSecondary, fontSize: 13)),
            ],
            const SizedBox(height: 16),
            vehiclesAsync.when(
              loading: () => const LinearProgressIndicator(),
              error: (e, _) => Text(ErrorHandler.message(e)),
              data: (vehicles) {
                if (vehicles.isEmpty) {
                  return const Text(
                    'No vehicles available. Assign a vehicle to a trip first.',
                    style: TextStyle(color: AppColors.error),
                  );
                }
                _vehicleId ??= vehicles.first.id;
                return DropdownMenu<int>(
                  width: double.infinity,
                  initialSelection: _vehicleId,
                  label: const Text('Vehicle'),
                  dropdownMenuEntries: vehicles
                      .map(
                          (v) => DropdownMenuEntry(value: v.id, label: v.label))
                      .toList(),
                  onSelected: (v) {
                    if (v != null) setState(() => _vehicleId = v);
                  },
                );
              },
            ),
            const SizedBox(height: 12),
            SgSheetAmountFormField(
              controller: _odometerCtrl,
              label: 'Odometer reading',
              unit: 'km',
              allowDecimal: false,
              helperExample: 'e.g. 45210',
            ),
            const SizedBox(height: 16),
            // Progress bar
            Builder(builder: (context) {
              final total = template.items.length;
              final checked = _results.values.where((r) => r.status == 'Pass').length;
              final pct = total > 0 ? (checked / total * 100).round() : 0;
              return Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Text(
                        '$checked of $total Checked',
                        style: TextStyle(
                          fontSize: 13,
                          fontWeight: FontWeight.w700,
                          color: context.sg.textPrimary,
                        ),
                      ),
                      Text(
                        '  (${total - checked} remaining)',
                        style: TextStyle(
                          fontSize: 12,
                          color: context.sg.textSecondary,
                        ),
                      ),
                      const Spacer(),
                      Text(
                        '$pct%',
                        style: TextStyle(
                          fontSize: 13,
                          fontWeight: FontWeight.w700,
                          color: AppColors.primary,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 6),
                  ClipRRect(
                    borderRadius: BorderRadius.circular(4),
                    child: LinearProgressIndicator(
                      value: total > 0 ? checked / total : 0,
                      minHeight: 6,
                      backgroundColor: AppColors.chipBg,
                      valueColor: AlwaysStoppedAnimation<Color>(
                        pct == 100 ? AppColors.success : AppColors.primary,
                      ),
                    ),
                  ),
                ],
              );
            }),
            const SizedBox(height: 16),
            // Grouped checklist sections per Stitch design
            ..._buildGroupedChecklist(context, template),
            const SizedBox(height: 8),
            const Text('Photos', style: TextStyle(fontWeight: FontWeight.w700)),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                ..._photos.map((f) => ClipRRect(
                      borderRadius: BorderRadius.circular(8),
                      child: Image.file(f,
                          width: 72, height: 72, fit: BoxFit.cover),
                    )),
                OutlinedButton.icon(
                  onPressed: () => _pickPhoto(ImageSource.camera),
                  icon: const Icon(Icons.camera_alt),
                  label: const Text('Camera'),
                ),
                OutlinedButton.icon(
                  onPressed: () => _pickPhoto(ImageSource.gallery),
                  icon: const Icon(Icons.photo_library),
                  label: const Text('Gallery'),
                ),
              ],
            ),
            const SizedBox(height: 16),
            const Text('Signature',
                style: TextStyle(fontWeight: FontWeight.w700)),
            const SizedBox(height: 8),
            Container(
              height: 140,
              decoration: BoxDecoration(
                border: Border.all(color: context.sg.divider),
                borderRadius: BorderRadius.circular(12),
                color: Colors.white,
              ),
              child: ClipRRect(
                borderRadius: BorderRadius.circular(12),
                child: RepaintBoundary(
                  key: _sigKey,
                  child: GestureDetector(
                    onPanStart: (d) => setState(
                        () => _strokes.add(_StrokePoint(d.localPosition))),
                    onPanUpdate: (d) => setState(
                        () => _strokes.add(_StrokePoint(d.localPosition))),
                    onPanEnd: (_) => setState(() => _strokes.add(null)),
                    child: CustomPaint(
                      painter: _SignaturePainter(_strokes),
                      child: const SizedBox.expand(),
                    ),
                  ),
                ),
              ),
            ),
            Align(
              alignment: AlignmentDirectional.centerEnd,
              child: TextButton(
                onPressed: () => setState(() => _strokes.clear()),
                child: const Text('Clear signature'),
              ),
            ),
            SgSheetTextFormField(
              controller: _commentsCtrl,
              label: 'Comments',
              maxLines: 3,
              textCapitalization: TextCapitalization.sentences,
            ),
            const SizedBox(height: 20),
            FilledButton.icon(
              onPressed: _busy ? null : () => _submit(template),
              icon: _busy
                  ? const SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : const Icon(Icons.fact_check),
              label: const Text('Submit Inspection'),
              style: FilledButton.styleFrom(
                  minimumSize: const Size.fromHeight(48)),
            ),
            const SizedBox(height: 24),
          ],
        );
      },
    );
  }
}

class _HistoryTab extends ConsumerWidget {
  const _HistoryTab();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final async = ref.watch(_historyProvider);
    return async.when(
      loading: () => const Center(child: SgBrandLoader()),
      error: (e, _) => Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(ErrorHandler.message(e)),
            FilledButton(
              onPressed: () => ref.invalidate(_historyProvider),
              child: const Text('Retry'),
            ),
          ],
        ),
      ),
      data: (items) {
        if (items.isEmpty) {
          return const Center(child: Text('No inspections yet'));
        }
        final fmt = DateFormat('dd MMM yyyy, HH:mm');
        return RefreshIndicator(
          onRefresh: () async => ref.invalidate(_historyProvider),
          child: ListView.separated(
            padding: const EdgeInsets.all(16),
            itemCount: items.length,
            separatorBuilder: (_, __) => const SizedBox(height: 8),
            itemBuilder: (_, i) {
              final item = items[i];
              final color = switch (item.result) {
                'Fail' => AppColors.error,
                'Warning' => AppColors.warning,
                _ => AppColors.success,
              };
              return Card(
                child: ListTile(
                  leading: CircleAvatar(
                    backgroundColor: color.withValues(alpha: 0.15),
                    child: Icon(Icons.fact_check, color: color),
                  ),
                  title: Text(item.vehicleName ?? 'Vehicle #${item.vehicleId}'),
                  subtitle: Text(
                    '${fmt.format(item.inspectionDate.toLocal())}'
                    '${item.photoCount > 0 ? ' · ${item.photoCount} photos' : ''}'
                    '${item.hasSignature ? ' · signed' : ''}',
                  ),
                  trailing: Text(
                    item.result,
                    style: TextStyle(color: color, fontWeight: FontWeight.w700),
                  ),
                ),
              );
            },
          ),
        );
      },
    );
  }
}

class _StrokePoint {
  _StrokePoint(this.offset);
  final Offset offset;
}

class _SignaturePainter extends CustomPainter {
  _SignaturePainter(this.points);
  final List<_StrokePoint?> points;

  @override
  void paint(Canvas canvas, Size size) {
    final paint = Paint()
      ..color = Colors.black87
      ..strokeWidth = 2.5
      ..strokeCap = StrokeCap.round
      ..style = PaintingStyle.stroke;
    for (var i = 0; i < points.length - 1; i++) {
      final a = points[i];
      final b = points[i + 1];
      if (a != null && b != null) {
        canvas.drawLine(a.offset, b.offset, paint);
      }
    }
  }

  @override
  bool shouldRepaint(covariant _SignaturePainter oldDelegate) => true;
}
