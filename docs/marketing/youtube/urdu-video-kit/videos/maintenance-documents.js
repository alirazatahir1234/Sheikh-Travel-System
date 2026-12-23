/* SheikhGo Nexus — Maintenance & Documents (Urdu).  Claims follow the public website copy
   (pages.predictiveMaintenance.*, pages.documentTracker.*) and the real ERP screens:
   rule-based predictions from odometer + maintenance history (oil / tyre / engine), "Schedule service" from a
   predictive card with the vehicle pre-selected, push + in-app reminders for the assigned driver, service records
   (description, date, next due, cost, provider), and the insurance / registration / fitness expiry tracker with
   daily scans.  All figures, vehicles, people and the workshop name on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Maintenance_Documents_Urdu',
  title: 'SheikhGo Nexus — Maintenance & Documents (Urdu)',
  tag: 'MAINTENANCE & DOCUMENTS',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'گاڑی کی سروس وقت پر، کاغذات مکمل | Maintenance & Document Tracker — SheikhGo Nexus (Urdu)',
    desc: `گاڑی راستے میں بند ہو جائے تو ڈیلیوری لیٹ، کلائنٹ ناراض اور مرمت کا خرچ الگ — حالانکہ وجہ اکثر وقت پر سروس نہ ہونا ہوتی ہے۔

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus گاڑیوں کی دیکھ بھال کو یادداشت سے نکال کر سسٹم پر کیسے لاتا ہے:
• پریڈکٹیو مینٹیننس — میٹر ریڈنگ اور سروس ریکارڈ سے آئل، ٹائر اور انجن سروس کی پیشگی خبر
• اسی بورڈ سے سروس شیڈول — گاڑی پہلے سے منتخب
• ڈرائیور کو موبائل ایپ پر یاد دہانی
• سروس ریکارڈ — کام، تاریخ، ورکشاپ اور خرچ
• انشورنس، رجسٹریشن اور فٹنس سرٹیفکیٹ کی ایکسپائری سے پہلے اطلاع

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers predictive maintenance from odometer and service history, scheduling a service straight from the predictive board, driver reminders on mobile, service records with cost, and the insurance / registration / fitness document expiry tracker.`,
    hashtags: '#SheikhGo #FleetManagement #VehicleMaintenance #GPSTracking #Pakistan #Urdu #Logistics #Transport',
    tags: 'SheikhGo, SheikhGo Nexus, fleet management, vehicle maintenance, preventive maintenance, predictive maintenance, document expiry tracker, insurance renewal reminder, fleet management software Pakistan, GPS tracking Pakistan, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook: breakdown on the highway */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'گاڑی راستے میں بند — کیوں؟', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'رات کا وقت ہے۔', pause: 0.6 },
        'آپ کی گاڑی، مال لے کر، ہائی وے پر رواں دواں ہے۔',
        'اور اچانک، راستے میں بند ہو جاتی ہے۔',
        'ڈیلیوری لیٹ، کلائنٹ ناراض، اور مرمت کا خرچ الگ۔',
        'حالانکہ وجہ اکثر چھوٹی سی ہوتی ہے۔ وقت پر آئل نہ بدلنا، یا سروس کا رہ جانا۔',
      ],
      html: (K) => K.drive({
        seed: 23, stopAt: 'c2', decel: 3,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x1 sh">رات کا وقت…</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">گاڑی مال لے کر<br><span class="g">ہائی وے</span> پر ہے</div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">اور اچانک…<br><span class="rd">گاڑی بند</span></div>' },
          { in: 'c3', out: 'c4-0.25', html: '<div class="ur x2 sh">ڈیلیوری لیٹ، کلائنٹ ناراض<br><span class="amb">مرمت کا خرچ الگ</span></div>' },
          { in: 'c4', html: '<div class="ur x2 sh">وجہ اکثر چھوٹی سی…<br><span class="rd">وقت پر سروس نہ ہونا</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:150px;width:664px;padding:24px 30px 18px" ${K.a('c1-0.3', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px;height:34px">
            <div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">TRUCK T-02 · ENGINE OIL</div>
            <div class="chip r" style="font-size:16px;padding:6px 14px" ${K.a('c2+2.7', { fx: 'pop', dur: 0.5 })}>${K.ic('alert', 18)}Breakdown</div>
          </div>
          <div style="font-size:52px;font-weight:800;margin-top:2px;font-variant-numeric:tabular-nums;white-space:nowrap"><span data-count="14600" data-from="14388" data-cat="c1" data-cdur="c2-c1+2.7" data-suf=" km">14,388 km</span></div>
          <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">since the last oil change · service interval 10,000 km</div>
          <div style="height:14px;border-radius:7px;background:rgba(255,255,255,.12);margin-top:14px;position:relative;overflow:hidden">
            <div style="position:absolute;left:0;top:0;bottom:0;width:68.5%;background:linear-gradient(90deg,#0faf9b,#00d49a)"></div>
            <div style="position:absolute;left:68.5%;top:0;bottom:0;width:0;background:linear-gradient(90deg,#f5a524,#ff5d5d)" data-grow="31.5%" data-gat="c1" data-gdur="c2-c1+2.7"></div>
          </div>
          <div style="display:flex;gap:10px;margin-top:16px">
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px">${K.ic('oil', 20)}Oil change overdue</div>
            <div class="chip r" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c3', { fx: 'pop', dur: 0.5 })}>${K.ic('clock', 20)}Delivery delayed</div>
            <div class="chip r" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c3+(e3-c3)*0.62', { fx: 'pop', dur: 0.5 })}>${K.ic('wrench', 20)}Repair cost</div>
          </div></div>
          ${K.toast({ in: 'c2+3.3', out: 'c4-0.3', fx: 'right', icon: 'alert', tone: 'bad', title: 'Truck T-02 stopped on the highway', text: 'Engine fault · delivery on hold', time: '02:14', style: 'left:104px;top:428px' })}`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو آپ کی ہر گاڑی کی سروس، اور کاغذات پر، وقت سے پہلے نظر رکھتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Maintenance &amp; Documents', topicUr: 'سروس وقت پر، کاغذات مکمل',
        icons: ['gear', 'wrench', 'oil', 'tyre', 'cal', 'doc', 'shield', 'bell'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 predictive board */
    {
      id: 'predict', title: 'PREDICTIVE MAINTENANCE', chapter: 'Predictive maintenance — خرابی سے پہلے خبر', note: true,
      lines: [
        'سب سے پہلے، پریڈکٹیو مینٹیننس۔ یعنی خرابی سے پہلے خبر۔',
        'سسٹم، ہر گاڑی کی میٹر ریڈنگ، اور پچھلی سروس کا ریکارڈ دیکھتا ہے۔',
        'اور بتاتا ہے کہ آئل، ٹائر، اور انجن کی سروس، کب آنے والی ہے۔',
        'جس گاڑی کی سروس قریب ہو، یا وقت گزر چکا ہو، وہ بورڈ پر صاف نظر آتی ہے۔',
      ],
      html: (K) => {
        const card = (o) => `<div class="card pcard" ${K.a(o.in, { fx: 'up', dist: 22, dur: 0.55 })} ${o.dc ? `data-class="${o.dc}"` : ''}>
            <div class="pc-h">${K.pill(o.cat, 'info')}${K.pill(o.status, o.tone)}</div>
            <div class="pc-t">${o.title}</div><div class="pc-m">${o.msg}</div>
            <div class="meter"><i class="${o.tone === 'ok' ? '' : o.tone}" data-grow="${o.pct}%" data-gat="${o.bar}" data-gdur="1.3"></i></div>
            <div class="pc-f">${K.ic('gauge', 16)}${o.due}<span class="pc-b">Schedule service</span></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 590, in: 0.3, kicker: 'Predictive maintenance', ur: 'خرابی سے پہلے خبر' })}
        ${K.bullets([
          { in: 'c1', icon: 'gauge', ur: 'میٹر ریڈنگ اور سروس ریکارڈ' },
          { in: 'c2', icon: 'oil', ur: 'آئل، ٹائر اور انجن' },
          { in: 'c3', icon: 'alert', tone: 'a', ur: 'جو قریب ہے، وہ سامنے' },
        ], { style: 'left:96px;top:440px;width:590px' })}
        ${K.win({ x: 760, y: 168, w: 1072, h: 640, in: 0.5, title: 'Predictive Maintenance', active: 'Maintenance',
          body: `<div class="row">
              ${K.kpi({ label: 'Predictive flags', value: 4, in: 1.0, tone: 'nt', delta: 'From odometer + history' })}
              ${K.kpi({ label: 'Overdue', value: 1, in: 1.15, tone: 'dn', delta: 'Needs action' })}
              ${K.kpi({ label: 'Due soon', value: 2, in: 1.3, tone: 'wn', delta: 'Plan this month' })}
            </div>
            <div class="pgrid">
              ${card({ in: 1.6, bar: 'c1+0.2', cat: 'Oil', status: 'Overdue', tone: 'bad', pct: 100, title: 'Truck T-02 · Engine oil change', msg: '4,600 km past the service interval', due: 'Due ~210,000 km', dc: 'sel:c3+0.6' })}
              ${card({ in: 1.75, bar: 'c1+0.5', cat: 'Tyres', status: 'Due soon', tone: 'warn', pct: 91, title: 'Hiace H-03 · Tyre replacement', msg: 'About 1,200 km left on this set', due: 'Due ~134,100 km' })}
              ${card({ in: 1.9, bar: 'c1+0.8', cat: 'Engine', status: 'Due soon', tone: 'warn', pct: 84, title: 'Truck T-01 · Engine service', msg: 'About 2,300 km left', due: 'Due ~86,800 km' })}
              ${card({ in: 2.05, bar: 'c1+1.1', cat: 'Oil', status: 'Upcoming', tone: 'ok', pct: 58, title: 'Corolla C-12 · Engine oil change', msg: 'About 4,200 km left', due: 'Due ~51,600 km' })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 04 schedule + driver reminder */
    {
      id: 'schedule', title: 'SCHEDULE SERVICE & DRIVER REMINDERS', chapter: 'Schedule service & driver reminder — سروس شیڈول', note: true,
      lines: [
        'اب ایڈمن، اسی بورڈ سے، سروس شیڈول کر سکتا ہے۔',
        'گاڑی پہلے سے منتخب ہوتی ہے۔ بس تاریخ، اندازاً خرچ، اور ورکشاپ درج کیجیے۔',
        'اور جس ڈرائیور کے پاس وہ گاڑی ہے، اسے موبائل ایپ پر یاد دہانی مل جاتی ہے۔',
        'یوں سروس، کسی کی یادداشت پر نہیں چھوڑی جاتی۔',
      ],
      html: (K) => {
        const P = (f) => `c1+(e1-c1)*${f}`;
        const fill = (label, ph, val, at, to) => `<div class="fld" ${K.a('c0+1.3', { fx: 'fade', dur: 0.4 })} data-class="hl:${at}:${to}"><label>${label}</label><div class="fv" style="position:relative"><span style="position:absolute;left:0;top:0;color:#a3b6bb;font-weight:500" ${K.a('c0+1.3', { fx: 'fade', dur: 0.3, out: at })}>${ph}</span><span ${K.a(at, { fx: 'fade', dur: 0.35 })}>${val}</span></div></div>`;
        return `
        ${K.win({ x: 88, y: 226, w: 1180, h: 520, in: 0.5, title: 'Schedule maintenance', active: 'Maintenance', crumb: 'Nexus ERP · Maintenance',
          body: `<div class="card pcard sel" style="flex:none" ${K.a(0.9, { fx: 'up', dist: 22, dur: 0.55 })}>
              <div class="pc-f" style="margin-top:0">${K.pill('Oil', 'info')}${K.pill('Overdue', 'bad')}<b style="font-size:16px;color:#0b2a33;margin-left:4px">Truck T-02 · Engine oil change</b><span style="font-weight:500">· 4,600 km past the service interval</span><span class="pc-b">Schedule service</span></div></div>
            <div class="card f1" ${K.a('c0+0.9', { fx: 'up', dist: 26 })}><div class="card-h">New service <small>Vehicle pre-selected from the predictive card</small></div>
              <div class="card-b"><div class="fgrid">
                ${K.field('Vehicle', 'Truck T-02 ' + K.pill('Pre-selected', 'ok'), 'c0+1.3', `data-class="hl:c1:${P(0.3)}"`)}
                ${K.field('Description', 'Engine oil change + oil filter', 'c0+1.3')}
                ${fill('Scheduled Date', 'Select a date', 'Thu, 14 Jan 2027', P(0.36), P(0.56))}
                ${fill('Estimated Cost (PKR)', '0', '18,500', P(0.56), P(0.8))}
                ${fill('Service Provider', 'Workshop name', 'City Auto Workshop', P(0.8), 'c2-0.3')}
                <div class="btn" style="height:auto" ${K.a('c0+1.3', { fx: 'fade', dur: 0.4 })}>${K.ic('cal', 20)}Schedule maintenance</div>
              </div>
              <div class="okbar" style="margin-top:12px" ${K.a('c2-0.2', { fx: 'up', dist: 16, dur: 0.5 })}>${K.ic('check', 22, 2.6)}Service scheduled · reminder sent to the assigned driver</div></div>
            </div>` })}
        ${K.head({ x: 1322, y: 146, w: 510, in: 0.3, kicker: 'Driver reminder', ur: 'ڈرائیور کو بھی خبر', urClass: 'x4' })}
        ${K.phone({ x: 1420, y: 300, in: 'c2-0.9', style: 'transform:scale(.84);transform-origin:0 0', icon: 'truck', title: 'My Vehicle',
          body: `${K.field('Assigned vehicle', 'Truck T-02', 'c2-0.5')}
            ${K.field('Odometer', '214,600 km', 'c2-0.35')}
            ${K.field('Next trip', 'Lahore – Multan · 06:00', 'c2-0.2')}
            <div class="ph-note" ${K.a('c2+1.5', { fx: 'up', dist: 20 })}><div class="lic warn">${K.ic('wrench', 22)}</div><div><b>Service booked</b><span>Thu, 14 Jan · City Auto Workshop</span></div></div>
            <div class="ph-note" style="position:absolute;left:10px;right:10px;top:-58px;z-index:5;box-shadow:0 18px 40px rgba(3,35,31,.4);border-color:#00d49a" ${K.a('c2+0.4', { fx: 'down', dist: 60, dur: 0.6 })}><div class="lic warn">${K.ic('bell', 22)}</div><div><b>Maintenance due · Truck T-02</b><span>Engine oil change · Thu, 14 Jan</span></div></div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 05 service records + cost */
    {
      id: 'records', title: 'SERVICE RECORDS & COST', chapter: 'Service records — کام اور خرچ کا ریکارڈ', note: true,
      lines: [
        'سروس مکمل ہوئی، تو اس کا ریکارڈ، سسٹم میں محفوظ ہو جاتا ہے۔',
        'کیا کام ہوا، کب ہوا، کس ورکشاپ سے ہوا، اور کتنا خرچ آیا۔',
        'اور اگلی سروس کی تاریخ بھی، ساتھ ہی درج ہو جاتی ہے۔',
      ],
      html: (K) => {
        const P = (f) => `c1+(e1-c1)*${f}`, done = K.pill(K.ic('check', 13, 3) + 'Completed');
        return `
        ${K.head({ x: 96, y: 146, w: 500, in: 0.3, kicker: 'Service records', ur: 'ہر سروس کا ریکارڈ', urClass: 'x4' })}
        ${K.bullets([
          { in: 'c1', icon: 'wrench', ur: 'کیا کام ہوا' },
          { in: P(0.24), icon: 'cal', ur: 'کب ہوا' },
          { in: P(0.46), icon: 'pin', ur: 'کس ورکشاپ سے' },
          { in: P(0.74), icon: 'cash', ur: 'کتنا خرچ آیا' },
        ], { style: 'left:96px;top:392px;width:500px' })}
        ${K.win({ x: 640, y: 168, w: 1192, h: 640, in: 0.5, title: 'Maintenance', active: 'Maintenance',
          body: `<div class="row">
              ${K.kpi({ label: 'Service records · this year', value: 86, in: 1.0 })}
              ${K.kpi({ label: 'Maintenance cost · this year', value: 1286400, pre: 'Rs. ', in: 1.15 })}
              ${K.kpi({ label: 'Overdue', value: 0, in: 1.3, tone: 'up', delta: 'No overdue maintenance' })}
            </div>
            <div class="card f1"><div class="card-h">Service Records <small>Every completed and scheduled service</small></div>
              ${K.table({ in: 1.6, step: 0.13,
                cols: [{ t: 'Vehicle', w: '112px' }, { t: 'Description', w: '1fr' }, { t: 'Date', w: '96px' }, { t: 'Next due', w: '100px' }, { t: 'Cost', w: '104px' }, { t: 'Provider', w: '156px' }, { t: 'Status', w: '112px' }],
                rows: [
                  { c: ['<b>Truck T-02</b>', 'Oil change + filter', '14 Jan', '<b style="color:#04875f">14 Apr</b>', '<span class="num">Rs. 18,500</span>', 'City Auto Workshop', done], cls: 'hl', in: 'c0+0.5', fx: 'fade', style: 'overflow:hidden;height:0', attrs: 'data-grow="46px" data-gp="height" data-gat="c0+0.35" data-gdur="0.5"' },
                  ['<b>Hiace H-03</b>', 'Tyre replacement (4)', '09 Jan', '—', '<span class="num">Rs. 96,000</span>', 'Punjab Tyre House', done],
                  ['<b>Bolan V-07</b>', 'Brake pads, front', '03 Jan', '03 Jul', '<span class="num">Rs. 7,800</span>', 'City Auto Workshop', done],
                  ['<b>Truck T-01</b>', 'Engine service', '28 Dec', '28 Jun', '<span class="num">Rs. 42,300</span>', 'Highway Diesel Works', done],
                  ['<b>Corolla C-12</b>', 'Battery replacement', '19 Dec', '—', '<span class="num">Rs. 24,000</span>', 'Punjab Tyre House', done],
                  ['<b>Hilux P-05</b>', 'Wheel alignment', '20 Jan', '—', '<span class="num">Rs. 3,500</span>', 'City Auto Workshop', K.pill('Scheduled', 'info')],
                ] })}
            </div>` })}
        <div class="abs" style="left:660px;top:842px;display:flex;gap:16px">
          <div class="chip g" ${K.a('c2', { fx: 'pop', dur: 0.5 })}>${K.ic('cal', 22)}Next due date saved with the record</div>
        </div>`;
      },
    },
    /* ------------------------------------------------------------ 06 documents */
    {
      id: 'docs', title: 'INSURANCE & DOCUMENT TRACKER', chapter: 'Document tracker — انشورنس، رجسٹریشن، فٹنس', note: true,
      lines: [
        'اب بات کرتے ہیں کاغذات کی۔',
        'انشورنس، رجسٹریشن، اور فٹنس سرٹیفکیٹ۔ ہر گاڑی کے کاغذات، ایک ہی جگہ پر۔',
        'سسٹم روزانہ ان کی تاریخیں چیک کرتا ہے۔',
        'اور ایکسپائری سے پہلے، فلیٹ ایڈمن اور ڈرائیور، دونوں کو اطلاع بھیج دیتا ہے۔',
        'نہ آخری دن کی بھاگ دوڑ، نہ ایکسپائر کاغذات کے ساتھ سڑک پر گاڑی۔',
      ],
      html: (K) => {
        const dc = (tone, icon, type, who, exp, days, lab, i, extra = '') => `<div class="card dcard ${tone}" ${K.a(i, { fx: 'up', dist: 20, dur: 0.5 })} ${extra}><div class="dic">${K.ic(icon, 24)}</div><div><div class="dt">${type}</div><div class="ds">${who} · ${exp}</div></div><div class="dd"><b>${days}</b><span>${lab}</span></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 590, in: 0.3, kicker: 'Document tracker', ur: 'کاغذات، وقت سے پہلے' })}
        ${K.bullets([
          { in: 'c1', icon: 'doc', ur: 'انشورنس، رجسٹریشن، فٹنس' },
          { in: 'c2', icon: 'clock', ur: 'روزانہ خودکار چیک' },
          { in: 'c3', icon: 'bell', ur: 'ایڈمن اور ڈرائیور کو اطلاع' },
        ], { style: 'left:96px;top:440px;width:590px' })}
        ${K.toast({ in: 'c3+0.9', icon: 'bell', tone: 'warn', title: 'Insurance expires in 14 days', text: 'Hiace H-03 · admin and assigned driver notified', time: 'now', style: 'left:96px;top:744px' })}
        ${K.win({ x: 760, y: 168, w: 1072, h: 512, in: 0.5, title: 'Document Tracker', active: 'Documents', crumb: 'Nexus ERP · Compliance',
          top: `<div class="pill mut" style="margin-right:8px" ${K.a('c2', { fx: 'fade', dur: 0.4 })}>${K.ic('clock', 14)}Daily scan · today 06:00</div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Documents tracked', value: 64, in: 1.0, tone: 'nt', delta: 'All vehicles' })}
              ${K.kpi({ label: 'Expiring in 30 days', value: 5, in: 1.15, tone: 'wn', delta: 'Renew soon' })}
              ${K.kpi({ label: 'Expired', value: 1, in: 1.3, tone: 'dn', delta: 'Needs action' })}
            </div>
            <div class="dgrid">
              ${dc('warn', 'shield', 'Insurance', 'Hiace H-03', 'expires 05 Jan 2027', '14', 'days left', 'c1+0.2', 'data-class="pulse:c3:c4"')}
              ${dc('bad', 'doc', 'Fitness certificate', 'Truck T-02', 'expired 19 Dec 2026', '3', 'days overdue', 'c1+0.4')}
              ${dc('warn', 'doc', 'Fitness certificate', 'Bolan V-07', 'expires 18 Jan 2027', '27', 'days left', 'c1+0.6')}
              ${dc('', 'doc', 'Registration', 'Truck T-01', 'expires 22 Mar 2027', '90', 'days left', 'c1+0.8')}
              ${dc('', 'shield', 'Insurance', 'Corolla C-12', 'expires 14 Jul 2027', '204', 'days left', 'c1+1.0')}
              ${dc('', 'user', 'Driving licence', 'Imran · driver', 'expires 02 Sep 2027', '254', 'days left', 'c1+1.2')}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 07 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'پیشگی اطلاع سے لے کر، سروس شیڈول، اور کاغذات کی یاد دہانی تک،',
        'شیخ گو نیکسس، آپ کی گاڑیوں کی دیکھ بھال کو، یادداشت سے نکال کر، سسٹم پر لے آتا ہے۔',
        'اسکول ٹرانسپورٹ ہو، لاجسٹکس ہو، یا رینٹ اے کار،',
        'گاڑی سڑک پر رہے گی، تو ہی کاروبار چلے گا۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Service on time. Documents in order.',
        cards: [
          { icon: 'gauge', en: 'Predictive Board', ur: 'سروس کی پیشگی خبر', in: 'c0' },
          { icon: 'cal', en: 'Service Scheduler', ur: 'اسی بورڈ سے شیڈول', in: 'c0+(e0-c0)*0.42' },
          { icon: 'bell', en: 'Driver Reminders', ur: 'ڈرائیور کو یاد دہانی', in: 'c0+(e0-c0)*0.72' },
          { icon: 'wrench', en: 'Service Records', ur: 'کام اور خرچ کا ریکارڈ', in: 'c1+0.4' },
          { icon: 'doc', en: 'Document Tracker', ur: 'ایکسپائری سے پہلے اطلاع', in: 'c1+1.6' },
        ],
        chips: [
          { icon: 'bus', en: 'School Transport', ur: 'اسکول ٹرانسپورٹ', in: 'c2' },
          { icon: 'box', en: 'Logistics', ur: 'لاجسٹکس', in: 'c2+(e2-c2)*0.45' },
          { icon: 'key', en: 'Rent-a-Car', ur: 'رینٹ اے کار', in: 'c2+(e2-c2)*0.74' },
        ],
        closeUr: 'گاڑی سڑک پر رہے گی، تو ہی <span class="g">کاروبار چلے گا</span>', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 08 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'وقت پر سروس۔ مکمل کاغذات۔ بے فکر سفر۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'وقت پر سروس', in: 'c0' }, { ur: 'مکمل کاغذات', in: 'c0+(e0-c0)*0.38' }, { ur: 'بے فکر سفر', in: 'c0+(e0-c0)*0.70' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
