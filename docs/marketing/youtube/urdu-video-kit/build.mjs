#!/usr/bin/env node
/* SheikhGo Urdu video kit — builds one video from videos/<name>.js
 *
 *   node build.mjs videos/fuel-management.js                 full build -> ../<file>.mp4 (+ .thumb.jpg, .script.md)
 *   node build.mjs videos/fuel-management.js --stills 3,12   JPEG stills at those seconds (for checking the look)
 *   node build.mjs videos/fuel-management.js --sheet 9       9 evenly spaced frames tiled into contact sheets
 *
 * Needs only what is already on this Mac: node, python3 + edge-tts (Urdu voice), ffmpeg, Google Chrome.
 * Steps: narration lines -> edge-tts mp3 (cached) -> exact line lengths -> timeline -> headless Chrome renders every
 * frame by calling seek(t) -> ffmpeg encodes, mixes narration with ducked background music, muxes.          */
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import crypto from 'node:crypto';
import { fileURLToPath, pathToFileURL } from 'node:url';

const KIT = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.resolve(KIT, '../../../..');
const CHROME = '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome';
const FPS = 30, W = 1920, H = 1080;
const BGM = path.join(REPO, 'docs/demo/audio-src/mixkit-motivating-mornings-33.mp3'); // Mixkit Free License, see docs/marketing/*bgm.license.txt
const ASSETS = {
  logoDark: pathToFileURL(path.join(REPO, 'Frontend/sheikhgo-erp/public/brand/sheikhgo-nexus-logo.png')).href,
  logoLight: pathToFileURL(path.join(REPO, 'Frontend/sheikhgo-erp/public/brand/sheikhgo-logo.png')).href,
};
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const argv = process.argv.slice(2);
const opt = (name, def) => { const i = argv.indexOf('--' + name); return i < 0 ? def : argv[i + 1]; };
const flag = (name) => argv.includes('--' + name);

function run(cmd, args, o = {}) {
  const r = spawnSync(cmd, args, { encoding: 'utf8', maxBuffer: 1 << 28, ...o });
  if (r.status !== 0) throw new Error(`${cmd} failed (${r.status})\n${(r.stderr || '').split('\n').slice(-12).join('\n')}`);
  return r.stdout;
}
const ff = (args) => run('ffmpeg', ['-hide_banner', '-loglevel', 'error', '-y', ...args]);
const probeDur = (f) => parseFloat(run('ffprobe', ['-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', f]).trim());
const sha = (s) => crypto.createHash('sha1').update(s).digest('hex').slice(0, 20);
const lufs = (f) => { const r = spawnSync('ffmpeg', ['-hide_banner', '-nostats', '-i', f, '-af', 'ebur128', '-f', 'null', '-'], { encoding: 'utf8', maxBuffer: 1 << 28 }); const m = [...r.stderr.matchAll(/I:\s+(-?[\d.]+) LUFS/g)]; return parseFloat(m[m.length - 1][1]); };
const norm = (l) => (typeof l === 'string' ? { say: l, show: l } : { ...l, show: l.show ?? l.say });

/* ------------------------------------------------------------------ CDP (no dependencies: Node's built-in WebSocket) */
async function launchChrome(port, profile) {
  const child = spawn(CHROME, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, `--window-size=${W},${H}`, '--hide-scrollbars', '--mute-audio',
    '--no-first-run', '--no-default-browser-check', '--force-color-profile=srgb', '--allow-file-access-from-files', '--disable-background-timer-throttling',
    '--disable-renderer-backgrounding', '--disable-backgrounding-occluded-windows', 'about:blank'], { stdio: 'ignore' });
  let list;
  for (let i = 0; i < 80; i++) { try { list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json(); if (list.some((x) => x.type === 'page')) break; } catch { /* not up yet */ } await sleep(250); }
  const page = list && list.find((x) => x.type === 'page');
  if (!page) { child.kill(); throw new Error('Chrome did not start on port ' + port); }
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = () => rej(new Error('CDP socket error')); });
  let id = 0; const pend = new Map(); const waiters = [];
  ws.onmessage = (m) => {
    const d = JSON.parse(m.data);
    if (d.id && pend.has(d.id)) { const p = pend.get(d.id); pend.delete(d.id); d.error ? p.rej(new Error(d.error.message)) : p.res(d.result); }
    else if (d.method) for (let i = waiters.length - 1; i >= 0; i--) if (waiters[i].m === d.method) { waiters[i].res(d.params); waiters.splice(i, 1); }
  };
  const send = (method, params = {}) => new Promise((res, rej) => { const i = ++id; pend.set(i, { res, rej }); ws.send(JSON.stringify({ id: i, method, params })); });
  const once = (m) => new Promise((res) => waiters.push({ m, res }));
  const ev = async (expression, awaitPromise = false) => {
    const r = await send('Runtime.evaluate', { expression, awaitPromise, returnByValue: true });
    if (r.exceptionDetails) throw new Error('page error: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text));
    return r.result.value;
  };
  return { send, once, ev, close: () => { try { ws.close(); } catch { /* ignore */ } child.kill(); } };
}
async function openPlayer(port, profile, playerUrl, timeline) {
  const c = await launchChrome(port, profile);
  await c.send('Page.enable');
  await c.send('Emulation.setDeviceMetricsOverride', { width: W, height: H, deviceScaleFactor: 1, mobile: false });
  const loaded = c.once('Page.loadEventFired');
  await c.send('Page.navigate', { url: playerUrl });
  await loaded;
  const info = await c.ev(`init(${JSON.stringify(timeline)})`, true);
  await c.ev(CAPFIX, false);
  return { c, info };
}

/* ------------------------------------------------------------------ worker: render frames [from,to) into one mp4 segment */
async function worker(p) {
  const { c } = await openPlayer(p.port, p.profile, p.player, JSON.parse(fs.readFileSync(p.timeline, 'utf8')));
  const enc = spawn('ffmpeg', ['-hide_banner', '-loglevel', 'error', '-y', '-f', 'image2pipe', '-framerate', String(FPS), '-c:v', 'mjpeg', '-i', '-',
    '-vf', 'scale=in_range=pc:in_color_matrix=bt601:out_range=tv:out_color_matrix=bt709,format=yuv420p',
    '-c:v', 'libx264', '-preset', 'medium', '-crf', '17', '-g', String(FPS * 2), '-keyint_min', String(FPS * 2), '-sc_threshold', '0', '-bf', '2',
    '-color_primaries', 'bt709', '-color_trc', 'bt709', '-colorspace', 'bt709', '-r', String(FPS), p.seg], { stdio: ['pipe', 'inherit', 'inherit'] });
  const done = new Promise((res, rej) => enc.on('close', (code) => (code === 0 ? res() : rej(new Error('ffmpeg exit ' + code)))));
  try {
    for (let f = p.from; f < p.to; f++) {
      await c.ev(`seek(${(f / FPS).toFixed(5)})`);
      const s = await c.send('Page.captureScreenshot', { format: 'jpeg', quality: 94, optimizeForSpeed: true });
      if (!enc.stdin.write(Buffer.from(s.data, 'base64'))) await new Promise((r) => enc.stdin.once('drain', r));
    }
  } finally { enc.stdin.end(); c.close(); }
  await done;
}

/* ------------------------------------------------------------------ --lint page probe (runs inside the player) */
/* English and Arabic captions (the page turns it off for Urdu): a caption too long for one line is split by a line
   break into two lines of similar width, at a comma or full stop when one is near the middle. Runs once after init;
   from then on every caption the engine sets goes through it. */
const CAPFIX = `(() => {
  if (!/lang-(en|ar)/.test(document.body.className)) return 'off';
  const cap = document.getElementById('cap'), sp = cap.firstChild, desc = Object.getOwnPropertyDescriptor(Node.prototype, 'textContent');
  const mk = (css) => { const e = document.createElement('span'); e.style.cssText = 'position:absolute;left:0;top:0;visibility:hidden;' + css; cap.appendChild(e); return e; };
  const wrapEl = mk(''), flatEl = mk('white-space:nowrap;max-width:none');
  const cs = getComputedStyle(sp), lh = parseFloat(cs.lineHeight), padV = parseFloat(cs.paddingTop) + parseFloat(cs.paddingBottom);
  const rows = (t) => { desc.set.call(wrapEl, t); return Math.round((wrapEl.getBoundingClientRect().height - padV) / lh); };
  const width = (t) => { desc.set.call(flatEl, t); return flatEl.getBoundingClientRect().width; };
  const memo = new Map();
  const fix = (t) => {
    if (memo.has(t)) return memo.get(t);
    let out = t;
    if (t.indexOf('\\n') < 0 && rows(t) > 1) {
      const w = t.split(' '), full = width(t); let best = null;
      for (let i = 1; i < w.length; i++) {
        const a = w.slice(0, i).join(' '), b = w.slice(i).join(' ');
        const score = Math.abs(width(a) - width(b)) - (/[,;:.!?\\u060c\\u061b\\u061f]$/.test(a) ? full * 0.12 : 0);
        if ((!best || score < best.score) && rows(a + '\\n' + b) === 2) best = { score, a, b };
      }
      if (best) out = best.a + '\\n' + best.b;
    }
    memo.set(t, out); return out;
  };
  Object.defineProperty(sp, 'textContent', { configurable: true, get() { return desc.get.call(this); }, set(v) { desc.set.call(this, fix(String(v))); } });
  return 'on';
})()`;

const LINT = `(() => {
  const vis = (el) => { for (let e = el; e && e.nodeType === 1; e = e.parentElement) { const cs = getComputedStyle(e); if (cs.visibility === 'hidden' || cs.display === 'none' || parseFloat(cs.opacity) < 0.5) return false; } return true; };
  const tight = (el) => { const r = document.createRange(); r.selectNodeContents(el); return r.getBoundingClientRect(); };
  const name = (el) => '[' + (typeof el.className === 'string' && el.className ? el.className : el.id || el.tagName) + '] ' + (el.textContent || '').trim().replace(/\\s+/g, ' ').slice(0, 30);
  const hit = (a, b) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > 6 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 6;
  const out = [];
  const texts = [...document.querySelectorAll('#scenes .ur')].filter((e) => e.textContent.trim() && vis(e)).map((e) => ({ e, r: tight(e) }));
  const blocks = [...document.querySelectorAll('#scenes .win,#scenes .phone,#scenes .toast,#scenes .bcard,#scenes .chip,#scenes .kicker,#scenes .h1,#scenes .h2,#scenes .glass,#scenes .card')].filter(vis).map((e) => ({ e, r: e.getBoundingClientRect() }));
  const rel = (a, b) => a === b || a.contains(b) || b.contains(a);
  // widths of the rendered lines of an element, top to bottom (a last line far shorter than the rest is a stranded word)
  const lines = (el) => { const g = document.createRange(); g.selectNodeContents(el); const rows = []; for (const q of g.getClientRects()) { if (q.width < 1) continue; const w = rows.find((x) => Math.abs(x.top - q.top) < q.height * 0.6); if (w) { w.left = Math.min(w.left, q.left); w.right = Math.max(w.right, q.right); } else rows.push({ top: q.top, left: q.left, right: q.right }); } return rows.sort((x, y) => x.top - y.top).map((x) => x.right - x.left); };
  const stranded = (el) => { const w = lines(el); return w.length > 1 && w[w.length - 1] < Math.max(...w) * 0.3; };
  texts.forEach((a, i) => {
    const r = a.r; if (r.left < 10 || r.right > 1910 || r.top < 10 || r.bottom > 1070) out.push('text leaves the frame: ' + name(a.e));
    if (stranded(a.e)) out.push('short last line: ' + name(a.e));
    const box = a.e.parentElement.closest('.bcard,.chip,.glass'); if (box) { const c = box.getBoundingClientRect(); if (r.left < c.left - 1 || r.right > c.right + 1 || r.top < c.top - 1 || r.bottom > c.bottom + 1) out.push('text leaves its box: ' + name(a.e)); }
    texts.slice(i + 1).forEach((b) => { if (!rel(a.e, b.e) && hit(a.r, b.r)) out.push('text over text: ' + name(a.e) + ' <> ' + name(b.e)); });
    blocks.forEach((b) => { if (!rel(a.e, b.e) && hit(a.r, b.r)) out.push('text over block: ' + name(a.e) + ' <> ' + name(b.e)); });
  });
  // two separate blocks whose edges nearly coincide: a gap (or overlap) under 9 px on one axis while they share 40 px or more on the other
  const outer = blocks.filter((b) => b.e.matches('.win,.phone,.toast,.glass,.card') && !b.e.parentElement.closest('.win,.phone,.toast,.glass,.card,.bcard'));
  outer.forEach((a, i) => outer.slice(i + 1).forEach((b) => {
    const ox = Math.min(a.r.right, b.r.right) - Math.max(a.r.left, b.r.left), oy = Math.min(a.r.bottom, b.r.bottom) - Math.max(a.r.top, b.r.top);
    if (ox > 40 && oy > -9 && oy < 9) out.push('blocks nearly touch (gap ' + Math.round(-oy) + ' px, one above the other): ' + name(a.e) + ' <> ' + name(b.e));
    else if (oy > 40 && ox > -9 && ox < 9) out.push('blocks nearly touch (gap ' + Math.round(-ox) + ' px, side by side): ' + name(a.e) + ' <> ' + name(b.e));
  }));
  const capEl = document.getElementById('cap');
  if (parseFloat(capEl.style.opacity) > 0.5) { const sp = capEl.firstChild, r = sp.getBoundingClientRect(), cs = getComputedStyle(sp), n = Math.round((r.height - parseFloat(cs.paddingTop) - parseFloat(cs.paddingBottom)) / parseFloat(cs.lineHeight));
    if (n > 2) out.push('caption has ' + n + ' lines: ' + sp.textContent.slice(0, 40));
    if (stranded(sp)) out.push('caption short last line: ' + sp.textContent.slice(-46));
    [...texts, ...blocks].forEach((b) => { if (hit(r, b.r)) out.push('caption (' + n + ' line) covers: ' + name(b.e)); }); }
  return out;
})()`;

/* ------------------------------------------------------------------ main */
async function main() {
  if (flag('worker')) { await worker(JSON.parse(opt('worker'))); return; }
  const specFile = path.resolve(argv[0]);
  const sb = {}; vm.createContext(sb); vm.runInContext(fs.readFileSync(specFile, 'utf8'), sb, { filename: specFile });
  const V = sb.VIDEO; if (!V) throw new Error('video file must define `var VIDEO = {...}`');
  // VIDEO.lang: 'ur' (default) | 'en' | 'ar' -> <body class="lang-xx"> in the player (see the end of kit.css).
  // VIDEO.pron: [[written, spoken], ...] changes only what the voice reads; captions keep the written form.
  const LANG = V.lang || 'ur', LNAME = { ur: 'Urdu', en: 'English', ar: 'Arabic' }[LANG] || LANG;
  const sayOf = (s) => (V.pron || []).reduce((a, [f, t]) => a.split(f).join(t), s);
  const OUT = path.resolve(opt('out', path.join(KIT, '..')));
  const WORK = path.resolve(opt('work', path.join(process.env.TMPDIR || '/tmp', 'sheikhgo-video-kit')), V.file);
  const CACHE = path.join(path.dirname(WORK), 'tts-cache');
  fs.mkdirSync(WORK, { recursive: true }); fs.mkdirSync(CACHE, { recursive: true });

  /* 1. narration */
  const all = []; V.scenes.forEach((s, si) => (s.lines || []).forEach((l, li) => all.push({ si, li, ...norm(l) })));
  const job = { voice: V.voice || 'ur-PK-AsadNeural', fallback: V.fallbackVoice || 'ur-IN-SalmanNeural', rate: V.rate || '-4%', pitch: V.pitch || '+0Hz', cache: CACHE, out: path.join(WORK, 'tts.json'), lines: all.map((l) => ({ say: sayOf(l.say) })) };
  fs.writeFileSync(path.join(WORK, 'tts-job.json'), JSON.stringify(job));
  const t0 = Date.now();
  const r = spawnSync('python3', [path.join(KIT, 'tts.py'), path.join(WORK, 'tts-job.json')], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'inherit'] });
  process.stdout.write(r.stdout || '');
  if (r.status !== 0) throw new Error('narration failed: some lines could not be synthesised');
  const tts = JSON.parse(fs.readFileSync(job.out, 'utf8'));
  const durs = V.scenes.map(() => []);
  all.forEach((l, i) => {
    const wav = tts.files[i].replace(/\.mp3$/, '.wav');
    if (!fs.existsSync(wav)) ff(['-i', tts.files[i], '-af', 'silenceremove=start_periods=1:start_silence=0.04:start_threshold=-45dB,areverse,silenceremove=start_periods=1:start_silence=0.07:start_threshold=-45dB,areverse', '-ar', '48000', '-ac', '1', wav]);
    l.wav = wav; l.dur = probeDur(wav); durs[l.si][l.li] = l.dur;
  });
  console.log(`narration: ${all.length} lines, voice ${tts.voice}, ${(all.reduce((a, l) => a + l.dur, 0)).toFixed(1)}s of speech (${((Date.now() - t0) / 1000).toFixed(0)}s)`);

  /* 2. timeline */
  let T = 0; const scenes = [], lines = [];
  V.scenes.forEach((s, si) => {
    const lead = s.lead ?? 1.0, tail = s.tail ?? 0.9, gap = s.gap ?? 0.42; let t = lead; const cues = [], ends = [];
    (s.lines || []).forEach((ln, li) => { const L = norm(ln); t += L.before ?? 0; cues.push(+t.toFixed(3)); const d = durs[si][li]; ends.push(+(t + d).toFixed(3)); lines.push({ scene: si, show: L.show, start: +(T + t).toFixed(3), end: +(T + t + d).toFixed(3) }); t += d + (L.pause ?? gap); });
    let dur = (ends.length ? ends[ends.length - 1] : lead) + tail; if (s.min) dur = Math.max(dur, s.min);
    dur = Math.ceil(dur * FPS) / FPS;
    scenes.push({ id: s.id, start: +T.toFixed(4), dur, cues, ends }); T += dur;
  });
  const TLN = { fps: FPS, duration: +T.toFixed(4), scenes, lines };
  const tlFile = path.join(WORK, 'timeline.json'); fs.writeFileSync(tlFile, JSON.stringify(TLN));
  const frames = Math.round(T * FPS);
  console.log(`timeline: ${scenes.length} scenes, ${T.toFixed(1)}s (${Math.floor(T / 60)}:${String(Math.round(T % 60)).padStart(2, '0')}), ${frames} frames`);
  scenes.forEach((s) => console.log(`  ${s.id.padEnd(12)} ${s.start.toFixed(1).padStart(6)}s  +${s.dur.toFixed(1)}s`));

  /* 2b. script + paste-ready YouTube upload note (also on their own with --meta) */
  const OUTDIR = OUT;
  function writeMeta() {
    fs.mkdirSync(OUTDIR, { recursive: true });
    const mmss = (t) => `${String(Math.floor(t / 60)).padStart(2, '0')}:${String(Math.floor(t % 60)).padStart(2, '0')}`;
    let md = `# ${V.title}\n\n${LNAME} narration script (voice: ${tts.voice}). Length ${mmss(T)}. Generated by urdu-video-kit/build.mjs from ${path.basename(specFile)} — edit that file, not this one.\n`;
    V.scenes.forEach((s, si) => { md += `\n### SCENE ${String(si + 1).padStart(2, '0')} — ${s.title || s.id}\n**${mmss(scenes[si].start)}–${mmss(scenes[si].start + scenes[si].dur)}**\n\n`; (s.lines || []).forEach((l) => { md += norm(l).show + '\n\n'; }); });
    fs.writeFileSync(path.join(OUTDIR, V.file + '.script.md'), md);
    const Y = V.youtube; if (!Y) return;
    const chapters = scenes.map((s, i) => `${mmss(s.start)} ${V.scenes[i].chapter || s.id}`).join('\n');
    const desc = `${Y.desc.trim()}\n\nChapters:\n${chapters}\n\n→ https://www.sheikhgo.com\n→ Book a demo: https://www.sheikhgo.com/request-demo\n\nScreens in this video are illustrative and use sample data.\n\n${Y.hashtags}`;
    const up = `# YouTube Studio — paste-ready upload (@SheikhGoTechnologies)\n\n**Channel:** [@SheikhGoTechnologies](https://www.youtube.com/@SheikhGoTechnologies)  \n**Channel ID:** \`UChih5-Qj46BP4J1x5UA_rSg\`  \n**Video file:** \`${V.file}.mp4\` (${mmss(T)}, 1080p, ${LNAME} narration)  \n**Suggested thumbnail:** \`${V.file}.thumb.jpg\`  \n**Status:** Not uploaded automatically — paste into YouTube Studio manually.\n\n` +
      `## Title\n\n\`\`\`\n${Y.title}\n\`\`\`\n\n## Description\n\n\`\`\`\n${desc}\n\`\`\`\n\n## Visibility / settings (suggested)\n\n- Visibility: **Unlisted** first, listen to the narration once, then **Public**\n- Category: **Science & Technology** (or Autos & Vehicles)\n- Audience: **No, it's not made for kids**\n- Video language: **${LNAME}**\n- Thumbnail: upload \`${V.file}.thumb.jpg\`\n- Tags: \`${Y.tags}\`\n\n` +
      `## Studio steps for Ali\n\n1. Open https://studio.youtube.com/ (logged in as the @SheikhGoTechnologies channel owner).\n2. Confirm the channel switcher shows **SheikhGo Technologies** / @SheikhGoTechnologies.\n3. Click **Create → Upload videos**.\n4. Select \`${V.file}.mp4\` from \`docs/marketing/youtube/\`.\n5. Paste title + description above; set the custom thumbnail.\n6. Publish (or Save as draft / Unlisted).\n\nNote: narration is a synthetic ${LNAME} voice (${tts.voice}) and the music is the Mixkit track already licensed in \`docs/marketing/\`. The picture was checked on sample frames from every scene and the sound by loudness meter, not by ear — play it once before publishing.\n`;
    fs.writeFileSync(path.join(OUTDIR, V.file + '.upload.md'), up);
  }
  if (flag('meta')) { writeMeta(); console.log('meta written for ' + V.file); return; }

  /* 3. player page */
  const player = path.join(WORK, 'player.html');
  fs.writeFileSync(player, `<!doctype html><html><head><meta charset="utf-8"><link rel="stylesheet" href="${pathToFileURL(path.join(KIT, 'kit.css')).href}"></head><body class="lang-${LANG}"><div id="stage"></div>
<script>window.ASSETS=${JSON.stringify(ASSETS)};</script><script src="${pathToFileURL(path.join(KIT, 'engine.js')).href}"></script><script src="${pathToFileURL(specFile).href}"></script></body></html>`);
  const playerUrl = pathToFileURL(player).href;

  /* 3a. --lint: look for text that leaves the frame or its box, overlaps another block, or a caption over 2 lines */
  if (flag('lint')) {
    const { c } = await openPlayer(9470, path.join(WORK, 'prof_l'), playerUrl, TLN); const seen = new Map();
    try {
      for (const sc of scenes) {
        const ts = [...sc.cues.map((x) => x + 0.9), ...sc.ends.map((x) => x - 0.05), sc.dur - 0.3].filter((x) => x > 0 && x < sc.dur).sort((a, b) => a - b);
        for (const t of ts) { await c.ev(`seek(${(sc.start + t).toFixed(4)})`); for (const m of await c.ev(LINT)) { const k = sc.id + ' | ' + m; if (!seen.has(k)) seen.set(k, t); } }
      }
    } finally { c.close(); }
    console.log(`lint ${V.file}: ${seen.size} finding(s)`); for (const [k, t] of seen) console.log(`  ${k}  @${t.toFixed(1)}s`);
    return;
  }

  /* 3b. stills / contact sheets (for checking the look, no encode) */
  if (opt('stills') || opt('sheet')) {
    const n = parseInt(opt('sheet', '0'), 10);
    const times = opt('stills') ? opt('stills').split(',').map((x) => { const m = /^(\w+):(.+)$/.exec(x); if (!m) return parseFloat(x); const sc = scenes.find((s) => s.id === m[1]); return sc.start + parseFloat(m[2]); }) : Array.from({ length: n }, (_, i) => ((i + 0.5) / n) * T);
    const dir = path.join(WORK, 'stills'); fs.rmSync(dir, { recursive: true, force: true }); fs.mkdirSync(dir, { recursive: true });
    const { c, info } = await openPlayer(9480, path.join(WORK, 'prof_s'), playerUrl, TLN);
    console.log('page ready:', JSON.stringify(info));
    try {
      for (let i = 0; i < times.length; i++) {
        await c.ev(`seek(${times[i].toFixed(4)})`);
        const s = await c.send('Page.captureScreenshot', { format: 'jpeg', quality: 88 });
        fs.writeFileSync(path.join(dir, `s${String(i).padStart(3, '0')}.jpg`), Buffer.from(s.data, 'base64'));
      }
    } finally { c.close(); }
    if (opt('sheet') || flag('tile')) { ff(['-framerate', '1', '-i', path.join(dir, 's%03d.jpg'), '-vf', 'scale=960:540,tile=2x2', '-q:v', '3', path.join(dir, 'sheet%02d.jpg')]); }
    console.log('stills in ' + dir + '  times: ' + times.map((t) => t.toFixed(1)).join(', '));
    return;
  }

  /* 4. audio: narration at exact cue times + looped, ducked music */
  const audio = path.join(WORK, 'audio.m4a');
  if (!flag('no-audio')) {
    const narr = path.join(WORK, 'narration.wav');
    const inputs = []; const parts = [];
    all.forEach((l, i) => { inputs.push('-i', l.wav); parts.push(`[${i}]adelay=${Math.round(lines[i].start * 1000)}:all=1[a${i}]`); });
    parts.push(all.map((_, i) => `[a${i}]`).join('') + `amix=inputs=${all.length}:normalize=0:dropout_transition=0,highpass=f=70,acompressor=threshold=0.1:ratio=2.5:attack=8:release=160:makeup=1.5,apad=whole_dur=${T.toFixed(3)}[n]`);
    ff([...inputs, '-filter_complex', parts.join(';'), '-map', '[n]', '-t', T.toFixed(3), '-ar', '48000', '-ac', '1', narr]);
    const loop = path.join(path.dirname(WORK), 'bgm_loop.wav');
    if (!fs.existsSync(loop)) ff(['-i', BGM, '-i', BGM, '-i', BGM, '-i', BGM, '-filter_complex', '[0][1]acrossfade=d=3:c1=tri:c2=tri[a];[a][2]acrossfade=d=3:c1=tri:c2=tri[b];[b][3]acrossfade=d=3:c1=tri:c2=tri[c]', '-map', '[c]', '-ar', '48000', '-ac', '2', loop]);
    // Levels are set from measurements, not by ear: music sits `musicGapDb` below the voice between lines and is
    // ducked further while a line is spoken; the finished mix gets one static gain to -16 LUFS (no pumping).
    const In = lufs(narr), lf = loop + '.lufs';
    const Ib = fs.existsSync(lf) ? parseFloat(fs.readFileSync(lf, 'utf8')) : (() => { const v = lufs(loop); fs.writeFileSync(lf, String(v)); return v; })();
    const mg = In - (V.musicGapDb ?? 11) - Ib, lastEnd = lines[lines.length - 1].end + 0.3, pre = path.join(WORK, 'premix.wav');
    ff(['-i', narr, '-i', loop, '-filter_complex',
      `[0]asplit=2[n1][n2];[1]atrim=0:${T.toFixed(3)},volume=${mg.toFixed(2)}dB,afade=t=in:d=1.5[b];[b][n2]sidechaincompress=threshold=0.03:ratio=5:attack=30:release=650[bd];` +
      `[bd]volume='if(gt(t,${lastEnd.toFixed(2)}),min(1+(t-${lastEnd.toFixed(2)})*1.1,2.4),1)':eval=frame[be];[n1]aformat=channel_layouts=stereo[ns];[ns][be]amix=inputs=2:normalize=0:duration=first[o]`,
      '-map', '[o]', '-t', T.toFixed(3), '-ar', '48000', '-c:a', 'pcm_f32le', pre]);
    const g = -16 - lufs(pre);
    ff(['-i', pre, '-af', `volume=${g.toFixed(2)}dB,alimiter=limit=0.84:attack=5:release=80:level=0,afade=t=out:st=${(T - 1.8).toFixed(3)}:d=1.8`, '-ar', '48000', '-c:a', 'aac', '-b:a', '192k', audio]);
    console.log(`audio: voice ${In.toFixed(1)} LUFS, music ${mg.toFixed(1)} dB, master gain ${g.toFixed(1)} dB`);
  }

  /* 5. video: parallel headless-Chrome workers, one mp4 segment each */
  const NW = Math.max(1, Math.min(parseInt(opt('workers', '6'), 10), Math.ceil(frames / 120)));
  const per = Math.ceil(frames / NW); const segs = []; const t1 = Date.now();
  await Promise.all(Array.from({ length: NW }, (_, k) => new Promise((res, rej) => {
    const seg = path.join(WORK, `seg${k}.mp4`); segs.push(seg);
    const p = { port: 9500 + k, profile: path.join(WORK, 'prof_' + k), player: playerUrl, timeline: tlFile, from: k * per, to: Math.min(frames, (k + 1) * per), seg };
    const ch = spawn(process.execPath, [fileURLToPath(import.meta.url), '--worker', JSON.stringify(p)], { stdio: 'inherit' });
    ch.on('close', (code) => (code === 0 ? res() : rej(new Error('render worker ' + k + ' failed'))));
  })));
  segs.sort();
  const listFile = path.join(WORK, 'segs.txt'); fs.writeFileSync(listFile, segs.map((s) => `file '${s}'`).join('\n'));
  const silent = path.join(WORK, 'video.mp4');
  ff(['-f', 'concat', '-safe', '0', '-i', listFile, '-c', 'copy', silent]);
  console.log(`video: ${frames} frames rendered by ${NW} workers in ${((Date.now() - t1) / 1000).toFixed(0)}s`);

  /* 6. mux + thumbnail + script */
  fs.mkdirSync(OUT, { recursive: true });
  const final = path.join(OUT, V.file + '.mp4');
  if (flag('no-audio')) fs.copyFileSync(silent, final);
  else ff(['-i', silent, '-i', audio, '-map', '0:v', '-map', '1:a', '-c', 'copy', '-movflags', '+faststart', '-metadata', `title=${V.title}`, final]);
  if (V.thumb) {
    const sc = scenes.find((s) => s.id === V.thumb.scene); const tt = sc.start + Math.min(sc.dur - 0.1, V.thumb.at);
    ff(['-ss', tt.toFixed(3), '-i', silent, '-frames:v', '1', '-vf', 'scale=1280:720', '-q:v', '2', path.join(OUT, V.file + '.thumb.jpg')]);
  }
  // small copy for phone viewing (the full file is the one to upload)
  const prevDir = path.join(OUT, 'previews'); fs.mkdirSync(prevDir, { recursive: true });
  const prev = path.join(prevDir, V.file + '.720p.mp4');
  if (!flag('no-audio')) ff(['-i', final, '-vf', 'scale=1280:720:flags=lanczos', '-c:v', 'libx264', '-preset', 'slow', '-crf', '25', '-c:a', 'aac', '-b:a', '128k', '-movflags', '+faststart', prev]);
  writeMeta();
  console.log(`done: ${final}  (${(fs.statSync(final).size / 1048576).toFixed(1)} MB, ${probeDur(final).toFixed(1)}s)`);
}
main().catch((e) => { console.error('BUILD FAILED: ' + e.message); process.exit(1); });
