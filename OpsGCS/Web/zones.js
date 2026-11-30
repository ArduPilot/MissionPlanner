/* HCDI GCS zones: geofence (written to the vehicle with the mission), no-fly zones and anti-UAV threat
   zones (a shared picture kept by the host in zones.json). PLAN checks the route against all of them;
   threat reach uses terrain line of sight computed by the host. FLY draws them and the host raises
   alerts when a vehicle enters a no-fly zone or comes within a threat's reach. */
(function () {
  'use strict';
  var Ops = window.Ops;
  if (!Ops) return;
  var $ = Ops.$, esc = Ops.esc, map = Ops.map, send = Ops.send;

  var COL = { 'fence-in': '#4FA3F7', 'fence-out': '#F0883E', 'fence-return': '#4FA3F7', nfz: '#E5484D', threat: '#E05BB5' };
  var KIND = { 'fence-in': 'Fence keep-in', 'fence-out': 'Fence keep-out', 'fence-return': 'Fence return point', nfz: 'No-fly zone', threat: 'Threat' };
  // Generic, notional defaults only: set real figures from the current intelligence picture.
  var PRESETS = [
    { id: 'gun', n: 'Gun / AAA', range: 3000, ceil: 1500 },
    { id: 'manpads', n: 'MANPADS', range: 5000, ceil: 3500 },
    { id: 'shorad', n: 'Short-range SAM', range: 10000, ceil: 6000 },
    { id: 'jammer', n: 'RF jammer', range: 2000, ceil: 0 },
    { id: 'laser', n: 'Directed energy (laser)', range: 1500, ceil: 1000 },
    { id: 'sensor', n: 'Detection sensor (radar / EO)', range: 8000, ceil: 0 },
    { id: 'custom', n: 'Custom', range: 2000, ceil: 0 }
  ];
  function preset(id) { return PRESETS.filter(function (p) { return p.id === id; })[0] || PRESETS[PRESETS.length - 1]; }

  var Z = {
    fence: [], shared: [], sel: null, tab: 'items', draw: null, menu: null,
    show: false, cov: { on: false, alt: 120, cache: {}, req: 0, wait: {} },
    opt: { enable: true, altMax: '' }, sharedSig: '[]', status: {}
  };
  try { var o = JSON.parse(Ops.store('opsgcs.fence.opt') || 'null'); if (o) { Z.opt.enable = o.enable !== false; Z.opt.altMax = o.altMax != null ? o.altMax : ''; } } catch (e) { /* defaults */ }
  try { var ca = parseFloat(Ops.store('opsgcs.zcov.alt')); if (isFinite(ca)) Z.cov.alt = ca; } catch (e) { /* default */ }

  function uid() { return 'z' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6); }
  function all() { return Z.fence.concat(Z.shared); }
  function byId(id) { return all().filter(function (z) { return z.id === id; })[0] || null; }
  function isShared(z) { return z.kind === 'nfz' || z.kind === 'threat'; }
  function clone(x) { return JSON.parse(JSON.stringify(x)); }
  function num(v, d) { var n = parseFloat(v); return isFinite(n) ? n : d; }
  function norm(z) {
    z = clone(z || {});
    z.id = z.id || uid();
    z.shape = z.shape || (z.kind === 'fence-return' ? 'point' : 'circle');
    z.name = z.name || KIND[z.kind] || 'Zone';
    if (z.points) z.points = z.points.map(function (p) { return [+p[0], +p[1]]; });
    return z;
  }

  // ---------------------------------------------------------------- geometry (local flat projection)
  var R = 6371000, D2R = Math.PI / 180;
  function proj(lat0) { var k = Math.cos(lat0 * D2R) * R * D2R; return function (lat, lon) { return [lon * k, lat * R * D2R]; }; }
  function dist(a, b, c, d) {
    var p1 = a * D2R, p2 = c * D2R, dp = (c - a) * D2R, dl = (d - b) * D2R;
    var h = Math.sin(dp / 2) * Math.sin(dp / 2) + Math.cos(p1) * Math.cos(p2) * Math.sin(dl / 2) * Math.sin(dl / 2);
    return 2 * R * Math.asin(Math.min(1, Math.sqrt(h)));
  }
  function dest(lat, lon, az, d) {
    var dr = d / R, b = az * D2R, p1 = lat * D2R, l1 = lon * D2R;
    var p2 = Math.asin(Math.sin(p1) * Math.cos(dr) + Math.cos(p1) * Math.sin(dr) * Math.cos(b));
    var l2 = l1 + Math.atan2(Math.sin(b) * Math.sin(dr) * Math.cos(p1), Math.cos(dr) - Math.sin(p1) * Math.sin(p2));
    return [p2 / D2R, ((l2 / D2R) + 540) % 360 - 180];
  }
  function inPoly(pts, lat, lon) {
    var P = proj(lat), q = P(lat, lon), inside = false;
    for (var i = 0, j = pts.length - 1; i < pts.length; j = i++) {
      var a = P(pts[i][0], pts[i][1]), b = P(pts[j][0], pts[j][1]);
      if ((a[1] > q[1]) !== (b[1] > q[1]) && q[0] < (b[0] - a[0]) * (q[1] - a[1]) / (b[1] - a[1]) + a[0]) inside = !inside;
    }
    return inside;
  }
  function contains(z, lat, lon) {
    if (z.shape === 'circle') return dist(z.lat, z.lon, lat, lon) <= z.radius;
    if (z.shape === 'polygon') return z.points.length >= 3 && inPoly(z.points, lat, lon);
    return false;
  }
  function segX(a, b, c, d) {
    function o(p, q, r) { return (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0]); }
    var d1 = o(c, d, a), d2 = o(c, d, b), d3 = o(a, b, c), d4 = o(a, b, d);
    return ((d1 > 0) !== (d2 > 0)) && ((d3 > 0) !== (d4 > 0));
  }
  /** Whether the straight leg a→b touches the zone (enters it or crosses its edge). */
  function legTouches(z, a, b) {
    if (contains(z, a.lat, a.lon) || contains(z, b.lat, b.lon)) return true;
    var P = proj((a.lat + b.lat) / 2), A = P(a.lat, a.lon), B = P(b.lat, b.lon);
    if (z.shape === 'circle') {
      var C = P(z.lat, z.lon), dx = B[0] - A[0], dy = B[1] - A[1], L2 = dx * dx + dy * dy;
      var t = L2 ? Math.max(0, Math.min(1, ((C[0] - A[0]) * dx + (C[1] - A[1]) * dy) / L2)) : 0;
      var x = A[0] + t * dx - C[0], y = A[1] + t * dy - C[1];
      return Math.sqrt(x * x + y * y) <= z.radius;
    }
    var pts = z.points.map(function (p) { return P(p[0], p[1]); });
    for (var i = 0, j = pts.length - 1; i < pts.length; j = i++) if (segX(A, B, pts[j], pts[i])) return true;
    return false;
  }
  /** Whether the leg stays inside a keep-in zone all the way. */
  function legInside(z, a, b) {
    if (!contains(z, a.lat, a.lon) || !contains(z, b.lat, b.lon)) return false;
    if (z.shape === 'circle') return true; // convex
    var P = proj((a.lat + b.lat) / 2), A = P(a.lat, a.lon), B = P(b.lat, b.lon);
    var pts = z.points.map(function (p) { return P(p[0], p[1]); });
    for (var i = 0, j = pts.length - 1; i < pts.length; j = i++) if (segX(A, B, pts[j], pts[i])) return false;
    return true;
  }
  function area(z) {
    if (z.shape === 'circle') return Math.PI * z.radius * z.radius;
    if (z.shape !== 'polygon') return 0;
    var P = proj(z.points[0][0]), s = 0, q = z.points.map(function (p) { return P(p[0], p[1]); });
    for (var i = 0, j = q.length - 1; i < q.length; j = i++) s += (q[j][0] + q[i][0]) * (q[j][1] - q[i][1]);
    return Math.abs(s / 2);
  }
  function centre(z) {
    if (z.shape !== 'polygon') return [z.lat, z.lon];
    var la = 0, lo = 0;
    z.points.forEach(function (p) { la += p[0]; lo += p[1]; });
    return [la / z.points.length, lo / z.points.length];
  }
  function bounds(z) {
    if (z.shape === 'polygon') return L.latLngBounds(z.points);
    if (z.shape === 'circle') { var n = dest(z.lat, z.lon, 0, z.radius), e = dest(z.lat, z.lon, 90, z.radius), s = dest(z.lat, z.lon, 180, z.radius), w = dest(z.lat, z.lon, 270, z.radius); return L.latLngBounds([s[0], w[1]], [n[0], e[1]]); }
    return L.latLngBounds([z.lat, z.lon], [z.lat, z.lon]);
  }
  function size(z) {
    if (z.shape === 'circle') return 'r ' + Ops.fmtDist(z.radius);
    if (z.shape === 'polygon') return z.points.length + ' pts · ' + (area(z) / 1e6).toFixed(area(z) < 1e7 ? 2 : 1) + ' km²';
    return 'point';
  }

  // ---------------------------------------------------------------- edits (one undo history with the mission)
  function edit(fn, noUndo) {
    var before = JSON.stringify(Z.shared);
    if (!noUndo && Ops.planPushUndo) Ops.planPushUndo();
    fn();
    if (JSON.stringify(Z.shared) !== before) pushShared();
    if (Ops.planChanged) Ops.planChanged(); else render();
  }
  function pushShared() {
    Z.sharedSig = JSON.stringify(Z.shared);
    send({ type: 'zonesSave', zones: Z.shared });
  }
  Ops.on('zonesData', function (m) {
    var sig = JSON.stringify(m.zones || []);
    Z.file = m.file;
    if (sig === Z.sharedSig) return;
    Z.sharedSig = sig;
    Z.shared = (m.zones || []).map(norm);
    if (Z.sel && !byId(Z.sel)) Z.sel = null;
    if (Ops.planChanged) Ops.planChanged(); else render();
  });
  Ops.on('zonesResult', function (m) { Ops.toast(m.text, m.ok ? 3000 : 7000); });

  // ---------------------------------------------------------------- drawing
  function startDraw(kind, shape, presetId) {
    cancelDraw(true);
    if (Z.imp) closeImport();
    Z.draw = { kind: kind, shape: shape, preset: presetId, pts: [], center: null, mouse: null };
    setTab('zones');
    map.doubleClickZoom.disable();
    $('mapwrap').classList.add('z-drawing');
    renderDrawbar();
    renderDraft();
  }
  function cancelDraw(silent) {
    if (!Z.draw) return;
    Z.draw = null;
    map.doubleClickZoom.enable();
    $('mapwrap').classList.remove('z-drawing');
    lyrDraft.clearLayers();
    renderDrawbar();
    if (!silent) Ops.toast('Drawing cancelled');
  }
  function finishDraw() {
    var d = Z.draw;
    if (!d) return;
    var z = { id: uid(), kind: d.kind, shape: d.shape };
    var count = all().filter(function (x) { return x.kind === d.kind; }).length + 1;
    if (d.shape === 'polygon') {
      if (d.pts.length < 3) { Ops.toast('A polygon needs at least 3 corners'); return; }
      z.points = d.pts.slice();
    } else if (d.shape === 'circle') {
      if (!d.center) { Ops.toast('Click the centre first'); return; }
      z.lat = d.center[0]; z.lon = d.center[1];
      z.radius = Math.max(20, Math.round(d.radius || (d.kind === 'threat' ? preset(d.preset).range : 500)));
    } else {
      if (!d.center) return;
      z.lat = d.center[0]; z.lon = d.center[1];
    }
    if (d.kind === 'threat') {
      var p = preset(d.preset);
      z.preset = p.id; z.name = p.n + ' ' + count; z.siteH = 2; z.effCeil = p.ceil; z.effFloor = 0; z.los = true;
    } else if (d.kind === 'nfz') { z.name = 'No-fly ' + count; z.enforce = false; }
    else if (d.kind === 'fence-in') z.name = 'Keep-in ' + count;
    else if (d.kind === 'fence-out') z.name = 'Keep-out ' + count;
    else z.name = 'Fence return';
    cancelDraw(true);
    edit(function () {
      if (z.kind === 'fence-return') Z.fence = Z.fence.filter(function (x) { return x.kind !== 'fence-return'; });
      (isShared(z) ? Z.shared : Z.fence).push(z);
      Z.sel = z.id;
    });
    Ops.toast(z.name + ' added' + (isShared(z) ? ' to the shared zone picture' : ' to this mission\'s fence'));
  }
  map.on('click', function (e) {
    var d = Z.draw;
    if (!d) return;
    var ll = [e.latlng.lat, e.latlng.lng];
    if (d.shape === 'polygon') {
      if (d.pts.length >= 3) {
        var f = map.latLngToContainerPoint(d.pts[0]);
        if (f.distanceTo(e.containerPoint) < 12) { finishDraw(); return; }
      }
      d.pts.push(ll);
    } else if (d.shape === 'circle') {
      if (!d.center || d.kind === 'threat') {
        d.center = ll;
        if (d.kind === 'threat') { finishDraw(); return; }
      } else { d.radius = dist(d.center[0], d.center[1], ll[0], ll[1]); finishDraw(); return; }
    } else { d.center = ll; finishDraw(); return; }
    renderDraft(); renderDrawbar();
  });
  map.on('dblclick', function () { if (Z.draw && Z.draw.shape === 'polygon' && Z.draw.pts.length >= 3) finishDraw(); });
  map.on('mousemove', function (e) { if (Z.draw) { Z.draw.mouse = [e.latlng.lat, e.latlng.lng]; renderDraft(); } });
  document.addEventListener('keydown', function (e) {
    if (!Z.draw) return;
    var t = e.target && e.target.tagName;
    if (t === 'INPUT' || t === 'SELECT' || t === 'TEXTAREA') return;
    if (e.key === 'Escape') { cancelDraw(); e.stopPropagation(); }
    else if (e.key === 'Enter') finishDraw();
    else if (e.key === 'Backspace' && Z.draw.pts.length) { Z.draw.pts.pop(); renderDraft(); renderDrawbar(); e.preventDefault(); }
  }, true);

  // ---------------------------------------------------------------- map layers
  map.createPane('zonePane').style.zIndex = 380;
  map.createPane('zoneHandles').style.zIndex = 660; // above the zone labels (tooltip pane 650)
  var cv = L.canvas({ pane: 'zonePane', padding: 0.3 });
  var lyr = L.layerGroup(), lyrCov = L.layerGroup(), lyrEdit = L.layerGroup(), lyrDraft = L.layerGroup().addTo(map);
  function visible() { return Z.show || !!Z.draw || (Ops.screen() === 'PLAN' && Z.tab === 'zones'); }
  function editable() { return Ops.screen() === 'PLAN' && Z.tab === 'zones' && !Z.draw; }

  function style(z, sel) {
    var c = COL[z.kind];
    var s = { pane: 'zonePane', renderer: cv, color: c, weight: sel ? 3 : 2, opacity: .95, fillColor: c, fillOpacity: .12 };
    if (z.kind === 'fence-in') { s.dashArray = '8 6'; s.fillOpacity = .03; }
    if (z.kind === 'nfz') s.fillOpacity = .18;
    if (z.kind === 'threat') { s.fillOpacity = Z.cov.on ? 0 : .07; s.dashArray = '2 5'; s.weight = sel ? 3 : 2; }
    return s;
  }
  var mapSig = '', shapes = {};
  function renderMap() {
    var on = visible(), ed = editable();
    var s = JSON.stringify([on, ed, Z.sel, Z.fence, Z.shared, Z.cov.on, Z.status, Ops.screen()]);
    if (s === mapSig) return;
    mapSig = s;
    lyr.clearLayers(); lyrEdit.clearLayers(); shapes = {};
    if (!on) { map.removeLayer(lyr); map.removeLayer(lyrEdit); return; }
    lyr.addTo(map); lyrEdit.addTo(map);
    all().forEach(function (z) {
      var sel = z.id === Z.sel, shape;
      if (z.shape === 'circle') shape = L.circle([z.lat, z.lon], Object.assign({ radius: z.radius, interactive: ed }, style(z, sel)));
      else if (z.shape === 'polygon') shape = L.polygon(z.points, Object.assign({ interactive: ed }, style(z, sel)));
      else {
        shape = L.marker([z.lat, z.lon], { pane: 'zoneHandles', interactive: ed, keyboard: false,
          icon: L.divIcon({ className: '', iconSize: [0, 0], html: '<div class="zret">R</div>' }) });
      }
      shape.addTo(lyr);
      shapes[z.id] = shape;
      if (z.kind === 'threat') L.circleMarker([z.lat, z.lon], { pane: 'zonePane', renderer: cv, radius: 4, color: COL.threat, weight: 2, fillColor: '#0B1017', fillOpacity: 1, interactive: false }).addTo(lyr);
      var st = Ops.screen() === 'PLAN' ? Z.status[z.id] : null; // route status belongs to the PLAN draft
      shape.bindTooltip(esc(z.name) + (st ? ' · ' + esc(st.text) : ''), { permanent: true, direction: z.kind === 'threat' || z.kind === 'fence-return' ? 'top' : 'center', offset: z.kind === 'threat' ? [0, -10] : z.kind === 'fence-return' ? [0, -12] : [0, 0], className: 'ztip k-' + z.kind + (st ? ' ' + st.lvl : '') + (sel ? ' sel' : ''), interactive: false });
      if (ed) shape.on('click', function (e) { L.DomEvent.stopPropagation(e); select(z.id); });
    });
    if (ed && Z.sel) handles(byId(Z.sel));
  }
  function handle(ll, cls, title) {
    return L.marker(ll, { pane: 'zoneHandles', draggable: true, keyboard: false, title: title || '',
      icon: L.divIcon({ className: '', iconSize: [0, 0], html: '<div class="zh ' + cls + '"></div>' }) }).addTo(lyrEdit);
  }
  function handles(z) {
    if (!z) return;
    var start = function () { Ops.planPushUndo && Ops.planPushUndo(); };
    if (z.shape === 'polygon') {
      z.points.forEach(function (p, i) {
        var h = handle(p, 'v', 'Drag to move · double-click to delete');
        h.on('dragstart', start);
        h.on('drag', function (e) { var ll = e.target.getLatLng(); z.points[i] = [ll.lat, ll.lng]; livePoly(z); });
        h.on('dragend', function () { mapSig = ''; edit(function () {}, true); });
        h.on('dblclick', function (e) {
          L.DomEvent.stopPropagation(e);
          if (z.points.length <= 3) { Ops.toast('A polygon keeps at least 3 corners'); return; }
          edit(function () { z.points.splice(i, 1); });
        });
      });
      z.points.forEach(function (p, i) {
        var q = z.points[(i + 1) % z.points.length];
        var h = handle([(p[0] + q[0]) / 2, (p[1] + q[1]) / 2], 'm', 'Drag to add a corner');
        h.on('dragstart', start);
        h.on('dragend', function (e) { var ll = e.target.getLatLng(); mapSig = ''; edit(function () { z.points.splice(i + 1, 0, [ll.lat, ll.lng]); }, true); });
      });
    } else {
      var c = handle([z.lat, z.lon], 'c', 'Drag to move');
      c.on('dragstart', start);
      c.on('dragend', function (e) { var ll = e.target.getLatLng(); mapSig = ''; edit(function () { z.lat = ll.lat; z.lon = ll.lng; }, true); });
      if (z.shape === 'circle') {
        var rh = handle(dest(z.lat, z.lon, 90, z.radius), 'r', 'Drag to change the radius');
        rh.on('dragstart', start);
        rh.on('dragend', function (e) { var ll = e.target.getLatLng(); mapSig = ''; edit(function () { z.radius = Math.max(20, Math.round(dist(z.lat, z.lon, ll.lat, ll.lng))); }, true); });
      }
    }
  }
  function livePoly(z) { var s = shapes[z.id]; if (s && s.setLatLngs) s.setLatLngs(z.points); }
  function renderDraft() {
    lyrDraft.clearLayers();
    var d = Z.draw;
    if (!d) return;
    var c = COL[d.kind];
    if (d.shape === 'polygon') {
      var line = d.pts.slice();
      if (d.mouse) line.push(d.mouse);
      if (line.length > 1) L.polyline(line, { color: c, weight: 2, dashArray: '5 5', interactive: false }).addTo(lyrDraft);
      d.pts.forEach(function (p, i) { L.circleMarker(p, { radius: i ? 4 : 6, color: c, weight: 2, fillColor: '#0B1017', fillOpacity: 1, interactive: false }).addTo(lyrDraft); });
    } else if (d.shape === 'circle' && d.center && d.mouse) {
      var r = dist(d.center[0], d.center[1], d.mouse[0], d.mouse[1]);
      L.circle(d.center, { radius: r, color: c, weight: 2, dashArray: '5 5', fillOpacity: .05, interactive: false }).addTo(lyrDraft);
      L.tooltip({ permanent: true, direction: 'right', className: 'ztip' }).setLatLng(d.mouse).setContent('r ' + Ops.fmtDist(r)).addTo(lyrDraft);
    }
  }

  // ---------------------------------------------------------------- threat reach (terrain LOS) from the host
  function covKey(z) { return JSON.stringify([z.lat, z.lon, z.radius, z.siteH, z.effCeil, z.effFloor, z.los, Z.cov.alt]); }
  var covSig = '';
  function renderCov() {
    var on = Z.cov.on && visible();
    var threats = Z.shared.filter(function (z) { return z.kind === 'threat'; });
    var s = JSON.stringify([on, threats.map(covKey), Object.keys(Z.cov.cache).length]);
    if (s === covSig) return;
    covSig = s;
    lyrCov.clearLayers();
    if (!on) { map.removeLayer(lyrCov); covStatus(); return; }
    lyrCov.addTo(map);
    threats.forEach(function (z) {
      var k = covKey(z), c = Z.cov.cache[k];
      if (!c) { requestCov(z, k); return; }
      var n = c.rays.length, half = 180 / n;
      c.rays.forEach(function (r) {
        r[1].forEach(function (sg) {
          var a0 = r[0] - half, a1 = r[0] + half;
          var ring = [dest(z.lat, z.lon, a0, sg[0]), dest(z.lat, z.lon, a1, sg[0]), dest(z.lat, z.lon, a1, sg[1]), dest(z.lat, z.lon, a0, sg[1])];
          L.polygon(ring, { pane: 'zonePane', renderer: cv, stroke: false, fillColor: COL.threat, fillOpacity: .28, interactive: false }).addTo(lyrCov);
        });
      });
    });
    covStatus();
  }
  function requestCov(z, k) {
    if (Z.cov.wait[k]) return;
    var req = ++Z.cov.req;
    Z.cov.wait[k] = req;
    send({ type: 'zoneCoverage', req: req, zone: z, against: Z.cov.alt });
    covStatus();
  }
  Ops.on('zoneCoverage', function (m) {
    var k = null;
    Object.keys(Z.cov.wait).forEach(function (w) { if (Z.cov.wait[w] === m.req) k = w; });
    if (!k) return;
    delete Z.cov.wait[k];
    if (m.error) { Ops.toast('Threat reach not computed: ' + m.error, 6000); return; }
    if (m.pending) { setTimeout(function () { covSig = ''; renderCov(); }, 3000); covStatus(m.pending); return; }
    Z.cov.cache[k] = { rays: m.rays, covered: m.covered, missing: m.terrainMissing };
    covSig = ''; renderCov(); renderList(); renderEditor();
  });
  function covStatus(extra) {
    var busy = Object.keys(Z.cov.wait).length;
    $('zcov-status').textContent = !Z.cov.on ? 'Where each threat can engage' :
      extra || (busy ? 'Computing ' + busy + ' threat' + (busy > 1 ? 's' : '') + '…' : 'Aircraft at ' + Z.cov.alt + ' m above ground · SRTM terrain');
  }

  // ---------------------------------------------------------------- checks (called from PLAN checks)
  function legsOf(ctx) {
    var legs = [], prev = ctx.home ? { lat: ctx.home.lat, lon: ctx.home.lon, seq: 0 } : null;
    ctx.items.forEach(function (it, i) {
      if (!ctx.flown(it)) return;
      var p = { lat: it.lat, lon: it.lon, seq: i + 1 };
      if (prev) legs.push({ a: prev, b: p });
      prev = p;
    });
    return legs;
  }
  function stretches(prof, test) {
    var out = [], cur = null;
    (prof || []).forEach(function (p, i) {
      if (test(p)) {
        if (!cur) cur = { d0: i ? prof[i - 1].d : p.d, d1: p.d, lat: p.lat, lon: p.lon, pts: [] };
        cur.d1 = p.d; cur.pts.push([p.lat, p.lon]);
      } else if (cur) { out.push(cur); cur = null; }
    });
    if (cur) out.push(cur);
    return out;
  }
  function seqsAt(prof, d0, d1) {
    var m = (prof.wpMarks || []).filter(function (w) { return w.seq > 0; }), a = null, b = null;
    m.forEach(function (w) { if (w.d <= d0) a = w.seq; if (b == null && w.d >= d1) b = w.seq; });
    return (a != null ? a : 'home') + '–' + (b != null ? b : 'end');
  }
  function showOnMap(pts) { return { label: 'Show on map', fn: function () { if (pts.length) map.fitBounds(L.latLngBounds(pts).pad(0.4)); } }; }
  function checks(add, ctx) {
    var fails = 0, prof = ctx.prof, legs = legsOf(ctx), st = {};
    var fail = function (z, text, extra) { fails++; st[z.id] = { lvl: 'bad', text: 'route crosses' }; return add('fail', text, extra); };
    var fenceIn = Z.fence.filter(function (z) { return z.kind === 'fence-in'; });
    var fenceOut = Z.fence.filter(function (z) { return z.kind === 'fence-out'; });
    var nfz = Z.shared.filter(function (z) { return z.kind === 'nfz'; });
    var thr = Z.shared.filter(function (z) { return z.kind === 'threat'; });

    if (ctx.home) {
      fenceIn.forEach(function (z) { if (!contains(z, ctx.home.lat, ctx.home.lon)) fail(z, 'Home is outside fence keep-in "' + z.name + '": the vehicle will not arm with the fence on', { fix: zoomFix(z) }); });
      fenceOut.forEach(function (z) { if (contains(z, ctx.home.lat, ctx.home.lon)) fail(z, 'Home is inside fence keep-out "' + z.name + '"', { fix: zoomFix(z) }); });
    }
    legs.forEach(function (l) {
      var name = (l.a.seq ? l.a.seq : 'home') + '→' + l.b.seq;
      fenceIn.forEach(function (z) { if (!legInside(z, l.a, l.b)) fail(z, 'Leg ' + name + ' leaves fence keep-in "' + z.name + '": the vehicle would breach', { seq: l.b.seq, fix: zoomFix(z) }); });
      fenceOut.forEach(function (z) { if (legTouches(z, l.a, l.b)) fail(z, 'Leg ' + name + ' crosses fence keep-out "' + z.name + '": the vehicle would breach', { seq: l.b.seq, fix: zoomFix(z) }); });
      nfz.forEach(function (z) {
        if (z.floor == null && z.ceiling == null && legTouches(z, l.a, l.b)) fail(z, 'Leg ' + name + ' crosses no-fly zone "' + z.name + '"', { seq: l.b.seq, fix: zoomFix(z) });
      });
    });
    // no-fly zones with an altitude band need the planned altitudes: use the profile samples
    if (prof && prof.profile) {
      nfz.filter(function (z) { return z.floor != null || z.ceiling != null; }).forEach(function (z) {
        var s = stretches(prof.profile, function (p) {
          return contains(z, p.lat, p.lon) && (z.floor == null || p.amsl >= z.floor) && (z.ceiling == null || p.amsl <= z.ceiling);
        });
        if (s.length) fail(z, 'Route is inside no-fly zone "' + z.name + '" (' + band(z) + ') between items ' + seqsAt(prof, s[0].d0, s[0].d1), { fix: showOnMap(s[0].pts) });
      });
      var altMax = parseFloat(Z.opt.altMax);
      if (Z.fence.length && Z.opt.enable && isFinite(altMax) && altMax > 0 && prof.homeAmsl != null) {
        var hi = stretches(prof.profile, function (p) { return p.amsl - prof.homeAmsl > altMax; });
        if (hi.length) { fails++; add('fail', 'Route climbs above the fence ceiling of ' + altMax + ' m above home between items ' + seqsAt(prof, hi[0].d0, hi[0].d1), { fix: showOnMap(hi[0].pts) }); }
      }
      thr.forEach(function (z) {
        var s = stretches(prof.profile, function (p) { return p.thr && p.thr.indexOf(z.id) >= 0; });
        if (!s.length) return;
        var len = s.reduce(function (a, x) { return a + (x.d1 - x.d0); }, 0), pts = [];
        s.forEach(function (x) { pts = pts.concat(x.pts); });
        st[z.id] = { lvl: 'warn', text: 'route exposed ' + Ops.fmtDist(len) };
        add('caution', 'Within reach of "' + z.name + '" for ' + Ops.fmtDist(len) + ' (items ' + seqsAt(prof, s[0].d0, s[s.length - 1].d1) + ')' +
          (z.los !== false ? ', with terrain line of sight' : ''), { fix: showOnMap(pts) });
      });
    } else if (thr.length && legs.length) {
      add('pending', 'Threat reach waits for the terrain profile');
    }
    var nf = Z.fence.filter(function (z) { return z.kind !== 'fence-return'; }).length + nfz.filter(function (z) { return z.enforce; }).length;
    if (nf) add('ok', 'Fence: ' + nf + ' zone' + (nf > 1 ? 's' : '') + ' written with the mission' + (Z.opt.enable ? ' and enabled' : ' (left disabled)'));
    var ok = 0;
    all().forEach(function (z) { if (z.kind !== 'fence-return' && !st[z.id]) ok++; });
    if (ok && legs.length && !fails) add('ok', 'Route clear of ' + ok + ' zone' + (ok > 1 ? 's' : ''));
    var changedSt = JSON.stringify(st) !== JSON.stringify(Z.status);
    Z.status = st;
    if (changedSt) mapSig = '';
    return fails;
  }
  function band(z) {
    return (z.floor != null ? Math.round(z.floor) : 'ground') + '–' + (z.ceiling != null ? Math.round(z.ceiling) + ' m AMSL' : 'unlimited');
  }
  function zoomFix(z) { return { label: 'Show', fn: function () { select(z.id); map.fitBounds(bounds(z).pad(0.3)); } }; }

  // ---------------------------------------------------------------- what goes to the vehicle
  function writeFence() {
    var zones = Z.fence.map(clone);
    Z.shared.filter(function (z) { return z.kind === 'nfz' && z.enforce; }).forEach(function (z) {
      var f = clone(z); f.kind = 'fence-out'; f.name = 'No-fly ' + z.name; zones.push(f);
    });
    if (!zones.length) return null;
    var areas = zones.filter(function (z) { return z.kind !== 'fence-return'; }).length;
    var altMax = parseFloat(Z.opt.altMax);
    return {
      msg: { zones: zones, enable: !!Z.opt.enable, altMax: isFinite(altMax) && altMax > 0 ? altMax : null },
      summary: areas + ' zone' + (areas === 1 ? '' : 's') + (zones.some(function (z) { return z.kind === 'fence-return'; }) ? ' + return point' : '') +
        (Z.opt.enable ? ' · enabled' : ' · not enabled') + (isFinite(altMax) && altMax > 0 ? ' · ceiling ' + altMax + ' m' : '')
    };
  }

  // ---------------------------------------------------------------- PLAN left rail: tabs, list, add menu
  function setTab(t) {
    Z.tab = t;
    $('tab-items').classList.toggle('on', t === 'items');
    $('tab-zones').classList.toggle('on', t === 'zones');
    $('tab-items').setAttribute('aria-selected', t === 'items');
    $('tab-zones').setAttribute('aria-selected', t === 'zones');
    document.querySelectorAll('.i-pane').forEach(function (el) { el.hidden = t !== 'items'; });
    document.querySelectorAll('.z-only').forEach(function (el) { el.hidden = t !== 'zones'; });
    $('z-pane').hidden = t !== 'zones';
    if (t !== 'zones') { cancelDraw(true); menu(null); if (Z.imp) { Z.imp = null; lyrImp.clearLayers(); impSig = ''; } }
    Ops.store('opsgcs.plan.tab', t);
    mapSig = ''; covSig = '';
    render();
  }
  $('tab-items').onclick = function () { setTab('items'); };
  $('tab-zones').onclick = function () { setTab('zones'); };

  var MENUS = {
    fence: [['fence-in', 'polygon', 'Keep-in polygon'], ['fence-in', 'circle', 'Keep-in circle'], ['fence-out', 'polygon', 'Keep-out polygon'],
      ['fence-out', 'circle', 'Keep-out circle'], ['fence-return', 'point', 'Return point']],
    nfz: [['nfz', 'polygon', 'Polygon'], ['nfz', 'circle', 'Circle']],
    threat: PRESETS.map(function (p) { return ['threat', 'circle', p.n + ' · ' + Ops.fmtDist(p.range), p.id]; })
  };
  function menu(which, btn) {
    Z.menu = which;
    var m = $('z-menu');
    if (!which) { m.hidden = true; return; }
    m.innerHTML = MENUS[which].map(function (x, i) { return '<button data-i="' + i + '">' + esc(x[2]) + '</button>'; }).join('') +
      (which === 'threat' ? '<div class="z-note">Notional ranges: set real figures from the current intelligence picture.</div>' : '');
    var r = btn.getBoundingClientRect(), pr = $('z-pane').getBoundingClientRect();
    m.style.left = (r.left - pr.left) + 'px';
    m.style.bottom = (pr.bottom - r.top + 4) + 'px';
    m.hidden = false;
    m.onclick = function (e) {
      var b = e.target.closest('button[data-i]');
      if (!b) return;
      var x = MENUS[which][+b.dataset.i];
      menu(null);
      startDraw(x[0], x[1], x[3]);
    };
  }
  document.querySelectorAll('.z-actions button').forEach(function (b) {
    b.onclick = function (e) { e.stopPropagation(); menu(Z.menu === b.dataset.menu ? null : b.dataset.menu, b); };
  });
  document.addEventListener('mousedown', function (e) { if (Z.menu && !e.target.closest('#z-menu') && !e.target.closest('.z-actions')) menu(null); });

  function renderDrawbar() {
    var d = Z.draw, bar = $('z-drawbar');
    if (!d) { bar.hidden = true; return; }
    var what = KIND[d.kind] + (d.kind === 'threat' ? ' · ' + preset(d.preset).n : '') + (d.shape !== 'point' && d.kind !== 'threat' ? ' · ' + d.shape : '');
    var how = d.shape === 'polygon' ? 'Click the map for each corner (' + d.pts.length + ' so far). Click the first corner, double-click or Enter to finish. Backspace removes the last.' :
      d.kind === 'threat' ? 'Click the threat site. Range ' + Ops.fmtDist(preset(d.preset).range) + ', change it after.' :
      d.shape === 'circle' ? (d.center ? 'Click the edge to set the radius.' : 'Click the centre.') : 'Click where the vehicle should go on a fence breach.';
    bar.innerHTML = '<b>' + esc(what) + '</b><span>' + esc(how) + '</span><div class="row">' +
      (d.shape === 'polygon' ? '<button class="pbtn" id="zd-done"' + (d.pts.length < 3 ? ' disabled' : '') + '>Finish</button>' : '') +
      '<button class="pbtn" id="zd-cancel">Cancel (Esc)</button></div>';
    bar.hidden = false;
    if ($('zd-done')) $('zd-done').onclick = finishDraw;
    $('zd-cancel').onclick = function () { cancelDraw(); };
  }

  function select(id) {
    Z.sel = id;
    if (id && Z.tab !== 'zones' && Ops.screen() === 'PLAN') setTab('zones');
    mapSig = ''; edSig = '';
    render();
  }
  var listSig = '';
  function renderList() {
    var groups = [
      ['FENCE · THIS MISSION', Z.fence, 'Written to the vehicle with the mission.'],
      ['NO-FLY ZONES · SHARED', Z.shared.filter(function (z) { return z.kind === 'nfz'; }), 'Kept for every mission. Route crossings fail the checks.'],
      ['THREATS · SHARED', Z.shared.filter(function (z) { return z.kind === 'threat'; }), 'Kept for every mission. Exposed stretches are flagged.']
    ];
    var html = groups.map(function (g) {
      return '<div class="z-grp"><div class="z-gh">' + g[0] + ' <span class="muted">' + g[1].length + '</span></div>' +
        (g[1].length ? g[1].map(function (z) {
          var st = Z.status[z.id], cov = z.kind === 'threat' && Z.cov.on ? Z.cov.cache[covKey(z)] : null;
          return '<button class="z-row' + (z.id === Z.sel ? ' sel' : '') + '" data-id="' + esc(z.id) + '"><i class="zsw k-' + z.kind + '"></i>' +
            '<span class="z-name">' + esc(z.name) + '</span><span class="z-det mono">' + esc(z.kind === 'threat' ? Ops.fmtDist(z.radius) + (z.effCeil > 0 ? ' · ≤' + z.effCeil + ' m' : '') : size(z)) + '</span>' +
            (st ? '<span class="z-st ' + st.lvl + '">' + esc(st.text) + '</span>' : z.kind === 'nfz' && z.enforce ? '<span class="z-st">fenced</span>' : '') +
            (cov ? '<span class="z-st">' + Math.round(cov.covered * 100) + '% reach</span>' : '') + '</button>';
        }).join('') : '<div class="z-empty">' + g[2] + '</div>') + '</div>';
    }).join('');
    if (html !== listSig) { listSig = html; $('z-list').innerHTML = html; }
    var n = all().length;
    $('z-tabcount').textContent = n ? n : '';
  }
  $('z-list').addEventListener('click', function (e) {
    var b = e.target.closest('.z-row');
    if (b) select(b.dataset.id);
  });
  $('z-list').addEventListener('dblclick', function (e) {
    var b = e.target.closest('.z-row'), z = b && byId(b.dataset.id);
    if (z) map.fitBounds(bounds(z).pad(0.3));
  });

  // ---------------------------------------------------------------- PLAN right rail: zone editor / fence settings
  var edSig = '';
  function fld(lbl, id, val, cls, ph) {
    return '<label' + (cls ? ' class="' + cls + '"' : '') + '>' + esc(lbl) + '<input id="' + id + '" value="' + esc(val == null ? '' : val) + '"' +
      (ph ? ' placeholder="' + esc(ph) + '"' : '') + ' autocomplete="off"></label>';
  }
  function renderEditor() {
    if (Z.imp) { renderImport(); return; }
    var ed = $('z-editor'), z = Z.sel ? byId(Z.sel) : null;
    var key = JSON.stringify([z, Z.opt, z && z.kind === 'threat' ? Z.cov.cache[covKey(z)] : null]);
    if (key === edSig && ed.contains(document.activeElement)) return;
    edSig = key;
    if (!z) {
      $('z-ed-title').textContent = 'FENCE SETTINGS';
      ed.innerHTML = '<label class="full chkrow"><input type="checkbox" id="zo-en"' + (Z.opt.enable ? ' checked' : '') + '> Enable the fence on the vehicle after write</label>' +
        fld('CEILING m above home', 'zo-alt', Z.opt.altMax, 'full', 'none') +
        '<div class="hint">ArduPilot keeps the vehicle inside <b>every</b> keep-in zone and outside every keep-out zone. Enabling sets FENCE_TYPE (polygon' +
        ' and, with a ceiling, max altitude), FENCE_ALT_MAX and FENCE_ENABLE; the breach action stays as FENCE_ACTION on the vehicle. No-fly zones marked' +
        ' "enforce" go up as keep-out fences. A mission with no fence zones leaves the vehicle\'s fence as it is.</div>' +
        '<div class="hint">Select a zone in the list or on the map to edit it. Shared zones are saved in ' + esc(Z.file || 'zones.json') + '.</div>';
      $('zo-en').onchange = function () { Z.opt.enable = this.checked; saveOpt(); Ops.planChanged && Ops.planChanged(true); };
      $('zo-alt').onchange = function () { var v = this.value.trim(); Z.opt.altMax = v === '' ? '' : Math.max(0, num(v, 0)); saveOpt(); Ops.planChanged && Ops.planChanged(true); };
      return;
    }
    $('z-ed-title').textContent = KIND[z.kind].toUpperCase();
    var h = fld('NAME', 'ze-name', z.name, 'full');
    if (z.kind === 'fence-in' || z.kind === 'fence-out') {
      h += '<label class="full">TYPE<select id="ze-kind"><option value="fence-in"' + (z.kind === 'fence-in' ? ' selected' : '') + '>Keep-in (stay inside)</option>' +
        '<option value="fence-out"' + (z.kind === 'fence-out' ? ' selected' : '') + '>Keep-out (stay outside)</option></select></label>';
    }
    if (z.kind === 'threat') {
      h += '<label class="full">TYPE<select id="ze-preset">' + PRESETS.map(function (p) { return '<option value="' + p.id + '"' + (p.id === z.preset ? ' selected' : '') + '>' + esc(p.n) + '</option>'; }).join('') + '</select></label>';
    }
    if (z.shape !== 'polygon') h += fld('LAT', 'ze-lat', z.lat.toFixed(7)) + fld('LON', 'ze-lon', z.lon.toFixed(7));
    if (z.shape === 'circle') h += fld(z.kind === 'threat' ? 'RANGE m' : 'RADIUS m', 'ze-rad', Math.round(z.radius), 'full');
    if (z.shape === 'polygon') h += '<div class="hint">' + z.points.length + ' corners · ' + size(z).split(' · ')[1] + '. Drag a corner to move it, drag a small dot between corners to add one, double-click a corner to delete it.</div>';
    if (z.kind === 'nfz') {
      h += fld('FLOOR m AMSL', 'ze-floor', z.floor, '', 'ground') + fld('CEILING m AMSL', 'ze-ceil', z.ceiling, '', 'unlimited') +
        '<label class="full chkrow"><input type="checkbox" id="ze-enf"' + (z.enforce ? ' checked' : '') + '> Enforce on the vehicle as a keep-out fence</label>' +
        (z.enforce && (z.floor != null || z.ceiling != null) ? '<div class="hint lv-caution">The vehicle fence is 2-D: it keeps out at every altitude, not only inside the band.</div>' : '');
    }
    if (z.kind === 'threat') {
      h += fld('MAX HEIGHT m above site', 'ze-ec', z.effCeil || '', '', 'no limit') + fld('MIN HEIGHT m above site', 'ze-ef', z.effFloor || 0) +
        fld('SITE HEIGHT m above ground', 'ze-sh', z.siteH, 'full') +
        '<label class="full chkrow"><input type="checkbox" id="ze-los"' + (z.los !== false ? ' checked' : '') + '> Needs terrain line of sight to engage</label>' +
        fld('NOTES', 'ze-notes', z.notes || '', 'full');
      var c = Z.cov.cache[covKey(z)];
      h += '<div class="hint">' + (c ? 'Reach at ' + Z.cov.alt + ' m above ground: ' + Math.round(c.covered * 100) + ' % of the ring' + (c.missing ? ' (terrain incomplete)' : '') + '. ' :
        'Turn on <b>Threat reach</b> in Map layers to see where it can engage. ') + 'Route stretches within reach show magenta on the altitude profile.</div>';
    }
    h += '<div class="row z-edbtns"><button class="pbtn" id="ze-zoom">Zoom to</button><button class="pbtn danger" id="ze-del">Delete</button></div>';
    if (isShared(z)) h += '<div class="hint">Shared zone: changes apply to every mission and to the FLY alerts.</div>';
    ed.innerHTML = h;
    var set = function (id, fn) {
      var el = $(id);
      if (!el) return;
      el.onchange = function () { var v = el.type === 'checkbox' ? el.checked : el.value.trim(); edSig = ''; edit(function () { fn(v); }); };
      if (el.tagName === 'INPUT' && el.type !== 'checkbox') el.onkeydown = function (e) { if (e.key === 'Enter') el.blur(); };
    };
    set('ze-name', function (v) { z.name = v || z.name; });
    set('ze-kind', function (v) { z.kind = v; });
    set('ze-preset', function (v) {
      var p = preset(v), old = preset(z.preset);
      if (z.name.indexOf(old.n) === 0) z.name = p.n + z.name.slice(old.n.length);
      z.preset = v; z.radius = p.range; z.effCeil = p.ceil;
    });
    set('ze-lat', function (v) { z.lat = Math.max(-90, Math.min(90, num(v, z.lat))); });
    set('ze-lon', function (v) { z.lon = Math.max(-180, Math.min(180, num(v, z.lon))); });
    set('ze-rad', function (v) { z.radius = Math.max(20, Math.round(num(v, z.radius))); });
    set('ze-floor', function (v) { z.floor = v === '' ? null : num(v, null); });
    set('ze-ceil', function (v) { z.ceiling = v === '' ? null : num(v, null); });
    set('ze-enf', function (v) { z.enforce = !!v; });
    set('ze-ec', function (v) { z.effCeil = v === '' ? 0 : Math.max(0, num(v, 0)); });
    set('ze-ef', function (v) { z.effFloor = Math.max(0, num(v, 0)); });
    set('ze-sh', function (v) { z.siteH = Math.max(0, num(v, 2)); });
    set('ze-los', function (v) { z.los = !!v; });
    set('ze-notes', function (v) { z.notes = v; });
    $('ze-zoom').onclick = function () { map.fitBounds(bounds(z).pad(0.3)); };
    $('ze-del').onclick = function () {
      edit(function () {
        Z.fence = Z.fence.filter(function (x) { return x.id !== z.id; });
        Z.shared = Z.shared.filter(function (x) { return x.id !== z.id; });
        Z.sel = null;
      });
      Ops.toast(z.name + ' deleted. Ctrl+Z restores it.');
    };
  }
  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Escape' || !Z.imp || Z.draw) return;
    var t = e.target && e.target.tagName;
    if (t === 'INPUT' || t === 'SELECT' || t === 'TEXTAREA') return;
    closeImport();
  });
  function saveOpt() { Ops.store('opsgcs.fence.opt', JSON.stringify(Z.opt)); edSig = ''; }
  document.addEventListener('keydown', function (e) {
    if (e.key !== 'Delete' || !Z.sel || Z.tab !== 'zones' || Ops.screen() !== 'PLAN') return;
    var t = e.target && e.target.tagName;
    if (t === 'INPUT' || t === 'SELECT' || t === 'TEXTAREA') return;
    e.stopImmediatePropagation();
    $('ze-del') && $('ze-del').click();
  }, true);

  // ---------------------------------------------------------------- map layer toggles (start off, like every layer)
  function renderToggles() {
    $('t-zones').classList.toggle('on', Z.show);
    $('t-zones').setAttribute('aria-pressed', Z.show);
    $('t-zcov').classList.toggle('on', Z.cov.on);
    $('t-zcov').setAttribute('aria-pressed', Z.cov.on);
    $('zcov').classList.toggle('off', !Z.show && !(Ops.screen() === 'PLAN' && Z.tab === 'zones'));
    if (document.activeElement !== $('zcov-alt')) $('zcov-alt').value = Z.cov.alt;
    var n = all().length;
    $('zones-status').textContent = n ? Z.fence.length + ' fence · ' + Z.shared.filter(function (z) { return z.kind === 'nfz'; }).length + ' no-fly · ' +
      Z.shared.filter(function (z) { return z.kind === 'threat'; }).length + ' threats' : 'Fence · no-fly · threats';
    $('legend').classList.toggle('zn', visible());
  }
  $('t-zones').onclick = function () { Z.show = !Z.show; render(); };
  $('t-zcov').onclick = function () { Z.cov.on = !Z.cov.on; if (Z.cov.on && !Z.show && !(Ops.screen() === 'PLAN' && Z.tab === 'zones')) Z.show = true; render(); };
  $('zcov-alt').onchange = function () {
    Z.cov.alt = Math.max(0, Math.round(num(this.value, Z.cov.alt)));
    Ops.store('opsgcs.zcov.alt', String(Z.cov.alt));
    render();
  };
  $('zcov-alt').onkeydown = function (e) { if (e.key === 'Enter') this.blur(); };

  // ---------------------------------------------------------------- KML / KMZ import
  // The host parses the file (KMZ is a zip) and returns shapes; the page decides what each becomes.
  var IMP_KINDS = {
    polygon: ['nfz', 'fence-in', 'fence-out'],
    circle: ['nfz', 'fence-in', 'fence-out', 'threat'],
    point: ['threat', 'fence-return']
  };
  var IMP_AS = [['nfz', 'No-fly zones (shared)'], ['fence-in', 'Fence keep-in (this mission)'], ['fence-out', 'Fence keep-out (this mission)'], ['threat', 'Threats (shared)']];
  var IMP_LBL = { nfz: 'No-fly', 'fence-in': 'Keep-in', 'fence-out': 'Keep-out', threat: 'Threat', 'fence-return': 'Return point' };
  var FENCE_SOFT_MAX = 100; // corners; vehicle fence storage varies by board and firmware

  function geoSig(z) {
    var r = function (v) { return Math.round(v * 1e6); };
    if (z.shape === 'polygon') return 'p' + z.points.map(function (p) { return r(p[0]) + ',' + r(p[1]); }).join(';');
    if (z.shape === 'circle') return 'c' + r(z.lat) + ',' + r(z.lon) + ',' + Math.round(z.radius);
    return 'x' + r(z.lat) + ',' + r(z.lon);
  }
  function impAllowed(it, kind) { return IMP_KINDS[it.shape].indexOf(kind) >= 0; }
  function impDefault(it, as) { return impAllowed(it, as) ? as : IMP_KINDS[it.shape][0]; }

  function openImport(m) {
    var have = {};
    all().forEach(function (z) {
      have[geoSig(z)] = true;
      if (z.shape !== 'polygon') have[geoSig({ shape: 'point', lat: z.lat, lon: z.lon })] = true; // a point imported earlier became a threat circle
    });
    var as = Z.impAs || 'nfz';
    Z.imp = {
      file: m.file, title: m.title, skipped: m.skipped || [], warnings: m.warnings || [], preset: Z.impPreset || 'custom',
      items: (m.items || []).map(function (it, i) {
        var dup = !!have[geoSig(it)];
        return { i: i, src: it, on: !dup, dup: dup, kind: impDefault(it, as) };
      })
    };
    cancelDraw(true); menu(null);
    Z.sel = null;
    if (Z.tab !== 'zones') setTab('zones');
    edSig = ''; impSig = '';
    render();
    fitImport();
  }
  function closeImport() { Z.imp = null; edSig = ''; impSig = ''; lyrImp.clearLayers(); render(); }
  function fitImport(only) {
    var b = null;
    Z.imp.items.forEach(function (x) {
      if (only != null && x.i !== only) return;
      var bb = x.src.shape === 'point' ? L.latLngBounds([x.src.lat, x.src.lon], [x.src.lat, x.src.lon]) : bounds(x.src);
      b = b ? b.extend(bb) : bb;
    });
    if (b) map.fitBounds(b.pad(0.25), { maxZoom: 16 });
  }

  Ops.on('zonesImportResult', function (m) {
    if (!m.ok) { Ops.toast(m.text || 'Import failed', 8000); return; }
    if (!(m.items || []).length) {
      Ops.toast('Nothing to import from ' + m.file + (m.skipped && m.skipped.length ? ': ' + m.skipped.join(', ') : '') +
        (m.warnings && m.warnings.length ? '. ' + m.warnings.join(' ') : ''), 8000);
      return;
    }
    openImport(m);
  });

  var lyrImp = L.layerGroup().addTo(map), impSig = '';
  function renderImpMap() {
    var s = Z.imp ? JSON.stringify([Z.imp.file, Z.imp.items.map(function (x) { return [x.on, x.kind]; }), Z.imp.preset]) : '';
    if (s === impSig) return;
    impSig = s;
    lyrImp.clearLayers();
    if (!Z.imp) return;
    Z.imp.items.forEach(function (x) {
      var it = x.src, c = x.on ? COL[x.kind] : '#8A96A8', o = { pane: 'zonePane', renderer: cv, color: c, weight: 2, dashArray: '6 5', opacity: x.on ? .95 : .5, fillColor: c, fillOpacity: x.on ? .1 : 0, interactive: true };
      var sh;
      if (it.shape === 'polygon') sh = L.polygon(it.holes ? [it.points].concat(it.holes) : it.points, o);
      else if (it.shape === 'circle') sh = L.circle([it.lat, it.lon], Object.assign({ radius: it.radius }, o));
      else if (x.kind === 'threat') sh = L.circle([it.lat, it.lon], Object.assign({ radius: preset(Z.imp.preset).range }, o));
      else sh = L.circleMarker([it.lat, it.lon], Object.assign({ radius: 6 }, o));
      sh.bindTooltip(esc(it.name), { permanent: true, direction: 'center', className: 'ztip k-' + x.kind, interactive: false }).addTo(lyrImp);
      sh.on('click', function (e) { L.DomEvent.stopPropagation(e); x.on = !x.on; edSig = ''; render(); });
    });
  }

  function impDetail(x) {
    var it = x.src, d = [], w = [];
    if (it.folder) d.push(it.folder);
    if (it.shape === 'polygon') d.push(it.points.length + ' corners · ' + (area(it) / 1e6).toFixed(area(it) < 1e7 ? 2 : 1) + ' km²');
    else if (it.shape === 'circle') d.push('circle r ' + Ops.fmtDist(it.radius));
    else d.push(x.kind === 'threat' ? 'point → range ' + Ops.fmtDist(preset(Z.imp.preset).range) : 'point');
    if (it.floor != null || it.ceiling != null) d.push(band(it));
    (it.notes || []).forEach(function (n) { d.push(n); });
    if (x.dup) w.push('already in the zones');
    if (it.selfX) w.push('edges cross each other: fix it in the source' + (x.kind.indexOf('fence') === 0 ? '; the vehicle may reject the fence' : ''));
    if (it.holes && it.holes.length) {
      if (x.kind === 'fence-in') d.push(it.holes.length + ' hole' + (it.holes.length > 1 ? 's' : '') + ' → keep-out zone' + (it.holes.length > 1 ? 's' : ''));
      else if (x.kind !== 'threat') w.push(it.holes.length + ' hole' + (it.holes.length > 1 ? 's' : '') + ' ignored: the zone is treated as solid');
    }
    if ((it.floor != null || it.ceiling != null) && x.kind.indexOf('fence') === 0) w.push('altitude band ignored: the vehicle fence is 2-D');
    if ((it.floor != null || it.ceiling != null) && x.kind === 'threat') w.push('altitude band ignored: set the threat\'s engagement heights');
    return esc(d.join(' · ')) + (w.length ? ' · <span class="w">' + esc(w.join(' · ')) + '</span>' : '');
  }

  function renderImport() {
    var ed = $('z-editor'), I = Z.imp;
    var key = JSON.stringify(['imp', I.file, I.items.map(function (x) { return [x.on, x.kind]; }), I.preset]);
    if (key === edSig && ed.contains(document.activeElement)) return;
    edSig = key;
    $('z-ed-title').textContent = 'IMPORT · ' + (I.file || 'KML').toUpperCase();
    var on = I.items.filter(function (x) { return x.on; });
    var anyThreat = I.items.some(function (x) { return x.kind === 'threat'; });
    var fenceCorners = Z.fence.reduce(function (a, z) { return a + (z.shape === 'polygon' ? z.points.length : z.shape === 'circle' ? 1 : 0); }, 0) +
      on.reduce(function (a, x) {
        if (x.kind !== 'fence-in' && x.kind !== 'fence-out') return a;
        var n = x.src.shape === 'polygon' ? x.src.points.length : 1;
        if (x.kind === 'fence-in' && x.src.holes) x.src.holes.forEach(function (hh) { n += hh.length; });
        return a + n;
      }, 0);
    var h = '<div class="zi-head"><label class="full">IMPORT ALL AS<select id="zi-as">' +
      IMP_AS.map(function (a) { return '<option value="' + a[0] + '"' + (a[0] === (Z.impAs || 'nfz') ? ' selected' : '') + '>' + esc(a[1]) + '</option>'; }).join('') + '</select></label>' +
      (anyThreat ? '<label class="full">THREAT TYPE (points use its range)<select id="zi-preset">' + PRESETS.map(function (p) {
        return '<option value="' + p.id + '"' + (p.id === I.preset ? ' selected' : '') + '>' + esc(p.n + ' · ' + Ops.fmtDist(p.range)) + '</option>';
      }).join('') + '</select></label>' : '') + '</div>';
    h += '<div class="zi-list">' + I.items.map(function (x) {
      var it = x.src;
      return '<div class="zi-row' + (x.on ? '' : ' off') + '" data-i="' + x.i + '"><input type="checkbox" data-on="' + x.i + '"' + (x.on ? ' checked' : '') + ' aria-label="Import ' + esc(it.name) + '">' +
        '<span class="zi-name" data-zoom="' + x.i + '" title="Show on map">' + esc(it.name) + '</span>' +
        '<select data-kind="' + x.i + '">' + IMP_KINDS[it.shape].map(function (k) { return '<option value="' + k + '"' + (k === x.kind ? ' selected' : '') + '>' + IMP_LBL[k] + '</option>'; }).join('') + '</select>' +
        '<div class="zi-det">' + impDetail(x) + '</div></div>';
    }).join('') + '</div>';
    var sum = [], warn = [];
    sum.push(on.length + ' of ' + I.items.length + ' shape' + (I.items.length > 1 ? 's' : '') + ' selected');
    if (I.skipped.length) sum.push('not importable: ' + I.skipped.join(', '));
    I.warnings.forEach(function (w) { warn.push(w); });
    if (fenceCorners > FENCE_SOFT_MAX) warn.push('The fence would have ' + fenceCorners + ' corners. Vehicle fence storage is limited (often around ' + FENCE_SOFT_MAX + '): the write may be refused. Simplify the polygons in the source.');
    if (on.filter(function (x) { return x.kind === 'fence-return'; }).length > 1) warn.push('A fence has one return point: only the last selected one is kept.');
    if (on.some(function (x) { return x.kind === 'threat'; })) warn.push('Threat ranges and heights are notional until you set them from the intelligence picture.');
    h += '<div class="zi-sum">' + esc(sum.join(' · ')) + (warn.length ? '<br><span class="w">' + warn.map(esc).join('<br>') + '</span>' : '') + '</div>';
    h += '<div class="row z-edbtns"><button class="pbtn primary" id="zi-go"' + (on.length ? '' : ' disabled') + '>Import ' + on.length + '</button><button class="pbtn" id="zi-cancel">Cancel</button></div>' +
      '<div class="hint">Click a shape on the map or its tick box to leave it out. Shared kinds go into ' + esc(Z.file || 'zones.json') + ' for every mission; fence kinds stay with this mission.</div>';
    ed.innerHTML = h;
    $('zi-as').onchange = function () {
      Z.impAs = this.value;
      I.items.forEach(function (x) { x.kind = impDefault(x.src, Z.impAs); });
      edSig = ''; render();
    };
    if ($('zi-preset')) $('zi-preset').onchange = function () { I.preset = Z.impPreset = this.value; edSig = ''; render(); };
    ed.querySelectorAll('[data-on]').forEach(function (el) {
      el.onchange = function () { I.items[+el.dataset.on].on = el.checked; edSig = ''; render(); };
    });
    ed.querySelectorAll('[data-kind]').forEach(function (el) {
      el.onchange = function () { I.items[+el.dataset.kind].kind = el.value; edSig = ''; render(); };
    });
    ed.querySelectorAll('[data-zoom]').forEach(function (el) { el.onclick = function () { fitImport(+el.dataset.zoom); }; });
    $('zi-go').onclick = doImport;
    $('zi-cancel').onclick = function () { closeImport(); Ops.toast('Import cancelled'); };
  }

  function doImport() {
    var I = Z.imp, made = [], p = preset(I.preset), nShared = 0, nFence = 0;
    I.items.filter(function (x) { return x.on; }).forEach(function (x) {
      var it = x.src, z = { id: uid(), kind: x.kind, name: it.name };
      if (x.kind === 'fence-return') { z.shape = 'point'; z.lat = it.lat; z.lon = it.lon; }
      else if (it.shape === 'polygon') { z.shape = 'polygon'; z.points = it.points.map(function (q) { return [q[0], q[1]]; }); }
      else { z.shape = 'circle'; z.lat = it.lat; z.lon = it.lon; z.radius = it.shape === 'circle' ? Math.max(20, Math.round(it.radius)) : p.range; }
      if (x.kind === 'nfz') { z.floor = it.floor != null ? it.floor : null; z.ceiling = it.ceiling != null ? it.ceiling : null; z.enforce = false; }
      if (x.kind === 'threat') { z.preset = p.id; z.siteH = 2; z.effCeil = p.ceil; z.effFloor = 0; z.los = true; z.notes = 'Imported from ' + I.file; }
      made.push(z);
      if (x.kind === 'fence-in' && it.holes) it.holes.forEach(function (hole, k) {
        made.push({ id: uid(), kind: 'fence-out', shape: 'polygon', name: it.name + ' hole ' + (k + 1), points: hole.map(function (q) { return [q[0], q[1]]; }) });
      });
    });
    var ret = made.filter(function (z) { return z.kind === 'fence-return'; });
    if (ret.length > 1) made = made.filter(function (z) { return z.kind !== 'fence-return' || z === ret[ret.length - 1]; });
    var file = I.file;
    Z.imp = null; impSig = ''; lyrImp.clearLayers(); edSig = '';
    edit(function () {
      if (ret.length) Z.fence = Z.fence.filter(function (z) { return z.kind !== 'fence-return'; });
      made.forEach(function (z) { if (isShared(z)) { Z.shared.push(z); nShared++; } else { Z.fence.push(z); nFence++; } });
      Z.sel = null;
    });
    var b = null;
    made.forEach(function (z) { b = b ? b.extend(bounds(z)) : bounds(z); });
    if (b) map.fitBounds(b.pad(0.2), { maxZoom: 16 });
    Ops.toast('Imported ' + made.length + ' zone' + (made.length > 1 ? 's' : '') + ' from ' + file +
      (nShared ? ' · ' + nShared + ' shared' : '') + (nFence ? ' · ' + nFence + ' in this mission\'s fence' : '') + '. Ctrl+Z undoes it.', 5000);
  }

  $('z-import').onclick = function () { menu(null); send({ type: 'zonesImport' }); };

  // drop a .kml/.kmz anywhere on the page while in PLAN; WebView2 would otherwise open the file in place of the app
  function hasFiles(e) { var t = e.dataTransfer && e.dataTransfer.types; return !!t && Array.prototype.indexOf.call(t, 'Files') >= 0; }
  var dropDepth = 0;
  document.addEventListener('dragenter', function (e) {
    if (!hasFiles(e)) return;
    e.preventDefault();
    if (Ops.screen() === 'PLAN' && dropDepth++ === 0) $('mapwrap').classList.add('z-dropping');
  });
  document.addEventListener('dragleave', function (e) {
    if (!hasFiles(e)) return;
    if (--dropDepth <= 0) { dropDepth = 0; $('mapwrap').classList.remove('z-dropping'); }
  });
  document.addEventListener('dragover', function (e) {
    if (!hasFiles(e)) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = Ops.screen() === 'PLAN' ? 'copy' : 'none';
  });
  document.addEventListener('drop', function (e) {
    if (!hasFiles(e)) return;
    e.preventDefault();
    dropDepth = 0;
    $('mapwrap').classList.remove('z-dropping');
    if (Ops.screen() !== 'PLAN') { Ops.toast('Open PLAN to import zones from a file'); return; }
    var f = e.dataTransfer.files && e.dataTransfer.files[0];
    if (!f) return;
    if (!/\.km[lz]$/i.test(f.name)) { Ops.toast(f.name + ' is not a KML or KMZ file'); return; }
    if (f.size > 20 * 1024 * 1024) { Ops.toast(f.name + ' is larger than 20 MB'); return; }
    var rd = new FileReader();
    rd.onload = function () { var u = String(rd.result); send({ type: 'zonesImportData', name: f.name, b64: u.slice(u.indexOf(',') + 1) }); };
    rd.onerror = function () { Ops.toast('Could not read ' + f.name); };
    rd.readAsDataURL(f);
    if (e.dataTransfer.files.length > 1) Ops.toast('Importing the first file only (' + f.name + ')');
  });

  // ---------------------------------------------------------------- FLY: what the host reports per vehicle
  Ops.onState(function (s) {
    var hits = [];
    (s.vehicles || []).forEach(function (v) { (v.zones || []).forEach(function (t) { hits.push(v.name + ': ' + t); }); });
    var sig = hits.join('|');
    if (sig !== Z.hitSig) {
      Z.hitSig = sig;
      $('zonehits').hidden = !hits.length;
      $('zonehits').innerHTML = hits.map(function (h) { return '<div>' + esc(h) + '</div>'; }).join('');
    }
    if (Ops.screen() !== 'PLAN') render();
  });

  // ---------------------------------------------------------------- render
  function render() {
    renderToggles();
    renderMap();
    renderImpMap();
    renderCov();
    if (Ops.screen() === 'PLAN') { renderList(); if (Z.tab === 'zones') renderEditor(); renderDrawbar(); }
  }
  Ops.onScreen(function () { if (Ops.screen() !== 'PLAN') { cancelDraw(true); if (Z.imp) { Z.imp = null; lyrImp.clearLayers(); impSig = ''; edSig = ''; } } mapSig = ''; covSig = ''; render(); });

  Ops.zones = {
    fenceGet: function () { return clone(Z.fence); },
    fenceSet: function (arr) { Z.fence = (arr || []).map(norm); if (Z.sel && !byId(Z.sel)) Z.sel = null; mapSig = ''; },
    sharedGet: function () { return clone(Z.shared); },
    sharedSet: function (arr, save) {
      var next = (arr || []).map(norm);
      if (JSON.stringify(next) === JSON.stringify(Z.shared)) return;
      Z.shared = next; mapSig = '';
      if (Z.sel && !byId(Z.sel)) Z.sel = null;
      if (save) pushShared();
    },
    threats: function () { return Z.shared.filter(function (z) { return z.kind === 'threat'; }); },
    checks: checks, writeFence: writeFence, render: render,
    drawing: function () { return !!Z.draw; }
  };

  setTab(Ops.store('opsgcs.plan.tab') === 'zones' ? 'zones' : 'items');
  send({ type: 'zonesGet' });
})();
