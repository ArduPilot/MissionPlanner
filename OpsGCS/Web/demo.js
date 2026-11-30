/* Demo data for reviewing the operator UI in a plain browser. Not used inside Mission Planner,
   where app.js receives real state over the WebView2 bridge. */
window.OpsDemo = (function () {
  var cb, t0 = Date.now(), layers = { viewshed: false, source: 'Sensor', weather: false }, active = '1:1';
  function H(k, l, v, d, x) { return { key: k, level: l, value: v, detail: d, extra: x }; }
  var route = [[37.990, 23.640], [38.030, 23.700], [38.060, 23.760], [38.040, 23.830], [38.000, 23.860], [37.970, 23.800], [37.975, 23.730]];
  function mission() {
    var items = route.map(function (p, i) { return { seq: i, lat: p[0], lon: p[1], alt: i ? 300 : 0, nav: true }; });
    var legs = [], prof = [], marks = [], d = 0;
    for (var i = 1; i < route.length; i++) {
      var a = route[i - 1], b = route[i];
      var len = Math.hypot((b[0] - a[0]) * 111320, (b[1] - a[1]) * 87700);
      legs.push({ to: i, len: len });
      for (var k = 0; k < 20; k++) {
        var f = k / 20, dd = d + len * f;
        prof.push({ d: dd, amsl: i === 1 ? 120 + 380 * f : 500 - (i === route.length - 1 ? 200 * f : 0), terrain: 140 + 120 * Math.sin(dd / 1800) + 90 * Math.sin(dd / 700) + (dd > 9000 && dd < 11000 ? 180 : 0) });
      }
      d += len;
      marks.push({ d: d, amsl: 500 });
    }
    prof.push({ d: d, amsl: 300, terrain: 150 });
    return { ver: 1, items: items, legs: legs, profile: prof, wpMarks: marks, minClearance: 60 };
  }
  var M = mission();
  function veh(key, name, fw, mode, armed, lat, lon, alt, gs, hdg, batt, link, health, wp) {
    var worst = 0; health.forEach(function (h) { worst = Math.max(worst, h.level); });
    return { key: key, name: name, link: key[0] === '3' ? 'UDP :14551' : 'COM6 · 57600', sysid: +key[0], firmware: fw, connected: true, active: key === active, mode: mode, armed: armed, failsafe: false,
      hasPos: true, lat: lat, lon: lon, alt: alt, altAmsl: alt + 150, gs: gs, as: gs + 1.5, vs: 0.4, hdg: hdg, roll: 8, pitch: 3,
      battPct: batt, battV: 23.9, linkPct: link, wp: wp, wpCount: wp ? 7 : 0, wpDist: 640, distHome: 7420, timeInAir: 1384,
      windFrom: 284, windMs: 10.8, home: { lat: 37.990, lon: 23.640 }, health: health, worst: worst };
  }
  function state() {
    var t = (Date.now() - t0) / 1000;
    var vs = [
      veh('1:1', 'FW-1', 'ArduPlane', 'Auto', true, 38.052 - 0.002 * Math.sin(t / 20), 23.788 + 0.003 * Math.cos(t / 20), 320, 22.2, 117, 62, 96,
        [H('LINK', 1, '96%', 'GCS packet reception'), H('BATT', 1, '62%', '23.9 V, 14.2 A', '23.9 V'), H('GPS', 1, '3D', '17 sats, HDOP 0.8', '17 sats'), H('EKF', 1, '0.12', 'Max EKF variance ratio'), H('VIBE', 1, '14', 'X 8 Y 9 Z 14 m/s²')], 3),
      veh('2:1', 'MR-2', 'ArduCopter2', 'Loiter', true, 38.015, 23.690, 180, 0.4, 40, 31, 74,
        [H('LINK', 2, '74%', 'GCS packet reception'), H('BATT', 2, '31%', '22.1 V, 18.0 A', '22.1 V'), H('GPS', 1, '3D', '14 sats, HDOP 0.9', '14 sats'), H('EKF', 1, '0.21', 'Max EKF variance ratio'), H('VIBE', 1, '22', 'X 12 Y 15 Z 22 m/s²')], 0),
      veh('3:1', 'UGV-3', 'ArduRover', 'RTL', true, 37.985, 23.660, 0, 2.1, 250, 18, 45,
        [H('LINK', 3, '45%', 'GCS packet reception'), H('BATT', 3, '18%', '21.2 V, 6.0 A', '21.2 V'), H('GPS', 1, '3D', '12 sats, HDOP 1.1', '12 sats'), H('EKF', 1, '0.30', 'Max EKF variance ratio'), H('VIBE', 1, '9', 'X 4 Y 6 Z 9 m/s²')], 0)
    ];
    vs[1].zones = ['Exposed to MANPADS 1 · 2.4 km, line of sight'];
    var grid = [];
    for (var r = 0; r < 6; r++) for (var c = 0; c < 6; c++)
      grid.push({ lat: 38.13 - r * 0.036, lon: 23.58 + c * 0.0455, windDir: 285 + r * 3, windKt: 10 + c * 2 + r, precip: (r < 2 && c < 3) ? 1.4 + r : 0 });
    return {
      type: 'state', product: 'HCDI GCS', role: 'OPERATOR', planDefaults: { minClearance: 60, defaultAlt: 120, defaultFrame: 'REL' }, links: demoLinks(),
      link: { connected: true, port: 'COM6', baud: '57600', ports: ['COM6', 'UDP', 'TCP', 'AUTO'], bauds: ['57600', '115200'] },
      vehicles: vs,
      commands: [{ label: 'Loiter here', mode: 'Loiter' }, { label: 'Return (RTL)', mode: 'RTL', caution: true }, { label: 'Resume mission', mode: 'Auto' }],
      modes: ['Manual', 'Circle', 'Stabilize', 'FBWA', 'FBWB', 'Cruise', 'Auto', 'RTL', 'Loiter', 'Guided', 'QHover', 'QLoiter', 'QLand', 'QRTL'],
      alerts: [
        { t: '14:31:02Z', veh: 'UGV-3', level: 3, text: 'BATT 18% - 21.2 V, 6.0 A' },
        { t: '14:29:40Z', veh: 'MR-2', level: 2, text: 'LINK 74% - GCS packet reception' },
        { t: '14:28:15Z', veh: 'FW-1', level: 0, text: 'Mode AUTO' }],
      layers: { viewshed: layers.viewshed, source: layers.source, weather: layers.weather, vsStatus: 'Sensor: 58% visible, 41% masked · 5 km · 212 ms' },
      weather: layers.weather ? { ver: 1, fetched: new Date(Date.now() - 6 * 60000).toISOString(), staleMin: 30, cellLat: 0.036, cellLon: 0.0455, grid: grid,
        lines: [['Wind sfc (model)', '290° / 14 kt G22'], ['Wind LGAV', '290 / 14 kt G22'], ['Wind @ vehicle', '284° / 21 kt (EKF)'], ['Ceiling', 'BKN 2400 ft (LGAV)'], ['Visibility', '9.7+ km (LGAV) -RA'], ['Temp / QNH', '14 °C / 1012 hPa']],
        alert: 'Precipitation 2.4 mm, 9 km NW', errors: null } : undefined,
      mission: M
    };
  }
  // ---- links
  var links = [{ id: 'L1', name: 'COM6 · 57600', kind: 'serial', active: true, vehicles: ['FW-1', 'QC-2'], lastRx: 0.2 },
    { id: 'L2', name: 'UDP :14551', kind: 'udp', active: false, vehicles: ['RV-3'], lastRx: 0.4 }];
  function demoLinks() { return links.map(function (l) { var c = {}; for (var k in l) c[k] = l[k]; if (!l.connecting && l.id === 'L2') c.lastRx = 0.2 + Math.random() * 0.5; return c; }); }
  var linkSeq = 3;
  function linkMsg(m) {
    if (m.type === 'linkAdd') {
      var name = m.kind === 'udp' ? 'UDP :' + m.port : m.kind === 'tcp' ? 'TCP ' + m.host + ':' + m.port : m.kind === 'udpclient' ? 'UDP → ' + m.host + ':' + m.port : m.port + ' · ' + m.baud;
      var pend = { id: 'P' + (linkSeq++), name: name, kind: m.kind, connecting: true, status: 'Waiting for heartbeat' };
      links.push(pend);
      setTimeout(function () {
        links.splice(links.indexOf(pend), 1);
        links.push({ id: 'L' + (linkSeq++), name: name, kind: m.kind, active: false, vehicles: [], lastRx: null });
        if (reply) reply({ type: 'linkResult', ok: true, text: 'Link ' + name + ' open' });
      }, 1500);
    } else if (m.type === 'linkClose' || m.type === 'linkCancel') {
      links = links.filter(function (l) { return l.id !== m.id; });
      if (reply) reply({ type: 'linkResult', ok: true, text: 'Link closed' });
    }
  }

  // ---- mission library
  var lib = [], libN = 1;
  function libList() { later(30, { type: 'missionList', root: 'C:\\Users\\you\\Documents\\Mission Planner\\OpsGCS\\missions', items: lib.slice().reverse() }); }
  function libMsg(m) {
    if (m.type === 'missionList') return libList();
    if (m.type === 'missionSave') {
      var e = m.replaceId && lib.filter(function (x) { return x.id === m.replaceId; })[0];
      if (!e) { e = { id: (m.source === 'saved' ? '' : m.source + ' ') + m.name + ' ' + (libN++) + '.waypoints' }; lib.push(e); }
      e.name = m.name; e.source = m.source; e.vehicle = m.vehicle; e.items = m.items; e.routeM = m.routeM; e.text = m.text; e.savedUtc = new Date().toISOString();
      if (m.source === 'saved') later(40, { type: 'missionResult', op: 'save', ok: true, id: e.id, text: 'Saved "' + m.name + '" to the mission library' });
      return libList();
    }
    if (m.type === 'missionLoad') { var x = lib.filter(function (y) { return y.id === m.id; })[0]; if (x) later(30, { type: 'missionData', id: x.id, name: x.name, source: x.source, text: x.text }); return; }
    if (m.type === 'missionRemove') { lib = lib.filter(function (y) { return y.id !== m.id; }); later(30, { type: 'missionResult', op: 'remove', ok: true, text: 'Removed from the library' }); return libList(); }
    later(30, { type: 'missionResult', op: m.type, ok: true, text: m.type + ' needs Mission Planner (native dialog)' });
  }

  // ---- PLAN replies (the host computes these from SRTM; the demo uses synthetic terrain)
  var reply = null;
  function terrain(la, lo) { return Math.max(0, 160 + 130 * Math.sin(la * 310) * Math.cos(lo * 260) + 70 * Math.sin(lo * 900)); }
  function dist(a, b, c, d) { var R = 6371000, r = Math.PI / 180, x = (d - b) * r * Math.cos((a + c) / 2 * r), y = (c - a) * r; return Math.sqrt(x * x + y * y) * R; }
  var NAVPOS = { 16: 1, 17: 1, 18: 1, 19: 1, 21: 1, 22: 1, 31: 1, 82: 1, 84: 1, 85: 1 };
  function planned(it, homeAmsl, g) { return it.frame === 0 ? it.alt : it.frame === 10 ? g + it.alt : homeAmsl + it.alt; }
  function profile(m) {
    var home = m.home, homeAmsl = home.alt != null ? home.alt : terrain(home.lat, home.lon);
    var nav = [{ seq: 0, cmd: 16, frame: 0, lat: home.lat, lon: home.lon, alt: homeAmsl }];
    (m.items || []).forEach(function (it, i) { if (NAVPOS[it.cmd] && (it.lat || it.lon)) nav.push({ seq: i + 1, cmd: it.cmd, frame: it.frame, lat: it.lat, lon: it.lon, alt: it.alt }); });
    var r = { type: 'planProfile', id: m.id, minClearance: 60, homeAmsl: homeAmsl, terrainMissing: 0, legs: [], profile: [], wpMarks: [], totalM: 0 };
    if (nav.length < 2) return r;
    for (var i = 1; i < nav.length; i++) r.legs.push({ to: nav[i].seq, len: dist(nav[i - 1].lat, nav[i - 1].lon, nav[i].lat, nav[i].lon), checked: nav[i - 1].seq !== 0 && nav[i].cmd !== 21 && nav[i].cmd !== 85, minClear: 1e9, minClearD: 0 });
    var total = r.legs.reduce(function (s, l) { return s + l.len; }, 0), step = Math.max(30, total / 400), d0 = 0;
    for (i = 0; i < nav.length; i++) {
      var a = nav[i], ga = terrain(a.lat, a.lon), aAlt = a.seq === 0 ? homeAmsl : planned(a, homeAmsl, ga);
      r.wpMarks.push({ seq: a.seq, d: d0, amsl: aAlt, terrain: ga, lat: a.lat, lon: a.lon });
      if (i === nav.length - 1) break;
      var b = nav[i + 1], leg = r.legs[i], gb = terrain(b.lat, b.lon), bAlt = planned(b, homeAmsl, gb);
      var follow = a.seq !== 0 && a.frame === 10 && b.frame === 10, n = Math.max(1, Math.ceil(leg.len / step));
      for (var k = 0; k <= n; k++) {
        var f = k / n, g = terrain(a.lat + (b.lat - a.lat) * f, a.lon + (b.lon - a.lon) * f);
        var amsl = follow ? g + a.alt + (b.alt - a.alt) * f : aAlt + (bAlt - aAlt) * f;
        if (k < n) r.profile.push({ d: d0 + leg.len * f, amsl: amsl, terrain: g, lat: a.lat + (b.lat - a.lat) * f, lon: a.lon + (b.lon - a.lon) * f });
        if (amsl - g < leg.minClear) { leg.minClear = amsl - g; leg.minClearD = d0 + leg.len * f; }
      }
      d0 += leg.len;
    }
    var last = nav[nav.length - 1], gl = terrain(last.lat, last.lon);
    r.profile.push({ d: total, amsl: planned(last, homeAmsl, gl), terrain: gl, lat: last.lat, lon: last.lon });
    r.totalM = total;
    return r;
  }
  function demoLos(pr, m) {
    if (!m.los) return;
    var g = terrain(m.home.lat, m.home.lon) + (+m.los.mast || 0), R = 6371000 / 0.75, lam = m.los.mhz > 0 ? 299.79 / m.los.mhz : 0;
    pr.losAntenna = { lat: m.home.lat, lon: m.home.lon, amsl: g, mast: m.los.mast, mhz: m.los.mhz, fresnel: m.los.fresnel };
    pr.profile.forEach(function (p) {
      if (p.lat == null) return;
      var tot = dist(m.home.lat, m.home.lon, p.lat, p.lon), n = Math.max(2, Math.min(100, Math.ceil(tot / 60))), blocked = false, worst = 1e9, at = null;
      for (var k = 1; k < n; k++) {
        var f = k / n, la = m.home.lat + (p.lat - m.home.lat) * f, lo = m.home.lon + (p.lon - m.home.lon) * f;
        var d1 = tot * f, d2 = tot - d1, over = g + (p.amsl - g) * f - (terrain(la, lo) + d1 * d2 / (2 * R));
        if (over < 0) blocked = true;
        var mg = over - (m.los.fresnel && lam ? 0.6 * Math.sqrt(lam * d1 * d2 / tot) : 0);
        if (mg < worst) { worst = mg; at = [la, lo]; }
      }
      p.los = blocked ? 0 : worst < 0 ? 1 : 2;
      p.losM = Math.round(worst);
      if (p.los !== 2) p.losAt = at;
    });
  }
  function demoMission() {
    var items = [{ cmd: 22, frame: 3, lat: 0, lon: 0, alt: 80, p1: 15, p2: 0, p3: 0, p4: 0 }];
    route.slice(1).forEach(function (p) { items.push({ cmd: 16, frame: 3, lat: p[0], lon: p[1], alt: 300, p1: 0, p2: 0, p3: 0, p4: 0 }); });
    items.splice(3, 0, { cmd: 206, frame: 3, lat: 0, lon: 0, alt: 0, p1: 25, p2: 0, p3: 1, p4: 0 });
    items[5].alt = 180;
    items.push({ cmd: 20, frame: 3, lat: 0, lon: 0, alt: 0, p1: 0, p2: 0, p3: 0, p4: 0 });
    return items;
  }
  function later(ms, msg) { setTimeout(function () { if (reply) reply(msg); }, ms); }
  // ---- zones: the host keeps them in zones.json and computes reach from SRTM; the demo uses synthetic terrain
  var dzones = [
    { id: 'dz1', kind: 'nfz', shape: 'circle', name: 'Airfield CTR', lat: route[2][0] + 0.02, lon: route[2][1] - 0.03, radius: 2500, enforce: false },
    { id: 'dz2', kind: 'threat', shape: 'circle', name: 'MANPADS 1', preset: 'manpads', lat: route[3][0] - 0.03, lon: route[3][1] + 0.01, radius: 5000, siteH: 250, effCeil: 3500, effFloor: 0, los: true }
  ];
  function dest(lat, lon, az, d) { var r = Math.PI / 180, dr = d / 6371000; return [lat + dr * Math.cos(az * r) / r, lon + dr * Math.sin(az * r) / r / Math.cos(lat * r)]; }
  function seen(z, g0, la, lo, amsl) {
    var tot = dist(z.lat, z.lon, la, lo); if (tot > z.radius) return false;
    var h = amsl - g0; if (h < (z.effFloor || 0) || (z.effCeil > 0 && h > z.effCeil)) return false;
    if (z.los === false) return true;
    var z0 = g0 + (+z.siteH || 0), n = Math.max(2, Math.min(80, Math.ceil(tot / 80)));
    for (var k = 1; k < n; k++) { var f = k / n; if (terrain(z.lat + (la - z.lat) * f, z.lon + (lo - z.lon) * f) > z0 + (amsl - z0) * f) return false; }
    return true;
  }
  // KML import: the host reads KML and KMZ; the demo reads plain KML only, with a sample for the Import button
  function demoKml() {
    var c = route[2], ring = function (la, lo, dl, dn) { return [[lo, la], [lo + dn, la], [lo + dn, la + dl], [lo, la + dl], [lo, la]].map(function (p) { return p[0] + ',' + p[1] + ',0'; }).join(' '); };
    var circ = []; for (var a = 0; a <= 360; a += 10) { var q = dest(c[0] - 0.05, c[1] + 0.05, a, 1200); circ.push(q[1] + ',' + q[0] + ',0'); }
    return '<?xml version="1.0"?><kml xmlns="http://www.opengis.net/kml/2.2"><Document><name>Sample airspace</name><Folder><name>Restricted</name>' +
      '<Placemark><name>Range R-12</name><ExtendedData><Data name="lower"><value>SFC</value></Data><Data name="upper"><value>FL95</value></Data></ExtendedData>' +
      '<Polygon><outerBoundaryIs><LinearRing><coordinates>' + ring(c[0] + 0.03, c[1] + 0.02, 0.025, 0.04) + '</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark>' +
      '<Placemark><name>Prison</name><Polygon><outerBoundaryIs><LinearRing><coordinates>' + circ.join(' ') + '</coordinates></LinearRing></outerBoundaryIs></Polygon></Placemark></Folder>' +
      '<Folder><name>Ops box</name><Placemark><name>Ops area</name><Polygon><outerBoundaryIs><LinearRing><coordinates>' + ring(c[0] - 0.12, c[1] - 0.12, 0.24, 0.26) +
      '</coordinates></LinearRing></outerBoundaryIs><innerBoundaryIs><LinearRing><coordinates>' + ring(c[0] - 0.01, c[1] - 0.09, 0.02, 0.03) + '</coordinates></LinearRing></innerBoundaryIs></Polygon></Placemark>' +
      '<Placemark><name>Reported SAM</name><Point><coordinates>' + (c[1] - 0.06) + ',' + (c[0] + 0.07) + ',0</coordinates></Point></Placemark>' +
      '<Placemark><name>Route in</name><LineString><coordinates>' + c[1] + ',' + c[0] + ' ' + (c[1] + 0.1) + ',' + (c[0] + 0.1) + '</coordinates></LineString></Placemark></Folder></Document></kml>';
  }
  function parseKml(text, file) {
    var doc = new DOMParser().parseFromString(text, 'application/xml');
    if (doc.getElementsByTagName('parsererror').length || doc.documentElement.localName !== 'kml') return { type: 'zonesImportResult', ok: false, file: file, text: 'Could not import ' + file + ': not a KML document' };
    var kids = function (e, n) { return Array.prototype.filter.call(e.children, function (x) { return x.localName === n; }); };
    var val = function (e, n) { var k = kids(e, n)[0]; return k ? k.textContent.trim() : null; };
    var coords = function (t) { return (t || '').trim().split(/\s+/).map(function (x) { var p = x.split(','); return [+p[1], +p[0]]; }).filter(function (p) { return isFinite(p[0]) && isFinite(p[1]); }); };
    var clean = function (r) { if (r.length > 1 && r[0][0] === r[r.length - 1][0] && r[0][1] === r[r.length - 1][1]) r.pop(); return r; };
    var lim = function (v) { if (!v) return null; v = v.toUpperCase(); if (v === 'SFC' || v === 'GND' || v === 'UNL') return null; var fl = /^FL(\d+)$/.exec(v); return fl ? +fl[1] * 30.48 : parseFloat(v); };
    var items = [], skipped = {};
    Array.prototype.forEach.call(doc.getElementsByTagNameNS('*', 'Placemark'), function (pm) {
      var name = val(pm, 'name') || 'Placemark', fe = pm.parentElement && pm.parentElement.localName === 'Folder' ? val(pm.parentElement, 'name') : null;
      var ext = {}; Array.prototype.forEach.call(pm.getElementsByTagNameNS('*', 'Data'), function (d) { ext[d.getAttribute('name').toLowerCase()] = val(d, 'value'); });
      var it = { name: name, folder: fe || undefined };
      var poly = pm.getElementsByTagNameNS('*', 'Polygon')[0], pt = pm.getElementsByTagNameNS('*', 'Point')[0];
      if (poly) {
        var ob = poly.getElementsByTagNameNS('*', 'outerBoundaryIs')[0];
        it.shape = 'polygon'; it.points = clean(coords(ob.getElementsByTagNameNS('*', 'coordinates')[0].textContent));
        var holes = Array.prototype.map.call(poly.getElementsByTagNameNS('*', 'innerBoundaryIs'), function (ib) { return clean(coords(ib.getElementsByTagNameNS('*', 'coordinates')[0].textContent)); });
        if (holes.length) it.holes = holes;
        if (it.points.length >= 12 && !holes.length) { // circle detection, as the host does
          var la = 0, lo = 0; it.points.forEach(function (p) { la += p[0]; lo += p[1]; }); la /= it.points.length; lo /= it.points.length;
          var rs = it.points.map(function (p) { return dist(la, lo, p[0], p[1]); }), mr = rs.reduce(function (a, b) { return a + b; }, 0) / rs.length;
          if (rs.every(function (r) { return Math.abs(r - mr) / mr < 0.02; })) { it = { name: name, folder: it.folder, shape: 'circle', lat: la, lon: lo, radius: Math.round(mr), notes: ['read as a circle (' + it.points.length + ' corners in the file)'] }; }
        }
        var f = lim(ext.lower || ext.floor), cc = lim(ext.upper || ext.ceiling);
        if (f != null) it.floor = Math.round(f); if (cc != null) it.ceiling = Math.round(cc);
        if (/^FL/i.test(ext.upper || '')) it.notes = (it.notes || []).concat(['ceiling "' + ext.upper + '": flight level read as pressure altitude']);
      } else if (pt) { var q = coords(val(pt, 'coordinates'))[0]; it.shape = 'point'; it.lat = q[0]; it.lon = q[1]; }
      else { var k = pm.getElementsByTagNameNS('*', 'LineString').length ? 'open line (path)' : 'placemark without a shape'; skipped[k] = (skipped[k] || 0) + 1; return; }
      items.push(it);
    });
    return { type: 'zonesImportResult', ok: true, file: file, title: val(doc.documentElement.children[0], 'name'), items: items,
      skipped: Object.keys(skipped).map(function (k) { return skipped[k] + ' ' + k; }), warnings: [] };
  }
  function zones(m) {
    if (m.type === 'zonesImport') return later(150, parseKml(demoKml(), 'sample-airspace.kml'));
    if (m.type === 'zonesImportData') {
      if (/\.kmz$/i.test(m.name)) return later(60, { type: 'zonesImportResult', ok: false, file: m.name, text: 'Could not import ' + m.name + ': KMZ needs the host (demo reads KML only)' });
      var txt; try { txt = decodeURIComponent(escape(atob(m.b64))); } catch (e) { txt = ''; }
      return later(60, parseKml(txt, m.name));
    }
    if (m.type === 'zonesGet') return later(40, { type: 'zonesData', zones: dzones, rev: 1, file: 'Documents\\Mission Planner\\OpsGCS\\zones.json' });
    if (m.type === 'zonesSave') { dzones = JSON.parse(JSON.stringify(m.zones)); return later(40, { type: 'zonesData', zones: dzones, rev: 2, file: 'zones.json' }); }
    if (m.type === 'zoneCoverage') {
      var z = m.zone, g0 = terrain(z.lat, z.lon), rays = [], n = 120, step = Math.max(60, z.radius / 120), hit = 0, tot = 0;
      for (var a = 0; a < n; a++) {
        var az = a * 360 / n, segs = [], s0 = -1, s1 = -1;
        for (var d = step; d <= z.radius; d += step) {
          var p = dest(z.lat, z.lon, az, d), vis = seen(z, g0, p[0], p[1], terrain(p[0], p[1]) + m.against);
          tot += d; if (vis) hit += d;
          if (vis) { if (s0 < 0) s0 = d - step / 2; s1 = Math.min(z.radius, d + step / 2); } else if (s0 >= 0) { segs.push([s0, s1]); s0 = -1; }
        }
        if (s0 >= 0) segs.push([s0, s1]);
        rays.push([az, segs]);
      }
      return later(300, { type: 'zoneCoverage', req: m.req, id: z.id, against: m.against, siteGround: g0, covered: hit / tot, terrainMissing: false, rays: rays });
    }
  }
  function plan(m) {
    if (m.type === 'planGet') {
      var v = state().vehicles.filter(function (x) { return x.key === (m.key || active); })[0];
      var data = { type: 'planData', key: v.key, vehicle: v.name, source: m.fromVehicle ? 'vehicle' : 'cache', home: { lat: v.home.lat, lon: v.home.lon, alt: 112 }, items: v.key === '1:1' ? demoMission() : [], defaults: { minClearance: 60, defaultAlt: 120, defaultFrame: 'REL' } };
      if (!m.fromVehicle) return later(50, data);
      for (var i = 0; i <= 5; i++) later(i * 120, { type: 'planProgress', op: 'read', pct: i * 20, text: 'Getting WP ' + i });
      later(700, data);
      later(720, { type: 'planResult', op: 'read', ok: true, text: 'Read ' + data.items.length + ' items from ' + v.name });
    } else if (m.type === 'planProfile') {
      var pr = profile(m); pr.homeTerrain = terrain(m.home.lat, m.home.lon); demoLos(pr, m);
      (m.threats || []).forEach(function (z) {
        var g0 = terrain(z.lat, z.lon);
        pr.profile.forEach(function (p) { if (p.lat != null && seen(z, g0, p.lat, p.lon, p.amsl)) (p.thr = p.thr || []).push(z.id); });
      });
      later(120, pr);
    } else if (m.type === 'planWrite') {
      var n = m.items.length;
      for (var j = 0; j <= 10; j++) later(j * 90, { type: 'planProgress', op: 'write', pct: j * 10, text: 'Uploading WP ' + Math.round(n * j / 10) });
      later(1000, { type: 'planResult', op: 'write', ok: true, text: 'Mission written to ' + m.key + ': ' + n + ' items' + (m.fence ? '; fence written (' + m.fence.zones.length + ' zones)' + (m.fence.enable ? '; fence enabled' : '') : '') });
    }
  }
  return {
    start: function (f, r) { cb = f; reply = r; f(state()); setInterval(function () { f(state()); }, 250); },
    handle: function (m) {
      if (/^plan/.test(m.type)) return plan(m);
      if (/^zone/.test(m.type)) return zones(m);
      if (/^link/.test(m.type)) return linkMsg(m);
      if (/^mission/.test(m.type)) return libMsg(m);
      if (m.type === 'layers') { if (m.viewshed != null) layers.viewshed = m.viewshed; if (m.weather != null) layers.weather = m.weather; if (m.source) layers.source = m.source; }
      if (m.type === 'select') active = m.key;
      if (cb) cb(state());
    }
  };
})();
