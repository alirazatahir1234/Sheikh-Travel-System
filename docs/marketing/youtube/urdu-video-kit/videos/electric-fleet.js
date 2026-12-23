/* SheikhGo Nexus — Electric Vehicle Fleet (Urdu).  Claims follow the public website copy
   (pages.electricFleet.*): mark vehicles as Electric, battery % from GPS telemetry and estimated range per EV
   on the EV board, tenant charging locations on the EV board and in the driver mobile app, warnings when range
   is tight, and smart assignment that weighs battery and rated range and skips candidates that cannot finish
   the trip.
   All vehicles, battery levels, ranges, stations and trips on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Electric_Fleet_Urdu',
  title: 'SheikhGo Nexus — Electric Vehicle Fleet (Urdu)',
  tag: 'ELECTRIC FLEET',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'الیکٹرک گاڑیاں، ایک ہی ڈیش بورڈ پر | EV Fleet: Battery, Range & Charging — SheikhGo Nexus (Urdu)',
    desc: `الیکٹرک گاڑیاں فلیٹ میں شامل ہو رہی ہیں — ایندھن کا خرچ کم، لیکن ایک نئی فکر: بیٹری کتنی باقی ہے، چارجنگ کہاں ہوگی، اور کیا یہ گاڑی ٹرپ پورا کر پائے گی؟

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus الیکٹرک فلیٹ کیسے سنبھالتا ہے:
• گاڑی کو Electric نشان زد کیجیے — وہ EV بورڈ پر آ جاتی ہے
• ہر گاڑی کی بیٹری فیصد اور اندازاً رینج
• رینج کم ہونے پر پیشگی اطلاع
• چارجنگ اسٹیشن EV بورڈ پر، اور ڈرائیور کی موبائل ایپ میں
• رینج دیکھ کر ٹرپ اسائنمنٹ — جو گاڑی ٹرپ پورا نہیں کر سکتی، وہ تجویز نہیں ہوتی

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers the electric vehicle fleet module: the battery dashboard with estimated range per EV, range alerts, charging locations for managers and drivers, and range-aware trip assignment.`,
    hashtags: '#SheikhGo #FleetManagement #ElectricVehicles #EVFleet #GPSTracking #Pakistan #Urdu #Logistics',
    tags: 'SheikhGo, SheikhGo Nexus, electric vehicle fleet, EV fleet management, EV battery monitoring, EV range alert, charging stations, range aware dispatch, fleet management software Pakistan, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'بیٹری کتنی باقی ہے؟', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'الیکٹرک گاڑیاں، فلیٹ میں شامل ہو رہی ہیں۔', pause: 0.5 },
        'ایندھن کا خرچ کم۔ لیکن ایک نئی فکر۔',
        'بیٹری کتنی باقی ہے؟ چارجنگ کہاں ہوگی؟',
        'اور کیا یہ گاڑی، ٹرپ پورا کر پائے گی؟',
      ],
      html: (K) => K.drive({
        seed: 71, speed: 0.95,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x2 sh"><span class="g">الیکٹرک گاڑیاں</span><br>فلیٹ میں شامل</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">خرچ کم<br><span class="amb">لیکن ایک نئی فکر</span></div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">بیٹری کتنی باقی ہے؟<br><span class="amb">چارجنگ کہاں ہوگی؟</span></div>' },
          { in: 'c3', html: '<div class="ur x2 sh">کیا یہ گاڑی<br><span class="amb">ٹرپ پورا کر پائے گی؟</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:664px;padding:22px 30px 22px" ${K.a('c0-0.4', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">VAN EV-03 · ELECTRIC</div>
              <div style="font-size:62px;font-weight:800;font-variant-numeric:tabular-nums;white-space:nowrap;line-height:1.12">28<span style="font-size:30px;font-weight:700;color:rgba(255,255,255,.66);margin-left:6px">% battery</span></div>
              <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">next trip · 120 km</div></div>
            <div class="iconbox a" style="width:118px;height:118px;border-radius:32px;flex:none" ${K.a('c1+(e1-c1)*0.5', { fx: 'pop', dur: 0.5 })}>${K.ic('battery', 60, 1.8)}</div>
          </div>
          <div style="display:flex;gap:10px;margin-top:14px;height:42px">
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.2', { fx: 'pop', dur: 0.5 })}>${K.ic('battery', 20)}Enough charge?</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+(e2-c2)*0.5', { fx: 'pop', dur: 0.5 })}>${K.ic('pin', 20)}Where to charge?</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو الیکٹرک فلیٹ کو بھی، اتنی ہی آسانی سے سنبھالتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Electric Vehicle Fleet', topicUr: 'بیٹری، رینج اور چارجنگ ایک جگہ',
        icons: ['battery', 'pin', 'gauge', 'route', 'bell', 'truck', 'phone', 'check'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 battery dashboard + range alert */
    {
      id: 'battery', title: 'BATTERY DASHBOARD', chapter: 'Battery & range — بیٹری اور رینج', note: true,
      lines: [
        'گاڑی کو الیکٹرک نشان زد کیجیے، اور وہ ای وی بورڈ پر آ جاتی ہے۔',
        'ہر گاڑی کی بیٹری فیصد، اور اندازاً رینج، ایک نظر میں۔',
        'رینج کم ہو، تو سسٹم پہلے ہی خبردار کر دیتا ہے۔',
      ],
      html: (K) => {
        const bat = (v, tone = '') => `<div style="display:flex;align-items:center;gap:10px"><b style="font-size:17px;color:#0b2a33;font-variant-numeric:tabular-nums;width:44px">${v}%</b><div class="meter" style="flex:1"><i class="${tone}" data-grow="${v}%" data-gat="c1" data-gdur="1.3"></i></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Battery dashboard', ur: 'بیٹری اور رینج، ایک نظر میں' })}
        ${K.bullets([
          { in: 'c0+0.4', icon: 'truck', ur: 'گاڑی: الیکٹرک' },
          { in: 'c1+0.2', icon: 'battery', ur: 'بیٹری فیصد' },
          { in: 'c1+(e1-c1)*0.5', icon: 'gauge', ur: 'اندازاً رینج' },
          { in: 'c2+0.3', icon: 'bell', tone: 'a', ur: 'کم رینج پر اطلاع' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 470, in: 0.5, title: 'Electric fleet', active: 'Vehicles', crumb: 'Nexus ERP · Fleet',
          top: `<div style="margin-right:12px">${K.pill('5 electric vehicles', 'ok')}</div>`,
          body: `<div class="card f1" data-class="pulse2:c1:c2-0.2"><div class="card-h">EV board <small>Battery from GPS telemetry · estimated range</small></div>
              ${K.table({ in: 1.2, step: 0.16,
                cols: [{ t: 'Vehicle', w: '1fr' }, { t: 'Type', w: '100px' }, { t: 'Battery', w: '210px' }, { t: 'Est. range', w: '110px' }, { t: 'Status', w: '130px' }],
                rows: [
                  ['<b>Van EV-01</b>', K.pill('Electric', 'ok'), bat(86), '215 km', K.pill('OK', 'ok')],
                  ['<b>Van EV-02</b>', K.pill('Electric', 'ok'), bat(64), '160 km', K.pill('OK', 'ok')],
                  { c: ['<b>Van EV-03</b>', K.pill('Electric', 'ok'), bat(28, 'bad'), '70 km', K.pill('Range tight', 'bad')], dc: 'hl:c2' },
                  ['<b>Car EV-04</b>', K.pill('Electric', 'ok'), bat(47, 'warn'), '130 km', K.pill('OK', 'ok')],
                  ['<b>Car EV-05</b>', K.pill('Electric', 'ok'), bat(92), '250 km', K.pill('Charging', 'info')],
                ] })}
            </div>` })}
        ${K.toast({ in: 'c2+0.5', fx: 'up', icon: 'battery', tone: 'bad', title: 'Range alert · Van EV-03', text: '28% battery · about 70 km left', time: 'now', style: 'left:1010px;top:700px' })}`;
      },
    },
    /* ------------------------------------------------------------ 04 charging locations */
    {
      id: 'charging', title: 'CHARGING LOCATIONS', chapter: 'Charging — چارجنگ اسٹیشن', note: true, cam: false,
      lines: [
        'آپ کے چارجنگ اسٹیشن، نقشے پر موجود ہیں۔',
        'فلیٹ مینیجر انہیں، ای وی بورڈ پر دیکھتا ہے۔',
        'اور ڈرائیور، اپنی موبائل ایپ میں۔',
      ],
      html: (K, sc) => {
        const D = sc.dur, L = 880, END = 0.84, pxs = (END * L) / Math.max(1, D - 0.6), k = 38 / pxs; // the van stops short of the Depot charger pin so its label never covers the pin
        const st = (name, sub, at) => `<div class="ph-note" ${K.a(at, { fx: 'up', dist: 20 })}><div class="lic">${K.ic('battery', 22)}</div><div><b>${name}</b><span>${sub}</span></div></div>`;
        return K.map({
          id: 'chgmap', seed: 37, names: [['Canal Road', 1000, 552], ['Ring Road', 1300, 852]],
          routes: [{ id: 'r1', pts: [[760, 560], [1640, 560]] }],
          pins: [
            { x: 1640, y: 548, icon: 'battery', label: 'Depot charger', tone: 'g', in: 'c0+0.3' },
            { x: 1220, y: 218, icon: 'battery', label: 'Mall Road station', tone: 'g', in: 'c0+0.7' },
            { x: 1000, y: 846, icon: 'battery', label: 'Ring Road station', tone: 'g', in: 'c0+1.1' },
          ],
          vehicles: [{ id: 'v1', route: 'r1', label: 'Van EV-03', linear: true, kmh: k, motion: [[0.6, 0], [+D.toFixed(2), END]], text: [[0, '28%']] }],
          overlay: `
            <div class="glass abs" style="left:66px;top:122px;width:500px;padding:20px 28px 10px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Charging locations</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>چارجنگ، نقشے پر</div></div>
            ${K.phone({ x: 150, y: 306, in: 'c2-0.6', style: 'transform:scale(.79);transform-origin:0 0', icon: 'battery', title: 'Charging stations',
              body: `<div class="fld"><label>Your vehicle</label><div class="fv">Van EV-03 · 28% · ~70 km</div></div>
                ${st('Depot charger', '6 km away', 'c2+0.2')}
                ${st('Mall Road station', '11 km away', 'c2+0.5')}
                ${st('Ring Road station', '14 km away', 'c2+0.8')}
                <div class="btn" style="margin-top:auto">${K.ic('pin', 18)}Navigate</div>` })}`,
        });
      },
    },
    /* ------------------------------------------------------------ 05 range-aware dispatch */
    {
      id: 'dispatch', title: 'RANGE-AWARE DISPATCH', chapter: 'Range-aware dispatch — رینج دیکھ کر ٹرپ', note: true,
      lines: [
        'ٹرپ دیتے وقت، اسمارٹ اسائنمنٹ، بیٹری اور رینج دیکھتی ہے۔',
        'جو گاڑی ٹرپ پورا نہیں کر سکتی، وہ تجویز ہی نہیں ہوتی۔',
        'یوں کوئی گاڑی، راستے میں بیٹری ختم ہونے سے نہیں رکتی۔',
      ],
      html: (K) => {
        const dash = '<span style="color:#8aa0a6">—</span>';
        const pick = `<span class="swap"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: 'c0+(e0-c0)*0.6' })}>${dash}</span><span ${K.a('c0+(e0-c0)*0.6', { fx: 'pop', dur: 0.4 })}>${K.pill('Suggested', 'ok')}</span></span>`;
        const skip = `<span class="swap"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: 'c1+(e1-c1)*0.5' })}>${dash}</span><span ${K.a('c1+(e1-c1)*0.5', { fx: 'pop', dur: 0.4 })}>${K.pill('Skipped · range', 'bad')}</span></span>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Range-aware dispatch', ur: 'رینج دیکھ کر ٹرپ' })}
        ${K.bullets([
          { in: 'c0+0.4', icon: 'battery', ur: 'بیٹری اور رینج' },
          { in: 'c0+(e0-c0)*0.6', icon: 'check', ur: 'موزوں گاڑی تجویز' },
          { in: 'c1+(e1-c1)*0.5', icon: 'x', tone: 'a', ur: 'ناکافی رینج: شامل نہیں' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 500, in: 0.5, title: 'Smart assignment', active: 'Trips', crumb: 'Nexus ERP · Trips',
          top: `<div style="margin-right:12px">${K.pill('Trip TR-2324 · 120 km', 'info')}</div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Trip distance', value: 120, unit: ' km', in: 0.9, cdur: 0.8 })}
              ${K.kpi({ label: 'Electric candidates', value: 4, in: 1.0, cdur: 0.8 })}
              ${K.kpi({ label: 'Can finish the trip', value: 3, in: 1.1, cdur: 0.8 })}
            </div>
            <div class="card f1" data-class="pulse2:c0+1:c2-0.2"><div class="card-h">Candidates <small>Battery and rated range weighed before proposing</small></div>
              ${K.table({ in: 1.4, step: 0.16,
                cols: [{ t: 'Vehicle', w: '1fr' }, { t: 'Driver', w: '110px' }, { t: 'Battery', w: '96px' }, { t: 'Est. range', w: '110px' }, { t: 'Trip', w: '90px' }, { t: 'Result', w: '160px' }],
                rows: [
                  { c: ['<b>Van EV-01</b>', 'Adnan', '86%', '215 km', '120 km', pick], dc: 'hl:c0+(e0-c0)*0.6:c1' },
                  ['<b>Van EV-02</b>', 'Usman', '64%', '160 km', '120 km', K.pill('Eligible', 'info')],
                  { c: ['<b>Van EV-03</b>', 'Bilal', '28%', '70 km', '120 km', skip], dc: 'hl:c1+(e1-c1)*0.5' },
                  ['<b>Car EV-04</b>', 'Imran', '47%', '130 km', '120 km', K.pill('Eligible', 'info')],
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 06 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'بیٹری، رینج، اور چارجنگ اسٹیشن، سب ایک ہی بورڈ پر۔',
        'کم رینج کی پیشگی اطلاع، اور رینج دیکھ کر ٹرپ کی تقسیم۔',
        'پیٹرول ہو، ڈیزل ہو، یا بجلی، پورا فلیٹ ایک ہی پلیٹ فارم پر۔',
        'کیونکہ فلیٹ بدل رہا ہے۔ اور سسٹم کو بھی، اس کے ساتھ چلنا ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Battery, charging, range alerts and smarter dispatch',
        cards: [
          { icon: 'battery', en: 'Battery Dashboard', ur: 'بیٹری فیصد', in: 'c0' },
          { icon: 'gauge', en: 'Estimated Range', ur: 'اندازاً رینج', in: 'c0+(e0-c0)*0.3' },
          { icon: 'pin', en: 'Charging Locations', ur: 'چارجنگ اسٹیشن', in: 'c0+(e0-c0)*0.55' },
          { icon: 'bell', en: 'Range Alerts', ur: 'کم رینج پر اطلاع', in: 'c1' },
          { icon: 'route', en: 'Range-aware Dispatch', ur: 'رینج دیکھ کر ٹرپ', in: 'c1+(e1-c1)*0.5' },
        ],
        chips: [
          { icon: 'fuel', en: 'Petrol · Diesel', ur: 'پیٹرول، ڈیزل', in: 'c2+0.2' },
          { icon: 'battery', en: 'Electric', ur: 'بجلی', in: 'c2+(e2-c2)*0.4' },
        ],
        closeUr: 'فلیٹ بدل رہا ہے، <span class="g">سسٹم بھی ساتھ چلے</span>', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 07 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'بیٹری پر نظر۔ رینج کا حساب۔ بے فکر سفر۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'بیٹری پر نظر', in: 'c0' }, { ur: 'رینج کا حساب', in: 'c0+(e0-c0)*0.36' }, { ur: 'بے فکر سفر', in: 'c0+(e0-c0)*0.68' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
