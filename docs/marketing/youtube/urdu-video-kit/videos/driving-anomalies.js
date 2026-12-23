/* SheikhGo Nexus — Driving Anomaly Detection (Urdu).  Claims follow the public website copy
   (pages.anomalyDetection.*): rule-based checks on each GPS position flag night driving in unfamiliar areas
   (no recent stop history), sudden speed drops from highway speed (possible incident signal) and off-route
   on an active trip (far from the pickup–destination corridor), with an admin review queue and instant
   notifications.  The ERP screen is "Driving anomalies" (type, severity, vehicle, driver, details, time,
   "Unreviewed only", "Mark reviewed").
   All vehicles, drivers, places, times and numbers on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Driving_Anomaly_Detection_Urdu',
  title: 'SheikhGo Nexus — Driving Anomaly Detection (Urdu)',
  tag: 'DRIVING ANOMALIES',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'گاڑی راستے سے ہٹی؟ فوراً پتا چلے | Route Deviation & Driving Anomaly Detection — SheikhGo Nexus (Urdu)',
    desc: `آپ کی گاڑی ٹرپ پر نکل چکی ہے۔ راستہ طے ہے، منزل طے ہے — لیکن کیا گاڑی واقعی اسی راستے پر ہے؟

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus لائیو GPS سے غیر معمولی ڈرائیونگ کیسے پہچانتا ہے:
• آف روٹ — ایکٹو ٹرپ پر گاڑی، پک اپ سے منزل کے راستے سے بہت دور نکل جائے
• اچانک رفتار گرنا — ہائی وے کی رفتار سے تیز کمی، ممکنہ حادثے کا اشارہ
• رات اور انجان علاقہ — رات کے وقت ایسی جگہ سفر جہاں گاڑی حال میں نہیں رکی
• فوری اطلاع
• ایڈمن کے لیے ریویو کی فہرست — ہر واقعہ دیکھ کر ریویو شدہ نشان زد کیجیے

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers driving anomaly detection: rule-based checks on each GPS position that flag off-route trips, sudden speed drops and night driving in unfamiliar areas, with instant notifications and an admin review queue.`,
    hashtags: '#SheikhGo #FleetManagement #GPSTracking #RouteDeviation #FleetSafety #Pakistan #Urdu #Logistics',
    tags: 'SheikhGo, SheikhGo Nexus, route deviation alert, off route alert, driving anomaly detection, sudden speed drop, night driving alert, vehicle tracking Pakistan, fleet management software Pakistan, GPS tracker, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'کیا گاڑی اسی راستے پر ہے؟', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'آپ کی گاڑی، ٹرپ پر نکل چکی ہے۔', pause: 0.5 },
        'راستہ طے ہے۔ منزل بھی طے ہے۔',
        'لیکن کیا گاڑی واقعی، اسی راستے پر ہے؟',
        'اور اگر نہیں، تو آپ کو کون بتائے گا؟',
      ],
      html: (K) => K.drive({
        seed: 31, speed: 1.0,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x2 sh">گاڑی <span class="g">ٹرپ پر</span> نکل چکی ہے</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">راستہ طے ہے<br><span class="g">منزل بھی طے ہے</span></div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">کیا گاڑی واقعی<br><span class="amb">اسی راستے پر ہے؟</span></div>' },
          { in: 'c3', html: '<div class="ur x2 sh">اگر نہیں، تو<br><span class="amb">آپ کو کون بتائے گا؟</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:712px;padding:22px 30px 22px" ${K.a('c0-0.4', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">TRUCK T-04 · ACTIVE TRIP</div>
              <div style="font-size:46px;font-weight:800;white-space:nowrap;line-height:1.2">Pickup <span style="color:#00d49a">→</span> Destination</div>
              <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">planned route · 64 km</div></div>
            <div style="position:relative;width:118px;height:118px;flex:none">
              <div class="iconbox" style="position:absolute;inset:0;border-radius:32px;background:rgba(255,255,255,.07);color:rgba(255,255,255,.5);box-shadow:inset 0 0 0 1px rgba(255,255,255,.16)" ${K.a('c0-0.4', { fx: 'fade', dur: 0.3, out: 'c3+(e3-c3)*0.5' })}>${K.ic('route', 60, 1.8)}</div>
              <div class="iconbox" style="position:absolute;inset:0;border-radius:32px" ${K.a('c3+(e3-c3)*0.5', { fx: 'pop', dur: 0.5 })}>${K.ic('bell', 60, 1.8)}</div></div>
          </div>
          <div style="display:flex;gap:10px;margin-top:14px;height:42px">
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.3', { fx: 'pop', dur: 0.5 })}>${K.ic('route', 20)}Off the route?</div>
            <div class="chip r" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.9', { fx: 'pop', dur: 0.5 })}>${K.ic('brake', 20)}Sudden stop?</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+1.5', { fx: 'pop', dur: 0.5 })}>${K.ic('clock', 20)}Night detour?</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو لائیو جی پی ایس سے، غیر معمولی ڈرائیونگ خود پہچانتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Driving Anomaly Detection', topicUr: 'غیر معمولی ڈرائیونگ کی فوری نشاندہی',
        icons: ['route', 'pin', 'brake', 'speed', 'clock', 'eye', 'bell', 'shield'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 off-route on an active trip */
    {
      id: 'offroute', title: 'OFF-ROUTE ON AN ACTIVE TRIP', chapter: 'Off-route — راستے سے ہٹنا', note: true, cam: false,
      lines: [
        'ہر ٹرپ کا ایک راستہ ہوتا ہے۔ پک اپ سے منزل تک۔',
        'لیکن اگر گاڑی، اس راستے سے بہت دور نکل جائے؟',
        'سسٹم اسے پہچان کر، آف روٹ الرٹ بنا دیتا ہے۔',
        'اور آپ کو، فوراً اطلاع مل جاتی ہے۔',
      ],
      html: (K, sc) => {
        const c = sc.cues, D = sc.dur;
        const L = 720, tJ = c[1] + 0.5, pxs = 460 / (tJ - 0.4), k = 46 / pxs;
        const tEnd = tJ + 260 / pxs, tOff = +(tJ + 150 / pxs).toFixed(2);
        const corridor = `<g ${K.a(0.5, { fx: 'fade', dur: 0.8 })}><polyline points="760,560 1640,560 1640,230" fill="none" stroke="rgba(77,184,255,.13)" stroke-width="124" stroke-linejoin="round" stroke-linecap="round"/>
          <polyline points="760,560 1640,560 1640,230" fill="none" stroke="#4db8ff" stroke-width="4" stroke-dasharray="14 12" stroke-linejoin="round"/>
          <text x="1262" y="490" font-family="Avenir Next, system-ui" font-size="16" font-weight="700" letter-spacing="2.4" fill="#9bd6ff">PICKUP – DESTINATION CORRIDOR</text></g>`;
        return K.map({
          id: 'offmap', seed: 17, names: [['Main Boulevard', 1110, 222], ['Ring Road', 1500, 852]],
          routes: [{ id: 'act', pts: [[760, 560], [1220, 560], [1220, 820]], in: +(tJ + 0.2).toFixed(2) }],
          svg: corridor,
          pins: [{ x: 690, y: 548, icon: 'box', label: 'Pickup', tone: 'g', in: 0.6 }, { x: 1640, y: 214, icon: 'pin', label: 'Destination', tone: 'g', in: 0.9 }],
          vehicles: [
            { id: 'v1', route: 'act', label: 'Truck T-04', linear: true, kmh: k, motion: [[0.4, 0], [+tJ.toFixed(2), +(460 / L).toFixed(4)], [+tEnd.toFixed(2), 1], ['end', 1]], cls: `out:${tOff}`, text: [[tOff, 'Off-route']] },
          ],
          overlay: `
            <div class="glass abs" style="left:66px;top:128px;width:560px;padding:22px 30px 12px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Off-route</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>راستے سے ہٹے، تو خبر</div></div>
            ${K.toast({ in: +(tOff + 0.2).toFixed(2), fx: 'right', icon: 'route', tone: 'warn', title: 'Off-route · Truck T-04', text: 'Active trip · far from the trip corridor', time: 'now', style: 'left:66px;top:356px' })}
            ${K.toast({ in: 'c3+0.2', fx: 'right', icon: 'bell', tone: 'ok', title: 'Notification sent', text: 'Added to the admin review queue', time: 'now', style: 'left:66px;top:468px' })}`,
        });
      },
    },
    /* ------------------------------------------------------------ 04 sudden speed drop + night in an unfamiliar area */
    {
      id: 'patterns', title: 'SPEED DROP & NIGHT DRIVING', chapter: 'Speed drop & night — رفتار اور رات', note: true, cam: false,
      lines: [
        'ہائی وے کی رفتار سے چلتی گاڑی، اچانک بہت آہستہ ہو جائے،',
        'تو یہ کسی حادثے کا اشارہ ہو سکتا ہے۔',
        'اور اگر گاڑی رات کے وقت، ایسے علاقے میں چل رہی ہو،',
        'جہاں وہ حال میں کبھی نہیں رکی، تو یہ بھی سامنے آ جاتا ہے۔',
      ],
      html: (K, sc) => {
        const c = sc.cues, e = sc.ends, D = sc.dur;
        const track = (L, k, t0, segs) => { const keys = [[t0, 0]]; let x = 0, t = t0; for (const [t1, kmh] of segs) { x = Math.min(L, x + Math.max(0, t1 - t) * (kmh / k)); t = t1; keys.push([+t1.toFixed(3), +(x / L).toFixed(4)]); } return keys; };
        const tD = c[0] + (e[0] - c[0]) * 0.62;
        // the truck always ends 640 px along its road, whatever the narration length, so its label stays clear of the van's road at x=1640;
        // it slows from 92 to the 8 km/h the alert quotes and stays there
        const segs = [[tD, 92], [tD + 0.7, 40], [D + 1, 8]];
        const k1 = segs.reduce((o, [t1, kmh]) => ({ t: t1, d: o.d + Math.max(0, t1 - o.t) * kmh }), { t: 0.4, d: 0 }).d / 640;
        const v1 = track(900, k1, 0.4, segs);
        const tN = c[2], k2 = 42 / (380 / Math.max(1, D + 1 - tN));
        return K.map({
          id: 'patmap', seed: 41, names: [['Main Boulevard', 1110, 222], ['Canal Road', 1000, 620]],
          routes: [{ id: 'hw', pts: [[700, 560], [1600, 560]] }, { id: 'nt', pts: [[1640, 800], [1640, 420]], in: +(tN - 0.3).toFixed(2) }],
          pins: [{ x: 900, y: 742, icon: 'box', label: 'Depot', tone: 'g', in: 'c2+0.2' }, { x: 1080, y: 392, icon: 'pin', label: 'Usual stop', tone: 'g', in: 'c2+0.5' }],
          vehicles: [
            { id: 'v1', route: 'hw', label: 'Truck T-01', linear: true, kmh: k1, motion: v1, cls: `out:${(tD + 1.3).toFixed(2)}` },
            { id: 'v2', route: 'nt', label: 'Van V-07', linear: true, kmh: k2, in: +(tN - 0.3).toFixed(2), motion: [[+tN.toFixed(2), 0], [+(D + 1).toFixed(2), 1]], cls: 'out:c3+0.6' },
          ],
          overlay: `
            <div class="glass abs" style="left:66px;top:128px;width:560px;padding:22px 30px 12px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Unusual patterns</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>غیر معمولی حرکت پر نظر</div></div>
            ${K.toast({ in: +(tD + 1.5).toFixed(2), fx: 'right', icon: 'brake', tone: 'bad', title: 'Sudden speed drop · Truck T-01', text: '92 → 8 km/h · possible incident signal', time: 'now', style: 'left:66px;top:356px' })}
            ${K.toast({ in: 'c3+0.8', fx: 'right', icon: 'clock', tone: 'warn', title: 'Night · unknown area · Van V-07', text: 'No recent stop history here', time: '11:48 PM', style: 'left:66px;top:468px' })}
            <div class="glass abs" style="right:60px;top:132px;width:400px;padding:18px 26px 20px" ${K.a('c2-0.2', { fx: 'left', dist: 60 })}>
              <div class="kicker" style="font-size:17px">Night driving</div>
              <div style="display:flex;align-items:baseline;gap:10px;margin-top:6px"><div style="font-size:50px;font-weight:800;font-variant-numeric:tabular-nums;line-height:1.1">11:48</div><div style="font-size:21px;font-weight:700;color:rgba(255,255,255,.66)">PM</div></div>
              <div style="font-size:16.5px;color:rgba(255,255,255,.7);font-weight:600;margin-top:2px">Van V-07 · away from its usual stops</div></div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 05 review queue */
    {
      id: 'review', title: 'ADMIN REVIEW QUEUE', chapter: 'Review queue — ہر واقعہ ایک فہرست میں', note: true,
      lines: [
        'تمام واقعات، ایک ہی فہرست میں آپ کے سامنے۔',
        'قسم، گاڑی، ڈرائیور، اور وقت کے ساتھ۔',
        'ایڈمن ہر واقعہ دیکھ کر، اسے ریویو شدہ نشان زد کر دیتا ہے۔',
        'یوں کوئی غیر معمولی بات، نظر سے نہیں بچتی۔',
      ],
      html: (K) => {
        const al = (icon, tone, name, sev, sevTone) => `<div style="display:flex;align-items:center;gap:9px"><span class="mic ${tone}">${K.ic(icon, 16, 2.3)}</span><b>${name}</b>${K.pill(sev, sevTone)}</div>`;
        const btn = (extra = '') => `<span class="abtn" style="white-space:nowrap" ${extra}>Mark reviewed</span>`;
        const R = 'c2+(e2-c2)*0.6';
        const swap = `<span class="swap"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: R })}>${btn(`data-class="on:${R}-0.6:${R}"`)}</span><span ${K.a(R, { fx: 'fade', dur: 0.3 })}>${K.pill('Reviewed', 'ok')}</span></span>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Review queue', ur: 'ہر واقعہ، ایک فہرست میں' })}
        ${K.bullets([
          { in: 'c1', icon: 'route', ur: 'واقعے کی قسم' },
          { in: 'c1+(e1-c1)*0.3', icon: 'truck', ur: 'گاڑی اور ڈرائیور' },
          { in: 'c1+(e1-c1)*0.68', icon: 'clock', ur: 'وقت' },
          { in: 'c2+0.3', icon: 'check', ur: 'ریویو شدہ' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 520, in: 0.5, title: 'Driving anomalies', active: 'Fleet', crumb: 'Nexus ERP · Fleet',
          top: `<div class="ckrow" style="margin-right:14px"><span class="cb"><i>${K.ic('check', 13, 3.4)}</i></span>Unreviewed only</div>`,
          body: `<div class="card f1" data-class="pulse2:c1:c2-0.2"><div class="card-h">Driving anomalies <small>Night driving in unfamiliar areas, sudden speed drops, and off-route alerts</small></div>
              ${K.table({ in: 1.2, step: 0.16,
                cols: [{ t: 'Anomaly', w: '268px' }, { t: 'Vehicle · Driver', w: '158px' }, { t: 'Details', w: '1fr' }, { t: 'When', w: '88px' }, { t: '', w: '118px' }],
                rows: [
                  { c: [al('route', 'warn', 'Off-route', 'High', 'bad'), 'Truck T-04 · Bilal', 'Off the trip corridor', '2 min ago', swap], dc: 'hl:c2' },
                  [al('brake', 'bad', 'Sudden speed drop', 'High', 'bad'), 'Truck T-01 · Adnan', '92 → 8 km/h', '14 min ago', btn()],
                  [al('clock', 'warn', 'Night unknown area', 'Medium', 'warn'), 'Van V-07 · Imran', '11:48 PM · new area', '9 hr ago', btn()],
                  [al('route', 'warn', 'Off-route', 'Medium', 'warn'), 'Truck T-02 · Usman', 'Off the trip corridor', 'Yesterday', btn()],
                  [al('brake', 'bad', 'Sudden speed drop', 'Medium', 'warn'), 'Corolla C-12 · Kashif', '84 → 12 km/h', 'Yesterday', btn()],
                  [al('clock', 'warn', 'Night unknown area', 'Medium', 'warn'), 'Truck T-06 · Asif', '01:20 AM · new area', '2 days ago', btn()],
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 06 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'راستے سے ہٹنا، اچانک رفتار گرنا، یا رات کو انجان علاقہ،',
        'شیخ گو نیکسس، ہر جی پی ایس پوزیشن پر یہ اصول چیک کرتا ہے۔',
        'فوری اطلاع دیتا ہے، اور ہر واقعہ ریویو کے لیے محفوظ رکھتا ہے۔',
        'کیونکہ جو نظر میں ہے، وہی قابو میں ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Unusual driving, surfaced from live GPS',
        cards: [
          { icon: 'route', en: 'Off-route', ur: 'راستے سے ہٹنا', in: 'c0' },
          { icon: 'brake', en: 'Sudden Speed Drop', ur: 'اچانک رفتار گرنا', in: 'c0+(e0-c0)*0.36' },
          { icon: 'clock', en: 'Night & Unknown Area', ur: 'رات اور انجان علاقہ', in: 'c0+(e0-c0)*0.7' },
          { icon: 'bell', en: 'Instant Notifications', ur: 'فوری اطلاع', in: 'c2' },
          { icon: 'eye', en: 'Admin Review Queue', ur: 'ریویو کی فہرست', in: 'c2+(e2-c2)*0.45' },
        ],
        chips: [
          { icon: 'gear', en: 'Rule-based', ur: 'واضح اصول', in: 'c1+(e1-c1)*0.5' },
          { icon: 'signal', en: 'Live GPS', ur: 'لائیو جی پی ایس', in: 'c1+0.3' },
        ],
        closeUr: 'جو نظر میں ہے، <span class="g">وہی قابو میں</span> ہے', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 07 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'ہر حرکت پر نظر۔ محفوظ سفر۔ مکمل کنٹرول۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'ہر حرکت پر نظر', in: 'c0' }, { ur: 'محفوظ سفر', in: 'c0+(e0-c0)*0.4' }, { ur: 'مکمل کنٹرول', in: 'c0+(e0-c0)*0.7' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
