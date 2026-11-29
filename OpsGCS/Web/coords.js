/* Coordinate conversions for the map cursor: WGS84, EPSG:2100 (GGRS87 / Greek Grid) and MGRS.
   Pure functions, no dependencies. Checked against PROJ / pyproj and the GeographicLib MGRS code
   (Greek Grid within 1 mm over Greece; MGRS identical to 1 m on 800 points worldwide). */
(function (root) {
  'use strict';
  var D2R = Math.PI / 180;

  function ellipsoid(a, invF) { var f = 1 / invF; return { a: a, f: f, e2: f * (2 - f) }; }
  var WGS84 = ellipsoid(6378137, 298.257223563);
  var GRS80 = ellipsoid(6378137, 298.257222101);

  function toEcef(lat, lon, h, el) {
    var p = lat * D2R, l = lon * D2R, s = Math.sin(p), c = Math.cos(p);
    var N = el.a / Math.sqrt(1 - el.e2 * s * s);
    return [(N + h) * c * Math.cos(l), (N + h) * c * Math.sin(l), (N * (1 - el.e2) + h) * s];
  }
  function fromEcef(x, y, z, el) {
    var lon = Math.atan2(y, x), p = Math.sqrt(x * x + y * y);
    var lat = Math.atan2(z, p * (1 - el.e2)), h = 0;
    for (var i = 0; i < 6; i++) {
      var s = Math.sin(lat), N = el.a / Math.sqrt(1 - el.e2 * s * s);
      h = p / Math.cos(lat) - N;
      lat = Math.atan2(z, p * (1 - el.e2 * N / (N + h)));
    }
    return { lat: lat / D2R, lon: lon / D2R, h: h };
  }

  // Transverse Mercator, Krüger series to n^6 (sub-millimetre inside a zone and well beyond it)
  function tm(lat, lon, lon0, k0, fe, fn, el) {
    var n = el.f / (2 - el.f), n2 = n * n, n3 = n2 * n, n4 = n3 * n, n5 = n4 * n, n6 = n5 * n;
    var A = el.a / (1 + n) * (1 + n2 / 4 + n4 / 64 + n6 / 256);
    var al = [0,
      n / 2 - 2 * n2 / 3 + 5 * n3 / 16 + 41 * n4 / 180 - 127 * n5 / 288 + 7891 * n6 / 37800,
      13 * n2 / 48 - 3 * n3 / 5 + 557 * n4 / 1440 + 281 * n5 / 630 - 1983433 * n6 / 1935360,
      61 * n3 / 240 - 103 * n4 / 140 + 15061 * n5 / 26880 + 167603 * n6 / 181440,
      49561 * n4 / 161280 - 179 * n5 / 168 + 6601661 * n6 / 7257600,
      34729 * n5 / 80640 - 3418889 * n6 / 1995840,
      212378941 * n6 / 319334400];
    var e = Math.sqrt(el.e2), p = lat * D2R, dl = (lon - lon0) * D2R;
    var t = Math.sinh(Math.atanh(Math.sin(p)) - e * Math.atanh(e * Math.sin(p)));
    var xi = Math.atan2(t, Math.cos(dl)), eta = Math.atanh(Math.sin(dl) / Math.sqrt(1 + t * t));
    var x = eta, y = xi;
    for (var j = 1; j <= 6; j++) {
      x += al[j] * Math.cos(2 * j * xi) * Math.sinh(2 * j * eta);
      y += al[j] * Math.sin(2 * j * xi) * Math.cosh(2 * j * eta);
    }
    return { e: fe + k0 * A * x, n: fn + k0 * A * y };
  }

  /** EPSG:2100 Greek Grid (GGRS87, TM lon0 24°, k 0.9996). Datum shift as EPSG:1272 (GGRS87 to WGS 84 (1)). */
  function toGreekGrid(lat, lon) {
    var w = toEcef(lat, lon, 0, WGS84);
    var g = fromEcef(w[0] + 199.87, w[1] - 74.79, w[2] - 246.62, GRS80);
    return tm(g.lat, g.lon, 24, 0.9996, 500000, 0, GRS80);
  }

  function utmZone(lat, lon) {
    var z = Math.floor((lon + 180) / 6) + 1;
    if (z > 60) z = 60;
    if (lat >= 56 && lat < 64 && lon >= 3 && lon < 12) z = 32;
    if (lat >= 72 && lat < 84) {
      if (lon >= 0 && lon < 9) z = 31; else if (lon >= 9 && lon < 21) z = 33;
      else if (lon >= 21 && lon < 33) z = 35; else if (lon >= 33 && lon < 42) z = 37;
    }
    return z;
  }
  function toUtm(lat, lon) {
    var z = utmZone(lat, lon);
    var r = tm(lat, lon, z * 6 - 183, 0.9996, 500000, lat < 0 ? 10000000 : 0, WGS84);
    return { zone: z, south: lat < 0, e: r.e, n: r.n };
  }

  var BANDS = 'CDEFGHJKLMNPQRSTUVWXX';
  var COLS = 'ABCDEFGHJKLMNPQRSTUVWXYZ';   // 24 letters, no I or O
  var ROWS = 'ABCDEFGHJKLMNPQRSTUV';       // 20 letters
  /** MGRS (AA lettering), 1 m precision, e.g. "34S GH 39511 06160". Null outside 80°S..84°N (UPS not handled). */
  function toMgrs(lat, lon) {
    if (lat < -80 || lat > 84) return null;
    var u = toUtm(lat, lon), set = ((u.zone - 1) % 6) + 1;
    var band = BANDS.charAt(Math.min(20, Math.floor((lat + 80) / 8)));
    var e = Math.floor(u.e + 1e-6), n = Math.floor(u.n + 1e-6);
    var col = COLS.charAt(((set - 1) % 3) * 8 + Math.floor(e / 100000) - 1);
    var row = ROWS.charAt((Math.floor(n / 100000) + (set % 2 === 0 ? 5 : 0)) % 20);
    var pad = function (v) { v = String(v % 100000); return '00000'.slice(v.length) + v; };
    return (u.zone < 10 ? '0' : '') + u.zone + band + ' ' + col + row + ' ' + pad(e) + ' ' + pad(n);
  }

  function dms(v, pos, neg) {
    var h = v < 0 ? neg : pos; v = Math.abs(v);
    var d = Math.floor(v), mf = (v - d) * 60, m = Math.floor(mf), s = (mf - m) * 60;
    if (s >= 59.995) { s = 0; m += 1; } if (m === 60) { m = 0; d += 1; }
    return d + '°' + (m < 10 ? '0' : '') + m + '′' + (s < 9.995 ? '0' : '') + s.toFixed(2) + '″' + h;
  }

  root.OpsCoords = {
    toGreekGrid: toGreekGrid, toUtm: toUtm, toMgrs: toMgrs,
    wgs84: function (lat, lon) { return lat.toFixed(6) + ', ' + lon.toFixed(6); },
    wgs84Dms: function (lat, lon) { return dms(lat, 'N', 'S') + ' ' + dms(lon, 'E', 'W'); },
    greekGrid: function (lat, lon) {
      var g = toGreekGrid(lat, lon);
      return 'E ' + Math.round(g.e) + '  N ' + Math.round(g.n);
    }
  };
  if (typeof module !== 'undefined' && module.exports) module.exports = root.OpsCoords;
})(typeof window !== 'undefined' ? window : this);
