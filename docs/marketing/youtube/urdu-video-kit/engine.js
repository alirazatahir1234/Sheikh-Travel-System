/* SheikhGo Urdu video kit — deterministic, seek-driven scene engine.
   Nothing here runs on wall-clock time: build.mjs calls seek(T) for every frame and screenshots the page.
   A video file (videos/*.js) defines `var VIDEO = { scenes:[{ id, lines:[...], html:(K,sc)=>'...' }] }`.
   Timing attributes inside scene html use cue expressions: c0 = start of narration line 0, e0 = its end,
   end = scene length, plus arithmetic ("c2+0.4").                                                     */
(function () {
  'use strict';
  const clamp = (x, a = 0, b = 1) => (x < a ? a : x > b ? b : x);
  const lerp = (a, b, t) => a + (b - a) * t;
  const E = {
    lin: (t) => t,
    out: (t) => 1 - Math.pow(1 - t, 3),
    out5: (t) => 1 - Math.pow(1 - t, 5),
    io: (t) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2),
    back: (t) => { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * Math.pow(t - 1, 3) + c1 * Math.pow(t - 1, 2); },
  };
  function rng(seed) { let a = seed >>> 0; return () => { a |= 0; a = (a + 0x6d2b79f5) | 0; let t = Math.imul(a ^ (a >>> 15), 1 | a); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
  const fmt = (v, dec = 0) => Number(v).toLocaleString('en-US', { minimumFractionDigits: dec, maximumFractionDigits: dec });
  const AS = () => window.ASSETS || {};

  /* ------------------------------------------------------------------ icons (24x24, stroke) */
  function gearPath() {
    const n = 8, ro = 9.6, ri = 7.3, pts = [];
    for (let i = 0; i < n; i++) {
      const a = (i / n) * Math.PI * 2, w = (Math.PI * 2) / n;
      [[a - w * 0.27, ri], [a - w * 0.17, ro], [a + w * 0.17, ro], [a + w * 0.27, ri]].forEach(([an, r]) => pts.push([12 + Math.cos(an) * r, 12 + Math.sin(an) * r]));
    }
    return 'M' + pts.map((p) => p[0].toFixed(2) + ' ' + p[1].toFixed(2)).join('L') + 'Z';
  }
  const IC = {
    check: '<path d="M5 12.5l4.5 4.5L19 7.5"/>',
    x: '<path d="M6 6l12 12M18 6L6 18"/>',
    alert: '<path d="M12 3.5L2.5 20h19L12 3.5z"/><path d="M12 10v4.6"/><circle cx="12" cy="17.2" r=".7" fill="currentColor"/>',
    bell: '<path d="M6 16.5V11a6 6 0 1 1 12 0v5.5l1.5 2h-15l1.5-2z"/><path d="M10 20.6a2 2 0 0 0 4 0"/>',
    pin: '<path d="M12 21s-6.5-6.2-6.5-11a6.5 6.5 0 0 1 13 0c0 4.8-6.5 11-6.5 11z"/><circle cx="12" cy="10" r="2.4"/>',
    fuel: '<rect x="4" y="3.5" width="9" height="17" rx="1.5"/><path d="M6.5 7h4v3.5h-4z"/><path d="M3 20.5h11"/><path d="M13 9.5h2.2a1.8 1.8 0 0 1 1.8 1.8V16a1.6 1.6 0 0 0 3.2 0V8.2L17.5 5.5"/>',
    drop: '<path d="M12 3.2s6 6.6 6 11a6 6 0 0 1-12 0c0-4.4 6-11 6-11z"/>',
    receipt: '<path d="M6 3h12v18l-2-1.4-2 1.4-2-1.4-2 1.4-2-1.4L6 21V3z"/><path d="M9 8h6M9 12h6M9 16h3.5"/>',
    gauge: '<path d="M4.2 17a8.5 8.5 0 1 1 15.6 0"/><path d="M12 13.5l4-5"/><circle cx="12" cy="13.8" r="1.3"/>',
    bars: '<path d="M5 20v-7M11 20V5M17 20v-10"/><path d="M2.5 20.5h19"/>',
    truck: '<path d="M2 6.5h11v10H2z"/><path d="M13 9.5h4.5l3.5 3.5v3.5h-8z"/><circle cx="6.5" cy="17.5" r="2"/><circle cx="17" cy="17.5" r="2"/>',
    gear: '<path d="' + gearPath() + '"/><circle cx="12" cy="12" r="3.1"/>',
    cal: '<rect x="3.5" y="5" width="17" height="15.5" rx="2"/><path d="M3.5 10h17M8 3v4M16 3v4"/>',
    doc: '<path d="M6.5 3h7.5l4 4v14H6.5z"/><path d="M14 3v4h4"/><path d="M9 12h6M9 16h6"/>',
    shield: '<path d="M12 3l7.5 2.8v5.6c0 4.6-3.2 8-7.5 9.6-4.3-1.6-7.5-5-7.5-9.6V5.8L12 3z"/><path d="M8.7 12.2l2.4 2.4 4.4-4.6"/>',
    user: '<circle cx="12" cy="8" r="3.8"/><path d="M4.5 20.5c.8-4 3.8-6 7.5-6s6.7 2 7.5 6"/>',
    wheel: '<circle cx="12" cy="12" r="8.8"/><circle cx="12" cy="12" r="2.2"/><path d="M3.6 10.6c3-1.2 5.2-1.1 6.4.3M20.4 10.6c-3-1.2-5.2-1.1-6.4.3M12 14.2v6.4"/>',
    star: '<path d="M12 3.2l2.7 5.6 6.1.8-4.5 4.3 1.1 6.1L12 17.1 6.6 20l1.1-6.1-4.5-4.3 6.1-.8z"/>',
    phone: '<rect x="7" y="2.5" width="10" height="19" rx="2.2"/><path d="M10.5 18.5h3"/>',
    clock: '<circle cx="12" cy="12" r="8.8"/><path d="M12 7v5.2l3.4 2"/>',
    route: '<circle cx="6" cy="18" r="2.2"/><circle cx="18" cy="6" r="2.2"/><path d="M8.2 18H15a3 3 0 0 0 0-6H9a3 3 0 0 1 0-6h6.8"/>',
    cash: '<rect x="3" y="6" width="18" height="12.5" rx="2"/><circle cx="12" cy="12.2" r="2.6"/><path d="M6.2 9.4h.01M17.8 15h.01"/>',
    battery: '<rect x="3" y="8" width="16" height="9" rx="1.8"/><path d="M21 11v3M6.5 11v3M9.5 11v3"/>',
    tyre: '<circle cx="12" cy="12" r="8.8"/><circle cx="12" cy="12" r="3.4"/><path d="M12 3.2v5.4M12 15.4v5.4M3.2 12h5.4M15.4 12h5.4"/>',
    trophy: '<path d="M7.5 4h9v5a4.5 4.5 0 0 1-9 0V4z"/><path d="M7.5 5.5h-3V7a3 3 0 0 0 3 3M16.5 5.5h3V7a3 3 0 0 1-3 3"/><path d="M12 13.5v4M8.5 20.5h7M9.5 17.5h5v3h-5z"/>',
    up: '<path d="M3.5 17l5.5-5.5 4 4L20.5 8"/><path d="M15 8h5.5v5.5"/>',
    down: '<path d="M3.5 7l5.5 5.5 4-4 7.5 7.5"/><path d="M15 16h5.5v-5.5"/>',
    eye: '<path d="M2.5 12s3.5-6.5 9.5-6.5S21.5 12 21.5 12s-3.5 6.5-9.5 6.5S2.5 12 2.5 12z"/><circle cx="12" cy="12" r="2.8"/>',
    signal: '<path d="M3 9.5a13 13 0 0 1 18 0M6 13a9 9 0 0 1 12 0M9 16.5a5 5 0 0 1 6 0"/><circle cx="12" cy="19.6" r="1.1" fill="currentColor"/>',
    lock: '<rect x="5" y="10.5" width="14" height="10" rx="2"/><path d="M8 10.5V7.5a4 4 0 0 1 8 0v3"/>',
    msg: '<path d="M4 5h16v11H9l-5 4V5z"/>',
    q: '<circle cx="12" cy="12" r="8.8"/><path d="M9.5 9.5a2.6 2.6 0 1 1 3.9 2.2c-.9.5-1.4 1-1.4 2"/><circle cx="12" cy="16.9" r=".7" fill="currentColor"/>',
    arrow: '<path d="M4 12h15M13 6l6 6-6 6"/>',
    cam: '<rect x="3" y="7" width="18" height="13" rx="2"/><circle cx="12" cy="13.5" r="3.5"/><path d="M8.5 7l1.5-2.5h4L15.5 7"/>',
    pause: '<circle cx="12" cy="12" r="8.8"/><path d="M10 8.8v6.4M14 8.8v6.4"/>',
    grid: '<rect x="3.5" y="3.5" width="7" height="7" rx="1.5"/><rect x="13.5" y="3.5" width="7" height="7" rx="1.5"/><rect x="3.5" y="13.5" width="7" height="7" rx="1.5"/><rect x="13.5" y="13.5" width="7" height="7" rx="1.5"/>',
    search: '<circle cx="11" cy="11" r="6.5"/><path d="M16 16l4.5 4.5"/>',
    oil: '<path d="M4 11h10l5-3 1.5 1.5L16 14v5H4z"/><path d="M7 11V8h4v3M20 14.5s1.6 2 1.6 3a1.6 1.6 0 0 1-3.2 0c0-1 1.6-3 1.6-3z"/>',
    speed: '<path d="M4.2 17a8.5 8.5 0 1 1 15.6 0"/><path d="M12 13.5l4-5"/><circle cx="12" cy="13.8" r="1.3"/><path d="M12 6v1.6M6.3 9.2l1.2 1M17.7 9.2l-1.2 1"/>',
    brake: '<circle cx="12" cy="12" r="6.5"/><path d="M12 8.5v4.2"/><circle cx="12" cy="15.4" r=".7" fill="currentColor"/><path d="M4.6 6.2A9.6 9.6 0 0 0 4.6 17.8M19.4 6.2a9.6 9.6 0 0 1 0 11.6"/>',
    globe: '<circle cx="12" cy="12" r="8.8"/><path d="M3.2 12h17.6M12 3.2c2.6 2.4 3.9 5.3 3.9 8.8s-1.3 6.4-3.9 8.8c-2.6-2.4-3.9-5.3-3.9-8.8S9.4 5.6 12 3.2z"/>',
    box: '<path d="M3.5 7.5L12 3.2l8.5 4.3v9L12 20.8l-8.5-4.3z"/><path d="M3.5 7.5L12 11.8l8.5-4.3M12 11.8v9"/>',
    bus: '<rect x="4" y="3.5" width="16" height="14" rx="2.5"/><path d="M4 11h16M7.5 17.5v2.5M16.5 17.5v2.5"/><circle cx="8" cy="14.2" r=".8" fill="currentColor"/><circle cx="16" cy="14.2" r=".8" fill="currentColor"/>',
    key: '<circle cx="8" cy="15" r="4.2"/><path d="M11 12l8.5-8.5M16 7l2.5 2.5M13.5 9.5l2 2"/>',
    mail: '<rect x="3" y="5.5" width="18" height="13" rx="2"/><path d="M3.5 7.5l8.5 6 8.5-6"/>',
    sos: '<circle cx="12" cy="12" r="8.8"/><path d="M12 7.2v5.6"/><circle cx="12" cy="16.3" r=".8" fill="currentColor"/>',
    wrench: '<path d="M15.5 4.2a4.6 4.6 0 0 0-5.9 5.9L3.6 16a2.1 2.1 0 0 0 3 3l5.9-5.9a4.6 4.6 0 0 0 5.9-5.9l-2.9 2.9-2.4-.6-.6-2.4z"/>',
  };
  IC.moon = '<path d="M20 14.2A8.4 8.4 0 1 1 9.8 4a6.8 6.8 0 0 0 10.2 10.2z"/>';
  IC.belloff = IC.bell + '<path d="M3.5 3.5l17 17"/>';
  IC.plus = '<rect x="3.5" y="3.5" width="17" height="17" rx="4.5"/><path d="M12 8v8M8 12h8"/>';
  function ic(name, size = 24, sw = 2) {
    return `<svg class="ic" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="${sw}" stroke-linecap="round" stroke-linejoin="round">${IC[name] || IC.check}</svg>`;
  }

  /* ------------------------------------------------------------------ builders */
  const K = { clamp, lerp, E, rng, fmt, ic, _cfg: {} };
  K.a = (i, o = {}) => ` data-in="${i}"` + (o.fx ? ` data-fx="${o.fx}"` : '') + (o.out != null ? ` data-out="${o.out}"` : '') + (o.dur ? ` data-dur="${o.dur}"` : '') + (o.dist != null ? ` data-dist="${o.dist}"` : '');
  K.logo = (size, dark = true, extra = '') => `<img src="${dark ? AS().logoDark : AS().logoLight}" width="${size}" height="${size}" ${extra}>`;

  const NAV = [['grid', 'Dashboard'], ['pin', 'Live GPS'], ['truck', 'Vehicles'], ['user', 'Drivers'], ['route', 'Trips'], ['fuel', 'Fuel'], ['gear', 'Maintenance'], ['doc', 'Documents'], ['bars', 'Reports']];
  K.win = (o) => {
    const nav = (o.nav || NAV).map((n) => `<div class="nav ${n[1] === o.active ? 'on' : ''}">${ic(n[0], 18)}${n[1]}</div>`).join('');
    return `<div class="win" style="left:${o.x}px;top:${o.y}px;width:${o.w}px;height:${o.h}px;${o.style || ''}" ${o.in != null ? K.a(o.in, { fx: o.fx || 'up', dur: 0.9, dist: 60 }) : ''}>
      <div class="win-side"><div class="win-brand"><img src="${AS().logoDark}">SheikhGo</div>${nav}</div>
      <div class="win-main"><div class="win-top"><div><div class="crumb">${o.crumb || 'Nexus ERP'}</div><div class="ttl">${o.title}</div></div><div class="sp"></div>${o.top || ''}<div class="srch">${ic('search', 15)}Search…</div><div class="av">SG</div></div>
      <div class="win-body">${o.body}</div></div></div>`;
  };
  K.kpi = (o) => `<div class="card kpi" ${o.in != null ? K.a(o.in, { fx: 'up', dist: 24 }) : ''} ${o.attrs || ''}><div class="l">${o.label}</div><div class="v"><span data-count="${o.value}" data-dec="${o.dec || 0}" data-pre="${o.pre || ''}" data-cat="${o.cat ?? o.in ?? 0}" data-cdur="${o.cdur || 1.3}">0</span>${o.unit ? `<small>${o.unit}</small>` : ''}</div>${o.delta ? `<div class="d ${o.tone || 'up'}">${o.delta}</div>` : ''}</div>`;
  K.pill = (t, tone = 'ok') => `<span class="pill ${tone}">${t}</span>`;
  K.table = (o) => {
    const tpl = o.cols.map((c) => c.w || '1fr').join(' ');
    const th = `<div class="th" style="grid-template-columns:${tpl}">${o.cols.map((c) => `<div>${c.t}</div>`).join('')}</div>`;
    const rows = o.rows.map((r, i) => {
      const cells = (r.c || r).map((c) => `<div>${c}</div>`).join('');
      const inn = r.in ?? (o.in != null ? `${o.in}+${(i * (o.step ?? 0.12)).toFixed(2)}` : null);
      return `<div class="tr ${r.cls || ''}" style="grid-template-columns:${tpl};${r.style || ''}" ${inn != null ? K.a(inn, { fx: r.fx || 'fade', dur: 0.5 }) : ''} ${r.dc ? `data-class="${r.dc}"` : ''} ${r.attrs || ''}>${cells}</div>`;
    }).join('');
    return `<div class="tbl">${th}${rows}</div>`;
  };
  K.hbars = (o) => o.rows.map((r, i) => {
    const at = `${o.in}+${(i * (o.step ?? 0.14)).toFixed(2)}`;
    return `<div class="hb" ${K.a(at, { fx: 'fade', dur: 0.4 })}><div>${r.label}</div><div class="trk"><div class="fill ${r.tone || ''}" data-grow="${((r.value / o.max) * 100).toFixed(1)}%" data-gat="${at}+0.1" data-gdur="1.1"></div></div><div class="val"><span data-count="${r.value}" data-dec="${o.dec ?? 1}" data-cat="${at}+0.1" data-cdur="1.1">0</span>${o.unit || ''}</div></div>`;
  }).join('');
  K.line = (o) => {
    const xs = o.pts.map((p) => p[0]), ys = o.pts.map((p) => p[1]);
    const x0 = Math.min(...xs), x1 = Math.max(...xs), y0 = o.min ?? Math.min(...ys), y1 = o.max ?? Math.max(...ys);
    const X = (x) => ((x - x0) / (x1 - x0)) * (o.w - 24) + 12, Y = (y) => o.h - 12 - ((y - y0) / (y1 - y0)) * (o.h - 28);
    const d = o.pts.map((p, i) => (i ? 'L' : 'M') + X(p[0]).toFixed(1) + ' ' + Y(p[1]).toFixed(1)).join(' ');
    const grid = [0, 0.25, 0.5, 0.75, 1].map((f) => { const y = (o.h - 12 - f * (o.h - 28)).toFixed(1); return `<line x1="12" x2="${o.w - 12}" y1="${y}" y2="${y}" stroke="#e6f0ed" stroke-width="1"/>`; }).join('');
    const col = o.color || '#0faf9b';
    return `<svg width="${o.w}" height="${o.h}" viewBox="0 0 ${o.w} ${o.h}" style="display:block"><defs><linearGradient id="lg${o.id}" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${col}" stop-opacity=".3"/><stop offset="1" stop-color="${col}" stop-opacity="0"/></linearGradient></defs>${grid}
      <path d="${d} L${X(x1).toFixed(1)} ${o.h - 12} L${X(x0).toFixed(1)} ${o.h - 12} Z" fill="url(#lg${o.id})" ${K.a(o.in + '+0.6', { fx: 'fade', dur: 1.2 })}/>
      <path d="${d}" pathLength="1" fill="none" stroke="${col}" stroke-width="3.5" stroke-linejoin="round" stroke-linecap="round" stroke-dasharray="1 1" stroke-dashoffset="1" data-draw="${o.in}" data-ddur="${o.dur || 1.6}"/>${o.extra ? o.extra(X, Y) : ''}</svg>`;
  };
  K.ring = (o) => {
    const s = o.size || 120, sw = o.sw || 11, r = s / 2 - sw / 2 - 1;
    return `<svg width="${s}" height="${s}" viewBox="0 0 ${s} ${s}" style="display:block"><circle cx="${s / 2}" cy="${s / 2}" r="${r}" fill="none" stroke="${o.track || '#edf5f2'}" stroke-width="${sw}"/><circle cx="${s / 2}" cy="${s / 2}" r="${r}" fill="none" stroke="${o.color || '#00d49a'}" stroke-width="${sw}" stroke-linecap="round" pathLength="1" stroke-dasharray="0 1" transform="rotate(-90 ${s / 2} ${s / 2})" data-arc="${o.frac}" data-aat="${o.in}" data-adur="${o.dur || 1.3}"/></svg>`;
  };
  K.toast = (o) => `<div class="toast" style="${o.style || ''}" ${K.a(o.in, { fx: o.fx || 'left', out: o.out, dist: 70 })}><div class="tic ${o.tone || 'ok'}">${ic(o.icon, 28)}</div><div><div class="tt">${o.title}</div><div class="tx">${o.text || ''}</div></div>${o.time ? `<div class="tm">${o.time}</div>` : ''}</div>`;
  K.phone = (o) => `<div class="phone" style="left:${o.x}px;top:${o.y}px;${o.style || ''}" ${o.in != null ? K.a(o.in, { fx: o.fx || 'up', dur: 0.9, dist: 70 }) : ''}><div class="ph-scr"><div class="ph-notch"></div><div class="ph-st"></div><div class="ph-hd">${ic(o.icon || 'truck', 24)}<div>${o.title}<small>${o.sub || 'SheikhGo Driver'}</small></div></div><div class="ph-bd">${o.body}</div></div></div>`;
  K.head = (o) => `<div class="abs" style="left:${o.x}px;top:${o.y}px;width:${o.w || 700}px"><div class="kicker" ${K.a(o.in, { fx: 'right', dist: 30 })}>${o.kicker}</div>${o.title ? `<div class="h2" style="margin-top:14px" ${K.a(o.in + '+0.15')}>${o.title}</div>` : ''}${o.ur ? `<div class="ur ${o.urClass || 'x3'} sh" style="margin-top:4px;text-align:right" ${K.a(o.in + '+0.3')}>${o.ur}</div>` : ''}</div>`;
  K.field = (label, value, i, extra = '') => `<div class="fld" ${i != null ? K.a(i, { fx: 'fade', dur: 0.4 }) : ''} ${extra}><label>${label}</label><div class="fv">${value}</div></div>`;
  K.bullets = (items, o = {}) => `<div class="ubul abs" style="${o.style || ''}">${items.map((it) => `<div class="it" ${K.a(it.in, { fx: 'left', dist: 40, out: it.out })}><div class="iconbox ${it.tone || ''}">${ic(it.icon || 'check', 30)}</div><div class="ur">${it.ur}</div></div>`).join('')}</div>`;

  /* ---- truck + driving scene */
  K.truck = () => {
    const wheel = (cx) => `<g transform="translate(${cx},262)"><circle r="42" fill="#0b1416"/><circle r="40" fill="none" stroke="#223236" stroke-width="3"/><g class="spin"><circle r="23" fill="#cfdcd9"/><circle r="23" fill="none" stroke="#8fa3a0" stroke-width="2"/>${[0, 72, 144, 216, 288].map((a) => `<rect x="-3" y="-21" width="6" height="15" rx="3" fill="#6f8582" transform="rotate(${a})"/>`).join('')}<circle r="7" fill="#42585a"/></g></g>`;
    return `<svg viewBox="0 0 760 330" width="100%" height="100%"><defs>
      <linearGradient id="tBox" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffffff"/><stop offset="1" stop-color="#d6e9e4"/></linearGradient>
      <linearGradient id="tCab" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#12e0aa"/><stop offset="1" stop-color="#06916f"/></linearGradient>
      <linearGradient id="tGl" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#13606a"/><stop offset="1" stop-color="#05262b"/></linearGradient></defs>
      <ellipse cx="370" cy="306" rx="352" ry="13" fill="rgba(0,0,0,.5)"/>
      <rect x="34" y="238" width="640" height="18" rx="5" fill="#0a2126"/>
      <rect x="18" y="38" width="452" height="204" rx="14" fill="url(#tBox)"/>
      <rect x="18" y="196" width="452" height="14" fill="#00d49a"/><rect x="18" y="210" width="452" height="6" fill="#06916f"/>
      <image href="${AS().logoLight}" x="44" y="62" width="110" height="110"/>
      <text x="166" y="126" font-family="Avenir Next, system-ui" font-weight="800" font-size="52" fill="#062f32">SheikhGo</text>
      <text x="168" y="160" font-family="Avenir Next, system-ui" font-weight="600" font-size="19" letter-spacing="5" fill="#0a9a84">NEXUS · FLEET</text>
      <rect x="474" y="92" width="8" height="150" rx="3" fill="#0a2126"/>
      <path d="M484 100h112q16 0 25 13l48 70q7 10 7 22v37H484z" fill="url(#tCab)"/>
      <path d="M572 116h22q9 0 14 8l38 56h-74z" fill="url(#tGl)"/><rect x="498" y="116" width="62" height="64" rx="7" fill="url(#tGl)"/>
      <rect x="498" y="196" width="26" height="6" rx="3" fill="#04604a"/><rect x="660" y="198" width="16" height="16" rx="5" fill="#ffe9a8"/><rect x="664" y="224" width="22" height="20" rx="5" fill="#0a2126"/>
      ${wheel(128)}${wheel(232)}${wheel(580)}</svg>`;
  };
  K.drive = (o = {}) => {
    const r = rng(o.seed || 11);
    const strip = (hmin, hmax, col, win) => {
      let x = 0, s = '';
      while (x < 1920) {
        const w = 44 + ((r() * 96) | 0), h = hmin + ((r() * (hmax - hmin)) | 0);
        s += `<rect x="${x}" y="${400 - h}" width="${w}" height="${h}" fill="${col}"/>`;
        if (win) for (let k = 0; k < Math.floor(h / 30); k++) for (let c = 0; c < Math.floor(w / 22); c++) if (r() < 0.2) s += `<rect x="${x + 8 + c * 22}" y="${400 - h + 10 + k * 30}" width="7" height="10" fill="${r() < 0.55 ? '#ffd98a' : '#39e6b9'}" opacity="${(0.2 + r() * 0.5).toFixed(2)}"/>`;
        x += w + ((r() * 10) | 0);
      }
      return `<svg viewBox="0 0 1920 400" width="1920" height="400" style="flex:none">${s}</svg>`;
    };
    const far = strip(70, 220, '#0a3d44', false), near = strip(60, 300, '#072d33', true);
    let stars = '';
    for (let i = 0; i < 70; i++) stars += `<circle cx="${(r() * 1920) | 0}" cy="${(r() * 430) | 0}" r="${(0.6 + r() * 1.3).toFixed(1)}" fill="#fff" opacity="${(0.15 + r() * 0.5).toFixed(2)}"/>`;
    const hls = (o.headlines || []).map((h) => `<div class="hl" ${K.a(h.in, { fx: h.fx || 'up', out: h.out, dist: 30 })}>${h.html}</div>`).join('');
    // o.stopAt (cue expression): the truck slows down and stops there, hazard lights blink and the engine smokes.
    const bd = o.stopAt != null ? `<div class="haz" style="left:222px;top:738px"></div><div class="haz" style="left:972px;top:706px"></div><div class="smoke">${'<i></i>'.repeat(7)}</div>` : '';
    const tri = o.stopAt != null ? `<svg class="tri" width="84" height="76" viewBox="0 0 84 76"><path d="M42 5L79 71H5z" fill="#2a0707" stroke="#ff5d5d" stroke-width="7" stroke-linejoin="round"/><path d="M42 30v20" stroke="#ff8a8a" stroke-width="6" stroke-linecap="round"/><circle cx="42" cy="60" r="3.6" fill="#ff8a8a"/></svg>` : '';
    return `<div class="drive" data-comp="drive" data-speed="${o.speed || 1}" ${o.stopAt != null ? `data-stop="${o.stopAt}" data-decel="${o.decel || 2.8}"` : ''}><svg class="stars" viewBox="0 0 1920 520">${stars}</svg>
      <div class="sk far">${far}${far}</div><div class="haze"></div><div class="sk near">${near}${near}</div>
      <div class="lamps">${[0, 1, 2, 3].map((i) => `<div class="lamp" data-x="${i * 760}"></div>`).join('')}</div>
      <div class="road"></div><div class="edge"></div><div class="lane"></div><div class="beam"></div><div class="truck">${K.truck()}</div>${bd}<div class="lane2"></div>${tri}
      ${o.widget || ''}<div class="hls">${hls}</div></div>`;
  };

  /* ---- logo with rings and orbiting module icons */
  K.orbit = (o) => {
    const s = o.size || 300;
    const rings = [1.3, 1.85, 2.45].map((m) => `<div class="ring" data-m="${m}"></div>`).join('');
    const ics = (o.icons || []).map((x, i) => `<div class="oi" data-i="${i}" ${K.a(x.in, { fx: 'pop', dur: 0.6 })}>${ic(x.name, 40)}</div>`).join('');
    return `<div class="orbit" data-comp="orbit" data-size="${s}" data-rx="${o.rx || 430}" data-ry="${o.ry || 250}" data-n="${(o.icons || []).length}" style="left:${o.x}px;top:${o.y}px"><div class="core"></div>${rings}
      <img class="lg" src="${AS().logoDark}" ${K.a(o.in ?? 0.2, { fx: 'zoom', dur: 1.2 })} style="width:${s}px;height:${s}px;left:${-s / 2}px;top:${-s / 2}px">${ics}</div>`;
  };

  /* ---- stylised city map with moving vehicles */
  K.map = (cfg) => {
    K._cfg[cfg.id] = cfg;
    const r = rng(cfg.seed || 5), MH = cfg.mh || [230, 560, 860], MV = cfg.mv || [300, 760, 1220, 1640];
    let s = '';
    for (let x = 70; x < 1920; x += 115) { if (MV.some((m) => Math.abs(m - x) < 60)) continue; const y0 = r() < 0.25 ? (r() * 500) | 0 : 0, y1 = r() < 0.25 ? (600 + r() * 480) | 0 : 1080; s += `<line x1="${x}" y1="${y0}" x2="${x}" y2="${y1}" stroke="#0b3b42" stroke-width="12"/>`; }
    for (let y = 120; y < 1080; y += 110) { if (MH.some((m) => Math.abs(m - y) < 60)) continue; const x0 = r() < 0.25 ? (r() * 700) | 0 : 0, x1 = r() < 0.25 ? (1100 + r() * 820) | 0 : 1920; s += `<line x1="${x0}" y1="${y}" x2="${x1}" y2="${y}" stroke="#0b3b42" stroke-width="12"/>`; }
    (cfg.parks || [[830, 640, 320, 150], [1300, 300, 270, 190], [380, 300, 300, 190]]).forEach((p) => { s += `<rect x="${p[0]}" y="${p[1]}" width="${p[2]}" height="${p[3]}" rx="26" fill="#0a4034"/>`; });
    s += `<path d="M-20 1010C300 930 520 1060 900 980S1500 900 1940 1000L1940 1100L-20 1100Z" fill="#083a52"/>`;
    MH.forEach((y) => { s += `<line x1="0" y1="${y}" x2="1920" y2="${y}" stroke="#12525b" stroke-width="30"/><line x1="0" y1="${y}" x2="1920" y2="${y}" stroke="rgba(255,255,255,.14)" stroke-width="2" stroke-dasharray="18 16"/>`; });
    MV.forEach((x) => { s += `<line x1="${x}" y1="0" x2="${x}" y2="1080" stroke="#12525b" stroke-width="30"/><line x1="${x}" y1="0" x2="${x}" y2="1080" stroke="rgba(255,255,255,.14)" stroke-width="2" stroke-dasharray="18 16"/>`; });
    (cfg.names || [['Main Boulevard', 420, 222], ['Canal Road', 1380, 552], ['Industrial Area', 880, 720], ['Ring Road', 1500, 852]]).forEach((n) => { s += `<text x="${n[1]}" y="${n[2]}" font-family="Avenir Next, system-ui" font-size="15" font-weight="600" letter-spacing="2" fill="rgba(255,255,255,.3)">${n[0].toUpperCase()}</text>`; });
    (cfg.routes || []).forEach((rt) => { const d = rt.pts.map((p) => p.join(',')).join(' '); s += `<polyline points="${d}" fill="none" stroke="rgba(0,212,154,.2)" stroke-width="10" stroke-linejoin="round" stroke-linecap="round" ${rt.in != null ? K.a(rt.in, { fx: 'fade', dur: 0.6 }) : ''}/><polyline class="trail" data-route="${rt.id}" points="${d}" pathLength="1" fill="none" stroke="#00d49a" stroke-width="6" stroke-linejoin="round" stroke-linecap="round" stroke-dasharray="1 1" stroke-dashoffset="1"/>`; });
    (cfg.zones || []).forEach((z) => { s += `<circle cx="${z.x}" cy="${z.y}" r="${z.r}" fill="${z.fill || 'rgba(0,212,154,.10)'}" stroke="${z.stroke || '#00d49a'}" stroke-width="3" stroke-dasharray="12 9" ${K.a(z.in, { fx: 'fade', dur: 0.8 })}/>`; });
    s += cfg.svg || '';
    (cfg.vehicles || []).forEach((v) => { s += `<g class="mv" data-v="${v.id}"><circle class="mvp" r="30" fill="none" stroke="#00d49a" stroke-width="3"/><circle class="mvh" r="27" fill="rgba(0,212,154,.22)"/><g class="mvr"><rect x="-24" y="-13" width="48" height="26" rx="9" fill="#fff"/><rect x="3" y="-10" width="11" height="20" rx="3.5" fill="#0b3d44"/><rect x="-17" y="-10" width="8" height="20" rx="3" fill="#0b3d44" opacity=".55"/><rect x="21" y="-11" width="3.5" height="6" rx="1.7" fill="#ffd66b"/><rect x="21" y="5" width="3.5" height="6" rx="1.7" fill="#ffd66b"/></g></g>`; });
    const pins = (cfg.pins || []).map((p) => `<div class="mpin ${p.tone || ''}" style="left:${p.x}px;top:${p.y}px" ${K.a(p.in, { fx: 'pop', dur: 0.6 })}><div class="hd">${ic(p.icon, 30)}</div>${p.label ? `<div class="lb">${p.label}</div>` : ''}</div>`).join('');
    const labels = (cfg.vehicles || []).map((v) => `<div class="mlabel" data-v="${v.id}" ${v.cls ? `data-class="${v.cls}"` : ''}><i></i>${v.label}<small></small></div>`).join('');
    return `<div class="map" data-comp="map" data-cfg="${cfg.id}"><svg class="base" viewBox="0 0 1920 1080" width="1920" height="1080"><rect width="1920" height="1080" fill="#062a2f"/>${s}</svg><div class="shade"></div>${pins}${labels}${cfg.overlay || ''}</div>`;
  };

  /* ---- shared scenes: intro, value cards, outro */
  K.intro = (o) => `
    ${K.orbit({ x: 960, y: 326, size: 240, rx: 600, ry: 196, in: 0.25, icons: o.icons })}
    <div class="abs" style="left:0;right:0;top:556px;text-align:center">
      <div class="h1 sh" ${K.a('c0+0.2', { dur: 0.9 })}>SheikhGo <span class="g">Nexus</span></div>
      <div class="ur x4 dim" style="margin-top:-6px" ${K.a('c1')}>${o.ur}</div>
    </div>
    <div class="abs glass" style="left:470px;right:470px;top:772px;padding:16px 40px 10px;text-align:center" ${K.a('c2', { fx: 'up', dist: 50 })}>
      <div class="kicker" style="font-size:20px">${o.topicEn}</div>
      <div class="ur x3 g" style="line-height:1.85">${o.topicUr}</div>
    </div>`;
  K.value = (o) => {
    const n = o.cards.length, w = n > 4 ? 340 : 400, gap = n > 4 ? 22 : 34, x0 = (1920 - (n * w + (n - 1) * gap)) / 2;
    const cards = o.cards.map((c, i) => `<div class="bcard glass" style="left:${x0 + i * (w + gap)}px;top:${o.cardsY ?? 300}px;width:${w}px" ${K.a(c.in, { fx: 'up', dist: 60 })}><div class="iconbox ${c.tone || ''}">${ic(c.icon, 46)}</div><div class="bt">${c.en}</div><div class="ur">${c.ur}</div></div>`).join('');
    const chips = (o.chips || []).map((c) => `<div class="chip g" ${K.a(c.in, { fx: 'pop', dur: 0.5 })}>${ic(c.icon, 24)}<span>${c.en}</span><span class="ur" style="font-size:25px;line-height:1.7">${c.ur}</span></div>`).join('');
    return `<div class="abs" style="left:0;right:0;top:150px;text-align:center"><div class="kicker" ${K.a(0.3)}>${o.kicker}</div><div class="h2 sh" style="margin-top:12px" ${K.a(0.45)}>${o.title}</div></div>
      ${cards}
      <div class="abs" style="left:0;right:0;top:${o.chipsY ?? 668}px;display:flex;justify-content:center;gap:22px">${chips}</div>
      ${o.closeUr ? `<div class="abs ur x3 sh" style="left:0;right:0;top:${o.closeY ?? 760}px;text-align:center" ${K.a(o.closeIn, { dist: 30 })}>${o.closeUr}</div>` : ''}`;
  };
  K.outro = (o) => `
    ${K.orbit({ x: 960, y: 300, size: 250, in: 0.2, icons: [] })}
    <div class="abs" style="left:0;right:0;top:468px;display:flex;justify-content:center;gap:46px;direction:rtl">
      ${o.words.map((w, i) => `<div class="ur x2 sh ${i === 1 ? 'g' : ''}" ${K.a(w.in, { fx: 'up', dist: 40 })}>${w.ur}</div>`).join('')}
    </div>
    <div class="abs" style="left:0;right:0;top:668px;display:flex;justify-content:center;gap:24px;align-items:center">
      <div class="glass" style="padding:16px 44px;border-radius:60px;font-size:40px;font-weight:800;letter-spacing:.02em;border-color:rgba(0,212,154,.5)" ${K.a(o.urlIn, { fx: 'zoom', dur: 0.7 })}>www.<span class="g">sheikhgo</span>.com</div>
      <div class="chip g" style="font-size:24px;padding:16px 30px" ${K.a(o.demoIn ?? o.urlIn + '+0.3', { fx: 'pop', dur: 0.5 })}>${ic('cal', 26)}Book a Demo</div>
    </div>
    <div class="abs" style="left:0;right:0;top:800px;text-align:center" ${K.a(o.tagIn, { dist: 24 })}>
      <div style="font-size:30px;font-weight:700;letter-spacing:.04em">SheikhGo Technologies</div>
      <div class="kicker" style="margin-top:10px;font-size:21px">Smarter Fleet. Stronger Business.</div>
    </div>`;

  /* ------------------------------------------------------------------ component mounts (per-frame code) */
  const COMP = {};
  COMP.drive = (el, sc) => {
    const far = el.querySelector('.sk.far'), near = el.querySelector('.sk.near'), lane = el.querySelector('.lane'), lane2 = el.querySelector('.lane2');
    const lamps = [...el.querySelectorAll('.lamp')], tr = el.querySelector('.truck'), spins = [...el.querySelectorAll('.spin')], beam = el.querySelector('.beam');
    const hz = [...el.querySelectorAll('.haz')], puffs = [...el.querySelectorAll('.smoke i')], tri = el.querySelector('.tri');
    const sp = parseFloat(el.dataset.speed || '1'), st = el.dataset.stop != null ? tx(el.dataset.stop, sc) : null, dd = parseFloat(el.dataset.decel || '2.8');
    // distance travelled (in "seconds at full speed") and current speed 0..1, with a smooth slow-down to the stop
    const dist = (t) => (st == null || t < st ? t : t < st + dd ? st + (t - st) - ((t - st) * (t - st)) / (2 * dd) : st + dd / 2) * sp;
    const vel = (t) => (st == null || t < st ? 1 : Math.max(0, 1 - (t - st) / dd));
    return (t) => {
      const d = dist(t), v = vel(t);
      far.style.transform = `translateX(${-((d * 16) % 1920)}px)`;
      near.style.transform = `translateX(${-((d * 52) % 1920)}px)`;
      lane.style.transform = `translateX(${-((d * 820) % 230)}px)`;
      lane2.style.transform = `translateX(${-((d * 1150) % 310)}px)`;
      lamps.forEach((l) => { l.style.left = ((((+l.dataset.x - d * 430) % 3040) + 3040) % 3040) - 300 + 'px'; });
      const bob = (Math.sin(t * 7.3) * 1.6 + Math.sin(t * 3.1) * 1.1) * v;
      tr.style.transform = `translateY(${bob}px)`; beam.style.transform = `translateY(${bob}px)`; beam.style.opacity = (0.85 + 0.15 * Math.sin(t * 5)) * (st == null ? 1 : 0.45 + 0.55 * v);
      const ang = (d * 640) % 360; spins.forEach((s) => s.setAttribute('transform', `rotate(${ang})`));
      if (st != null) {
        const s0 = t - (st + dd * 0.75), on = s0 > 0 && Math.floor(s0 / 0.46) % 2 === 0;
        hz.forEach((h) => { h.style.opacity = s0 <= 0 ? 0 : on ? 1 : 0.1; });
        if (tri) { const p = E.back(clamp((t - (st + dd + 0.5)) / 0.5)); tri.style.opacity = clamp((t - (st + dd + 0.5)) / 0.3).toFixed(3); tri.style.scale = Math.max(0, p).toFixed(3); }
        const k = clamp((t - (st + dd * 0.35)) / 1.6);
        puffs.forEach((pf, i) => { const ph = (((t * 0.3 + i / puffs.length) % 1) + 1) % 1; pf.style.transform = `translate(${(ph * 96 + Math.sin(t * 1.1 + i * 2.1) * 18).toFixed(1)}px,${(-ph * 230).toFixed(1)}px) scale(${(0.4 + ph * 2.2).toFixed(3)})`; pf.style.opacity = (k * Math.sin(ph * Math.PI) * 0.5).toFixed(3); });
      }
    };
  };
  COMP.orbit = (el) => {
    const s = +el.dataset.size, rx = +el.dataset.rx, ry = +el.dataset.ry, n = +el.dataset.n || 1;
    const rings = [...el.querySelectorAll('.ring')], core = el.querySelector('.core'), ois = [...el.querySelectorAll('.oi')];
    return (t) => {
      rings.forEach((r, i) => { const d = s * +r.dataset.m * (1 + 0.025 * Math.sin(t * 1.3 + i * 1.7)); r.style.width = r.style.height = d + 'px'; r.style.left = r.style.top = -d / 2 + 'px'; r.style.opacity = clamp(t / 1.2 - i * 0.25) * (0.9 - i * 0.24); });
      const cd = s * 2.7 * (1 + 0.04 * Math.sin(t * 1.1)); core.style.width = core.style.height = cd + 'px'; core.style.left = core.style.top = -cd / 2 + 'px';
      const half = Math.ceil(n / 2);
      ois.forEach((o, i) => {
        const right = i < half, k = right ? i : i - half, m = right ? half : n - half, f = m > 1 ? k / (m - 1) : 0.5;
        const a = ((right ? lerp(-46, 46, f) : 180 - lerp(-46, 46, f)) * Math.PI) / 180;
        o.style.left = Math.cos(a) * rx + Math.sin(t * 0.8 + i * 1.9) * 9 + 'px'; o.style.top = Math.sin(a) * ry + Math.cos(t * 0.7 + i * 1.3) * 9 + 'px';
      });
    };
  };
  function mkRoute(pts) { const cum = [0]; for (let i = 1; i < pts.length; i++) cum.push(cum[i - 1] + Math.hypot(pts[i][0] - pts[i - 1][0], pts[i][1] - pts[i - 1][1])); return { pts, cum, len: cum[cum.length - 1] }; }
  function ptAt(rt, u) { const d = clamp(u) * rt.len; let i = 1; while (i < rt.cum.length - 1 && rt.cum[i] < d) i++; const a = rt.pts[i - 1], b = rt.pts[i], seg = rt.cum[i] - rt.cum[i - 1] || 1, f = (d - rt.cum[i - 1]) / seg; return { x: lerp(a[0], b[0], f), y: lerp(a[1], b[1], f) }; }
  function uAt(keys, t, lin) { if (t <= keys[0][0]) return keys[0][1]; for (let i = 1; i < keys.length; i++) if (t <= keys[i][0]) { const [t0, u0] = keys[i - 1], [t1, u1] = keys[i]; return lerp(u0, u1, (lin ? E.lin : E.io)((t - t0) / (t1 - t0 || 1))); } return keys[keys.length - 1][1]; }
  COMP.map = (el, sc) => {
    const cfg = K._cfg[el.dataset.cfg], routes = {};
    (cfg.routes || []).forEach((rt) => { routes[rt.id] = mkRoute(rt.pts); });
    const vs = (cfg.vehicles || []).map((v) => {
      const g = el.querySelector(`.mv[data-v="${v.id}"]`), lab = el.querySelector(`.mlabel[data-v="${v.id}"]`);
      return { v, g, rot: g.querySelector('.mvr'), pulse: g.querySelector('.mvp'), halo: g.querySelector('.mvh'), inAt: v.in != null ? tx(v.in, sc) : null, sosAt: v.sos != null ? tx(v.sos, sc) : null, texts: (v.text || []).map(([te, x]) => [tx(te, sc), x]), lab, sm: lab.querySelector('small'), trail: v.trail === false ? null : el.querySelector(`.trail[data-route="${v.route}"]`), keys: v.motion.map(([te, u]) => [tx(te, sc), u]) };
    });
    return (t) => {
      vs.forEach((o) => {
        const lin = !!o.v.linear, w = lin ? 0.45 : 0.05, rt = routes[o.v.route], u = uAt(o.keys, t, lin), p = ptAt(rt, u), p2 = ptAt(rt, Math.min(1, u + 0.014)), p0 = ptAt(rt, Math.max(0, u - 0.014));
        const ang = (Math.atan2(p2.y - p0.y, p2.x - p0.x) * 180) / Math.PI;
        o.g.setAttribute('transform', `translate(${p.x.toFixed(1)},${p.y.toFixed(1)})`); o.rot.setAttribute('transform', `rotate(${ang.toFixed(1)})`);
        const ph = (t * 0.9) % 1; o.pulse.setAttribute('r', (30 + ph * 34).toFixed(1)); o.pulse.setAttribute('opacity', ((1 - ph) * 0.8).toFixed(2));
        o.lab.style.left = p.x + 'px'; o.lab.style.top = p.y - 46 + 'px';
        const sp = (Math.abs(uAt(o.keys, t + w, lin) - uAt(o.keys, t - w, lin)) / (2 * w)) * rt.len * (o.v.kmh || 0.2);
        if (o.v.limit != null) o.lab.classList.toggle('over', Math.round(sp) > o.v.limit);
        let fixed = null; for (const [tt, x] of o.texts) if (t >= tt) fixed = x;
        o.sm.textContent = fixed != null ? fixed : sp < 1.5 ? o.v.stopText || 'Stopped' : Math.round(sp) + ' km/h';
        if (o.inAt != null) { const a = clamp((t - o.inAt) / 0.5).toFixed(3); o.g.setAttribute('opacity', a); o.lab.style.opacity = a; }
        if (o.sosAt != null) { const on = t >= o.sosAt; o.pulse.setAttribute('stroke', on ? '#ff5d5d' : '#00d49a'); o.pulse.setAttribute('stroke-width', on ? '5' : '3'); o.halo.setAttribute('fill', on ? 'rgba(255,93,93,.4)' : 'rgba(0,212,154,.22)'); if (on) { const q = ((t - o.sosAt) * 1.3) % 1; o.pulse.setAttribute('r', (30 + q * 74).toFixed(1)); o.pulse.setAttribute('opacity', ((1 - q) * 0.95).toFixed(2)); } }
        if (o.trail) o.trail.setAttribute('stroke-dashoffset', (1 - u).toFixed(4));
      });
    };
  };

  /* ------------------------------------------------------------------ engine */
  let TL = null; const SC = []; let capEl, capSpan, bugEl, tagEl, noteEl, fadeEl, glows, gridEl, lastCap = null;
  function tx(expr, sc) {
    if (typeof expr === 'number') return expr;
    const s = String(expr).replace(/\bend\b/g, sc.dur).replace(/\bc(\d+)\b/g, (_, n) => sc.cues[+n] ?? sc.cues[sc.cues.length - 1] ?? 0).replace(/\be(\d+)\b/g, (_, n) => sc.ends[+n] ?? sc.dur);
    const v = Function('return (' + s + ')')();
    if (!isFinite(v)) throw new Error('bad time expression: ' + expr);
    return v;
  }
  function collect(root, sc) {
    const A = [], du = (v, def) => (v != null && v !== '' ? tx(v, sc) : def);
    root.querySelectorAll('[data-in]').forEach((el) => { const d = el.dataset; A.push({ k: 'in', el, at: tx(d.in, sc), dur: du(d.dur, 0.7), fx: d.fx || 'up', dist: parseFloat(d.dist || '36'), out: d.out != null ? tx(d.out, sc) : null, odur: parseFloat(d.odur || '0.35') }); });
    root.querySelectorAll('[data-count]').forEach((el) => { const d = el.dataset; A.push({ k: 'count', el, to: parseFloat(d.count), from: parseFloat(d.from || '0'), at: tx(d.cat || '0', sc), dur: du(d.cdur, 1.4), dec: parseInt(d.dec || '0', 10), pre: d.pre || '', suf: d.suf || '', ease: E[d.ce] || E.out }); });
    root.querySelectorAll('[data-grow]').forEach((el) => { const d = el.dataset, m = /^([\d.]+)(.*)$/.exec(d.grow); A.push({ k: 'grow', el, val: parseFloat(m[1]), unit: m[2] || 'px', prop: d.gp || 'width', at: tx(d.gat || '0', sc), dur: du(d.gdur, 1), ease: E[d.ge] || E.out }); });
    root.querySelectorAll('[data-draw]').forEach((el) => { const d = el.dataset; A.push({ k: 'draw', el, at: tx(d.draw, sc), dur: du(d.ddur, 1.4) }); });
    root.querySelectorAll('[data-arc]').forEach((el) => { const d = el.dataset; A.push({ k: 'arc', el, frac: parseFloat(d.arc), at: tx(d.aat || '0', sc), dur: du(d.adur, 1.3) }); });
    root.querySelectorAll('[data-rot]').forEach((el) => { const d = el.dataset, [a, b] = d.rot.split(',').map(Number); A.push({ k: 'rot', el, a, b, at: tx(d.rat || '0', sc), dur: du(d.rdur, 2) }); });
    // data-class="on:c1:c2;on:c4;dim:c3" -> class is present while t is inside ANY of its intervals
    root.querySelectorAll('[data-class]').forEach((el) => { const by = {}; el.dataset.class.split(';').forEach((part) => { const [cls, from, to] = part.split(':'); (by[cls] = by[cls] || []).push([tx(from, sc), to ? tx(to, sc) : Infinity]); }); Object.keys(by).forEach((cls) => A.push({ k: 'cls', el, cls, iv: by[cls] })); });
    return A;
  }
  function applyAnims(A, t) {
    for (const a of A) {
      const s = a.el.style;
      if (a.k === 'in') {
        const raw = clamp((t - a.at) / a.dur), p = E.out(raw); let o = p;
        if (a.out != null) o *= 1 - clamp((t - a.out) / a.odur);
        s.opacity = o.toFixed(3);
        if (a.fx === 'up') s.translate = `0 ${((1 - p) * a.dist).toFixed(2)}px`;
        else if (a.fx === 'down') s.translate = `0 ${(-(1 - p) * a.dist).toFixed(2)}px`;
        else if (a.fx === 'left') s.translate = `${((1 - p) * a.dist).toFixed(2)}px 0`;
        else if (a.fx === 'right') s.translate = `${(-(1 - p) * a.dist).toFixed(2)}px 0`;
        else if (a.fx === 'zoom') s.scale = lerp(0.84, 1, p).toFixed(4);
        else if (a.fx === 'pop') s.scale = Math.max(0, E.back(raw)).toFixed(4);
      } else if (a.k === 'count') {
        const p = a.ease(clamp((t - a.at) / a.dur)); a.el.textContent = a.pre + fmt(lerp(a.from, a.to, p), a.dec) + a.suf;
      } else if (a.k === 'grow') {
        s[a.prop] = (a.ease(clamp((t - a.at) / a.dur)) * a.val).toFixed(2) + a.unit;
      } else if (a.k === 'draw') {
        a.el.setAttribute('stroke-dashoffset', (1 - E.io(clamp((t - a.at) / a.dur))).toFixed(4));
      } else if (a.k === 'arc') {
        a.el.setAttribute('stroke-dasharray', `${(E.out(clamp((t - a.at) / a.dur)) * a.frac).toFixed(4)} 1`);
      } else if (a.k === 'rot') {
        s.rotate = lerp(a.a, a.b, E.io(clamp((t - a.at) / a.dur))).toFixed(2) + 'deg';
      } else if (a.k === 'cls') {
        a.el.classList.toggle(a.cls, a.iv.some(([f, to]) => t >= f && t < to));
      }
    }
  }

  window.init = async function (timeline) {
    TL = timeline; const V = window.VIDEO, stage = document.getElementById('stage');
    stage.innerHTML = `<div id="bg"><div class="glow a"></div><div class="glow b"></div><div class="glow c"></div><div class="grid"></div></div><div id="scenes"></div><div id="vig"></div>
      <div id="chrome"><div id="bug">${K.logo(60)}<b>SheikhGo <i>Nexus</i></b></div><div id="tag">${V.tag || ''}</div><div id="note">Illustrative screens · sample data</div></div>
      <div id="cap"><span></span></div><div id="fade"></div>`;
    const host = document.getElementById('scenes');
    capEl = document.getElementById('cap'); capSpan = capEl.firstChild; bugEl = document.getElementById('bug'); tagEl = document.getElementById('tag'); noteEl = document.getElementById('note'); fadeEl = document.getElementById('fade');
    glows = [...document.querySelectorAll('#bg .glow')]; gridEl = document.querySelector('#bg .grid');
    TL.scenes.forEach((sc, i) => {
      const spec = V.scenes[i], root = document.createElement('div'); root.className = 'scene'; root.dataset.id = sc.id;
      const cam = document.createElement('div'); cam.className = 'cam'; cam.innerHTML = spec.html(K, sc); root.appendChild(cam); host.appendChild(root);
      const ups = []; cam.querySelectorAll('[data-comp]').forEach((el) => ups.push(COMP[el.dataset.comp](el, sc)));
      if (spec.update) ups.push((t) => spec.update(cam, t, sc, K));
      SC.push({ root, cam, spec, anims: collect(cam, sc), ups, on: false });
    });
    await document.fonts.load('40px "Noto Nastaliq Urdu"', 'اردو');
    await document.fonts.ready;
    await Promise.all([...document.images].map((im) => (im.complete ? Promise.resolve() : new Promise((r) => { im.onload = im.onerror = r; }))));
    window.seek(0);
    return { scenes: SC.length, anims: SC.reduce((n, s) => n + s.anims.length, 0) };
  };

  window.seek = function (T) {
    const XF = 0.7; let chromeA = 0, noteA = 0;
    glows[0].style.transform = `translate(${-200 + Math.sin(T * 0.11) * 260}px,${-380 + Math.cos(T * 0.09) * 140}px)`;
    glows[1].style.transform = `translate(${1000 + Math.cos(T * 0.08) * 300}px,${260 + Math.sin(T * 0.1) * 160}px)`;
    glows[2].style.transform = `translate(${420 + Math.sin(T * 0.07 + 2) * 380}px,${420 + Math.cos(T * 0.06) * 120}px)`;
    gridEl.style.transform = `translate(${-(T * 6) % 96}px,${-(T * 3) % 96}px)`;
    TL.scenes.forEach((sc, i) => {
      const S = SC[i], lt = T - sc.start, last = i === TL.scenes.length - 1;
      const vis = lt >= 0 && lt < sc.dur + (last ? 0.05 : XF);
      if (!vis) { if (S.on) { S.root.style.visibility = 'hidden'; S.root.style.opacity = 0; S.on = false; } return; }
      S.on = true; S.root.style.visibility = 'visible';
      const a = i === 0 ? 1 : E.io(clamp(lt / XF)), gone = last ? 0 : E.io(clamp((lt - sc.dur) / XF)); // the outgoing scene fades out while the next one fades in
      S.root.style.opacity = (a * (1 - gone)).toFixed(3);
      if (S.spec.cam !== false) S.cam.style.transform = `scale(${(1 + 0.028 * clamp(lt / sc.dur, 0, 1.2) + (1 - a) * 0.025).toFixed(5)})`;
      applyAnims(S.anims, lt); for (const u of S.ups) u(lt);
      const wantChrome = S.spec.chrome === false ? 0 : 1, wantNote = S.spec.note ? 1 : 0;
      chromeA = lerp(chromeA, wantChrome, a); noteA = lerp(noteA, wantNote, a);
    });
    bugEl.style.opacity = tagEl.style.opacity = chromeA.toFixed(3); noteEl.style.opacity = noteA.toFixed(3);
    fadeEl.style.opacity = Math.max(1 - clamp(T / 0.9), clamp((T - (TL.duration - 1.3)) / 1.3)).toFixed(3);
    let cap = null, ca = 0;
    for (const l of TL.lines) { if (T >= l.start - 0.08 && T <= l.end + 0.28) { cap = l.show; ca = Math.min(clamp((T - (l.start - 0.08)) / 0.2), clamp((l.end + 0.28 - T) / 0.22)); break; } }
    if (cap !== lastCap) { if (cap != null) capSpan.textContent = cap; lastCap = cap; }
    capEl.style.opacity = (window.VIDEO.captions === false ? 0 : ca).toFixed(3);
    return true;
  };
  window.K = K;
})();
