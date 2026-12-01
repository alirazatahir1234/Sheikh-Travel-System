import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// Low #32: every path in ApiEndpoints must exist as a route on the backend
/// (same repository). Catches dead constants and typos before a phone gets a
/// 404 in production.
///
/// App side: `lib/core/api/api_endpoints.dart` is read as text; `$id` and
/// `${...}` become `{}`, query strings are dropped.
/// Backend side: `[Route]` on each controller joined with the action's
/// `[HttpGet]` / `[HttpPost]` / ... / `[Route]` templates; `[controller]`
/// is the class name without `Controller`; `{id:int}` becomes `{}`.
/// Matching ignores case, as ASP.NET routing does.

const _backendControllers = '../../Backend/SheikhTravelSystem.API/Controllers';

/// Known open defects, each tracked as its own finding. Remove an entry when
/// it is fixed; the test fails if an entry starts resolving.
const _knownMissing = <String, String>{
  'ownerEarnings':
      'Mobile audit High: GET /settlements/owner-earnings has no backend route.',
};

String _norm(String path) {
  var p = path.trim().toLowerCase();
  final q = p.indexOf('?');
  if (q >= 0) p = p.substring(0, q);
  // `{id:int}` keeps its constraint (`{int}`): `settlements/{id:int}`
  // must not "match" a literal like `settlements/owner-earnings`.
  p = p.replaceAllMapped(RegExp(r'\{[^}:]*(?::(\w+)[^}]*)?\}'), (m) {
    final c = m.group(1);
    return c == null ? '{}' : '{$c}';
  });
  p = p.replaceAll(RegExp(r'/+'), '/');
  if (p.startsWith('~/')) p = p.substring(1);
  if (p.startsWith('/')) p = p.substring(1);
  if (p.endsWith('/')) p = p.substring(0, p.length - 1);
  if (p.startsWith('api/')) p = p.substring(4);
  if (p == 'api') p = '';
  return p;
}

/// name -> normalized path, from the Dart source.
Map<String, String> _appEndpoints() {
  final src = File('lib/core/api/api_endpoints.dart').readAsStringSync();
  final out = <String, String>{};
  final decl = RegExp(
    r"static\s+(?:const|String)\s+(\w+)(?:\s*\([^)]*\))?\s*(?:=>|=)\s*'([^']*)'\s*;",
    multiLine: true,
  );
  for (final m in decl.allMatches(src)) {
    final raw = m.group(2)!;
    if (raw.startsWith('http')) continue;
    final path = raw
        .replaceAll(RegExp(r'\$\{[^}]*\}'), '{}')
        .replaceAll(RegExp(r'\$\w+'), '{}');
    out[m.group(1)!] = _norm(path);
  }
  return out;
}

/// Every route template the API controllers declare, normalized. Two
/// passes, because a partial controller (e.g. GpsTrackingController.Analytics)
/// declares its class route in another file.
Set<String> _backendRoutes() {
  final files = Directory(_backendControllers)
      .listSync(recursive: true)
      .whereType<File>()
      .where((f) => f.path.endsWith('.cs'))
      .map((f) => f.readAsLinesSync())
      .toList();
  final routeAttr = RegExp(r'\[Route\("([^"]*)"\)\]');
  final httpAttr =
      RegExp(r'\[Http(?:Get|Post|Put|Patch|Delete)(?:\("([^"]*)"[^\]]*\))?\]');
  final classDecl = RegExp(r'\bclass\s+(\w+?)Controller\b');
  bool isTop(String line) => !line.startsWith(' ') && !line.startsWith('\t');

  // Pass 1: class name -> class-level route templates.
  final classRoutes = <String, List<String>>{};
  for (final lines in files) {
    var pending = <String>[];
    for (final line in lines) {
      final route = routeAttr.firstMatch(line);
      if (route != null && isTop(line)) {
        pending.add(route.group(1)!);
        continue;
      }
      final cls = classDecl.firstMatch(line);
      if (cls != null) {
        if (pending.isNotEmpty) {
          (classRoutes[cls.group(1)!] ??= []).addAll(pending);
        }
        pending = [];
      }
    }
  }

  // Pass 2: action templates joined with their class prefixes.
  final routes = <String>{};
  for (final lines in files) {
    var prefixes = <String>[];
    for (final line in lines) {
      final cls = classDecl.firstMatch(line);
      if (cls != null) {
        final name = cls.group(1)!;
        final templates = classRoutes[name] ?? const ['api/[controller]'];
        prefixes = [
          for (final t in templates)
            t.replaceAll(RegExp(r'\[controller\]', caseSensitive: false), name),
        ];
        routes.addAll(prefixes.map(_norm));
        continue;
      }
      if (isTop(line)) continue;
      final route = routeAttr.firstMatch(line);
      final templates = <String>[
        ...httpAttr.allMatches(line).map((m) => m.group(1)).whereType<String>(),
        if (route != null) route.group(1)!,
      ];
      for (final t in templates) {
        if (t.startsWith('/') || t.startsWith('~/')) {
          routes.add(_norm(t));
          continue;
        }
        for (final p in prefixes) {
          routes.add(_norm('$p/$t'));
        }
      }
    }
  }
  return routes;
}

bool _isParam(String segment) => segment.startsWith('{');

bool _segmentMatches(String app, String backend) {
  if (_isParam(backend)) {
    // An app parameter fits any backend parameter.
    if (app == '{}') return true;
    // A literal fits an unconstrained parameter, or a numeric constraint
    // only when it is a number.
    if (backend == '{}') return true;
    if (backend == '{int}' || backend == '{long}') {
      return int.tryParse(app) != null;
    }
    return false;
  }
  return app == backend;
}

bool _matches(String app, String backend) {
  final a = app.split('/');
  final b = backend.split('/');
  if (a.length != b.length) return false;
  for (var i = 0; i < a.length; i++) {
    if (!_segmentMatches(a[i], b[i])) return false;
  }
  return true;
}

void main() {
  final backendDir = Directory(_backendControllers);

  test('every ApiEndpoints path has a backend route', () {
    if (!backendDir.existsSync()) {
      markTestSkipped('Backend sources not checked out next to the app');
      return;
    }
    final app = _appEndpoints();
    final backend = _backendRoutes();
    expect(app.length, greaterThan(100), reason: 'parser found endpoints');
    expect(backend.length, greaterThan(500), reason: 'parser found routes');

    final missing = <String>[];
    final nowResolving = <String>[];
    app.forEach((name, path) {
      final found = backend.any((r) => _matches(path, r));
      if (_knownMissing.containsKey(name)) {
        if (found) nowResolving.add(name);
      } else if (!found) {
        missing.add('$name -> /$path');
      }
    });

    expect(missing, isEmpty,
        reason: 'App endpoints with no backend route (404 in production)');
    expect(nowResolving, isEmpty,
        reason: 'Fixed now: remove these from _knownMissing');
  });
}
