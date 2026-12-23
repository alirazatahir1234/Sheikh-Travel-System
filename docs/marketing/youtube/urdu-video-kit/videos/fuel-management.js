/* SheikhGo Nexus — Fuel Management (Urdu).  Every claim follows the public website copy (pages.fuel.*):
   fuel logs + driver receipts, km/L reports by vehicle/driver/route, fuel-station stop alerts, and the
   OBD fuel-level comparison only "for vehicles whose tracker reports it".  All figures on screen are sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Fuel_Management_Urdu',
  title: 'SheikhGo Nexus — Fuel Management (Urdu)',
  tag: 'FUEL MANAGEMENT',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'فیول کا پورا حساب | Fuel Management for Fleets — SheikhGo Nexus (Urdu)',
    desc: `آپ کی کمپنی ہر مہینے فیول پر لاکھوں روپے خرچ کرتی ہے — لیکن یہ فیول واقعی کہاں جا رہا ہے؟

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus فیول کا پورا حساب ایک جگہ کیسے رکھتا ہے:
• فیول لاگز اور ڈرائیور کی رسیدیں (موبائل ایپ سے)
• فی لیٹر کلومیٹر (km/L) رپورٹس — گاڑی، ڈرائیور اور روٹ کے حساب سے
• پیٹرول پمپ پر اسٹاپ کے الرٹس (GPS)
• OBD فیول لیول کا موازنہ — جن گاڑیوں کا ٹریکر یہ ڈیٹا بھیجتا ہے
• آئیڈل ٹائم اینالیٹکس

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers fuel logs and driver receipts, km/L reports by vehicle, driver and route, fuel-station stop alerts, the OBD fuel-level comparison (where the tracker reports it) and idle-time analytics.`,
    hashtags: '#SheikhGo #FleetManagement #FuelManagement #GPSTracking #Pakistan #Urdu #Logistics #Transport',
    tags: 'SheikhGo, SheikhGo Nexus, fleet management, fuel management, fuel monitoring, fleet management software Pakistan, GPS tracking Pakistan, km per litre report, fuel log, idle time, vehicle tracking, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'فیول کا خرچ — سوال', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'ذرا سوچیے۔', pause: 0.7 },
        'آپ کی کمپنی ہر مہینے فیول پر لاکھوں روپے خرچ کرتی ہے۔',
        'لیکن کیا آپ کو معلوم ہے کہ یہ فیول واقعی کہاں استعمال ہو رہا ہے؟',
        'کون سی گاڑی کتنا فیول لے رہی ہے، اور کتنے کلومیٹر چل رہی ہے؟',
        'اگر حساب صرف پرچیوں اور اندازوں پر چل رہا ہو، تو نقصان نظر ہی نہیں آتا۔',
      ],
      html: (K) => K.drive({
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x1 sh">ذرا سوچیے…</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">ہر مہینے فیول پر<br><span class="g">لاکھوں روپے</span> کا خرچ</div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">یہ فیول واقعی<br><span class="amb">کہاں</span> جا رہا ہے؟</div>' },
          { in: 'c3', out: 'c4-0.25', html: '<div class="ur x2 sh">کون سی گاڑی، کتنا فیول،<br>کتنے کلومیٹر؟</div>' },
          { in: 'c4', html: '<div class="ur x2 sh">حساب اندازوں پر…<br><span class="rd">نقصان نظر ہی نہیں آتا</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:664px;padding:24px 30px 22px" ${K.a('c1-0.3', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">FUEL SPEND · THIS MONTH</div>
              <div style="font-size:52px;font-weight:800;margin-top:4px;font-variant-numeric:tabular-nums;white-space:nowrap"><span data-count="1845300" data-pre="Rs. " data-cat="c1" data-cdur="c4-c1+3">Rs. 0</span></div></div>
            <svg width="176" height="112" viewBox="0 0 260 165" style="flex:none">
              <path d="M25 135A105 105 0 0 1 235 135" fill="none" stroke="rgba(255,255,255,.16)" stroke-width="16" stroke-linecap="round"/>
              <path d="M25 135A105 105 0 0 1 56 61" fill="none" stroke="#ff6b6b" stroke-width="16" stroke-linecap="round"/>
              <text x="14" y="162" font-size="22" font-weight="800" fill="#ff8a8a" font-family="Avenir Next">E</text><text x="226" y="162" font-size="22" font-weight="800" fill="#7ff0cf" font-family="Avenir Next">F</text>
              <g style="transform-origin:130px 135px" data-rot="60,-58" data-rat="c1" data-rdur="c4-c1+3"><line x1="130" y1="135" x2="130" y2="46" stroke="#fff" stroke-width="6" stroke-linecap="round"/></g>
              <circle cx="130" cy="135" r="11" fill="#00d49a"/></svg>
          </div>
          <div style="display:flex;gap:12px;margin-top:16px">
            <div class="chip a" ${K.a('c3', { fx: 'pop', dur: 0.5 })}>${K.ic('truck', 22)}Truck T-01 · ? km/L</div>
            <div class="chip a" ${K.a('c3+0.6', { fx: 'pop', dur: 0.5 })}>${K.ic('truck', 22)}Van V-07 · ? km/L</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو آپ کے فیول کا پورا حساب، ایک ہی جگہ پر رکھتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Fuel Management', topicUr: 'فیول کا پورا حساب، ایک ہی جگہ',
        icons: ['pin', 'truck', 'user', 'fuel', 'gear', 'doc', 'bars', 'bell'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 fuel logs + receipts */
    {
      id: 'logs', title: 'FUEL LOGS & DRIVER RECEIPTS', chapter: 'Fuel logs & driver receipts — فیول لاگز اور رسیدیں', note: true,
      lines: [
        'سب سے پہلے، فیول لاگز۔',
        'ڈرائیور جب بھی فیول ڈلواتا ہے، موبائل ایپ سے اس کی رسید جمع کرا دیتا ہے۔',
        'لیٹر، رقم اور میٹر ریڈنگ، سب کچھ ریکارڈ ہو جاتا ہے۔',
        'اور دفتر میں آپ کی ٹیم، ہر انٹری کو فیول ماڈیول میں دیکھ کر، ملا سکتی ہے۔',
        'نہ کاغذ کی پرچیاں، نہ رجسٹر کی تلاش۔',
      ],
      html: (K) => `
        ${K.head({ x: 96, y: 146, w: 500, in: 0.3, kicker: 'Fuel logs &amp; receipts', ur: 'ہر رسید، سیدھی سسٹم میں', urClass: 'x4' })}
        ${K.phone({ x: 180, y: 296, in: 'c1-0.2', style: 'transform:scale(.84);transform-origin:0 0', icon: 'fuel', title: 'Add Fuel Receipt',
          body: `${K.field('Vehicle', 'Truck T-01', 'c1+0.5')}
            <div data-class="hl:c2:c3-0.2">${K.field('Litres', '45.0 L', 'c1+1.1')}</div>
            <div data-class="hl:c2+0.5:c3-0.2">${K.field('Amount', 'Rs. 12,150', 'c1+1.7')}</div>
            <div data-class="hl:c2+1.0:c3-0.2">${K.field('Odometer', '84,512 km', 'c1+2.3')}</div>
            <div class="fld" style="display:flex;align-items:center;gap:12px" ${K.a('c1+2.9', { fx: 'fade', dur: 0.4 })}><div style="width:42px;height:42px;border-radius:11px;background:#e3f9f1;color:#04875f;display:flex;align-items:center;justify-content:center">${K.ic('cam', 22)}</div><div><label>Receipt photo</label><div style="font-size:15px;font-weight:700;color:#0b2a33">receipt.jpg attached</div></div></div>
            <div class="btn" ${K.a('c1+3.3', { fx: 'fade', dur: 0.4 })}>Submit receipt</div>
            <div class="ph-note" ${K.a('e2-0.1', { fx: 'up', dist: 20 })}><div class="lic">${K.ic('check', 22)}</div><div><b>Receipt submitted</b><span>Sent to the Fuel module</span></div></div>` })}
        ${K.win({ x: 640, y: 168, w: 1192, h: 650, in: 0.5, title: 'Fuel Logs', active: 'Fuel',
          body: `<div class="row">
              ${K.kpi({ label: 'Fuel entries · this month', value: 128, in: 1.0 })}
              ${K.kpi({ label: 'Litres · this month', value: 5460, unit: 'L', in: 1.15 })}
              ${K.kpi({ label: 'Fuel cost · this month', value: 1474200, pre: 'Rs. ', in: 1.3 })}
            </div>
            <div class="card f1"><div class="card-h">Recent fuel logs <small>Driver receipts from the mobile app</small></div>
              ${K.table({ in: 1.6, step: 0.13,
                cols: [{ t: 'Date', w: '128px' }, { t: 'Vehicle', w: '1.2fr' }, { t: 'Driver', w: '1fr' }, { t: 'Litres', w: '84px' }, { t: 'Amount', w: '120px' }, { t: 'Odometer', w: '118px' }, { t: 'Receipt', w: '132px' }],
                rows: [
                  { c: ['<b>Today 14:32</b>', '<b>Truck T-01</b>', 'Imran', '<span class="num">45.0 L</span>', '<span class="num">Rs. 12,150</span>', '<span class="num">84,512 km</span>', K.pill(K.ic('check', 13, 3) + 'Attached')], cls: 'hl', in: 'c3+0.35', fx: 'fade', style: 'overflow:hidden;height:0', attrs: 'data-grow="46px" data-gp="height" data-gat="c3+0.2" data-gdur="0.5"' },
                  ['Today 11:05', '<b>Hiace H-03</b>', 'Bilal', '<span class="num">38.5 L</span>', '<span class="num">Rs. 10,395</span>', '<span class="num">132,907 km</span>', K.pill(K.ic('check', 13, 3) + 'Attached')],
                  ['Yesterday', '<b>Bolan V-07</b>', 'Kashif', '<span class="num">22.0 L</span>', '<span class="num">Rs. 5,940</span>', '<span class="num">61,244 km</span>', K.pill(K.ic('check', 13, 3) + 'Attached')],
                  ['Yesterday', '<b>Truck T-02</b>', 'Usman', '<span class="num">60.0 L</span>', '<span class="num">Rs. 16,200</span>', '<span class="num">205,118 km</span>', K.pill('Review', 'warn')],
                  ['2 days ago', '<b>Corolla C-12</b>', 'Adnan', '<span class="num">30.0 L</span>', '<span class="num">Rs. 8,100</span>', '<span class="num">47,390 km</span>', K.pill(K.ic('check', 13, 3) + 'Attached')],
                  ['2 days ago', '<b>Hilux P-05</b>', 'Imran', '<span class="num">52.5 L</span>', '<span class="num">Rs. 14,175</span>', '<span class="num">98,760 km</span>', K.pill(K.ic('check', 13, 3) + 'Attached')],
                ] })}
            </div>` })}
        <div class="abs" style="left:660px;top:852px;display:flex;gap:16px">
          <div class="chip r" ${K.a('c4', { fx: 'pop', dur: 0.5 })}>${K.ic('x', 22, 2.6)}<span class="ur" style="font-size:25px;line-height:1.7">کاغذ کی پرچیاں</span></div>
          <div class="chip r" ${K.a('c4+0.9', { fx: 'pop', dur: 0.5 })}>${K.ic('x', 22, 2.6)}<span class="ur" style="font-size:25px;line-height:1.7">رجسٹر کی تلاش</span></div>
        </div>`,
    },
    /* ------------------------------------------------------------ 04 km/L reports */
    {
      id: 'kml', title: 'KM/L EFFICIENCY REPORTS', chapter: 'Km/L reports — ایوریج رپورٹس', note: true,
      lines: [
        'اب بات کرتے ہیں ایوریج کی۔',
        'شیخ گو نیکسس، فیول لاگز اور طے شدہ فاصلے سے، فی لیٹر کلومیٹر کا حساب نکالتا ہے۔',
        'گاڑی کے حساب سے، ڈرائیور کے حساب سے، اور روٹ کے حساب سے۔',
        'یوں آپ ایک نظر میں دیکھ سکتے ہیں کہ کون سی گاڑی اچھی ایوریج دے رہی ہے، اور کس پر توجہ کی ضرورت ہے۔',
      ],
      html: (K) => {
        const T1 = 'c2+(e2-c2)*0.36', T2 = 'c2+(e2-c2)*0.70';
        const group = (i, o, rows, max) => `<div class="abs" style="left:18px;right:18px;top:52px" ${K.a(i, { fx: 'fade', dur: 0.35, out: o ? o + '-0.4' : null })}>${K.hbars({ in: i, max, unit: ' km/L', rows })}</div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 590, in: 0.3, kicker: 'Km/L efficiency reports', ur: 'ایوریج، ایک نظر میں' })}
        ${K.bullets([
          { in: 'c2', icon: 'truck', ur: 'گاڑی کے حساب سے' },
          { in: T1, icon: 'user', ur: 'ڈرائیور کے حساب سے' },
          { in: T2, icon: 'route', ur: 'روٹ کے حساب سے' },
        ], { style: 'left:96px;top:440px;width:590px' })}
        ${K.win({ x: 760, y: 150, w: 1072, h: 748, in: 0.5, title: 'Fuel Efficiency', active: 'Fuel',
          top: `<div class="tabs" style="margin-right:8px"><span data-class="on:0:${T1};on:c3">By vehicle</span><span data-class="on:${T1}:${T2}">By driver</span><span data-class="on:${T2}:c3">By route</span></div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Fleet average · this month', value: 9.4, dec: 1, unit: 'km/L', in: 1.0 })}
              ${K.kpi({ label: 'Distance · this month', value: 51320, unit: 'km', in: 1.15 })}
              ${K.kpi({ label: 'Fuel used · this month', value: 5460, unit: 'L', in: 1.3 })}
            </div>
            <div class="card" style="height:290px;flex:none" ${K.a(1.5, { fx: 'up', dist: 24 })}><div class="card-h">Kilometres per litre <small>From fuel logs and trip distance</small></div>
              ${group('c1+0.3', T1, [
                { label: 'Corolla C-12', value: 13.8 }, { label: 'Bolan V-07', value: 12.1 }, { label: 'Hiace H-03', value: 10.6 },
                { label: 'Hilux P-05', value: 9.2 }, { label: 'Truck T-01', value: 5.9 }, { label: 'Truck T-02', value: 4.1 }], 15)}
              ${group(T1, T2, [
                { label: 'Imran', value: 11.9 }, { label: 'Bilal', value: 11.2 }, { label: 'Kashif', value: 10.4 }, { label: 'Usman', value: 9.1 }, { label: 'Adnan', value: 7.3 }], 15)}
              ${group(T2, 'c3', [
                { label: 'Lahore – Islamabad', value: 11.8 }, { label: 'Lahore – Faisalabad', value: 10.9 }, { label: 'Lahore – Multan', value: 9.7 }, { label: 'City delivery', value: 8.2 }], 15)}
              ${group('c3', null, [
                { label: 'Corolla C-12 ' + K.pill('Best', 'ok'), value: 13.8 }, { label: 'Bolan V-07', value: 12.1 }, { label: 'Hiace H-03', value: 10.6 },
                { label: 'Hilux P-05', value: 9.2 }, { label: 'Truck T-01', value: 5.9 }, { label: 'Truck T-02 ' + K.pill('Low', 'bad'), value: 4.1, tone: 'bad' }], 15)}
            </div>
            <div class="card f1" ${K.a(1.7, { fx: 'up', dist: 24 })}><div class="card-h">Fleet km/L trend <small>Last 6 months</small></div>
              <div style="padding:0 8px">${K.line({ id: 'trend', w: 790, h: 150, in: 'c1+0.6', dur: 2.2, min: 7.5, max: 10.5, pts: [[0, 8.3], [1, 8.6], [2, 8.5], [3, 8.9], [4, 9.1], [5, 9.4]] })}</div></div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 05 GPS: station stops + OBD comparison */
    {
      id: 'gps', title: 'FUEL STATION ALERTS & OBD COMPARISON', chapter: 'Fuel station alerts & OBD — پمپ الرٹس', note: true, cam: false,
      lines: [
        'اور جی پی ایس کے ساتھ، بات اس سے بھی آگے جاتی ہے۔',
        'گاڑی جب کسی پیٹرول پمپ پر رکتی ہے، تو سسٹم اس اسٹاپ کو پہچان کر الرٹ بنا دیتا ہے۔',
        'تاکہ ہر فیول انٹری کو، جگہ اور وقت کے ساتھ ملایا جا سکے۔',
        'اور جن گاڑیوں کا ٹریکر، او بی ڈی سے فیول لیول بھیجتا ہے،',
        'وہاں سسٹم، لکھے گئے لیٹر کا موازنہ، ٹینک میں آنے والے اصل اضافے سے کرتا ہے۔',
        'فرق نکلے، تو فلیٹ منیجر کو فوراً اطلاع مل جاتی ہے۔',
      ],
      html: (K) => K.map({
        id: 'fuelmap', seed: 9, names: [['Main Boulevard', 420, 222], ['Canal Road', 1010, 552], ['Industrial Area', 880, 720], ['Ring Road', 1500, 852]],
        routes: [{ id: 'r1', pts: [[300, 1010], [300, 860], [760, 860], [760, 452]] }],
        vehicles: [{ id: 'v1', route: 'r1', label: 'Truck T-01', kmh: 0.11, stopText: 'Stopped', motion: [[0.5, 0], ['c1+2.2', 1]] }],
        pins: [{ x: 912, y: 446, icon: 'fuel', label: 'Fuel Station', in: 0.9 }],
        zones: [{ x: 818, y: 440, r: 132, in: 'c1+2.2' }],
        overlay: `
          <div class="glass abs" style="left:66px;top:128px;width:560px;padding:22px 30px 12px">
            <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>GPS + Fuel</div>
            <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>پمپ پر اسٹاپ، خود پہچان</div></div>
          ${K.toast({ in: 'c1+2.9', out: 'c3-0.4', icon: 'fuel', tone: 'warn', title: 'Fuel station stop detected', text: 'Truck T-01 · Fuel Station · 14:32', time: 'now', style: 'right:70px;top:140px' })}
          <div class="glass abs" style="right:70px;top:292px;width:540px;padding:22px 26px" ${K.a('c2', { fx: 'left', dist: 60, out: 'c3-0.4' })}>
            <div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">FUEL ENTRY · TRUCK T-01</div>
            <div style="font-size:34px;font-weight:800;margin:6px 0 14px">45.0 L <span class="dim" style="font-size:22px;font-weight:600">· Rs. 12,150</span></div>
            <div style="display:flex;gap:12px">
              <div class="chip g" ${K.a('c2+0.9', { fx: 'pop', dur: 0.5 })}>${K.ic('pin', 22)}Location matched</div>
              <div class="chip g" ${K.a('c2+1.6', { fx: 'pop', dur: 0.5 })}>${K.ic('clock', 22)}Time matched</div>
            </div></div>
          <div class="card" style="position:absolute;right:70px;top:132px;width:660px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c3', { fx: 'left', dist: 60 })}>
            <div class="card-h" style="font-size:19px;padding:18px 22px 4px">Truck T-02 · Tank level <small style="font-size:14px">OBD fuel telemetry</small></div>
            <div style="padding:0 12px">${K.line({ id: 'obd', w: 636, h: 210, in: 'c3+0.5', dur: 2.4, min: 0, max: 80, pts: [[0, 25], [1, 24], [2, 23], [3, 22], [3.9, 21.2], [4.25, 61], [5, 60.4], [6, 59.6], [7, 58.8]],
              extra: (X, Y) => `<g ${K.a('c3+2.6', { fx: 'fade', dur: 0.5 })}><line x1="${X(4.08)}" y1="${Y(21)}" x2="${X(4.08)}" y2="${Y(61)}" stroke="#f5a524" stroke-width="2" stroke-dasharray="5 5"/><text x="${X(4.08) + 12}" y="${Y(41)}" font-size="16" font-weight="700" fill="#a86a00" font-family="SF Pro Text, system-ui">Refill</text></g>` })}</div>
            <div style="padding:2px 22px 6px" class="hbwide">
              ${K.hbars({ in: 'c4+0.8', step: 0.9, max: 70, dec: 0, unit: ' L', rows: [{ label: 'Logged at the pump', value: 60 }, { label: 'Tank increase (OBD)', value: 48, tone: 'warn' }] })}
            </div>
            <div style="margin:4px 22px 20px;padding:12px 16px;border-radius:14px;background:#ffe9e9;color:#cc3636;font-size:17px;font-weight:800;display:flex;align-items:center;gap:10px" ${K.a('c5', { fx: 'pop', dur: 0.5 })}>${K.ic('alert', 22, 2.4)}12 L short — alert sent to the fleet manager</div>
          </div>
          ${K.toast({ in: 'c5+0.8', icon: 'bell', tone: 'bad', title: 'Fuel mismatch · Truck T-02', text: 'Logged 60 L · tank +48 L · 12 L short', time: 'now', style: 'right:70px;top:640px' })}`,
      }),
    },
    /* ------------------------------------------------------------ 06 idle time */
    {
      id: 'idle', title: 'IDLE TIME ANALYTICS', chapter: 'Idle analytics — آئیڈلنگ', note: true,
      lines: [
        'ایک اور خاموش خرچ ہے، آئیڈلنگ۔',
        'یعنی گاڑی کھڑی ہے، لیکن انجن چل رہا ہے، اور فیول جل رہا ہے۔',
        'شیخ گو نیکسس کی آئیڈل اینالیٹکس دکھاتی ہے کہ کل کتنا وقت آئیڈلنگ میں گیا،',
        'اور کون سی گاڑیاں سب سے زیادہ دیر، انجن چلا کر کھڑی رہیں۔',
      ],
      html: (K) => `
        ${K.head({ x: 96, y: 146, w: 590, in: 0.3, kicker: 'Idle analytics', ur: 'گاڑی کھڑی، انجن چالو' })}
        ${K.bullets([
          { in: 'c1', icon: 'pause', tone: 'a', ur: 'گاڑی کھڑی، فیول جل رہا ہے' },
          { in: 'c2', icon: 'clock', ur: 'کل آئیڈل وقت' },
          { in: 'c3', icon: 'truck', ur: 'سب سے زیادہ آئیڈل گاڑیاں' },
        ], { style: 'left:96px;top:440px;width:590px' })}
        ${K.win({ x: 760, y: 168, w: 1072, h: 612, in: 0.5, title: 'GPS Analytics', active: 'Live GPS', crumb: 'Nexus ERP · GPS',
          body: `<div class="row">
              ${K.kpi({ label: 'Total idle time · last 7 days', value: 46.3, dec: 1, unit: 'hours', in: 1.0, cat: 'c2', tone: 'wn', delta: 'Engine on, not moving' })}
              ${K.kpi({ label: 'Longest idle · last 7 days', value: 2.3, dec: 1, unit: 'hours', in: 1.15, cat: 'c2+0.3', tone: 'nt', delta: 'Truck T-02' })}
              ${K.kpi({ label: 'Vehicles tracked', value: 24, in: 1.3, tone: 'nt', delta: 'Live GPS' })}
            </div>
            <div class="card f1" ${K.a(1.5, { fx: 'up', dist: 24 })}><div class="card-h">Top idle vehicles <small>Hours with engine on and no movement · last 7 days</small></div>
              <div class="card-b">${K.hbars({ in: 'c3', max: 13, unit: ' h', rows: [
                { label: 'Truck T-02', value: 11.4, tone: 'bad' }, { label: 'Truck T-01', value: 8.6, tone: 'warn' }, { label: 'Hilux P-05', value: 6.2, tone: 'warn' },
                { label: 'Hiace H-03', value: 4.9 }, { label: 'Bolan V-07', value: 3.1 }, { label: 'Corolla C-12', value: 1.8 }] })}</div>
            </div>` })}`,
    },
    /* ------------------------------------------------------------ 07 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'فیول لاگز سے لے کر ایوریج رپورٹس، اور پمپ الرٹس تک،',
        'شیخ گو نیکسس، آپ کے فیول کے خرچ کو اندازوں سے نکال کر، ڈیٹا پر لے آتا ہے۔',
        'ٹرانسپورٹ کمپنی ہو، لاجسٹکس ہو، یا رینٹ اے کار،',
        'جہاں گاڑیاں ہیں، وہاں فیول کا حساب ضروری ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Fuel control, backed by data',
        cards: [
          { icon: 'receipt', en: 'Fuel Logs', ur: 'ہر انٹری ریکارڈ پر', in: 'c0' },
          { icon: 'bars', en: 'Km/L Reports', ur: 'ایوریج ایک نظر میں', in: 'c0+(e0-c0)*0.4' },
          { icon: 'pin', en: 'Pump Alerts', ur: 'جگہ اور وقت کی تصدیق', in: 'c0+(e0-c0)*0.75' },
          { icon: 'shield', en: 'Mismatch Alerts', ur: 'فرق پر فوری اطلاع', in: 'c1+0.4' },
          { icon: 'pause', en: 'Idle Analytics', ur: 'آئیڈلنگ پر نظر', in: 'c1+1.6' },
        ],
        chips: [
          { icon: 'truck', en: 'Transport', ur: 'ٹرانسپورٹ', in: 'c2' },
          { icon: 'box', en: 'Logistics', ur: 'لاجسٹکس', in: 'c2+(e2-c2)*0.42' },
          { icon: 'key', en: 'Rent-a-Car', ur: 'رینٹ اے کار', in: 'c2+(e2-c2)*0.74' },
        ],
        closeUr: 'جہاں گاڑیاں ہیں، وہاں <span class="g">فیول کا حساب</span> ضروری ہے', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 08 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'ایک پلیٹ فارم۔ مکمل حساب۔ بہتر فیصلے۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'ایک پلیٹ فارم', in: 'c0' }, { ur: 'مکمل حساب', in: 'c0+(e0-c0)*0.38' }, { ur: 'بہتر فیصلے', in: 'c0+(e0-c0)*0.70' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
