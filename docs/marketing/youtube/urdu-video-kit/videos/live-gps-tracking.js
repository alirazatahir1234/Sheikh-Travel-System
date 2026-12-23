/* SheikhGo Nexus — Live GPS Tracking (Urdu).  Narration is the owner's own 7-scene script
   ("Live GPS Tracking — Cinematic Product Demonstration"), translated line by line from Hinglish into Urdu.
   Scene 01 of that script is split into `hook` + `reveal` here; the rest map one to one.
   Screen labels follow the real ERP pages: Fleet Tracking live map (Total / Moving / Idle / Parked / Offline,
   Current location, Last update, Tracker, GPS Signal, Speed, Ignition), Geofences (Activity, Entered / Exited,
   Geofence Enter / Exit alerts) and GPS History (Timeline, Route overview, Distance so far km, Duration,
   Max km/h, Avg km/h, Distance per day (km)).
   All vehicles, drivers, places, times and figures on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Live_GPS_Tracking_Urdu',
  title: 'SheikhGo Nexus — Live GPS Tracking (Urdu)',
  tag: 'LIVE GPS TRACKING',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'reveal', at: 99 },
  youtube: {
    title: 'اس وقت آپ کی ہر گاڑی کہاں ہے؟ | Live GPS Tracking, Geofencing & Trip History — SheikhGo Nexus (Urdu)',
    desc: `آپ کی کمپنی کے پاس کئی گاڑیاں ہیں — مختلف مقامات، مختلف ڈرائیور، کئی راستے۔ کیا آپ کو معلوم ہے کہ اس وقت آپ کی ہر گاڑی کہاں ہے؟

اس ویڈیو میں SheikhGo Nexus کی GPS ٹریکنگ خصوصیات دیکھیے:
• لائیو GPS ٹریکنگ — گاڑی منتخب کیجیے اور اس کی تازہ ترین رپورٹ شدہ لوکیشن، ڈیوائس اسٹیٹس اور ٹریکنگ تفصیلات دیکھیے
• پورا فلیٹ ایک ہی ڈیش بورڈ پر
• جیو فینسنگ — نقشے پر حدود بنائیے اور گاڑی کے داخل ہونے اور نکلنے کے واقعات دیکھیے
• ٹرپ ہسٹری اور روٹ پلے بیک — ہر سفر دوبارہ دیکھیے
• ٹرانسپورٹ، لاجسٹکس، رینٹل اور کئی گاڑیاں سنبھالنے والے اداروں کے لیے

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu product demonstration covers live GPS tracking on one centralized dashboard, geofencing with entry and exit events, and trip history with route playback.`,
    hashtags: '#SheikhGo #GPSTracking #FleetManagement #LiveTracking #Geofencing #Pakistan #Urdu #Logistics',
    tags: 'SheikhGo, SheikhGo Nexus, live GPS tracking, vehicle tracking, fleet management, geofencing, trip history, route playback, fleet management software Pakistan, GPS tracker Pakistan, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01a hook (script scene 01, first half) */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'اس وقت آپ کی ہر گاڑی کہاں ہے؟', lead: 1.2, gap: 0.5, note: true, cam: false,
      lines: [
        { say: 'ذرا تصور کیجیے۔', pause: 0.4 },
        'آپ کی کمپنی کے پاس، کئی گاڑیاں ہیں۔',
        'مختلف مقامات، مختلف ڈرائیور، اور کئی راستے۔',
        'لیکن کیا آپ کو معلوم ہے، کہ اس وقت، آپ کی ہر گاڑی کہاں ہے؟',
        'کیا آپ ان کی نقل و حرکت، راستوں، اور سرگرمیوں پر نظر رکھ سکتے ہیں؟',
      ],
      html: (K, sc) => {
        const c = sc.cues, T1 = sc.dur + 1, F = 1.5; // F = km/h shown per pixel-per-second, the same for every vehicle
        const L = (p) => p.slice(1).reduce((a, q, i) => a + Math.hypot(q[0] - p[i][0], q[1] - p[i][1]), 0);
        const fleet = [ // label, road, appears at, km/h shown
          ['Truck T-01', [[120, 860], [1100, 860]], 0.3, 44],
          ['Van V-07', [[1220, 930], [1220, 480]], c[1], 30],
          ['Truck T-04', [[1800, 560], [1300, 560]], c[1] + 0.5, 34],
          ['Corolla C-12', [[1640, 250], [1640, 540]], c[1] + 1.0, 20],
          ['Truck T-02', [[830, 230], [1500, 230]], c[2], 36],
          ['Bus B-03', [[760, 930], [760, 560]], c[2] + 0.6, 28],
        ];
        const hl = (i, o, html) => `<div class="abs" style="left:0;right:0;top:0;bottom:0;display:flex;align-items:center;justify-content:flex-end;padding:0 36px" ${K.a(i, { fx: 'up', dist: 30, out: o })}><div class="ur x2 sh" style="text-align:right">${html}</div></div>`;
        return K.map({
          id: 'hookmap', seed: 31,
          routes: fleet.map((f, i) => ({ id: 'r' + i, pts: f[1], in: f[2] })),
          vehicles: fleet.map((f, i) => {
            const t0 = f[2] - 0.6, u1 = Math.min(1, ((f[3] / F) * (T1 - t0)) / L(f[1]));
            return { id: 'v' + i, route: 'r' + i, label: f[0], linear: true, kmh: F, in: f[2], motion: [[t0, 0], [T1, u1]], cls: `q:${c[3].toFixed(2)}`, text: [[c[3], '?']] };
          }),
          overlay: `<div class="glass abs" style="left:66px;top:128px;width:650px;height:316px">
              ${hl('c0', 'c1-0.25', 'ذرا تصور کیجیے…')}
              ${hl('c1', 'c2-0.25', 'آپ کی کمپنی،<br><span class="g">کئی گاڑیاں</span>')}
              ${hl('c2', 'c3-0.25', 'مختلف مقامات<br><span class="g">کئی راستے</span>')}
              ${hl('c3', 'c4-0.25', 'اس وقت، ہر گاڑی<br><span class="amb">کہاں ہے؟</span>')}
              ${hl('c4', null, 'نقل و حرکت پر<br><span class="amb">نظر ہے؟</span>')}
            </div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 01b reveal (script scene 01, second half) */
    {
      id: 'reveal', title: 'INTRODUCING SHEIKHGO NEXUS', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.2,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'آپ کا ذہین فلیٹ مینجمنٹ، اور جی پی ایس ٹریکنگ پلیٹ فارم۔',
        'اسمارٹر فلیٹ۔ اسٹرونگر بزنس۔',
      ],
      html: (K) => K.intro({
        ur: 'ذہین فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ پلیٹ فارم',
        topicEn: 'Live GPS Tracking', topicUr: 'اسمارٹر فلیٹ · اسٹرونگر بزنس',
        icons: ['pin', 'truck', 'user', 'route', 'bars', 'bell', 'shield', 'signal'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 02 introducing the platform */
    {
      id: 'platform', title: 'INTRODUCING THE PLATFORM', chapter: 'One platform — ایک ہی پلیٹ فارم', note: true,
      lines: [
        'شیخ گو نیکسس، ایک مرکزی فلیٹ مینجمنٹ سلوشن ہے،',
        'جو آپ کے فلیٹ آپریشنز کو، ایک ہی پلیٹ فارم پر جوڑ دیتا ہے۔',
        'گاڑیوں کے انتظام سے لے کر، ڈرائیور آپریشنز تک،',
        'اور جی پی ایس ٹریکنگ سے لے کر، فلیٹ اینالیٹکس تک۔',
        'سب کچھ اس لیے بنایا گیا ہے، کہ آپ کے کاروبار کو، بہتر نگرانی اور کنٹرول ملے۔',
        'آئیے، اس کی جی پی ایس ٹریکنگ کی خصوصیات دیکھتے ہیں۔',
      ],
      html: (K) => `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'One platform', ur: 'پورا فلیٹ، ایک جگہ' })}
        ${K.bullets([
          { in: 'c2', icon: 'truck', ur: 'گاڑیوں کا انتظام' },
          { in: 'c2+(e2-c2)*0.55', icon: 'user', ur: 'ڈرائیور آپریشنز' },
          { in: 'c3', icon: 'pin', ur: 'جی پی ایس ٹریکنگ' },
          { in: 'c3+(e3-c3)*0.55', icon: 'bars', ur: 'فلیٹ اینالیٹکس' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 226, w: 1124, h: 500, in: 0.5, title: 'Fleet overview', active: 'Dashboard', crumb: 'Nexus ERP',
          top: `<div class="pill ok" style="margin-right:8px">● Live</div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Vehicles', value: 24, in: 1.0, attrs: 'data-class="hl:c2:c2+(e2-c2)*0.55"' })}
              ${K.kpi({ label: 'Drivers', value: 31, in: 1.1, attrs: 'data-class="hl:c2+(e2-c2)*0.55:c3"' })}
              ${K.kpi({ label: 'Online now', value: 21, in: 1.2, attrs: 'data-class="hl:c3:c3+(e3-c3)*0.55"' })}
              ${K.kpi({ label: 'Trips today', value: 42, in: 1.3, attrs: 'data-class="hl:c3+(e3-c3)*0.55:c4"' })}
            </div>
            <div class="row" style="flex:1">
              <div class="card f1" ${K.a(1.5, { fx: 'up', dist: 24 })} data-class="pulse2:c4:c5"><div class="card-h">Fleet status <small>From GPS trackers</small></div>
                <div class="card-b" style="padding-top:12px">${K.hbars({ in: 1.8, max: 24, dec: 0, rows: [{ label: 'Moving', value: 11 }, { label: 'Idle', value: 4, tone: 'warn' }, { label: 'Parked', value: 6 }, { label: 'Offline', value: 3, tone: 'bad' }] })}</div></div>
              <div class="card f1" ${K.a(1.65, { fx: 'up', dist: 24 })} data-class="pulse2:c4:c5"><div class="card-h">Distance per day (km) <small>This week</small></div>
                <div class="card-b">${K.line({ id: 'pl', w: 384, h: 176, in: 2.0, dur: 1.8, min: 0, pts: [[0, 620], [1, 710], [2, 660], [3, 780], [4, 740], [5, 860], [6, 820]] })}</div></div>
            </div>` })}`,
    },
    /* ------------------------------------------------------------ 03 live GPS tracking */
    {
      id: 'live', title: 'LIVE GPS TRACKING', chapter: 'Live GPS tracking — لائیو ٹریکنگ', note: true, cam: false,
      lines: [
        'سب سے پہلے، لائیو جی پی ایس ٹریکنگ کو دیکھتے ہیں۔',
        'یہاں فلیٹ مینیجرز، اپنی رجسٹرڈ گاڑیوں کی لوکیشن دیکھ سکتے ہیں۔',
        { say: 'بس اپنی گاڑی منتخب کیجیے۔', pause: 0.5 },
        'اور سسٹم، دستیاب ٹریکنگ معلومات، آپ کے سامنے رکھ دیتا ہے۔',
        'آپ گاڑی کی تازہ ترین رپورٹ شدہ لوکیشن، ڈیوائس کا اسٹیٹس، اور دستیاب ٹریکنگ تفصیلات دیکھ سکتے ہیں۔',
        'آپ کی گاڑیاں شہر کے اندر چل رہی ہوں، یا مختلف راستوں پر سفر میں ہوں،',
        'شیخ گو نیکسس، پورے فلیٹ کی نگرانی، ایک ہی مرکزی ڈیش بورڈ پر لے آتا ہے۔',
        'الگ الگ ٹریکنگ ایپس کے درمیان، بار بار جانے کی ضرورت نہیں۔',
      ],
      html: (K, sc) => {
        const D = sc.dur, r1 = [[640, 560], [1220, 560], [1220, 300]], r2 = [[700, 860], [1560, 860]];
        const L = (p) => p.slice(1).reduce((a, q, i) => a + Math.hypot(q[0] - p[i][0], q[1] - p[i][1]), 0);
        const F = 42 / ((L(r1) * 0.89) / (D + 2)); // Truck T-01 reads 42 km/h, the same figure as its details card
        const li = (name, sub, pill, tone, extra = '') => `<div class="li" style="padding:9px 18px" ${extra}><div class="lic">${K.ic('truck', 22)}</div><div><div class="lt">${name}</div><div class="ls">${sub}</div></div><div class="lr">${K.pill(pill, tone)}</div></div>`;
        const kv = (k, v, at) => `<div class="li" style="padding:9px 22px"><div class="ls" style="font-size:13.5px;margin:0">${k}</div><div class="lt" style="margin-left:auto;position:relative"><span style="position:absolute;right:0;top:0;color:#b5c5c9" ${K.a(0, { fx: 'fade', dur: 0.05, out: at })}>—</span><span ${K.a(at, { fx: 'fade', dur: 0.4 })}>${v}</span></div></div>`;
        const P = (f) => `c4+(e4-c4)*${f}`;
        const stat = (t, n, tone, at) => `<div class="chip ${tone}" style="font-size:18px;padding:9px 16px;gap:8px" ${K.a(at, { fx: 'pop', dur: 0.45 })}><b style="font-size:21px">${n}</b>${t}</div>`;
        return K.map({
          id: 'livemap', seed: 14, names: [['Canal Road', 1380, 552], ['Industrial Area', 880, 720], ['Ring Road', 300, 852]],
          routes: [{ id: 'r1', pts: r1 }, { id: 'r2', pts: r2 }, { id: 'r3', pts: [[1220, 720], [1221, 720]] }, { id: 'r4', pts: [[760, 700], [760, 699]] }, { id: 'r5', pts: [[1640, 700], [1641, 700]] }],
          vehicles: [
            { id: 'v1', route: 'r1', label: 'Truck T-01', linear: true, kmh: F, motion: [[-1, 0.04], [D + 1, 0.93]], cls: 'sel:c2+0.7' },
            { id: 'v2', route: 'r2', label: 'Van V-07', linear: true, kmh: F, motion: [[-1, 0.02], [D + 1, 0.96]] },
            { id: 'v3', route: 'r3', label: 'Truck T-04', trail: false, stopText: 'Idle', motion: [[0, 0], ['end', 0]] },
            { id: 'v4', route: 'r4', label: 'Corolla C-12', trail: false, stopText: 'Parked', motion: [[0, 0], ['end', 0]] },
            { id: 'v5', route: 'r5', label: 'Truck T-02', trail: false, motion: [[0, 0], ['end', 0]], cls: 'off:0', text: [[0, 'Offline']] },
          ],
          overlay: `
            <div class="glass abs" style="left:66px;top:122px;width:470px;padding:20px 28px 10px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Fleet Tracking</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>ہر گاڑی، نقشے پر</div></div>
            <div class="card" style="position:absolute;left:66px;top:324px;width:470px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c1-0.2', { fx: 'right', dist: 60 })}>
              <div class="card-h">Vehicles <small>5 of 24 shown</small></div>
              <div class="lst" style="border-top:1px solid #edf5f2">
                ${li('Truck T-01', 'Adnan · Canal Road', 'Moving', 'ok', 'data-class="sel:c2+0.7"')}
                ${li('Van V-07', 'Bilal · Ring Road', 'Moving', 'ok')}
                ${li('Truck T-04', 'Kashif · Industrial Area', 'Idle', 'warn')}
                ${li('Corolla C-12', 'Imran · City centre', 'Parked', 'info')}
                ${li('Truck T-02', 'Not assigned', 'Offline', 'mut')}
              </div></div>
            <div class="card" style="position:absolute;right:60px;top:132px;width:500px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c3', { fx: 'left', dist: 60 })}>
              <div style="display:flex;align-items:center;gap:13px;padding:16px 22px 12px"><div class="mic" style="width:46px;height:46px;border-radius:13px">${K.ic('truck', 26)}</div>
                <div><div style="font-size:19px;font-weight:800;color:#0b2a33">Truck T-01</div><div style="font-size:13.5px;color:#637780;font-weight:500">Driver · Adnan</div></div>
                <div style="margin-left:auto">${K.pill('Moving', 'ok')}</div></div>
              <div class="lst" style="border-top:1px solid #edf5f2">
                ${kv('Current location', 'Canal Road, near Industrial Area', P(0.14))}
                ${kv('Last update', '1 min ago', P(0.34))}
                ${kv('Tracker', K.pill('Online', 'ok'), P(0.48))}
                ${kv('GPS Signal', 'Strong', P(0.58))}
                ${kv('Speed', '42 km/h', P(0.76))}
                ${kv('Ignition', 'On', P(0.88))}
              </div>
              <div style="padding:13px 22px 16px;display:flex;gap:10px"><span class="abtn pri" style="height:32px;padding:0 14px;font-size:13.5px">${K.ic('pin', 15, 2.4)}View on Google Maps</span><span class="abtn" style="height:32px;padding:0 14px;font-size:13.5px">Route</span></div>
            </div>
            <div class="glass abs" style="left:600px;top:132px;padding:14px 18px;display:flex;gap:10px" ${K.a('c6', { fx: 'up', dist: 30 })}>
              ${stat('Total', 24, 'g', 'c6+0.2')}${stat('Moving', 11, 'g', 'c6+0.45')}${stat('Idle', 4, 'a', 'c6+0.7')}${stat('Parked', 6, 'g', 'c6+0.95')}${stat('Offline', 3, 'r', 'c6+1.2')}
            </div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 04 smart geofencing */
    {
      id: 'geofence', title: 'SMART GEOFENCING', chapter: 'Geofencing — جیو فینسنگ', note: true, cam: false,
      lines: [
        'اب بات کرتے ہیں، جیو فینسنگ کی۔',
        'جیو فینسنگ کے ذریعے، آپ نقشے پر، ورچوئل جغرافیائی حدود بنا سکتے ہیں۔',
        'مثال کے طور پر، کوئی ویئر ہاؤس، دفتر، کسٹمر کی لوکیشن، یا کوئی ممنوعہ علاقہ۔',
        'آپ جیو فینس کی حدود طے کر کے، گاڑی کے داخل ہونے، اور باہر نکلنے کے واقعات دیکھ سکتے ہیں۔',
        'اس سے فلیٹ مینیجرز کو، گاڑیوں کی نقل و حرکت اور آپریشنل سرگرمیوں پر، بہتر کنٹرول ملتا ہے۔',
        'بات صرف یہ جاننے کی نہیں، کہ آپ کی گاڑیاں کہاں ہیں۔',
        'بات یہ سمجھنے کی ہے، کہ انہیں کہاں چلنے کی اجازت ہے۔',
      ],
      html: (K, sc) => {
        /* Road 640,560 → 1220,560 → 1220,860 → 1500,860 is 1160 px long. It is inside the Warehouse circle (990,470 r150)
           from px 230 to px 470, and crosses into the Customer circle (1500,780 r130) at px 1057.5. One speed on every leg. */
        const c = sc.cues, e = sc.ends, D = sc.dur, LEN = 1160;
        const tIn = c[3] + (e[3] - c[3]) * 0.45, tOut = e[3] + 0.15, v = 240 / (tOut - tIn);
        const t0 = tIn - 230 / v, tCust = tOut + 587.5 / v, tEnd = Math.min(D - 0.8, tOut + 690 / v), n = (x) => +x.toFixed(2);
        const Z = (f) => `c2+(e2-c2)*${f}`;
        const ev = (tone, t, sub, at) => `<div class="li" style="padding:10px 18px;position:relative">
          <div style="position:absolute;left:18px;right:18px;top:0;bottom:0;display:flex;align-items:center;gap:13px" ${K.a(0, { fx: 'fade', dur: 0.05, out: n(at) })}><div style="width:40px;height:40px;border-radius:12px;background:#eef4f6"></div><div><div style="width:190px;height:11px;border-radius:6px;background:#e3ecee"></div><div style="width:120px;height:9px;border-radius:5px;background:#eef4f6;margin-top:8px"></div></div></div>
          <div style="display:flex;align-items:center;gap:13px" ${K.a(n(at), { fx: 'up', dist: 16, dur: 0.45 })}><div class="lic ${tone}">${K.ic('pin', 22)}</div><div><div class="lt">${t}</div><div class="ls">${sub}</div></div></div></div>`; // grey placeholder row until the event happens
        return K.map({
          id: 'geomap', seed: 5, names: [['Canal Road', 1300, 552], ['Industrial Area', 880, 720], ['Ring Road', 900, 852]],
          routes: [{ id: 'r1', pts: [[640, 560], [1220, 560], [1220, 860], [1500, 860]], in: n(t0) }],
          zones: [
            { x: 990, y: 470, r: 150, in: 'c1+0.8' },
            { x: 1480, y: 330, r: 112, in: Z(0.34), fill: 'rgba(77,184,255,.10)', stroke: '#4db8ff' },
            { x: 1500, y: 780, r: 130, in: Z(0.52) },
            { x: 700, y: 790, r: 105, in: Z(0.8), fill: 'rgba(255,93,93,.12)', stroke: '#ff5d5d' },
          ],
          pins: [
            { x: 990, y: 440, icon: 'box', label: 'Warehouse', tone: 'g', in: Z(0.16) },
            { x: 1480, y: 330, icon: 'grid', label: 'Office', tone: 'g', in: Z(0.34) },
            { x: 1500, y: 745, icon: 'user', label: 'Customer location', tone: 'g', in: Z(0.52) },
            { x: 700, y: 800, icon: 'lock', label: 'Restricted area', tone: 'r', in: Z(0.8) },
          ],
          vehicles: [{ id: 'v1', route: 'r1', label: 'Truck T-01', linear: true, kmh: 38 / v, in: n(t0 + 0.5), stopText: 'Arrived', motion: [[n(t0), 0], [n(tIn), 230 / LEN], [n(tOut), 470 / LEN], [n(tEnd), 1], [D + 1, 1]] }],
          overlay: `
            <div class="glass abs" style="left:66px;top:122px;width:470px;padding:20px 28px 10px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Geofences</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>نقشے پر اپنی حدود</div></div>
            <div class="card" style="position:absolute;left:66px;top:324px;width:470px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c3-0.3', { fx: 'right', dist: 60 })}>
              <div class="card-h">Activity <small>Truck T-01 · today</small></div>
              <div class="lst" style="border-top:1px solid #edf5f2;min-height:190px">
                ${ev('', 'Entered · Warehouse', '10:42 · Canal Road', tIn + 0.1)}
                ${ev('warn', 'Exited · Warehouse', '10:47 · Canal Road', tOut + 0.1)}
                ${ev('', 'Entered · Customer location', '11:05 · Ring Road', tCust + 0.1)}
              </div></div>
            ${K.toast({ in: n(tIn), out: n(tOut - 0.3), fx: 'up', icon: 'pin', tone: 'ok', title: 'Geofence Enter · Warehouse', text: 'Truck T-01 · 10:42', time: 'now', style: 'left:640px;top:132px' })}
            ${K.toast({ in: n(tOut), out: n(tCust - 0.4), fx: 'up', icon: 'pin', tone: 'warn', title: 'Geofence Exit · Warehouse', text: 'Truck T-01 · 10:47', time: 'now', style: 'left:640px;top:132px' })}
            ${K.toast({ in: n(tCust), fx: 'up', icon: 'pin', tone: 'ok', title: 'Geofence Enter · Customer location', text: 'Truck T-01 · 11:05', time: 'now', style: 'left:640px;top:132px' })}`,
        });
      },
    },
    /* ------------------------------------------------------------ 05 trip history & analytics */
    {
      id: 'history', title: 'TRIP HISTORY & ANALYTICS', chapter: 'Trip history & playback — ٹرپ ہسٹری', note: true, cam: false,
      lines: [
        'ایک اور اہم خصوصیت ہے، ٹرپ ہسٹری اور اینالیٹکس۔',
        'فلیٹ مینیجرز، ریکارڈ شدہ ٹرپس دیکھ سکتے ہیں، راستوں کا جائزہ لے سکتے ہیں،',
        'اور دستیاب ٹرپ معلومات کا تجزیہ کر سکتے ہیں۔',
        'روٹ پلے بیک کے ذریعے، آپ گاڑی کے پورے سفر کو، وقت کے ساتھ ساتھ، دوبارہ دیکھ سکتے ہیں۔',
        'اس سے کاروبار کو، گاڑیوں کے استعمال کو سمجھنے، سرگرمیوں کا جائزہ لینے، اور بہتر فیصلے کرنے میں مدد ملتی ہے۔',
        'ہر سفر، کاروبار کے لیے، قیمتی معلومات دے سکتا ہے۔',
      ],
      html: (K, sc) => {
        /* Road 660,860 → 760,860 → 760,560 → 1220,560 → 1220,860 → 1560,860 is 1500 px long; the two stops are at px 260 and px 1000. */
        const c = sc.cues, e = sc.ends, D = sc.dur, LEN = 1500, HOLD = 1.6, n = (x) => +x.toFixed(2);
        const t0 = c[3] + 0.4, t3 = e[5] - 0.3, mv = t3 - t0 - 2 * HOLD, v = LEN / mv; // playback runs to the end of the narration
        const tA = t0 + 260 / v, tB = tA + HOLD + 740 / v, run = n(t3 - t0);
        const stop = (x, y, at) => `<g transform="translate(${x},${y})"><g ${K.a(n(at), { fx: 'fade', dur: 0.4 })}><circle r="17" fill="#ffb547" stroke="#3b2500" stroke-width="3"/><text y="6" text-anchor="middle" font-size="17" font-weight="800" fill="#3b2500" font-family="Avenir Next, system-ui">P</text></g></g>`;
        const end = (x, y, t, col) => `<g transform="translate(${x},${y})"><circle r="15" fill="${col}" stroke="#03231f" stroke-width="3"/><text y="6" text-anchor="middle" font-size="16" font-weight="800" fill="#03231f" font-family="Avenir Next, system-ui">${t}</text></g>`;
        const trip = (t, sub, km, extra = '') => `<div class="li" style="padding:10px 18px" ${extra}><div class="lic info">${K.ic('route', 22)}</div><div><div class="lt">${t}</div><div class="ls">${sub}</div></div><div class="lr"><b style="font-size:15px;color:#0b2a33">${km}</b></div></div>`;
        const kv = (k, val, at) => `<div class="li" style="padding:9px 22px" ${K.a(at, { fx: 'fade', dur: 0.4 })}><div class="ls" style="font-size:13.5px;margin:0">${k}</div><div class="lt" style="margin-left:auto;font-variant-numeric:tabular-nums">${val}</div></div>`;
        return K.map({
          id: 'histmap', seed: 41, names: [['Canal Road', 1380, 552], ['Industrial Area', 880, 720], ['Ring Road', 900, 852]],
          routes: [{ id: 'r1', pts: [[660, 860], [760, 860], [760, 560], [1220, 560], [1220, 860], [1560, 860]] }],
          svg: end(660, 900, 'A', '#00d49a') + end(1560, 900, 'B', '#ff8a8a') + stop(716, 700, tA) + stop(1264, 700, tB),
          vehicles: [{ id: 'v1', route: 'r1', label: 'Truck T-01', linear: true, kmh: 46 / v,
            motion: [[n(t0), 0], [n(tA), 260 / LEN], [n(tA + HOLD), 260 / LEN], [n(tB), 1000 / LEN], [n(tB + HOLD), 1000 / LEN], [n(t3), 1], [D + 1, 1]],
            text: [[0, 'Depot · 09:10'], [n(t0), null], [n(t3 + 0.3), 'Arrived · 10:28']] }],
          overlay: `
            <div class="glass abs" style="left:66px;top:122px;width:470px;padding:20px 28px 10px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>GPS History</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>ہر سفر کا ریکارڈ</div></div>
            <div class="card" style="position:absolute;left:66px;top:324px;width:470px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c1-0.2', { fx: 'right', dist: 60 })}>
              <div class="card-h">Timeline <small>Truck T-01 · recorded trips</small></div>
              <div class="lst" style="border-top:1px solid #edf5f2">
                ${trip('Today · 09:10 → 10:28', 'Depot → Customer location', '42.6 km', `data-class="sel:${n(t0 - 0.5)}"`)}
                ${trip('Yesterday · 14:05 → 15:40', 'Warehouse → City centre', '55.1 km')}
                ${trip('Monday · 08:30 → 09:12', 'Depot → Warehouse', '23.4 km')}
              </div></div>
            <div class="card" style="position:absolute;left:66px;top:610px;width:470px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c4', { fx: 'right', dist: 60 })}>
              <div class="card-h">Distance per day (km) <small>Truck T-01 · this week</small></div>
              <div class="card-b" style="padding-top:8px">${K.hbars({ in: 'c4+0.4', max: 60, dec: 0, step: 0.12, rows: [{ label: 'Mon', value: 23 }, { label: 'Tue', value: 48 }, { label: 'Wed', value: 37 }, { label: 'Thu', value: 55 }, { label: 'Today', value: 43 }] })}</div></div>
            <div class="glass abs" style="left:600px;top:132px;width:770px;padding:14px 22px;display:flex;align-items:center;gap:16px" ${K.a('c3-0.2', { fx: 'up', dist: 30 })}>
              <div class="iconbox" style="width:44px;height:44px;border-radius:50%">${K.ic('pause', 22, 2.6)}</div>
              <div style="font-size:15px;font-weight:700;color:rgba(255,255,255,.75);white-space:nowrap">09:10</div>
              <div style="flex:1;height:10px;border-radius:5px;background:rgba(255,255,255,.14);overflow:hidden"><div style="height:100%;width:0;border-radius:5px;background:#00d49a" data-grow="100%" data-ge="lin" data-gat="${n(t0)}" data-gdur="${run}"></div></div>
              <div style="font-size:15px;font-weight:700;color:rgba(255,255,255,.75);white-space:nowrap">10:28</div>
              <div class="chip g" style="font-size:15px;padding:6px 12px">Route playback</div>
            </div>
            <div class="card" style="position:absolute;right:60px;top:240px;width:420px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c1+0.6', { fx: 'left', dist: 60 })}>
              <div class="card-h">Route overview <small>Today · 09:10 → 10:28</small></div>
              <div class="lst" style="border-top:1px solid #edf5f2">
                ${kv('Distance so far km', `<span data-count="42.6" data-dec="1" data-ce="lin" data-cat="${n(t0)}" data-cdur="${run}">0.0</span>`, 'c1+0.9')}
                ${kv('Duration', '1 h 18 min', 'c1+1.1')}
                ${kv('Max km/h', '78', 'c1+1.3')}
                ${kv('Avg km/h', '33', 'c1+1.5')}
                ${kv('Stops', '2', 'c1+1.7')}
              </div></div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 06 final value proposition */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'مرکزی فلیٹ نگرانی سے لے کر، جغرافیائی مانیٹرنگ، اور ٹرپ اینالیٹکس تک،',
        'شیخ گو نیکسس، کاروبار کے فلیٹ آپریشنز کو، ایک ذہین نظام کے تحت لے آتا ہے۔',
        'یہ ٹرانسپورٹ کمپنیوں، لاجسٹکس کے کاروبار، رینٹل سروسز، اور ہر اس ادارے کے لیے ہے، جو کئی گاڑیاں سنبھالتا ہے۔',
        'ایک پلیٹ فارم۔ بہتر نگرانی۔ زیادہ اسمارٹ فلیٹ آپریشنز۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'One platform. Better visibility.',
        cards: [
          { icon: 'pin', en: 'Live GPS Tracking', ur: 'ہر گاڑی، نقشے پر', in: 'c0' },
          { icon: 'shield', en: 'Geofencing', ur: 'حدود اور واقعات', in: 'c0+(e0-c0)*0.42' },
          { icon: 'route', en: 'Trip History', ur: 'ہر سفر کا ریکارڈ', in: 'c0+(e0-c0)*0.7' },
          { icon: 'bars', en: 'Fleet Analytics', ur: 'بہتر فیصلے', in: 'c1+0.5' },
        ],
        chips: [
          { icon: 'truck', en: 'Transport', ur: 'ٹرانسپورٹ', in: 'c2+0.3' },
          { icon: 'box', en: 'Logistics', ur: 'لاجسٹکس', in: 'c2+(e2-c2)*0.3' },
          { icon: 'key', en: 'Rental', ur: 'رینٹل سروسز', in: 'c2+(e2-c2)*0.5' },
          { icon: 'grid', en: 'Fleets', ur: 'کئی گاڑیوں والے ادارے', in: 'c2+(e2-c2)*0.72' },
        ],
        closeUr: 'ایک پلیٹ فارم · <span class="g">بہتر نگرانی</span> · اسمارٹ فلیٹ آپریشنز', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 07 cinematic closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'www.sheikhgo.com', chrome: false, tail: 3.2,
      lines: [
        { say: 'فلیٹ مینجمنٹ کا مستقبل، مربوط، ذہین، اور ڈیٹا پر مبنی ہے۔', pause: 0.5 },
        'شیخ گو نیکسس کے ساتھ، فلیٹ مینجمنٹ کی نئی نسل کا تجربہ کیجیے۔',
        'آج ہی وزٹ کیجیے، شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'مربوط', in: 'c0+(e0-c0)*0.45' }, { ur: 'ذہین', in: 'c0+(e0-c0)*0.62' }, { ur: 'ڈیٹا پر مبنی', in: 'c0+(e0-c0)*0.78' }],
        demoIn: 'c2+0.5', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
