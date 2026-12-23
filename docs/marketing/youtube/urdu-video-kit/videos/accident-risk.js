/* SheikhGo Nexus — Predictive Accident Risk Scores (Urdu).  Claims follow the public website copy
   (pages.accidentRisk.*): rule-based scores (not a black-box ML score) that combine logged accidents, GPS
   overspeed alerts, fatigue events (only when camera integration / fatigue detection is enabled) and route
   difficulty; per-driver scores with clear contributing factors, per-route scores for dispatch planning, and
   high-risk rows trigger Smart Alerts for fleet admins in ERP.
   All drivers, routes, scores and counts on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Accident_Risk_Scores_Urdu',
  title: 'SheikhGo Nexus — Accident Risk Scores (Urdu)',
  tag: 'ACCIDENT RISK',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'حادثے سے پہلے خطرہ پہچانیے | Accident Risk Scores for Drivers & Routes — SheikhGo Nexus (Urdu)',
    desc: `حادثہ ایک لمحے میں ہوتا ہے، لیکن اس کے اشارے اکثر پہلے سے موجود ہوتے ہیں — بار بار تیز رفتاری، تھکاوٹ، مشکل راستہ۔

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus ڈرائیوروں اور راستوں کا رسک اسکور کیسے بناتا ہے:
• حادثات کا ریکارڈ
• GPS اوور اسپیڈ الرٹس
• تھکاوٹ کے واقعات — جب کیمرہ انٹیگریشن فعال ہو
• راستے کی مشکل — لمبا راستہ، پرانے واقعات اور اس راستے پر تیز رفتاری
• ہر اسکور کے ساتھ اس کی وجوہات — کوئی بلیک باکس نہیں
• زیادہ خطرے پر فلیٹ ایڈمن کو Smart Alert

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers predictive accident risk scores: transparent rule-based scores for drivers and routes built from logged accidents, GPS overspeed alerts, fatigue events (when camera integration is enabled) and route difficulty, with Smart Alerts for high-risk rows.`,
    hashtags: '#SheikhGo #FleetManagement #FleetSafety #DriverSafety #GPSTracking #Pakistan #Urdu #Logistics',
    tags: 'SheikhGo, SheikhGo Nexus, accident risk score, driver risk score, route risk, fleet safety, overspeed, driver fatigue, vehicle tracking Pakistan, fleet management software Pakistan, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'حادثے کے اشارے پہلے سے ہوتے ہیں', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'حادثہ، ایک لمحے میں ہوتا ہے۔', pause: 0.5 },
        'لیکن اس کے اشارے، اکثر پہلے سے موجود ہوتے ہیں۔',
        'بار بار تیز رفتاری۔ تھکاوٹ۔ مشکل راستہ۔',
        'سوال یہ ہے، کیا آپ انہیں وقت پر دیکھ پاتے ہیں؟',
      ],
      html: (K) => K.drive({
        seed: 53, speed: 1.15,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x2 sh">حادثہ<br><span class="amb">ایک لمحے میں</span> ہوتا ہے</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">لیکن اشارے<br><span class="g">پہلے سے موجود</span> ہوتے ہیں</div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">تیز رفتاری، تھکاوٹ<br><span class="amb">مشکل راستہ</span></div>' },
          { in: 'c3', html: '<div class="ur x2 sh">کیا آپ انہیں<br><span class="g">وقت پر دیکھ پاتے ہیں؟</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:664px;padding:22px 30px 22px" ${K.a('c0-0.4', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">TRUCK T-06 · LAST 30 DAYS</div>
              <div style="font-size:50px;font-weight:800;white-space:nowrap;line-height:1.18">Warning signs</div>
              <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">visible long before an incident</div></div>
            <div class="iconbox a" style="width:118px;height:118px;border-radius:32px;flex:none" ${K.a('c1', { fx: 'pop', dur: 0.5 })}>${K.ic('alert', 60, 1.8)}</div>
          </div>
          <div style="display:flex;gap:10px;margin-top:14px;height:42px">
            <div class="chip r" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.1', { fx: 'pop', dur: 0.5 })}>${K.ic('speed', 20)}9 overspeed alerts</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+(e2-c2)*0.42', { fx: 'pop', dur: 0.5 })}>${K.ic('eye', 20)}Fatigue</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+(e2-c2)*0.68', { fx: 'pop', dur: 0.5 })}>${K.ic('route', 20)}Hard route</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو حادثے سے پہلے، خطرے کی نشاندہی کرتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Accident Risk Scores', topicUr: 'حادثے سے پہلے خطرے کی نشاندہی',
        icons: ['shield', 'speed', 'alert', 'eye', 'route', 'user', 'bell', 'gauge'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 driver risk scores */
    {
      id: 'drivers', title: 'DRIVER RISK SCORES', chapter: 'Driver risk — ڈرائیور کا رسک اسکور', note: true,
      lines: [
        'ہر ڈرائیور کا، ایک رسک اسکور بنتا ہے۔',
        'یہ اسکور، حادثات کے ریکارڈ، اور تیز رفتاری کے الرٹس سے بنتا ہے۔',
        'کیمرہ انٹیگریشن فعال ہو، تو تھکاوٹ کے واقعات بھی شامل ہوتے ہیں۔',
        'اور ہر اسکور کے ساتھ، اس کی وجوہات صاف لکھی ہوتی ہیں۔',
      ],
      html: (K) => {
        const sc = (v, tone = '') => `<div style="display:flex;align-items:center;gap:10px"><b style="font-size:17px;color:#0b2a33;font-variant-numeric:tabular-nums;width:26px">${v}</b><div class="meter" style="flex:1"><i class="${tone}" data-grow="${v}%" data-gat="1.9" data-gdur="1.3"></i></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Driver risk', ur: 'ڈرائیور کا رسک اسکور' })}
        ${K.bullets([
          { in: 'c1+0.3', icon: 'alert', ur: 'حادثات کا ریکارڈ' },
          { in: 'c1+(e1-c1)*0.55', icon: 'speed', ur: 'تیز رفتاری کے الرٹس' },
          { in: 'c2+(e2-c2)*0.5', icon: 'eye', tone: 'a', ur: 'تھکاوٹ کے واقعات' },
          { in: 'c3+0.3', icon: 'doc', ur: 'وجوہات واضح' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 520, in: 0.5, title: 'Accident risk', active: 'Drivers', crumb: 'Nexus ERP · Safety',
          top: `<div class="tabs" style="margin-right:10px"><span class="on">Drivers</span><span>Routes</span></div>`,
          body: `<div class="card f1" data-class="pulse2:c3"><div class="card-h">Driver risk scores <small>Rule-based · contributing factors shown</small></div>
              ${K.table({ in: 1.2, step: 0.16,
                cols: [{ t: 'Driver', w: '104px' }, { t: 'Risk score', w: '176px' }, { t: 'Level', w: '92px' }, { t: 'Contributing factors', w: '1fr' }],
                rows: [
                  { c: ['<b>Asif</b>', sc(82, 'bad'), K.pill('High', 'bad'), '2 accidents · 9 overspeed · 3 fatigue'], dc: 'hl:c3' },
                  ['<b>Kashif</b>', sc(64, 'warn'), K.pill('Medium', 'warn'), '1 accident · 6 overspeed'],
                  ['<b>Imran</b>', sc(41, 'warn'), K.pill('Medium', 'warn'), '5 overspeed · 1 fatigue'],
                  ['<b>Bilal</b>', sc(22), K.pill('Low', 'ok'), '2 overspeed'],
                  ['<b>Adnan</b>', sc(12), K.pill('Low', 'ok'), '1 overspeed'],
                  ['<b>Usman</b>', sc(0), K.pill('Low', 'ok'), 'No incidents in this period'],
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 04 route risk + smart alert */
    {
      id: 'routes', title: 'ROUTE RISK & SMART ALERTS', chapter: 'Route risk — راستے کا اسکور', note: true,
      lines: [
        'راستوں کا بھی، اسکور بنتا ہے۔',
        'لمبا راستہ، پرانے واقعات، اور اس راستے پر تیز رفتاری، سب شمار ہوتے ہیں۔',
        'یوں ڈسپیچ سے پہلے، آپ جان لیتے ہیں کہ کون سا راستہ زیادہ احتیاط مانگتا ہے۔',
        'اور جب خطرہ زیادہ ہو، تو ایڈمن کو اسمارٹ الرٹ مل جاتا ہے۔',
      ],
      html: (K) => {
        const sc = (v, tone = '') => `<div style="display:flex;align-items:center;gap:10px"><b style="font-size:17px;color:#0b2a33;font-variant-numeric:tabular-nums;width:26px">${v}</b><div class="meter" style="flex:1"><i class="${tone}" data-grow="${v}%" data-gat="1.9" data-gdur="1.3"></i></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Route risk', ur: 'راستے کا اسکور' })}
        ${K.bullets([
          { in: 'c1+0.2', icon: 'route', ur: 'راستے کی لمبائی' },
          { in: 'c1+(e1-c1)*0.32', icon: 'alert', ur: 'پرانے واقعات' },
          { in: 'c1+(e1-c1)*0.6', icon: 'speed', ur: 'راستے پر تیز رفتاری' },
          { in: 'c3+0.3', icon: 'bell', tone: 'a', ur: 'اسمارٹ الرٹ' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 470, in: 0.5, title: 'Accident risk', active: 'Trips', crumb: 'Nexus ERP · Safety',
          top: `<div class="tabs" style="margin-right:10px"><span>Drivers</span><span class="on">Routes</span></div>`,
          body: `<div class="card f1" data-class="pulse2:c2:c3-0.2"><div class="card-h">Route risk scores <small>For dispatch planning</small></div>
              ${K.table({ in: 1.2, step: 0.16,
                cols: [{ t: 'Route', w: '1fr' }, { t: 'Distance', w: '96px' }, { t: 'Incidents', w: '92px' }, { t: 'Overspeed', w: '96px' }, { t: 'Risk score', w: '170px' }, { t: 'Level', w: '92px' }],
                rows: [
                  { c: ['<b>Lahore → Karachi</b>', '1,210 km', '4', '31', sc(78, 'bad'), K.pill('High', 'bad')], dc: 'hl:c3' },
                  ['<b>Lahore → Peshawar</b>', '520 km', '2', '14', sc(55, 'warn'), K.pill('Medium', 'warn')],
                  ['<b>Lahore → Multan</b>', '340 km', '1', '9', sc(38, 'warn'), K.pill('Medium', 'warn')],
                  ['<b>Lahore → Faisalabad</b>', '180 km', '0', '4', sc(16), K.pill('Low', 'ok')],
                  ['<b>City deliveries</b>', '45 km', '0', '2', sc(8), K.pill('Low', 'ok')],
                ] })}
            </div>` })}
        ${K.toast({ in: 'c3+0.4', fx: 'up', icon: 'bell', tone: 'bad', title: 'Smart Alert · High accident risk', text: 'Lahore → Karachi · score 78 · review before dispatch', time: 'now', style: 'left:990px;top:700px' })}`;
      },
    },
    /* ------------------------------------------------------------ 05 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'یہ کوئی بلیک باکس نہیں۔ واضح اصولوں پر بنا اسکور ہے۔',
        'حادثات، تیز رفتاری، تھکاوٹ، اور راستے کی مشکل، سب ایک جگہ۔',
        'تاکہ آپ، حادثے کے بعد نہیں، حادثے سے پہلے قدم اٹھائیں۔',
        'کیونکہ احتیاط، علاج سے بہتر ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'See who needs attention before an incident',
        cards: [
          { icon: 'alert', en: 'Accident History', ur: 'حادثات کا ریکارڈ', in: 'c1' },
          { icon: 'speed', en: 'Speed Violations', ur: 'تیز رفتاری', in: 'c1+(e1-c1)*0.25' },
          { icon: 'eye', en: 'Fatigue Signals', ur: 'تھکاوٹ', in: 'c1+(e1-c1)*0.45' },
          { icon: 'route', en: 'Route Difficulty', ur: 'راستے کی مشکل', in: 'c1+(e1-c1)*0.65' },
          { icon: 'bell', en: 'Smart Alerts', ur: 'بروقت اطلاع', in: 'c2' },
        ],
        chips: [
          { icon: 'gear', en: 'Rule-based', ur: 'واضح اصول', in: 'c0+(e0-c0)*0.55' },
          { icon: 'doc', en: 'Clear factors', ur: 'وجوہات واضح', in: 'c0+(e0-c0)*0.8' },
        ],
        closeUr: 'احتیاط، <span class="g">علاج سے بہتر</span> ہے', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 06 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'محفوظ ڈرائیور۔ محفوظ راستے۔ محفوظ فلیٹ۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'محفوظ ڈرائیور', in: 'c0' }, { ur: 'محفوظ راستے', in: 'c0+(e0-c0)*0.36' }, { ur: 'محفوظ فلیٹ', in: 'c0+(e0-c0)*0.68' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
