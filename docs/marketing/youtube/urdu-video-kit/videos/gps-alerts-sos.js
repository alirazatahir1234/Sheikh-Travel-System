/* SheikhGo Nexus — GPS Alerts & Driver SOS (Urdu).  Claims follow the public website copy (pages.gpsAlerts.*)
   and the real ERP / driver-app screens: alert types (Speed Exceeded, Geofence Enter/Exit, Offline, Ignition
   On/Off, Low Battery, Power Cut, Fuel Station Stop, SOS), the GPS Alerts page (Critical Open / SOS Open /
   Unread / Today, Open → Acknowledged → Resolved), Alert Rules (speed limit, geofence enter/exit), per-type
   notification preferences (In-app, Push, Email), and SOS auto-dispatch (driver taps SOS, admin and fleet
   managers are alerted with live GPS speed and recent route, the nearest verified team is auto-assigned or the
   fastest responder is suggested, regional towing / tyre / medical partners).
   Channels follow the website sentence "app, dashboard, email or SMS".
   All vehicles, drivers, places, times and event numbers on screen are made-up sample data. */
var VIDEO = {
  file: 'SheikhGo_Nexus_GPS_Alerts_SOS_Urdu',
  title: 'SheikhGo Nexus — GPS Alerts & Driver SOS (Urdu)',
  tag: 'GPS ALERTS & SOS',
  voice: 'ur-PK-AsadNeural',
  thumb: { scene: 'intro', at: 99 },
  youtube: {
    title: 'گاڑی کو کچھ ہو، تو فوراً پتا چلے | GPS Alerts & Driver SOS — SheikhGo Nexus (Urdu)',
    desc: `رات کے دو بجے ہیں، آپ سو رہے ہیں، اور آپ کی گاڑی شہر سے باہر سڑک پر ہے۔ اگر اس وقت کچھ ہو جائے، تو آپ کو کب پتا چلے گا — صبح، یا اسی لمحے؟

اس ویڈیو میں دیکھیے کہ SheikhGo Nexus کے GPS الرٹس اور ڈرائیور SOS کیسے کام کرتے ہیں:
• رفتار حد سے بڑھنے پر الرٹ
• گاڑی کے زون (جیو فینس) سے نکلنے یا داخل ہونے پر الرٹ
• ٹریکر کی بجلی کٹنے، ڈیوائس آف لائن، اگنیشن، بیٹری اور فیول اسٹیشن پر رکنے کے الرٹس
• الرٹس موبائل ایپ، ڈیش بورڈ، ای میل یا SMS پر
• الرٹ کے اصول اور اطلاع کا ذریعہ آپ کی مرضی سے
• ڈرائیور ایپ میں ایک بٹن — SOS: ایڈمن اور فلیٹ مینیجرز کو فوری اطلاع، لائیو لوکیشن، رفتار اور حالیہ راستے کے ساتھ
• قریب ترین تصدیق شدہ ٹیم خودکار طور پر مقرر، ساتھ ٹوئنگ، ٹائر اور میڈیکل پارٹنرز

SheikhGo Nexus is a fleet management and GPS tracking platform. This Urdu walkthrough covers real-time GPS alerts (speeding, geofence exit, tracker power cut, device offline, ignition, low battery, fuel station stop), the alert centre, alert rules and notification preferences, and one-tap driver SOS with auto-dispatch to the nearest verified team.`,
    hashtags: '#SheikhGo #FleetManagement #GPSTracking #GPSAlerts #VehicleSecurity #Pakistan #Urdu #Logistics',
    tags: 'SheikhGo, SheikhGo Nexus, GPS alerts, overspeed alert, geofence alert, tracker power cut alert, driver SOS, panic button, vehicle tracking Pakistan, fleet management software Pakistan, GPS tracker alerts, Urdu',
  },
  scenes: [
    /* ------------------------------------------------------------ 01 hook: 2 AM, would you know? */
    {
      id: 'hook', title: 'THE HOOK', chapter: 'کچھ ہو جائے تو کب پتا چلے گا؟', lead: 1.3, gap: 0.5,
      lines: [
        { say: 'رات کے دو بجے ہیں۔ آپ سو رہے ہیں۔', pause: 0.5 },
        'اور آپ کی گاڑی، شہر سے باہر، سنسان سڑک پر ہے۔',
        'اگر اس وقت کچھ ہو جائے، تو آپ کو کب پتا چلے گا؟',
        'صبح؟ یا اسی لمحے؟',
      ],
      html: (K) => K.drive({
        seed: 47, speed: 1.05,
        headlines: [
          { in: 'c0', out: 'c1-0.25', html: '<div class="ur x2 sh">رات کے <span class="g">دو بجے</span>…</div>' },
          { in: 'c1', out: 'c2-0.25', html: '<div class="ur x2 sh">گاڑی، شہر سے باہر<br><span class="amb">سنسان سڑک پر</span></div>' },
          { in: 'c2', out: 'c3-0.25', html: '<div class="ur x2 sh">کچھ ہو جائے تو<br><span class="amb">کب پتا چلے گا؟</span></div>' },
          { in: 'c3', html: '<div class="ur x2 sh">صبح؟<br>یا <span class="g">اسی لمحے؟</span></div>' },
        ],
        widget: `<div class="glass abs" style="left:104px;top:162px;width:664px;padding:22px 30px 22px" ${K.a('c0-0.4', { fx: 'right', dist: 50 })}>
          <div style="display:flex;align-items:center;justify-content:space-between;gap:10px">
            <div><div style="font-size:15px;font-weight:700;letter-spacing:.2em;color:rgba(255,255,255,.6)">TRUCK T-04 · ON THE HIGHWAY</div>
              <div style="font-size:62px;font-weight:800;font-variant-numeric:tabular-nums;white-space:nowrap;line-height:1.12">02:14<span style="font-size:25px;font-weight:700;color:rgba(255,255,255,.66);margin-left:10px">AM</span></div>
              <div style="font-size:17px;color:rgba(255,255,255,.66);font-weight:600">Last call from the driver · 11:40 PM</div></div>
            <div style="position:relative;width:118px;height:118px;flex:none">
              <div class="iconbox" style="position:absolute;inset:0;border-radius:32px;background:rgba(255,255,255,.07);color:rgba(255,255,255,.5);box-shadow:inset 0 0 0 1px rgba(255,255,255,.16)" ${K.a('c0-0.4', { fx: 'fade', dur: 0.3, out: 'c3+(e3-c3)*0.5' })}>${K.ic('belloff', 60, 1.8)}</div>
              <div class="iconbox" style="position:absolute;inset:0;border-radius:32px" ${K.a('c3+(e3-c3)*0.5', { fx: 'pop', dur: 0.5 })}>${K.ic('bell', 60, 1.8)}</div></div>
          </div>
          <div style="display:flex;gap:10px;margin-top:14px;height:42px">
            <div class="chip r" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.3', { fx: 'pop', dur: 0.5 })}>${K.ic('speed', 20)}Speeding?</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+0.9', { fx: 'pop', dur: 0.5 })}>${K.ic('route', 20)}Left the route?</div>
            <div class="chip a" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a('c2+1.5', { fx: 'pop', dur: 0.5 })}>${K.ic('battery', 20)}Tracker unplugged?</div>
          </div></div>`,
      }),
    },
    /* ------------------------------------------------------------ 02 intro */
    {
      id: 'intro', title: 'INTRODUCING THE PLATFORM', chapter: 'SheikhGo Nexus', chrome: false, tail: 1.3,
      lines: [
        'پیش ہے، شیخ گو نیکسس۔',
        'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا ایک مکمل پلیٹ فارم۔',
        'جو چوبیس گھنٹے، آپ کی گاڑیوں پر نظر رکھتا ہے۔',
      ],
      html: (K) => K.intro({
        ur: 'فلیٹ مینجمنٹ اور جی پی ایس ٹریکنگ کا مکمل پلیٹ فارم',
        topicEn: 'GPS Alerts & SOS', topicUr: 'ہر اہم واقعے کی فوری اطلاع',
        icons: ['bell', 'speed', 'pin', 'signal', 'battery', 'key', 'fuel', 'sos'].map((name, i) => ({ name, in: `c1+${(i * 0.14).toFixed(2)}` })),
      }),
    },
    /* ------------------------------------------------------------ 03 alerts on the live map */
    {
      id: 'alerts', title: 'REAL-TIME GPS ALERTS', chapter: 'GPS alerts — رفتار، زون اور ڈیوائس', note: true, cam: false,
      lines: [
        'رفتار حد سے بڑھے، تو الرٹ۔',
        'گاڑی اپنے زون سے باہر نکلے، تو الرٹ۔',
        'ٹریکر کی بجلی کٹے، یا ڈیوائس آف لائن ہو، تو بھی الرٹ۔',
        'اگنیشن، بیٹری، اور فیول اسٹیشن پر رکنے تک، ہر اہم واقعہ آپ کے سامنے۔',
      ],
      html: (K, sc) => {
        const c = sc.cues, D = sc.dur;
        // piecewise-constant speeds (km/h on screen) -> route fractions, so the read-outs match the story
        const track = (L, k, t0, segs) => { const keys = [[t0, 0]]; let x = 0, t = t0; for (const [t1, kmh] of segs) { x = Math.min(L, x + Math.max(0, t1 - t) * (kmh / k)); t = t1; keys.push([+t1.toFixed(3), +(x / L).toFixed(4)]); } return { keys, x }; };
        const L1 = 1560, k1 = 0.59, a1 = track(L1, k1, 0.4, [[c[0], 56], [c[0] + 0.9, 80], [c[1] - 0.2, 96], [c[1] + 0.9, 70]]);
        const cruise = Math.min(45, ((L1 - a1.x) * k1) / Math.max(1, D + 1.2 - (c[1] + 0.9)));
        const v1 = track(L1, k1, 0.4, [[c[0], 56], [c[0] + 0.9, 80], [c[1] - 0.2, 96], [c[1] + 0.9, 70], [D + 1.2, cruise]]).keys;
        const L2 = 660, k2 = 0.3, tA = c[1] - 0.3, xA = (tA - 0.3) * (7 / k2), tExit = tA + (222 - xA) / (38 / k2);
        const v2 = track(L2, k2, 0.3, [[tA, 7], [c[1] + 2.0, 38], [c[1] + 5.0, 22], [D, 0]]).keys;
        const sign = (x, y) => `<g transform="translate(${x},${y})"><circle r="29" fill="#fff" stroke="#e03d3d" stroke-width="8"/><text y="9" text-anchor="middle" font-size="25" font-weight="800" fill="#16242a" font-family="Avenir Next, system-ui">80</text></g>`;
        const chip = (icon, t, at) => `<div class="chip g" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a(at, { fx: 'pop', dur: 0.45 })}>${K.ic(icon, 20)}${t}</div>`;
        return K.map({
          id: 'alertmap', seed: 23,
          routes: [{ id: 'r1', pts: [[40, 860], [1600, 860]] }, { id: 'r2', pts: [[900, 560], [1560, 560]] }, { id: 'r3', pts: [[1640, 700], [1640, 701]] }],
          zones: [{ x: 990, y: 470, r: 160, in: 0.6 }],
          pins: [{ x: 990, y: 452, icon: 'box', label: 'Warehouse Zone', tone: 'g', in: 0.8 }],
          svg: sign(520, 922) + sign(1100, 922),
          vehicles: [
            { id: 'v1', route: 'r1', label: 'Truck T-01', linear: true, limit: 80, kmh: k1, motion: v1 },
            { id: 'v2', route: 'r2', label: 'Truck T-04', linear: true, kmh: k2, motion: v2, cls: `out:${tExit.toFixed(2)}` },
            { id: 'v3', route: 'r3', label: 'Van V-07', trail: false, stopText: 'Parked', motion: [[0, 0], ['end', 0]], cls: 'off:c2+0.9', text: [['c2+0.9', 'Power cut'], ['c2+(e2-c2)*0.62', 'Offline']] },
          ],
          overlay: `
            <div class="glass abs" style="left:66px;top:128px;width:560px;padding:22px 30px 12px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>GPS Alerts</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>ہر واقعے کی فوری اطلاع</div></div>
            ${K.toast({ in: 'c0+1.3', fx: 'right', icon: 'speed', tone: 'bad', title: 'Speed Exceeded · 96 km/h', text: 'Truck T-01 · limit 80 km/h · Ring Road', time: 'now', style: 'left:66px;top:356px' })}
            ${K.toast({ in: +(tExit + 0.15).toFixed(2), fx: 'right', icon: 'pin', tone: 'warn', title: 'Geofence Exit · Warehouse Zone', text: 'Truck T-04 · Canal Road', time: 'now', style: 'left:66px;top:468px' })}
            ${K.toast({ in: 'c2+1.1', fx: 'right', icon: 'battery', tone: 'bad', title: 'Power Cut · Van V-07', text: 'Tracker power disconnected', time: 'now', style: 'left:66px;top:580px' })}
            <div class="glass abs" style="right:60px;top:132px;width:500px;padding:20px 26px 22px" ${K.a('c3-0.2', { fx: 'left', dist: 60 })}>
              <div class="kicker" style="font-size:17px">More alert types</div>
              <div style="display:flex;flex-wrap:wrap;gap:10px;margin-top:14px">
                ${chip('key', 'Ignition On', 'c3+0.15')}${chip('key', 'Ignition Off', 'c3+0.4')}
                ${chip('battery', 'Low Battery', 'c3+(e3-c3)*0.24')}${chip('signal', 'Offline', 'c3+(e3-c3)*0.24+0.25')}
                ${chip('fuel', 'Fuel Station Stop', 'c3+(e3-c3)*0.42')}
              </div></div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 04 alert centre + channels */
    {
      id: 'centre', title: 'ALERT CENTRE & CHANNELS', chapter: 'Alert centre — ایپ، ڈیش بورڈ، ای میل، ایس ایم ایس', note: true,
      lines: [
        'ہر الرٹ، فوراً آپ تک پہنچتا ہے۔',
        'موبائل ایپ، ڈیش بورڈ، ای میل، یا ایس ایم ایس پر۔',
        'ہر الرٹ کے ساتھ، گاڑی، ڈرائیور، اور وقت درج ہوتا ہے۔',
        'آپ الرٹ کو دیکھ کر، اس کی تصدیق کریں، اور مسئلہ حل ہونے پر، اسے بند کر دیں۔',
      ],
      html: (K) => {
        const al = (icon, tone, name, sev, sevTone) => `<div style="display:flex;align-items:center;gap:9px"><span class="mic ${tone}">${K.ic(icon, 16, 2.3)}</span><b>${name}</b>${K.pill(sev, sevTone)}</div>`;
        const acts = (a = '', b = '') => `<div style="display:flex;gap:6px"><span class="abtn" ${a}>Ack</span><span class="abtn" ${b}>Resolve</span></div>`;
        const R = 'c3+(e3-c3)*0.7';
        const swap = `<span class="swap"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: 'c3+1.4' })}>${K.pill('Open', 'info')}</span><span ${K.a('c3+1.4', { fx: 'fade', dur: 0.3, out: R })}>${K.pill('Acknowledged', 'warn')}</span><span ${K.a(R, { fx: 'fade', dur: 0.3 })}>${K.pill('Resolved', 'ok')}</span></span>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Alert centre', ur: 'ہر الرٹ، فوراً آپ تک' })}
        ${K.bullets([
          { in: 'c1', icon: 'phone', ur: 'موبائل ایپ' },
          { in: 'c1+(e1-c1)*0.27', icon: 'grid', ur: 'ڈیش بورڈ' },
          { in: 'c1+(e1-c1)*0.5', icon: 'mail', ur: 'ای میل' },
          { in: 'c1+(e1-c1)*0.72', icon: 'msg', ur: 'ایس ایم ایس' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 196, w: 1124, h: 556, in: 0.5, title: 'GPS Alerts', active: 'Live GPS', crumb: 'Nexus ERP · GPS',
          top: `<div class="tabs" style="margin-right:10px"><span class="on">Alerts</span><span>Alert Rules</span></div>`,
          body: `<div class="row">
              ${K.kpi({ label: 'Critical Open', value: 2, in: 1.0, cdur: 0.8 })}
              ${K.kpi({ label: 'SOS Open', value: 0, in: 1.1, cdur: 0.8 })}
              ${K.kpi({ label: 'Unread', value: 5, in: 1.2, cdur: 0.8 })}
              ${K.kpi({ label: 'Today', value: 14, in: 1.3, cdur: 0.8 })}
            </div>
            <div class="card f1" data-class="pulse2:c2:c3-0.2"><div class="card-h"><div class="tabs"><span class="on">Open</span><span>Acknowledged</span><span>Resolved</span></div><small>All Severities · All Types</small></div>
              ${K.table({ in: 1.6, step: 0.13,
                cols: [{ t: 'Alert', w: '1fr' }, { t: 'Vehicle', w: '100px' }, { t: 'Driver', w: '76px' }, { t: 'When', w: '88px' }, { t: 'Status', w: '118px' }, { t: 'Actions', w: '128px' }],
                rows: [
                  { c: [al('speed', 'bad', 'Speed Exceeded', 'High', 'warn'), 'Truck T-01', 'Adnan', '2 min ago', swap, `<span class="swap" style="width:128px;height:26px"><span ${K.a(0, { fx: 'fade', dur: 0.05, out: R + '+0.5' })}>${acts('data-class="on:c3+0.8:c3+1.6"', `data-class="on:${R}-0.5:${R}+0.4"`)}</span><span style="top:3px;color:#8aa0a6" ${K.a(R + '+0.5', { fx: 'fade', dur: 0.3 })}>—</span></span>`], dc: 'hl:c3' },
                  [al('pin', 'warn', 'Geofence Exit', 'Medium', 'info'), 'Truck T-04', 'Bilal', '6 min ago', K.pill('Open', 'info'), acts()],
                  [al('battery', 'bad', 'Power Cut', 'Critical', 'bad'), 'Van V-07', '—', '9 min ago', K.pill('Open', 'info'), acts()],
                  [al('battery', 'mut', 'Low Battery', 'Low', 'mut'), 'Corolla C-12', 'Imran', '25 min ago', K.pill('Acknowledged', 'warn'), acts()],
                  [al('fuel', 'info', 'Fuel Station Stop', 'Low', 'mut'), 'Truck T-02', 'Usman', '41 min ago', K.pill('Resolved', 'ok'), '<span style="color:#8aa0a6">—</span>'],
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 05 alert rules + notification preferences */
    {
      id: 'rules', title: 'ALERT RULES & PREFERENCES', chapter: 'Alert rules — اصول آپ کی مرضی سے', note: true,
      lines: [
        'الرٹ کے اصول، آپ خود طے کرتے ہیں۔',
        'کس گاڑی کے لیے، رفتار کی حد کتنی ہو۔',
        'کس زون میں داخل ہونے، یا نکلنے پر، اطلاع ملے۔',
        'اور کون سا الرٹ، کس ذریعے سے آئے۔ یہ بھی آپ کی مرضی۔',
      ],
      html: (K) => {
        const fill = (label, ph, val, at, to) => `<div class="fld" ${K.a(1.3, { fx: 'fade', dur: 0.4 })} data-class="hl:${at}:${to}"><label>${label}</label><div class="fv" style="position:relative"><span style="position:absolute;left:0;top:0;color:#a3b6bb;font-weight:500" ${K.a(1.3, { fx: 'fade', dur: 0.3, out: at })}>${ph}</span><span ${K.a(at, { fx: 'fade', dur: 0.35 })}>${val}</span></div></div>`;
        const cb = (at) => `<span class="cb">${at != null ? `<i ${K.a(at, { fx: 'pop', dur: 0.3 })}>${K.ic('check', 13, 3.4)}</i>` : ''}</span>`;
        const pref = (name, a, b, c, base) => [`<b>${name}</b>`, cb(a ? base : null), cb(b ? `${base}+0.1` : null), cb(c ? `${base}+0.2` : null)];
        const yes = `<span style="color:#04875f;display:inline-flex">${K.ic('check', 17, 3)}</span>`;
        return `
        ${K.head({ x: 96, y: 146, w: 560, in: 0.3, kicker: 'Alert rules', ur: 'اصول، آپ کی مرضی سے' })}
        ${K.bullets([
          { in: 'c1', icon: 'speed', ur: 'رفتار کی حد' },
          { in: 'c2', icon: 'pin', ur: 'زون میں آمد و رفت' },
          { in: 'c3', icon: 'bell', tone: 'a', ur: 'اطلاع کا ذریعہ' },
        ], { style: 'left:96px;top:410px;width:560px' })}
        ${K.win({ x: 716, y: 164, w: 1124, h: 676, in: 0.5, title: 'GPS Alerts', active: 'Live GPS', crumb: 'Nexus ERP · GPS',
          top: `<div class="tabs" style="margin-right:10px"><span>Alerts</span><span class="on">Alert Rules</span></div>`,
          body: `<div class="row">
              <div class="card f1" ${K.a(0.9, { fx: 'up', dist: 24 })} data-class="pulse2:c1:c3-0.2"><div class="card-h">Create Alert Rule <small>Speed and geofence rules for the current fleet</small></div>
                <div class="card-b"><div class="fgrid">
                  ${K.field('Vehicle', 'Truck T-01', 1.3)}
                  ${fill('Speed Limit (km/h)', 'e.g. 80', '80', 'c1+(e1-c1)*0.5', 'c2')}
                  ${fill('Geofence (optional)', 'None', 'Warehouse Zone', 'c2+0.5', 'c2+(e2-c2)*0.45')}
                  <div class="fld" ${K.a(1.3, { fx: 'fade', dur: 0.4 })}><div class="ckrow">${cb('c2+(e2-c2)*0.45')}Alert on geofence enter</div><div class="ckrow" style="margin-top:7px">${cb('c2+(e2-c2)*0.68')}Alert on geofence exit</div></div>
                </div>
                <div class="btn" style="height:46px;margin-top:12px" ${K.a(1.3, { fx: 'fade', dur: 0.4 })} data-class="on:e2-0.2:e2+0.5">Create Rule</div></div></div>
              <div class="card" style="width:340px;flex:none" ${K.a(1.05, { fx: 'up', dist: 24 })} data-class="pulse2:c3"><div class="card-h">Notification preferences</div>
                ${K.table({ in: 1.5, step: 0.1,
                  cols: [{ t: 'Type', w: '1fr' }, { t: 'In-app', w: '48px' }, { t: 'Push', w: '40px' }, { t: 'Email', w: '42px' }],
                  rows: [pref('SOS', 1, 1, 1, 'c3+0.3'), pref('Speed Exceeded', 1, 1, 0, 'c3+0.6'), pref('Geofence Exit', 1, 1, 1, 'c3+0.9'), pref('Power Cut', 1, 1, 1, 'c3+1.2'), pref('Low Battery', 1, 0, 0, 'c3+1.5')] })}
              </div>
            </div>
            <div class="card" ${K.a(1.2, { fx: 'up', dist: 24 })}><div class="card-h">Alert Rules <small>Active rules for this fleet</small></div>
              ${K.table({ in: 1.7, step: 0.12,
                cols: [{ t: 'Vehicle', w: '1fr' }, { t: 'Speed Limit', w: '120px' }, { t: 'Geofence', w: '190px' }, { t: 'Enter', w: '64px' }, { t: 'Exit', w: '64px' }, { t: 'Status', w: '100px' }],
                rows: [
                  ['<b>Van V-07</b>', '60 km/h', 'City Depot', yes, yes, K.pill('Active', 'ok')],
                  ['<b>Truck T-02</b>', '70 km/h', '—', '—', '—', K.pill('Active', 'ok')],
                  { c: ['<b>Truck T-01</b>', '80 km/h', 'Warehouse Zone', yes, yes, K.pill('Active', 'ok')], in: 'e2+0.2', dc: 'hl:e2+0.2', fx: 'up' },
                ] })}
            </div>` })}`;
      },
    },
    /* ------------------------------------------------------------ 06 driver SOS + auto-dispatch */
    {
      id: 'sos', title: 'DRIVER SOS & AUTO-DISPATCH', chapter: 'Driver SOS — ایک بٹن، فوری مدد', note: true, cam: false,
      lines: [
        'اور اگر ڈرائیور خود مشکل میں ہو؟',
        'ڈرائیور ایپ میں، ایک بٹن ہے۔ ایس او ایس۔',
        'بٹن دباتے ہی، ایڈمن اور فلیٹ مینیجرز کو فوری اطلاع ملتی ہے۔',
        'ساتھ ہی، گاڑی کی لائیو لوکیشن، رفتار، اور حالیہ راستہ بھی۔',
        'سسٹم، قریب ترین تصدیق شدہ ٹیم کو خود مقرر کر دیتا ہے، یا تیز ترین مددگار تجویز کرتا ہے۔',
        'ٹوئنگ، ٹائر، اور میڈیکل پارٹنرز بھی، علاقے کے حساب سے شامل کیے جا سکتے ہیں۔',
      ],
      html: (K, sc) => {
        const c = sc.cues, D = sc.dur, t0 = +(c[4] + 0.6).toFixed(2), t1 = +(D - 0.8).toFixed(2), kf = 46 / (890 / Math.max(1, t1 - t0));
        const kv = (k, v, at) => `<div class="li" style="padding:9px 22px"><div class="ls" style="font-size:13.5px;margin:0">${k}</div><div class="lt" style="margin-left:auto;position:relative">${at != null ? `<span style="position:absolute;right:0;top:0;color:#b5c5c9" ${K.a(0, { fx: 'fade', dur: 0.05, out: at })}>—</span><span ${K.a(at, { fx: 'fade', dur: 0.4 })}>${v}</span>` : v}</div></div>`;
        const chip = (icon, t, at) => `<div class="chip g" style="font-size:17.5px;padding:9px 15px;gap:8px" ${K.a(at, { fx: 'pop', dur: 0.45 })}>${K.ic(icon, 20)}${t}</div>`;
        return K.map({
          id: 'sosmap', seed: 9, names: [['Main Boulevard', 1110, 222], ['Canal Road', 940, 552], ['Industrial Area', 880, 720], ['Ring Road', 1500, 852]],
          routes: [{ id: 'ra', pts: [[760, 300], [760, 640]] }, { id: 'rb', pts: [[1560, 860], [760, 860], [760, 770]], in: 'c4+0.3' }],
          vehicles: [
            { id: 'vs', route: 'ra', label: 'Truck T-04', kmh: 0.3, motion: [[0, 0.35], ['c0+1.5', 1], ['end', 1]], cls: 'sos:c2', sos: 'c2', text: [['c2', 'SOS']] },
            { id: 'vr', route: 'rb', label: 'Team · Kashif', linear: true, kmh: kf, in: 'c4+0.3', cls: 'resp:0', motion: [[t0, 0], [t1, 1]], text: [[t1, 'Arrived']] },
          ],
          overlay: `
            <div class="glass abs" style="left:66px;top:122px;width:470px;padding:20px 28px 10px">
              <div class="kicker" ${K.a(0.3, { fx: 'right', dist: 30 })}>Emergency SOS</div>
              <div class="ur x3 sh" style="text-align:right" ${K.a(0.5)}>ایک بٹن، فوری مدد</div></div>
            ${K.phone({ x: 150, y: 330, in: 'c1-0.5', style: 'transform:scale(.79);transform-origin:0 0', icon: 'sos', title: 'Emergency SOS',
              body: `<div class="fld"><label>Real emergency only</label><div style="font-size:13.5px;line-height:1.38;color:#52707a;font-weight:500;margin-top:3px">Help is dispatched automatically with your GPS speed and recent route.</div></div>
                <div class="sosbtn" data-class="on:c2">SOS</div>
                <div class="ph-note" ${K.a('c2+0.6', { fx: 'up', dist: 20 })}><div class="lic bad">${K.ic('sos', 22)}</div><div><b>SOS sent to dispatch.</b><span>Your live location is shared</span></div></div>
                <div class="ph-note" ${K.a('c4+1.5', { fx: 'up', dist: 20 })}><div class="lic">${K.ic('check', 22)}</div><div><b>Help is on the way</b><span>Team: Kashif · ETA: ~6 min</span></div></div>
                <div class="btn" style="margin-top:auto;background:#fff;border:1px solid #cfe0db;color:#0b2a33">${K.ic('phone', 18)}Call dispatch</div>` })}
            ${K.toast({ in: 'c2+0.3', out: 'c4-0.2', fx: 'up', icon: 'sos', tone: 'bad', title: 'SOS · Truck T-04', text: 'Admin and fleet managers notified', time: 'now', style: 'left:640px;top:132px' })}
            <div class="card" style="position:absolute;right:60px;top:132px;width:520px;color:#102b36;box-shadow:0 40px 90px rgba(0,0,0,.55)" ${K.a('c2+0.8', { fx: 'left', dist: 60 })}>
              <div style="display:flex;align-items:center;gap:13px;padding:16px 22px 12px"><div class="mic bad" style="width:46px;height:46px;border-radius:13px">${K.ic('sos', 26)}</div>
                <div><div style="font-size:19px;font-weight:800;color:#0b2a33">SOS #1042</div><div style="font-size:13.5px;color:#637780;font-weight:500">Truck T-04 · Bilal · just now</div></div>
                <div style="margin-left:auto">${K.pill('Open', 'bad')}</div></div>
              <div class="lst" style="border-top:1px solid #edf5f2">
                ${kv('Status', 'Open · admin and fleet managers alerted', null)}
                ${kv('Speed', '0 km/h', 'c3+(e3-c3)*0.42')}
                ${kv('Route', 'Canal Road → Main Boulevard', 'c3+(e3-c3)*0.66')}
                ${kv('Mode', K.pill('Auto-assigned', 'ok'), 'c4+0.9')}
                ${kv('Team / ETA', 'Kashif (~6 min)', 'c4+1.3')}
              </div>
              <div style="padding:13px 22px 16px;display:flex;gap:10px;align-items:center">
                <span class="abtn pri" style="height:32px;padding:0 14px;font-size:13.5px" ${K.a('c3+0.3', { fx: 'pop', dur: 0.4 })}>${K.ic('pin', 15, 2.4)}Open live location</span><span class="abtn" style="height:32px;padding:0 14px;font-size:13.5px">Resolve</span></div>
            </div>
            <div class="glass abs" style="right:60px;top:500px;width:520px;padding:18px 26px 20px" ${K.a('c5-0.2', { fx: 'left', dist: 60 })}>
              <div class="kicker" style="font-size:16px">Regional recovery partners</div>
              <div style="display:flex;gap:10px;margin-top:13px">
                ${chip('truck', 'Towing', 'c5+0.2')}${chip('tyre', 'Flat tyre', 'c5+(e5-c5)*0.2')}${chip('plus', 'Medical', 'c5+(e5-c5)*0.36')}
              </div></div>`,
        });
      },
    },
    /* ------------------------------------------------------------ 07 value */
    {
      id: 'value', title: 'FINAL VALUE PROPOSITION', chapter: 'Why SheikhGo Nexus — خلاصہ',
      lines: [
        'رفتار، زون، بجلی، اور بیٹری کے الرٹس سے لے کر، ایس او ایس تک،',
        'شیخ گو نیکسس، چوبیس گھنٹے آپ کی گاڑیوں پر نظر رکھتا ہے۔',
        'تاکہ چھوٹا مسئلہ، بڑا نقصان بننے سے پہلے، آپ کے علم میں ہو۔',
        'کیونکہ بروقت اطلاع ہی، بروقت فیصلہ ہے۔',
      ],
      html: (K) => K.value({
        kicker: 'Why SheikhGo Nexus', title: 'Know the moment something needs attention',
        cards: [
          { icon: 'speed', en: 'Speed Alerts', ur: 'رفتار کی حد', in: 'c0' },
          { icon: 'pin', en: 'Geofence Alerts', ur: 'زون میں آمد و رفت', in: 'c0+(e0-c0)*0.2' },
          { icon: 'battery', en: 'Device Alerts', ur: 'بجلی اور بیٹری', in: 'c0+(e0-c0)*0.42' },
          { icon: 'bell', en: 'Your Rules', ur: 'اصول، آپ کی مرضی', in: 'c1+0.4' },
          { icon: 'sos', en: 'Driver SOS', ur: 'ایک بٹن، فوری مدد', tone: 'r', in: 'c0+(e0-c0)*0.8' },
        ],
        chips: [
          { icon: 'clock', en: '24/7', ur: 'چوبیس گھنٹے نگرانی', in: 'c1+(e1-c1)*0.4' },
          { icon: 'bell', en: 'Real-time', ur: 'فوری اطلاع', in: 'c2' },
        ],
        closeUr: 'بروقت اطلاع ہی، <span class="g">بروقت فیصلہ</span> ہے', closeIn: 'c3',
      }),
    },
    /* ------------------------------------------------------------ 08 closing */
    {
      id: 'outro', title: 'CINEMATIC CLOSING', chapter: 'Book a demo — ڈیمو بک کیجیے', chrome: false, tail: 3.2,
      lines: [
        { say: 'فوری الرٹ۔ محفوظ سفر۔ مکمل کنٹرول۔', pause: 0.7 },
        'آج ہی اپنا ڈیمو بک کیجیے۔',
        'شیخ گو ڈاٹ کام۔',
        'شیخ گو ٹیکنالوجیز۔ اسمارٹر فلیٹ، اسٹرونگر بزنس۔',
      ],
      html: (K) => K.outro({
        words: [{ ur: 'فوری الرٹ', in: 'c0' }, { ur: 'محفوظ سفر', in: 'c0+(e0-c0)*0.36' }, { ur: 'مکمل کنٹرول', in: 'c0+(e0-c0)*0.68' }],
        demoIn: 'c1', urlIn: 'c2-0.2', tagIn: 'c3',
      }),
    },
  ],
};
