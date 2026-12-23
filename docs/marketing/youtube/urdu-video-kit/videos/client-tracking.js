/* SheikhGo Nexus — Shareable Client Tracking Links (Urdu).  Claims follow the public website copy
   (pages.clientTracking.*): tokenized public tracking URLs generated in ERP, no login and no app install for
   the customer, mobile-friendly /t/{token} page with ETA, driver and last known position, hard expiry, and
   ops can revoke or regenerate a link.  (The website says the ETA is traffic-adjusted where Google Routes is
   configured; the video just says "expected arrival time".)
   All trips, clients, drivers, links and times on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Client_Tracking_Links_Urdu',
  title: 'SheikhGo Nexus — Client Tracking Links (Urdu)',
  tag: 'CLIENT TRACKING',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'کلائنٹ خود دیکھے، گاڑی کہاں ہے | Shareable Client Tracking Links — SheikhGo Nexus (Urdu)',
    desc: `سامان راستے میں ہے اور کلائنٹ بار بار فون کر رہا ہے — گاڑی کہاں پہنچی؟ کب تک آئے گی؟

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus کے کلائنٹ ٹریکنگ لنک کیسے کام کرتے ہیں:
• ERP سے ہر ٹرپ کا ٹریکنگ لنک بنائیے اور کلائنٹ کو بھیج دیجیے
• کلائنٹ کو نہ ایپ انسٹال کرنی ہے، نہ لاگ ان کرنا ہے
• موبائل کے لیے بنا صفحہ — گاڑی کی آخری معلوم لوکیشن، ڈرائیور اور پہنچنے کا متوقع وقت
• محفوظ ٹوکن اور مقررہ وقت پر خود ختم ہونے والے لنک
• جب چاہیں لنک منسوخ کیجیے یا نیا بنائیے

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers shareable client tracking links: tokenized public tracking pages generated in the ERP, no login or app install for the customer, a mobile-friendly page with ETA, driver and last known position, link expiry, and revoke / regenerate.`,
    hashtags: '#SheikhGo #FleetManagement #GPSTracking #ShipmentTracking #CustomerExperience #Pakistan #Urdu #Logistics',
    tags: 'SheikhGo, SheikhGo Nexus, client tracking link, shipment tracking link, share live location customer, delivery tracking, vehicle tracking Pakistan, fleet management software Pakistan, logistics software, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'گاڑی کہاں پہنچی؟', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'آپ کا سامان، راستے میں ہے۔', pause: 0.5 },
        'اور کلائنٹ، بار بار فون کر رہا ہے۔',
        'گاڑی کہاں پہنچی؟ کب تک آئے گی؟',
        'ہر بار یہی سوال۔ اور ہر بار، وہی جواب۔',
      ],
      html: (K) => K.drive({
        seed: 12, speed: 1.0,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x2 sh">سامان <span class="g">راستے میں</span> ہے</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">کلائنٹ<br><span class="amb">بار بار فون</span> کر رہا ہے</div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">گاڑی کہاں پہنچی؟<br><span class="amb">کب تک آئے گی؟</span></div>' },
          { in: 'c3', html: '<div class="ur x2 sh">ہر بار یہی سوال<br><span class="g">ہر بار وہی جواب</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:664px;padding:22px 30px 22px" ${K.a('c0-0.4', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">INCOMING CALL · CLIENT</div>
              <div style="font-size:50px;font-weight:800;white-space:nowrap;line-height:1.18">Al-Noor Traders</div>
              <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">4th call today · order on Truck T-04</div></div>
            <div class="iconbox a" style="width:118px;height:118px;border-radius:32px;flex:none" ${K.a('c1', { fx: 'pop', dur: 0.5 })}>${K.ic('phone', 60, 1.8)}</div>
          </div>
          <div style="display:flex;gap:10px;margin-top:14px;height:42px">
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.2', { fx: 'pop', dur: 0.5 })}>${K.ic('pin', 20)}Where is it?</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+(e2-c2)*0.5', { fx: 'pop', dur: 0.5 })}>${K.ic('clock', 20)}When will it arrive?</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جس میں کلائنٹ، اپنی ڈیلیوری خود دیکھ سکتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Client Tracking Links', topicUr: 'کلائنٹ کے لیے لائیو ٹریکنگ لنک',
        icons: ['pin', 'phone', 'route', 'clock', 'user', 'lock', 'truck', 'msg'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 generate + share the link */
    {
      id: 'share', title: 'GENERATE & SHARE THE LINK', chapter: 'Share a link — لنک بنائیے، بھیج دیجیے', note: true,
      lines: [
        'ہر ٹرپ کے لیے، ایک ٹریکنگ لنک بنایا جا سکتا ہے۔',
        'آپ ای آر پی سے لنک بنائیے، اور کلائنٹ کو بھیج دیجیے۔',
        'کلائنٹ کو، نہ ایپ انسٹال کرنی ہے، نہ لاگ ان کرنا ہے۔',
      ],
      html: (K) => `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Share a link', ur: 'لنک بنائیے، بھیج دیجیے' })}
        ${K.bullets([
          { in: 'c0+0.4', icon: 'route', ur: 'ہر ٹرپ کا اپنا لنک' },
          { in: 'c1+(e1-c1)*0.5', icon: 'msg', ur: 'کلائنٹ کو بھیجیے' },
          { in: 'c2+0.3', icon: 'phone', ur: 'ایپ کی ضرورت نہیں' },
          { in: 'c2+(e2-c2)*0.55', icon: 'lock', ur: 'لاگ ان کی ضرورت نہیں' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 476, in: 0.5, title: 'Trip TR-2318', active: 'Trips', crumb: 'Nexus ERP · Trips',
          top: `<div style="margin-right:12px">${K.pill('In progress', 'ok')}</div>`,
          body: `<div class="row">
              <div class="card f1" ${K.a(0.9, { fx: 'up', dist: 24 })}><div class="card-h">Trip details</div>
                <div class="card-b"><div class="fgrid">
                  ${K.field('Client', 'Al-Noor Traders', 1.2)}
                  ${K.field('Route', 'Lahore → Faisalabad', 1.3)}
                  ${K.field('Vehicle', 'Truck T-04', 1.4)}
                  ${K.field('Driver', 'Bilal', 1.5)}
                </div></div></div>
              <div class="card f1" ${K.a(1.05, { fx: 'up', dist: 24 })} data-class="pulse2:c1:c2-0.2"><div class="card-h">Client tracking link <small>Public page · no login</small></div>
                <div class="card-b">
                  <div class="fld" data-class="hl:c1+1.2:c2"><label>Tracking link</label><div class="fv" style="position:relative"><span style="position:absolute;left:0;top:0;color:#a3b6bb;font-weight:500" ${K.a(1.2, { fx: 'fade', dur: 0.3, out: 'c1+1.2' })}>Not generated yet</span><span ${K.a('c1+1.2', { fx: 'fade', dur: 0.35 })}>sheikhgo.com/t/7Fk2…Qx9</span></div></div>
                  <div style="display:flex;gap:10px;align-items:center;margin-top:12px;height:30px">
                    <span ${K.a('c1+1.4', { fx: 'pop', dur: 0.4 })}>${K.pill('Active', 'ok')}</span>
                    <span style="font-size:14px;color:#637780;font-weight:600" ${K.a('c1+1.6', { fx: 'fade', dur: 0.4 })}>Expires in 24 hours</span></div>
                  <div style="display:flex;gap:10px;margin-top:12px">
                    <div class="btn" style="height:46px;flex:1" data-class="on:c1+0.5:c1+1.3">Generate link</div>
                    <div class="btn" style="height:46px;flex:1;background:#fff;border:1px solid #cfe0db;color:#0b2a33" ${K.a('c1+1.5', { fx: 'fade', dur: 0.4 })} data-class="on:e1-0.5:e1+0.3">${K.ic('msg', 18)}Copy &amp; share</div>
                  </div></div></div>
            </div>` })}
        ${K.toast({ in: 'e1-0.2', out: 'c2+(e2-c2)*0.7', fx: 'up', icon: 'msg', tone: 'ok', title: 'Link shared with the client', text: 'Al-Noor Traders · Trip TR-2318', time: 'now', style: 'left:1040px;top:704px' })}`,
    },
    /* ------------------------------------------------------------ 04 what the client sees */
    {
      id: 'page', title: 'WHAT THE CLIENT SEES', chapter: 'Tracking page — کلائنٹ کیا دیکھتا ہے', note: true, cam: false,
      lines: [
        'لنک کھولتے ہی، کلائنٹ کو گاڑی نقشے پر نظر آتی ہے۔',
        'ساتھ ہی، ڈرائیور کا نام، اور پہنچنے کا متوقع وقت۔',
        'یہ صفحہ موبائل کے لیے بنا ہے۔ کسی بھی فون پر کھل جاتا ہے۔',
      ],
      html: (K, sc) => {
        const D = sc.dur, L = 1340, pxs = (0.78 * L) / Math.max(1, D - 0.6), k = 44 / pxs;
        const row = (k2, v, at) => `<div class="fld" ${K.a(at, { fx: 'fade', dur: 0.4 })}><label>${k2}</label><div class="fv">${v}</div></div>`;
        return K.map({
          id: 'pagemap', seed: 29, names: [['Canal Road', 1100, 606], ['Ring Road', 1300, 852]],
          routes: [{ id: 'r1', pts: [[760, 300], [760, 560], [1640, 560], [1640, 760]] }],
          pins: [{ x: 1640, y: 846, icon: 'box', label: 'Al-Noor Traders', tone: 'g', in: 0.8 }],
          vehicles: [{ id: 'v1', route: 'r1', label: 'Truck T-04', linear: true, kmh: k, motion: [[0.6, 0.04], [+D.toFixed(2), 0.82]] }],
          overlay: `
            <div class="glass abs" style="left:66px;top:122px;width:500px;padding:20px 28px 10px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Tracking page</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>کلائنٹ خود دیکھے</div></div>
            ${K.phone({ x: 150, y: 330, in: 0.6, style: 'transform:scale(.79);transform-origin:0 0', icon: 'pin', title: 'Track your delivery', sub: 'sheikhgo.com/t/7Fk2…Qx9',
              body: `<div class="ph-note" ${K.a('c0+0.6', { fx: 'up', dist: 20 })}><div class="lic">${K.ic('truck', 22)}</div><div><b>On the way</b><span>Lahore → Faisalabad</span></div></div>
                ${row('Driver', 'Bilal', 'c1+0.4')}
                ${row('Vehicle', 'Truck T-04', 'c1+0.7')}
                ${row('Estimated arrival', '4:35 PM · about 25 min', 'c1+(e1-c1)*0.55')}
                ${row('Last update', '1 min ago', 'c1+(e1-c1)*0.8')}
                <div class="btn" style="margin-top:auto;background:#fff;border:1px solid #cfe0db;color:#0b2a33">${K.ic('pin', 18)}Open map</div>` })}
            <div class="glass abs" style="right:60px;top:132px;width:440px;padding:18px 26px 20px" ${K.a('c2-0.2', { fx: 'left', dist: 60 })}>
              <div class="kicker" style="font-size:17px">Mobile web page</div>
              <div style="display:flex;flex-wrap:wrap;gap:10px;margin-top:13px">
                <div class="chip g" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.2', { fx: 'pop', dur: 0.45 })}>${K.ic('phone', 20)}Any phone</div>
                <div class="chip g" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+(e2-c2)*0.5', { fx: 'pop', dur: 0.45 })}>${K.ic('check', 20)}No app install</div>
              </div></div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 05 expiry + revoke */
    {
      id: 'control', title: 'EXPIRY & REVOKE', chapter: 'Expiry & revoke — کنٹرول آپ کے پاس', note: true,
      lines: [
        'ہر لنک، محفوظ ٹوکن سے بنتا ہے۔',
        'اور مقررہ وقت پر، خود ختم ہو جاتا ہے۔',
        'ٹرپ بدل جائے، تو آپ لنک منسوخ کر کے، نیا بنا سکتے ہیں۔',
        'یعنی کنٹرول، ہمیشہ آپ کے پاس۔',
      ],
      html: (K) => {
        const R = 'c2+(e2-c2)*0.45';
        const btn = (t, extra = '') => `<span class="abtn" style="white-space:nowrap" ${extra}>${t}</span>`;
        const swapS = `<span class="swap"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: R })}>${K.pill('Active', 'ok')}</span><span ${K.a(R, { fx: 'fade', dur: 0.3 })}>${K.pill('Revoked', 'bad')}</span></span>`;
        const swapB = `<span class="swap"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: R })}>${btn('Revoke', `data-class="on:${R}-0.6:${R}"`)}</span><span ${K.a(R, { fx: 'fade', dur: 0.3 })}>${btn('Regenerate', `data-class="on:e2-0.5:e2+0.2"`)}</span></span>`;
        const dash = '<span style="color:#8aa0a6">—</span>';
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'You stay in control', ur: 'کنٹرول، آپ کے پاس' })}
        ${K.bullets([
          { in: 'c0+0.3', icon: 'lock', ur: 'محفوظ ٹوکن' },
          { in: 'c1+0.2', icon: 'clock', ur: 'مقررہ وقت پر ختم' },
          { in: 'c2+0.3', icon: 'x', tone: 'a', ur: 'جب چاہیں منسوخ' },
          { in: 'c2+(e2-c2)*0.7', icon: 'check', ur: 'نیا لنک بنائیے' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 500, in: 0.5, title: 'Client tracking links', active: 'Trips', crumb: 'Nexus ERP · Trips',
          body: `<div class="card f1" data-class="pulse2:c1:c2-0.2"><div class="card-h">Tracking links <small>Share only the link you generate in ERP</small></div>
              ${K.table({ in: 1.2, step: 0.16,
                cols: [{ t: 'Trip', w: '96px' }, { t: 'Client', w: '1fr' }, { t: 'Link', w: '216px' }, { t: 'Expires', w: '112px' }, { t: 'Status', w: '100px' }, { t: '', w: '116px' }],
                rows: [
                  { c: ['<b>TR-2318</b>', 'Al-Noor Traders', 'sheikhgo.com/t/7Fk2…Qx9', 'in 22 hours', swapS, swapB], dc: 'hl:c2' },
                  ['<b>TR-2316</b>', 'City Mart', 'sheikhgo.com/t/b93L…w2P', 'in 6 hours', K.pill('Active', 'ok'), btn('Revoke')],
                  ['<b>TR-2309</b>', 'Hassan Steel', 'sheikhgo.com/t/Zq47…mC1', 'Expired', K.pill('Expired', 'mut'), dash],
                  ['<b>TR-2301</b>', 'Green Valley', 'sheikhgo.com/t/k0Ve…8sN', 'Expired', K.pill('Expired', 'mut'), dash],
                  { c: ['<b>TR-2318</b>', 'Al-Noor Traders', 'sheikhgo.com/t/Rm81…Ta4', 'in 24 hours', K.pill('Active', 'ok'), btn('Revoke')], in: 'e2+0.2', dc: 'hl:e2+0.2', fx: 'up' },
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 06 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'ایک لنک۔ نہ ایپ، نہ لاگ ان۔',
        'گاڑی کی لوکیشن، ڈرائیور، اور پہنچنے کا وقت، کلائنٹ کے سامنے۔',
        'فون کالز کم۔ اور کلائنٹ کا اعتماد زیادہ۔',
        'کیونکہ باخبر کلائنٹ ہی، مطمئن کلائنٹ ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Customers follow shipments live',
        cards: [
          { icon: 'msg', en: 'One Link', ur: 'ایک لنک', in: 'c0' },
          { icon: 'phone', en: 'No App, No Login', ur: 'نہ ایپ، نہ لاگ ان', in: 'c0+(e0-c0)*0.4' },
          { icon: 'pin', en: 'Last Known Position', ur: 'گاڑی کی لوکیشن', in: 'c1' },
          { icon: 'clock', en: 'ETA & Driver', ur: 'ڈرائیور اور وقت', in: 'c1+(e1-c1)*0.45' },
          { icon: 'lock', en: 'Expiry & Revoke', ur: 'کنٹرول آپ کے پاس', in: 'c2' },
        ],
        chips: [
          { icon: 'phone', en: 'Fewer calls', ur: 'فون کالز کم', in: 'c2+0.2' },
          { icon: 'star', en: 'More trust', ur: 'اعتماد زیادہ', in: 'c2+(e2-c2)*0.55' },
        ],
        closeUr: 'باخبر کلائنٹ ہی، <span class="g">مطمئن کلائنٹ</span> ہے', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 07 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'ایک لنک۔ لائیو ٹریکنگ۔ مطمئن کلائنٹ۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'ایک لنک', in: 'c0' }, { ur: 'لائیو ٹریکنگ', in: 'c0+(e0-c0)*0.3' }, { ur: 'مطمئن کلائنٹ', in: 'c0+(e0-c0)*0.65' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
