/* SheikhGo Nexus — Driver Performance (Urdu).  Claims follow the public website copy
   (pages.driverPerformance.*, pages.driverRatings.*, pages.tripFeedback.*) and the real ERP / driver-app screens:
   safety score lowered by overspeed and harsh events from GPS alerts, fuel efficiency from distance vs logged
   fuel, on-time delivery from completed trips vs planned end time, adjustable score weights (default 40/30/30),
   driver rankings with "Reward eligible" / "Needs training", "My Performance" in the driver app, and 1-5 star
   client ratings for politeness, on-time delivery and vehicle condition.
   All drivers, vehicles, scores, trips and review texts on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_Driver_Performance_Urdu',
  title: 'SheikhGo Nexus — Driver Performance (Urdu)',
  tag: 'DRIVER PERFORMANCE',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'ڈرائیور کی کارکردگی، ڈیٹا کے ساتھ | Driver Performance & Safety Score — SheikhGo Nexus (Urdu)',
    desc: `آپ کی گاڑی سڑک پر ہے اور اسٹیئرنگ آپ کے ڈرائیور کے ہاتھ میں — وہ کتنی رفتار سے چلاتا ہے، کتنی بار اچانک بریک لگاتا ہے، اور ڈیلیوری وقت پر پہنچاتا ہے یا نہیں؟

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus ہر ڈرائیور کی کارکردگی اصل ڈیٹا سے کیسے ناپتا ہے:
• سیفٹی اسکور — اوور اسپیڈ اور سخت ڈرائیونگ کے GPS الرٹس سے
• فیول ایفیشنسی — طے شدہ فاصلے اور فیول لاگز سے
• وقت کی پابندی — مکمل ٹرپس بمقابلہ طے شدہ وقت
• اسکور کے وزن آپ کی مرضی سے
• ڈرائیور رینکنگ — انعام کے حق دار اور ٹریننگ کی نشاندہی
• ڈرائیور ایپ میں My Performance
• کلائنٹ کی 1 سے 5 اسٹار ریٹنگ

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers the driver safety score from GPS overspeed and harsh-event alerts, fuel efficiency, on-time delivery, adjustable score weights, driver rankings with reward and training flags, the driver app's My Performance screen, and post-trip client ratings.`,
    hashtags: '#SheikhGo #FleetManagement #DriverSafety #GPSTracking #Pakistan #Urdu #Logistics #Transport',
    tags: 'SheikhGo, SheikhGo Nexus, fleet management, driver performance, driver safety score, driver scorecard, overspeed alert, harsh braking, driver rating, fleet management software Pakistan, GPS tracking Pakistan, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook: who is driving, and how? */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'ڈرائیور سڑک پر کیسے چلاتا ہے؟', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'آپ کی گاڑی، اس وقت سڑک پر ہے۔', pause: 0.5 },
        'اور اسٹیئرنگ، آپ کے ڈرائیور کے ہاتھ میں ہے۔',
        'وہ کتنی رفتار سے چلا رہا ہے؟ کتنی بار اچانک بریک لگاتا ہے؟',
        'اور ڈیلیوری، وقت پر پہنچاتا ہے یا نہیں؟',
        'زیادہ تر مالکان کو یہ سب، تب پتا چلتا ہے، جب شکایت آتی ہے۔',
      ],
      html: (K) => K.drive({
        seed: 31, speed: 1.5,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x2 sh">گاڑی سڑک پر ہے…</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">اسٹیئرنگ<br><span class="g">ڈرائیور</span> کے ہاتھ میں</div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">کتنی رفتار؟<br><span class="amb">کتنی بریکیں؟</span></div>' },
          { in: 'c3', out: 'c4-0.25', html: '<div class="ur x2 sh">ڈیلیوری<br>وقت پر، یا <span class="amb">لیٹ؟</span></div>' },
          { in: 'c4', html: '<div class="ur x2 sh">پتا تب چلتا ہے…<br><span class="rd">جب شکایت آتی ہے</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:664px;padding:22px 30px 22px" ${K.a('c1-0.3', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">TRUCK T-01 · LIVE SPEED</div>
              <div style="font-size:62px;font-weight:800;font-variant-numeric:tabular-nums;white-space:nowrap;line-height:1.12"><span data-count="118" data-from="62" data-ce="io" data-cat="c1+0.4" data-cdur="c2-c1+1.6">62</span><span style="font-size:25px;font-weight:700;color:rgba(255,255,255,.66);margin-left:10px">km/h</span></div>
              <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">speed limit on this road · 80 km/h</div></div>
            <svg width="208" height="132" viewBox="0 0 260 165" style="flex:none">
              <path d="M25 135A105 105 0 0 1 130 30" fill="none" stroke="rgba(0,212,154,.6)" stroke-width="16" stroke-linecap="round"/>
              <path d="M130 30A105 105 0 0 1 235 135" fill="none" stroke="#ff6b6b" stroke-width="16" stroke-linecap="round"/>
              <text x="130" y="72" text-anchor="middle" font-size="21" font-weight="800" fill="rgba(255,255,255,.72)" font-family="Avenir Next">80</text>
              <text x="8" y="162" font-size="19" font-weight="800" fill="#7ff0cf" font-family="Avenir Next">0</text><text x="214" y="162" font-size="19" font-weight="800" fill="#ff8a8a" font-family="Avenir Next">160</text>
              <g style="transform-origin:130px 135px" data-rot="-20.2,42.8" data-rat="c1+0.4" data-rdur="c2-c1+1.6"><line x1="130" y1="135" x2="130" y2="50" stroke="#fff" stroke-width="6" stroke-linecap="round"/></g>
              <circle cx="130" cy="135" r="11" fill="#00d49a"/></svg>
          </div>
          <div style="display:flex;gap:10px;margin-top:14px;height:42px">
            <div class="chip r" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+1.2', { fx: 'pop', dur: 0.5 })}>${K.ic('speed', 20)}Overspeed</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+(e2-c2)*0.62', { fx: 'pop', dur: 0.5 })}>${K.ic('brake', 20)}Harsh braking</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c3+0.5', { fx: 'pop', dur: 0.5 })}>${K.ic('clock', 20)}Late delivery?</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو ہر ڈرائیور کی کارکردگی کو، اصل ڈیٹا سے ناپتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'Driver Performance', topicUr: 'ہر ڈرائیور کی کارکردگی، ایک نظر میں',
        icons: ['user', 'wheel', 'speed', 'shield', 'fuel', 'clock', 'star', 'trophy'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 safety: overspeed + harsh events on the map */
    {
      id: 'safety', title: 'SAFETY SCORE FROM GPS ALERTS', chapter: 'Safety score — سیفٹی اسکور', note: true, cam: false,
      lines: [
        'اسکور کا پہلا حصہ ہے، سیفٹی۔',
        'جی پی ایس ٹریکر، گاڑی کی رفتار پر مسلسل نظر رکھتا ہے۔',
        'رفتار حد سے بڑھے، یا ڈرائیونگ سخت ہو، تو الرٹ بن جاتا ہے۔',
        'اور یہی الرٹس، ڈرائیور کے سیفٹی اسکور کو کم کر دیتے ہیں۔',
      ],
      html: (K) => {
        const sign = (x, y) => `<g transform="translate(${x},${y})"><circle r="29" fill="#fff" stroke="#e03d3d" stroke-width="8"/><text y="9" text-anchor="middle" font-size="25" font-weight="800" fill="#16242a" font-family="Avenir Next, system-ui">80</text></g>`;
        return K.map({
          id: 'safemap', seed: 14,
          routes: [{ id: 'r1', pts: [[300, 960], [300, 860], [1220, 860], [1220, 560], [760, 560]] }],
          svg: sign(470, 922) + sign(940, 922),
          vehicles: [{ id: 'v1', route: 'r1', label: 'Truck T-01', linear: true, limit: 80, kmh: 0.59,
            motion: [[0.6, 0], ['c1', 0.0562], ['c2-0.5', 0.2955], ['c2+2.3', 0.573], ['c2+2.9', 0.5904], ['c3+1.5', 0.7416], ['end', 0.9309]] }],
          overlay: `
            <div class="glass abs" style="left:66px;top:128px;width:560px;padding:22px 30px 12px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Safety score</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>رفتار پر مسلسل نظر</div></div>
            ${K.toast({ in: 'c2+0.4', fx: 'right', icon: 'speed', tone: 'bad', title: 'Overspeed · 104 km/h', text: 'Truck T-01 · limit 80 km/h · Ring Road', time: 'now', style: 'left:66px;top:356px' })}
            ${K.toast({ in: 'c2+2.6', fx: 'right', icon: 'brake', tone: 'warn', title: 'Harsh braking', text: 'Truck T-01 · Ring Road junction', time: 'now', style: 'left:66px;top:468px' })}
            <div class="card" style="position:absolute;right:60px;top:132px;width:520px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c1+0.6', { fx: 'left', dist: 60 })}>
              <div style="display:flex;align-items:center;gap:13px;padding:18px 22px 12px"><div class="avt" style="width:46px;height:46px;font-size:16px">AD</div>
                <div><div style="font-size:19px;font-weight:800;color:#0b2a33">Adnan</div><div style="font-size:13.5px;color:#637780;font-weight:500">Driver · Truck T-01 · this month</div></div></div>
              <div class="lst" style="border-top:1px solid #edf5f2">
                <div class="li"><div class="lic bad">${K.ic('speed', 22)}</div><div><div class="lt">Overspeed alerts</div><div class="ls">GPS speed above the road limit</div></div>
                  <div class="lr"><b style="font-size:26px;font-weight:800;color:#cc3636;font-variant-numeric:tabular-nums"><span data-count="7" data-from="6" data-cat="c2+0.9" data-cdur="0.25">6</span></b></div></div>
                <div class="li"><div class="lic warn">${K.ic('brake', 22)}</div><div><div class="lt">Harsh events</div><div class="ls">Harsh braking and acceleration</div></div>
                  <div class="lr"><b style="font-size:26px;font-weight:800;color:#a86a00;font-variant-numeric:tabular-nums"><span data-count="4" data-from="3" data-cat="c2+3.1" data-cdur="0.25">3</span></b></div></div>
              </div>
              <div style="display:flex;align-items:center;gap:22px;padding:18px 22px 22px">
                <div style="position:relative;width:116px;height:116px;flex:none">${K.ring({ size: 116, sw: 12, frac: 0.72, color: '#f5a524', in: 'c3+0.3', dur: 1.4 })}
                  <div style="position:absolute;inset:0;display:flex;align-items:center;justify-content:center;font-size:36px;font-weight:800;color:#0b2a33;font-variant-numeric:tabular-nums"><span style="position:absolute;color:#b5c5c9" ${K.a('c1+0.6', { fx: 'fade', dur: 0.3, out: 'c3+0.2' })}>—</span><span ${K.a('c3+0.3', { fx: 'fade', dur: 0.3 })} data-count="72" data-cat="c3+0.3" data-cdur="1.4">0</span></div></div>
                <div><div style="font-size:13px;font-weight:700;letter-spacing:.07em;text-transform:uppercase;color:#637780">Safety score</div>
                  <div style="font-size:19px;font-weight:800;color:#0b2a33;margin-top:3px">Fleet average 84</div>
                  <div class="d wn" ${K.a('c3+1.6', { fx: 'pop', dur: 0.45 })}>12 points below the fleet</div></div>
              </div>
            </div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 04 fuel + on-time + weights */
    {
      id: 'scores', title: 'FUEL EFFICIENCY, ON-TIME & WEIGHTS', chapter: 'Fuel efficiency & on-time — فیول اور وقت کی پابندی', note: true,
      lines: [
        'دوسرا حصہ ہے، فیول ایفیشنسی۔',
        'طے شدہ فاصلے، اور فیول لاگز سے، ہر ڈرائیور کی ایوریج نکلتی ہے۔',
        'تیسرا حصہ ہے، وقت کی پابندی۔',
        'مکمل ہونے والے ٹرپس کا موازنہ، طے شدہ وقت سے کیا جاتا ہے۔',
        'اور آپ خود طے کرتے ہیں، کہ مجموعی اسکور میں، کس حصے کا وزن کتنا ہو۔',
      ],
      html: (K) => `
        ${K.head({ x: 96, y: 146, w: 590, in: 0.3, kicker: 'Score breakdown', ur: 'اسکور کے تین حصے' })}
        ${K.bullets([
          { in: 0.9, icon: 'shield', ur: 'سیفٹی' },
          { in: 'c0', icon: 'fuel', ur: 'فیول ایفیشنسی' },
          { in: 'c2', icon: 'clock', ur: 'وقت کی پابندی' },
          { in: 'c4', icon: 'gear', tone: 'a', ur: 'وزن، آپ کی مرضی سے' },
        ], { style: 'left:96px;top:410px;width:590px' })}
        ${K.win({ x: 760, y: 216, w: 1072, h: 486, in: 0.5, title: 'Driver Performance', active: 'Drivers', crumb: 'Nexus ERP · GPS',
          top: `<div class="pill mut" style="margin-right:8px">${K.ic('cal', 14)}This month</div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Safety Score', value: 84, unit: '/100', in: 1.0, tone: 'nt', delta: 'Fewer safety violations', attrs: 'data-class="hl:1.3:c0"' })}
              ${K.kpi({ label: 'Fuel Efficiency', value: 80, unit: '/100', in: 1.15, tone: 'nt', delta: 'Lower fuel consumption', attrs: 'data-class="hl:c0:c2"' })}
              ${K.kpi({ label: 'On-Time Performance', value: 83, unit: '/100', in: 1.3, tone: 'nt', delta: 'Better punctuality', attrs: 'data-class="hl:c2:c4"' })}
            </div>
            <div class="row">
              <div class="card f1" ${K.a(1.6, { fx: 'up', dist: 24 })} data-class="pulse2:c1:c2"><div class="card-h">Fuel efficiency · Adnan <small>Distance ÷ logged fuel</small></div>
                <div class="card-b" style="display:flex;align-items:center;gap:6px;padding-top:10px">
                  <div class="stat"><b>4,820 km</b><span>Trip distance</span></div><div class="op">÷</div>
                  <div class="stat"><b>612 L</b><span>Fuel logged</span></div><div class="op">=</div>
                  <div class="stat g" ${K.a('c1+1.5', { fx: 'pop', dur: 0.5 })}><b>7.9 km/L</b><span>Average</span></div></div></div>
              <div class="card f1" ${K.a(1.75, { fx: 'up', dist: 24 })} data-class="pulse2:c3:c4"><div class="card-h">On-time delivery · Adnan <small>Trips vs planned end time</small></div>
                <div class="card-b" style="display:flex;align-items:center;gap:6px;padding-top:10px">
                  <div class="stat"><b>36 / 42</b><span>Trips on time</span></div><div class="op">=</div>
                  <div class="stat g" ${K.a('c3+1.5', { fx: 'pop', dur: 0.5 })}><b>86%</b><span>On-time</span></div>
                  <div style="flex:1.2"><div class="meter" style="height:12px;border-radius:6px"><i style="border-radius:6px" data-grow="86%" data-gat="c3+1.5" data-gdur="1.2"></i></div></div></div></div>
            </div>
            <div class="card" ${K.a(1.9, { fx: 'up', dist: 24 })} data-class="pulse2:c4"><div class="card-h">Score Weights <small>Overall = weighted Safety + Fuel + On-time</small></div>
              <div class="card-b" style="display:flex;gap:12px">
                <div class="wt">${K.ic('shield', 20)}Safety<div class="stp"><span>−</span><b><span data-count="45" data-from="40" data-suf="%" data-cat="c4+2.0" data-cdur="0.5">40%</span></b><span>+</span></div></div>
                <div class="wt">${K.ic('fuel', 20)}Fuel<div class="stp"><span>−</span><b><span data-count="25" data-from="30" data-suf="%" data-cat="c4+3.0" data-cdur="0.5">30%</span></b><span>+</span></div></div>
                <div class="wt">${K.ic('clock', 20)}On-time<div class="stp"><span>−</span><b>30%</b><span>+</span></div></div>
              </div></div>` })}`,
    },
    /* ------------------------------------------------------------ 05 rankings + driver app */
    {
      id: 'ranking', title: 'DRIVER RANKINGS & DRIVER APP', chapter: 'Driver rankings — رینکنگ، انعام اور ٹریننگ', note: true,
      lines: [
        'نتیجہ؟ ڈرائیورز کی ایک صاف رینکنگ۔',
        'سب سے اوپر والے ڈرائیور، انعام کے حق دار۔',
        'اور جہاں اسکور کم ہو، وہاں ٹریننگ کی نشاندہی۔',
        'ڈرائیور خود بھی، اپنی موبائل ایپ میں، اپنا اسکور دیکھ سکتا ہے۔',
      ],
      html: (K) => {
        const rk = (n) => `<span class="rk ${n <= 3 ? 'g' + n : ''}">${n}</span>`;
        const drv = (ini, name) => `<div style="display:flex;align-items:center;gap:10px"><div class="avt">${ini}</div><b>${name}</b></div>`;
        const sc = (v, tone = '') => `<div class="sc">${v}<div class="meter"><i class="${tone}" data-grow="${v}%" data-gat="1.9" data-gdur="1.3"></i></div></div>`;
        const tr = (n) => (n > 0 ? `<span class="tu">▲ +${n}</span>` : n < 0 ? `<span class="td">▼ ${n}</span>` : '<span class="tn">—</span>');
        const flag = (t, tone, icon, at) => `<span class="pill ${tone}" ${K.a(at, { fx: 'pop', dur: 0.45 })}>${K.ic(icon, 13, 2.6)}${t}</span>`;
        const bar = (label, v, at) => `<div class="fld" ${K.a(at, { fx: 'fade', dur: 0.4 })}><label>${label}</label><div style="display:flex;align-items:center;gap:10px;margin-top:3px"><div class="meter" style="flex:1"><i data-grow="${v}%" data-gat="${at}+0.1" data-gdur="1.1"></i></div><b style="font-size:17px;color:#0b2a33;font-variant-numeric:tabular-nums">${v}</b></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 500, in: 0.3, kicker: 'Driver rankings', ur: 'ڈرائیورز کی رینکنگ', urClass: 'x4' })}
        ${K.bullets([
          { in: 'c1', out: 'c3-0.6', icon: 'trophy', ur: 'انعام کے حق دار' },
          { in: 'c2', out: 'c3-0.6', icon: 'alert', tone: 'a', ur: 'ٹریننگ کی نشاندہی' },
        ], { style: 'left:96px;top:410px;width:500px' })}
        ${K.phone({ x: 180, y: 296, in: 'c3-0.3', style: 'transform:scale(.84);transform-origin:0 0', icon: 'trophy', title: 'My Performance',
          body: `<div class="fld" style="display:flex;align-items:center;gap:14px" ${K.a('c3+0.2', { fx: 'fade', dur: 0.4 })}>
              <div style="position:relative;width:92px;height:92px;flex:none">${K.ring({ size: 92, sw: 10, frac: 0.94, in: 'c3+0.4', dur: 1.3 })}
                <div style="position:absolute;inset:0;display:flex;align-items:center;justify-content:center;font-size:29px;font-weight:800;color:#0b2a33"><span data-count="94" data-cat="c3+0.4" data-cdur="1.3">0</span></div></div>
              <div><label>Overall score</label><div class="fv">Rank #1 <span style="font-size:13px;color:#637780;font-weight:600">of 18</span></div></div></div>
            ${bar('Safety', 96, 'c3+0.7')}
            ${bar('Fuel efficiency', 91, 'c3+0.9')}
            ${bar('On-time delivery', 95, 'c3+1.1')}
            <div class="ph-note" ${K.a('c3+2.2', { fx: 'up', dist: 20 })}><div class="lic">${K.ic('trophy', 22)}</div><div><b>Reward eligible</b><span>Top performer this month</span></div></div>` })}
        ${K.win({ x: 640, y: 168, w: 1192, h: 606, in: 0.5, title: 'Driver Performance', active: 'Drivers', crumb: 'Nexus ERP · GPS',
          top: `<div class="pill mut" style="margin-right:8px">${K.ic('cal', 14)}This month</div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Average Driver Score', value: 83, unit: '/100', in: 1.0 })}
              ${K.kpi({ label: 'Drivers Evaluated', value: 18, in: 1.15 })}
              ${K.kpi({ label: 'Trips · this month', value: 412, in: 1.3 })}
            </div>
            <div class="card f1"><div class="card-h">Driver Rankings <small>Overall = weighted Safety + Fuel + On-time</small></div>
              ${K.table({ in: 1.6, step: 0.13,
                cols: [{ t: '#', w: '40px' }, { t: 'Driver', w: '1fr' }, { t: 'Overall Score', w: '132px' }, { t: 'Safety', w: '62px' }, { t: 'Fuel', w: '54px' }, { t: 'On-time', w: '70px' }, { t: 'Trips', w: '54px' }, { t: 'Trend', w: '64px' }, { t: '', w: '150px' }],
                rows: [
                  { c: [rk(1), drv('IM', 'Imran'), sc(94), 96, 91, 95, 48, tr(3), flag('Reward eligible', 'ok', 'trophy', 'c1+0.3')], dc: 'hl:c1:c2-0.2' },
                  { c: [rk(2), drv('BL', 'Bilal'), sc(91), 93, 88, 92, 44, tr(1), flag('Reward eligible', 'ok', 'trophy', 'c1+0.8')], dc: 'hl:c1+0.5:c2-0.2' },
                  [rk(3), drv('KS', 'Kashif'), sc(86), 90, 82, 85, 39, tr(0), ''],
                  [rk(4), drv('US', 'Usman'), sc(81), 84, 77, 82, 41, tr(2), ''],
                  [rk(5), drv('AD', 'Adnan'), sc(78, 'warn'), '<b style="color:#a86a00">72</b>', 79, 86, 42, tr(-2), ''],
                  { c: [rk(6), drv('ZH', 'Zahid'), sc(57, 'bad'), '<b style="color:#cc3636">52</b>', 64, 58, 36, tr(-5), flag('Needs training', 'bad', 'alert', 'c2+0.3')], dc: 'wr:c2:c3-0.2' },
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 06 client ratings */
    {
      id: 'ratings', title: 'CLIENT RATINGS', chapter: 'Client ratings — کلائنٹ کی ریٹنگ', note: true,
      lines: [
        'اور ایک رائے، آپ کے کلائنٹ کی بھی ہے۔',
        'ٹرپ مکمل ہونے کے بعد، کلائنٹ، ڈرائیور کو ریٹنگ دے سکتا ہے۔',
        'اخلاق، وقت کی پابندی، اور گاڑی کی حالت۔ ایک سے پانچ ستاروں تک۔',
        'اور اوسط ریٹنگ، ڈرائیور کے پروفائل پر نظر آتی ہے۔',
      ],
      html: (K) => {
        const SP = 'M12 2.6l2.9 5.9 6.5.9-4.7 4.6 1.1 6.5L12 17.4l-5.8 3.1 1.1-6.5L2.6 9.4l6.5-.9z';
        const star = (on, at, sz) => `<div class="st" style="width:${sz}px;height:${sz}px"><svg width="${sz}" height="${sz}" viewBox="0 0 24 24"><path d="${SP}" fill="#dbe6e3"/></svg>${on ? `<svg width="${sz}" height="${sz}" viewBox="0 0 24 24" ${at != null ? K.a(at, { fx: 'pop', dur: 0.35 }) : ''}><path d="${SP}" fill="#f5a524"/></svg>` : ''}</div>`;
        const stars = (n, at, sz = 30) => `<div class="strs" style="gap:${sz > 24 ? 5 : 2}px">${[1, 2, 3, 4, 5].map((i) => star(i <= n, at != null ? `${at}+${((i - 1) * 0.14).toFixed(2)}` : null, sz)).join('')}</div>`;
        const rate = (label, n, at) => `<div class="fld" ${K.a('c1+0.5', { fx: 'fade', dur: 0.4 })}><label>${label}</label><div style="margin-top:6px">${stars(n, at)}</div></div>`;
        const fb = (n, text, sub, extra = '') => `<div class="li" ${extra}><div style="flex:none">${stars(n, null, 18)}</div><div><div class="lt">${text}</div><div class="ls">${sub}</div></div></div>`;
        return `
        ${K.head({ x: 96, y: 146, w: 590, in: 0.3, kicker: 'Client ratings', ur: 'کلائنٹ کی رائے' })}
        ${K.phone({ x: 250, y: 316, in: 'c1-0.3', style: 'transform:scale(.8);transform-origin:0 0', icon: 'star', title: 'Rate your trip', sub: 'Driver: Imran',
          body: `<div class="fld" ${K.a('c1+0.3', { fx: 'fade', dur: 0.4 })}><label>Completed trip</label><div class="fv" style="font-size:18px">Lahore – Islamabad</div></div>
            ${rate('Politeness', 5, 'c2')}
            ${rate('On-time delivery', 5, 'c2+(e2-c2)*0.22')}
            ${rate('Vehicle condition', 5, 'c2+(e2-c2)*0.42')}
            <div class="btn" ${K.a('c1+0.7', { fx: 'fade', dur: 0.4 })}>Submit feedback</div>
            <div class="ph-note" ${K.a('c3-0.5', { fx: 'up', dist: 20 })}><div class="lic">${K.ic('check', 22)}</div><div><b>Thank you</b><span>Your rating was submitted</span></div></div>` })}
        ${K.win({ x: 760, y: 180, w: 1072, h: 622, in: 0.5, title: 'Driver profile', active: 'Drivers', crumb: 'Nexus ERP · Drivers',
          body: `<div class="row">
              <div class="card" style="width:270px;flex:none;padding:18px 20px 16px;text-align:center" ${K.a(1.0, { fx: 'up', dist: 24 })}>
                <div class="avt" style="width:60px;height:60px;font-size:21px;margin:0 auto">IM</div>
                <div style="font-size:20px;font-weight:800;color:#0b2a33;margin-top:8px">Imran</div>
                <div style="font-size:13px;color:#637780;font-weight:500">Driver · Corolla C-12</div>
                <div style="font-size:52px;font-weight:800;color:#0b2a33;line-height:1.15;margin-top:6px;font-variant-numeric:tabular-nums">4.8</div>
                <div style="display:flex;justify-content:center;margin-top:2px">${stars(5, null, 24)}</div>
                <div style="font-size:13.5px;color:#637780;font-weight:700;margin-top:8px"><span data-count="127" data-from="126" data-cat="c3+0.6" data-cdur="0.25">126</span> client reviews</div>
              </div>
              <div class="card f1" ${K.a(1.15, { fx: 'up', dist: 24 })}><div class="card-h">Average by category <small>1–5 stars after each completed trip</small></div>
                <div class="card-b" style="padding-top:14px">${K.hbars({ in: 1.5, max: 5, dec: 1, unit: ' ★', rows: [{ label: 'Politeness', value: 4.9 }, { label: 'On-time delivery', value: 4.7 }, { label: 'Vehicle condition', value: 4.8 }] })}</div></div>
            </div>
            <div class="card f1" ${K.a(1.3, { fx: 'up', dist: 24 })}><div class="card-h">Recent client feedback <small>Shown on the driver profile</small></div>
              <div class="lst">
                <div style="overflow:hidden;height:0;background:#e8fbf4;box-shadow:inset 3px 0 0 #00d49a" data-grow="63px" data-gp="height" data-gat="c3" data-gdur="0.5">${fb(5, 'Polite driver, reached on time, clean car.', 'Lahore – Islamabad · just now')}</div>
                ${fb(5, 'Very professional and careful on the road.', 'Airport pickup · yesterday')}
                ${fb(4, 'Good trip, a little late at pickup.', 'City tour · 2 days ago')}
              </div></div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 07 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'سیفٹی، فیول، اور وقت کی پابندی سے لے کر، کلائنٹ کی ریٹنگ تک،',
        'شیخ گو نیکسس، ہر ڈرائیور کی کارکردگی کو، اندازوں سے نکال کر، ڈیٹا پر لے آتا ہے۔',
        'اچھے ڈرائیور کی حوصلہ افزائی، اور کمزور حصوں پر بروقت توجہ۔',
        'کیونکہ آپ کا ڈرائیور ہی، سڑک پر آپ کی کمپنی کا چہرہ ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Every driver, measured by real data',
        cards: [
          { icon: 'shield', en: 'Safety Score', ur: 'رفتار اور ڈرائیونگ', in: 'c0' },
          { icon: 'fuel', en: 'Fuel Efficiency', ur: 'فی لیٹر کلومیٹر', in: 'c0+(e0-c0)*0.3' },
          { icon: 'clock', en: 'On-time Delivery', ur: 'وقت کی پابندی', in: 'c0+(e0-c0)*0.55' },
          { icon: 'trophy', en: 'Driver Rankings', ur: 'انعام اور ٹریننگ', in: 'c1+0.4' },
          { icon: 'star', en: 'Client Ratings', ur: 'کلائنٹ کی رائے', in: 'c0+(e0-c0)*0.82' },
        ],
        chips: [
          { icon: 'trophy', en: 'Reward', ur: 'حوصلہ افزائی', in: 'c2' },
          { icon: 'up', en: 'Coach', ur: 'بروقت توجہ', in: 'c2+(e2-c2)*0.55' },
        ],
        closeUr: 'آپ کا ڈرائیور، سڑک پر <span class="g">آپ کی کمپنی کا چہرہ</span>', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 08 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'محفوظ ڈرائیونگ۔ بہتر ایوریج۔ وقت کی پابندی۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'محفوظ ڈرائیونگ', in: 'c0' }, { ur: 'بہتر ایوریج', in: 'c0+(e0-c0)*0.38' }, { ur: 'وقت کی پابندی', in: 'c0+(e0-c0)*0.70' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
