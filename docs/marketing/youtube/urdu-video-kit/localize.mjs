#!/usr/bin/env node
/* SheikhGo video kit — English / Arabic copies of the Urdu video files.
 *
 *   node localize.mjs extract videos/fuel-management.js       -> i18n/fuel-management.src.txt  (every Urdu text, numbered)
 *   node localize.mjs apply   videos/fuel-management.js en    -> videos/en/fuel-management.js  from i18n/fuel-management.en.txt
 *
 * A "unit" is one piece of Arabic-script text in the Urdu file: a whole string, a whole template without ${},
 * or one text run between tags inside a template that has ${}.  Units are numbered in file order.  The translation
 * file repeats those numbers:   @12   on its own line, then the text (several lines are allowed).  An empty text
 * removes the element from the picture (kit.css hides an empty .ur).  Screens (windows, tables, map) stay as
 * they are: they were English already.  Needs acorn from the ERP's node_modules.
 *
 * One optional named unit:   @value.title   replaces the headline of the closing "Why SheikhGo Nexus" scene, which is
 * English in the Urdu file.  The Arabic files use it so that scene's headline is Arabic like every other headline.  */
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const KIT = path.dirname(fileURLToPath(import.meta.url));
const acorn = createRequire(import.meta.url)(path.resolve(KIT, '../../../../Frontend/sheikhgo-erp/node_modules/acorn'));
const AR = /[\u0600-\u06FF]/;
const LANGS = {
  en: { name: 'English', voice: 'en-US-AvaNeural', fallback: 'en-US-JennyNeural', rate: '-2%',
    pron: [['sheikhgo.com', 'Sheikh Go dot com'], ['SheikhGo', 'Sheikh Go'], ['km/L', 'kilometres per litre']] },
  ar: { name: 'Arabic', voice: 'ar-SA-ZariyahNeural', fallback: 'ar-AE-FatimaNeural', rate: '+5%',
    pron: [['sheikhgo.com', 'شيخ Go دوت كوم'], ['SheikhGo', 'شيخ Go'], ['تفضّل', 'تَفَضَّلْ']] },
};

function walk(node, anc, fn) {
  if (!node || typeof node.type !== 'string') return;
  fn(node, anc);
  const a2 = [...anc, node];
  for (const k of Object.keys(node)) {
    const v = node[k];
    if (Array.isArray(v)) v.forEach((x) => walk(x, a2, fn)); else if (v && typeof v.type === 'string') walk(v, a2, fn);
  }
}
const keyOf = (p) => (p.key.type === 'Identifier' ? p.key.name : String(p.key.value));
const INLINE = /^<\/?(br|b|i|small|strong|em)\b[^>]*>$/i;

/* text runs with Arabic script inside one template piece (raw text between ` / } and ${ / `) */
function segments(raw) {
  const toks = []; let i = 0;
  const firstGt = raw.indexOf('>'), firstLt = raw.indexOf('<');
  if (firstGt >= 0 && (firstLt < 0 || firstGt < firstLt)) { toks.push({ t: 'block', s: 0, e: firstGt + 1 }); i = firstGt + 1; } // tail of a tag cut by ${}
  const re = /<[^<>]*>?/g; re.lastIndex = i; let m; const stack = [];
  while ((m = re.exec(raw))) {
    if (m.index > i) toks.push({ t: 'text', s: i, e: m.index });
    const tag = m[0]; let t = 'block';
    if (INLINE.test(tag)) t = 'inline';
    else if (/^<span\b/i.test(tag)) { const isUr = /class="[^"]*\bur\b/.test(tag); stack.push(isUr ? 'block' : 'inline'); t = isUr ? 'block' : 'inline'; }
    else if (/^<\/span>/i.test(tag)) t = stack.length ? stack.pop() : 'block';
    toks.push({ t, s: m.index, e: m.index + tag.length }); i = m.index + tag.length;
  }
  if (i < raw.length) toks.push({ t: 'text', s: i, e: raw.length });
  const out = []; let run = [];
  const flush = () => {
    while (run.length && (run[0].t === 'inline' && /^<\//.test(raw.slice(run[0].s, run[0].e)) || !raw.slice(run[0].s, run[0].e).trim())) run.shift();
    while (run.length && !raw.slice(run[run.length - 1].s, run[run.length - 1].e).trim()) run.pop();
    if (run.length) {
      let s = run[0].s, e = run[run.length - 1].e;
      while (/\s/.test(raw[s])) s++; while (/\s/.test(raw[e - 1])) e--;
      if (AR.test(raw.slice(s, e))) out.push({ s, e });
    }
    run = [];
  };
  for (const t of toks) { if (t.t === 'block') flush(); else run.push(t); }
  flush();
  return out;
}

function collect(src) {
  const ast = acorn.parse(src, { ecmaVersion: 'latest' });
  const units = []; let video = null;
  walk(ast, [], (n, anc) => {
    if (n.type === 'VariableDeclarator' && n.id.name === 'VIDEO') video = n.init;
    const ctx = () => {
      let key = '', sibs = [], scene = '', line = null;
      for (let i = anc.length - 1; i >= 0; i--) {
        const a = anc[i], child = anc[i + 1] || n;
        if (a.type === 'Property' && !key) key = keyOf(a);
        if (a.type === 'ArrayExpression' && line == null && anc[i - 1] && anc[i - 1].type === 'Property' && keyOf(anc[i - 1]) === 'lines') line = a.elements.indexOf(child);
        if (a.type === 'ObjectExpression') {
          if (!sibs.length && i === anc.length - 2) sibs = a.properties.filter((p) => ['en', 'kicker', 'title', 'topicEn', 'icon'].includes(keyOf(p)) && p.value.type === 'Literal').map((p) => `${keyOf(p)}=${p.value.value}`);
          const id = a.properties.find((p) => p.type === 'Property' && keyOf(p) === 'id'), ln = a.properties.find((p) => p.type === 'Property' && keyOf(p) === 'lines');
          if (id && ln && !scene) scene = id.value.value;
        }
      }
      return `${scene || 'top'} ${line != null ? 'line' + line : key}${sibs.length ? '  (' + sibs.join(', ') + ')' : ''}`;
    };
    if (n.type === 'Literal' && typeof n.value === 'string' && AR.test(n.value)) units.push({ kind: 'str', start: n.start, end: n.end, text: n.value, ctx: ctx() });
    else if (n.type === 'TemplateLiteral') {
      if (!n.expressions.length) { if (AR.test(n.quasis[0].value.cooked)) units.push({ kind: 'tpl', start: n.start, end: n.end, text: n.quasis[0].value.cooked, ctx: ctx() }); }
      else n.quasis.forEach((q) => { const raw = src.slice(q.start, q.end); if (AR.test(raw)) segments(raw).forEach((g) => units.push({ kind: 'seg', start: q.start + g.s, end: q.start + g.e, text: raw.slice(g.s, g.e), ctx: ctx() + ' html: ' + raw.slice(Math.max(0, g.s - 46), g.s).replace(/\s+/g, ' ') })); });
    }
  });
  units.sort((a, b) => a.start - b.start);
  return { units, video, ast };
}

const [cmd, specArg, lang] = process.argv.slice(2);
if (!cmd || !specArg) { console.error('usage: node localize.mjs extract|apply videos/<name>.js [en|ar]'); process.exit(1); }
const specFile = path.resolve(specArg), name = path.basename(specFile, '.js'), src = fs.readFileSync(specFile, 'utf8');
const { units, video, ast } = collect(src);
const covered = units.reduce((n, u) => n + (src.slice(u.start, u.end).match(/[\u0600-\u06FF]/g) || []).length, 0);
const total = (src.replace(/^\/\*[\s\S]*?\*\//, '').match(/[\u0600-\u06FF]/g) || []).length;

if (cmd === 'extract') {
  const out = units.map((u, i) => `@${i} ${u.kind} | ${u.ctx}\n${u.text}`).join('\n') + '\n';
  fs.writeFileSync(path.join(KIT, 'i18n', name + '.src.txt'), out);
  console.log(`${name}: ${units.length} units, ${covered}/${total} Urdu characters covered${covered !== total ? '  <-- SOME URDU TEXT IS NOT IN A UNIT' : ''}`);
} else if (cmd === 'apply') {
  const L = LANGS[lang]; if (!L) throw new Error('language must be en or ar');
  const tf = path.join(KIT, 'i18n', `${name}.${lang}.txt`), tr = new Map(), named = new Map(); let cur = null;
  for (const line of fs.readFileSync(tf, 'utf8').split('\n')) {
    const m = /^@(\d+)\b/.exec(line), nm = /^@([a-z][\w.]*)\s*$/.exec(line);
    if (m) { cur = +m[1]; if (tr.has(cur)) throw new Error('unit @' + cur + ' given twice'); tr.set(cur, []); }
    else if (nm) { cur = nm[1]; if (named.has(cur)) throw new Error('unit @' + cur + ' given twice'); named.set(cur, []); }
    else if (cur != null) (typeof cur === 'number' ? tr : named).get(cur).push(line);
  }
  const badNamed = [...named.keys()].filter((k) => k !== 'value.title'); if (badNamed.length) throw new Error(`${name}.${lang}: unknown named unit @${badNamed.join(', @')}`);
  const missing = units.map((_, i) => i).filter((i) => !tr.has(i)), extra = [...tr.keys()].filter((i) => i >= units.length);
  if (missing.length || extra.length) throw new Error(`${name}.${lang}: missing units ${missing.join(',') || '-'}; unknown units ${extra.join(',') || '-'}`);
  const edits = [];
  const q1 = (s) => "'" + s.replace(/\\/g, '\\\\').replace(/'/g, "\\'").replace(/\n/g, '\\n') + "'";
  const tq = (s) => s.replace(/\\/g, '\\\\').replace(/`/g, '\\`').replace(/\$\{/g, '\\${');
  units.forEach((u, i) => {
    const t = tr.get(i).join('\n').trim();
    if (lang === 'en' && AR.test(t)) throw new Error(`unit @${i} still has Arabic script in the English text`);
    const tags = (x) => (x.match(/<[^>]+>/g) || []).length;
    if (t && tags(t) !== tags(u.text)) console.warn(`  note @${i}: ${tags(u.text)} tag(s) in Urdu, ${tags(t)} in ${L.name}`);
    edits.push({ start: u.start, end: u.end, text: u.kind === 'str' ? q1(t) : u.kind === 'tpl' ? '`' + tq(t) + '`' : tq(t) });
  });
  // @value.title: the closing scene's headline (an English literal next to `kicker` and `cards`)
  if (named.has('value.title')) {
    const t = named.get('value.title').join('\n').trim(); let lit = null;
    const has = (o, k) => o.properties.some((p) => p.type === 'Property' && keyOf(p) === k);
    walk(ast, [], (n) => { if (n.type === 'ObjectExpression' && has(n, 'kicker') && has(n, 'cards')) { const p = n.properties.find((q) => q.type === 'Property' && keyOf(q) === 'title'); if (p && p.value.type === 'Literal') lit = p.value; } });
    if (!lit) throw new Error(`${name}.${lang}: @value.title given but the file has no closing-scene headline`);
    if (lang === 'en' && AR.test(t)) throw new Error('@value.title still has Arabic script in the English text');
    if (t) edits.push({ start: lit.start, end: lit.end, text: q1(lang === 'ar' ? `<span class="ur">${t}</span>` : t) });
  }
  // top-level fields that have no Urdu text in them
  const prop = (obj, k) => obj.properties.find((p) => keyOf(p) === k);
  const inUnit = (n) => units.some((u) => u.start <= n.start && u.end >= n.end);
  const swap = (p, fn) => { if (p && p.value.type === 'Literal' && !inUnit(p.value)) edits.push({ start: p.value.start, end: p.value.end, text: q1(fn(p.value.value)) }); };
  swap(prop(video, 'file'), (s) => s.replace(/_Urdu$/, '_' + L.name));
  swap(prop(video, 'title'), (s) => s.replace(/\bUrdu\b/g, L.name));
  const v = prop(video, 'voice');
  edits.push({ start: v.value.start, end: v.value.end, text: `${q1(L.voice)}, fallbackVoice: ${q1(L.fallback)}, lang: ${q1(lang)}, rate: ${q1(L.rate)},\n  pron: ${JSON.stringify(L.pron)}` });
  const yt = prop(video, 'youtube').value;
  swap(prop(yt, 'title'), (s) => s.replace(/\bUrdu\b/g, L.name));
  swap(prop(yt, 'hashtags'), (s) => (lang === 'en' ? s.replace(/\s*#Urdu\b/g, '') : s.replace(/#Urdu\b/g, '#Arabic')).replace(/\s*#Pakistan\b/g, lang === 'ar' ? '' : ' #Pakistan'));
  swap(prop(yt, 'tags'), (s) => (lang === 'en' ? s.replace(/,\s*Urdu\b/g, '') : s.replace(/\bUrdu\b/g, 'Arabic')));
  let out = src; edits.sort((a, b) => b.start - a.start).forEach((e) => { out = out.slice(0, e.start) + e.text + out.slice(e.end); });
  out = `/* GENERATED by localize.mjs from videos/${name}.js + i18n/${name}.${lang}.txt — edit those, not this file. */\n` + out;
  const dest = path.join(KIT, 'videos', lang, name + '.js'); fs.mkdirSync(path.dirname(dest), { recursive: true });
  const load = (code) => { const sb = {}; vm.createContext(sb); vm.runInContext(code, sb); return sb.VIDEO; };
  const A = load(src), B = load(out);
  const shape = (V) => V.scenes.map((s) => `${s.id}:${(s.lines || []).length}`).join(' ');
  if (shape(A) !== shape(B)) throw new Error('scene/line shape changed');
  if (lang === 'en') { const left = JSON.stringify(B, (k, x) => (typeof x === 'function' ? x.toString() : x)).match(/[\u0600-\u06FF]+/g); if (left) console.warn('  note: Arabic script left in the English file: ' + [...new Set(left)].slice(0, 6).join(' ')); }
  fs.writeFileSync(dest, out);
  console.log(`${name}.${lang}: ${units.length} units -> videos/${lang}/${name}.js  (${B.file}; YouTube title ${B.youtube.title.length} chars)`);
} else throw new Error('unknown command ' + cmd);
