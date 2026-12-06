/**
 * Kinovea Swim · the race report, 2nd version (Apps Script 2.22.0; 2.23.0: «Πού κρύβεται ο χρόνος» in the place of the target time;
 * 2.24.0: how far behind the reference each phase is, in %, and the whole time it loses, in the place of the gains of half the way;
 * 2.24.1: the last metres against the PB and the reference only at the same distance as the race's; 2.25.0: what the comparison
 * means in the place of the recommendations, and the conclusion of the whole race; 2.26.0: the slides of the race, the
 * pages at the end of the video (16:9) and the posts for the social media of the federation (4:5); 2.26.1: the start in the chart of
 * the post of the speed).
 *
 * The pages of the templates approved by the analysts on 24.11.2026 (SwimAnalysis/report_templates, 2nd version), made from the real
 * analysis of a race: the race, the personal best (a stored analysis of the athlete) and the reference (elite times). One self-contained
 * HTML page per report (inline SVG charts, A4 pages): Kinovea prints it to PDF with Edge on the analysis computer and sends the PDF back
 * ('pdfStore'), so that the PDF is exactly the template. Everything the pages show comes from swimAnalyze_ and the values Kinovea sends,
 * the same numbers as the sheet of the report and the graphics of the video. A value that is missing (not marked, no PB, a reference
 * with times only) is shown as «–» and compared with nothing.
 *
 * All in one namespace (SwimV2): the files of an Apps Script project share their names.
 */
var SwimV2 = (function () {
  'use strict';

  // ---------------------------------------------------------------------------------------------------------------------------
  // (2.34.0) The language of the report
  // ---------------------------------------------------------------------------------------------------------------------------
  // The pages, the slides and the posts in English when the request asks for it (SWIM_LANG_ of SwimRaceAnalysis.gs is 'en'), else as
  // they are written. _t('…'): a text (also a value that came in Greek, as the names of the stretches); _l`…`: a template literal, its key
  // its texts with {0}, {1}… in the place of its values, so that the English puts them where its sentence needs them; tr({…}): a table
  // made when the file loads (in Greek then), translated where it is read. The English: SWIM_V2_EN at the end of the file. A text
  // without English stays as it is (missing() lists them, for the tests).
  const inEnglish = () => typeof SWIM_LANG_ !== 'undefined' && SWIM_LANG_ === 'en';
  const hasEn = k => Object.prototype.hasOwnProperty.call(SWIM_V2_EN, k);
  const MISSING = new Set();
  const KEYS = new Map();
  function _t(s) {
    if (typeof s !== 'string' || !inEnglish()) return s;
    if (hasEn(s)) return SWIM_V2_EN[s];
    if (/[\u0370-\u03FF\u1F00-\u1FFF]/.test(s)) MISSING.add(s);
    return s;
  }
  function _l(strings) {
    const n = arguments.length, args = arguments;
    if (inEnglish()) {
      let key = KEYS.get(strings);
      if (key === undefined) {
        key = strings[0];
        for (let i = 1; i < strings.length; i++) key += '{' + (i - 1) + '}' + strings[i];
        KEYS.set(strings, key);
      }
      if (hasEn(key)) return SWIM_V2_EN[key].replace(/\{(\d+)\}/g, (all, k) => { const i = Number(k) + 1; return i < n ? String(args[i]) : all; });
      MISSING.add(key);
    }
    let text = strings[0];
    for (let i = 1; i < n; i++) text += String(args[i]) + strings[i];
    return text;
  }
  /**
   * (2.36.0) _l for a text with the «15» of the start or of a turn (15 yd, +15, −5/+15, 0–15): in a pool in yards with the «15» of each
   * length at the 15 m mark (Kinovea 2.49.0, ev.mark) its label (16.4) in the texts of the template, never in its values; _l elsewhere.
   */
  function _m(ev) {
    return function (strings) {
      const n = arguments.length, args = arguments;
      if (!markOf(ev)) return _l.apply(null, args);
      if (inEnglish()) {
        let key = strings[0];
        for (let i = 1; i < strings.length; i++) key += '{' + (i - 1) + '}' + strings[i];
        if (hasEn(key)) return fix15(ev, SWIM_V2_EN[key]).replace(/\{(\d+)\}/g, (all, k) => { const i = Number(k) + 1; return i < n ? String(args[i]) : all; });
        MISSING.add(key);
      }
      let text = fix15(ev, strings[0]);
      for (let i = 1; i < n; i++) text += String(args[i]) + fix15(ev, strings[i]);
      return text;
    };
  }
  function tr(table) {
    const out = Array.isArray(table) ? [] : {};
    Object.keys(table).forEach(k => Object.defineProperty(out, k, { get: () => _t(table[k]), enumerable: true }));
    return out;
  }
  /** A value that came with the race in Greek (the round, the category, the pool): in English as the sheet writes it (swimL_). */
  const dataT = v => inEnglish() && typeof swimL_ === 'function' && typeof v === 'string' ? swimL_(v) : v;

  const STYLE_NAME = tr({ fs: 'Ελεύθερο', bk: 'Ύπτιο', br: 'Πρόσθιο', fly: 'Πεταλούδα', im: 'Μικτή' });
  const IM_ORDER = ['fly', 'bk', 'br', 'fs'];
  const MEDLEY_RELAY = ['bk', 'br', 'fly', 'fs'];
  const PPC = s => (s === 'fs' || s === 'bk') ? 2 : 1;
  const YD = 0.9144;

  // ---------------------------------------------------------------------------------------------------------------------------
  // Charts (inline SVG)
  // ---------------------------------------------------------------------------------------------------------------------------
  // Inline SVG charts for the report templates. Thin marks, light grid, one y axis, legend for two series or more, direct labels.

  const C = {
    ink: '#0B111A', navy: '#14243A', text: '#1F2D3D', dim: '#5B6B7B', faint: '#8A97A6', grid: '#E6EAEF', axis: '#C9D2DC',
    race: '#2E6BD6', pb: '#8A94A3', ref: '#3F4752', gain: '#1C55B8', gainMark: '#2E6BD6', loss: '#A24A07', lossMark: '#E57B22',
    p1: '#123B8A', p2: '#5A8EDC', p3: '#0E8A7E', p4: '#3F4752', first25: '#123B8A', second25: '#5A8EDC', surface: '#FFFFFF'
  };

  /** A value to draw (not null, not NaN). */
  const isNum = v => typeof v === 'number' && isFinite(v);
  /** A value of a chart with n decimals, «–» when there is none. */
  const fx = (v, n) => isNum(v) ? v.toFixed(n) : '–';
  const esc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

  function niceTicks(min, max, count) {
    if (!(max > min)) { max = min + 1; }
    const span = max - min;
    const raw = span / Math.max(1, count);
    const mag = Math.pow(10, Math.floor(Math.log10(raw)));
    const step = [1, 2, 2.5, 5, 10].map(m => m * mag).find(s => s >= raw) || 10 * mag;
    const lo = Math.floor(min / step) * step, hi = Math.ceil(max / step) * step;
    const ticks = [];
    for (let v = lo; v <= hi + step * 1e-6; v += step) ticks.push(+v.toFixed(10));
    return { lo, hi, step, ticks };
  }

  function marker(shape, x, y, color, r) {
    r = r || 4;
    if (shape === 'square') return `<rect x="${(x - r).toFixed(1)}" y="${(y - r).toFixed(1)}" width="${2 * r}" height="${2 * r}" rx="1.5" fill="${color}" stroke="${C.surface}" stroke-width="1.5"/>`;
    if (shape === 'diamond') return `<path d="M${x.toFixed(1)} ${(y - r - 1).toFixed(1)} L${(x + r + 1).toFixed(1)} ${y.toFixed(1)} L${x.toFixed(1)} ${(y + r + 1).toFixed(1)} L${(x - r - 1).toFixed(1)} ${y.toFixed(1)} Z" fill="${color}" stroke="${C.surface}" stroke-width="1.5"/>`;
    if (shape === 'ring') return `<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r - 0.5}" fill="${C.surface}" stroke="${color}" stroke-width="2"/>`;
    return `<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="${r}" fill="${color}" stroke="${C.surface}" stroke-width="1.5"/>`;
  }

  function dashOf(d) { return d === 'dash' ? '6 4' : d === 'dot' ? '1.5 3.5' : ''; }

  function legend(items, x, y) {
    let out = '', cx = x;
    items.forEach(it => {
      const w = 22;
      if (it.kind === 'bar') out += `<rect x="${cx}" y="${y - 6}" width="12" height="9" rx="2" fill="${it.color}"/>`;
      else {
        out += `<line x1="${cx}" y1="${y - 1.5}" x2="${cx + w - 4}" y2="${y - 1.5}" stroke="${it.color}" stroke-width="2" stroke-dasharray="${dashOf(it.dash)}" stroke-linecap="round"/>`;
        if (it.marker && it.marker !== 'none') out += marker(it.marker, cx + (w - 4) / 2, y - 1.5, it.color, 3.5);
      }
      const tx = cx + (it.kind === 'bar' ? 17 : w + 2);
      out += `<text x="${tx}" y="${y + 2}" class="lg">${esc(it.name)}</text>`;
      cx = tx + it.name.length * 5.6 + 16;
    });
    return out;
  }

  /**
   * Line chart over categories. o: { w, h, cats, series: [{ name, color, dash, values, marker, width, label }], fmt, yTitle, yMin, yMax, ticks,
   * every (x label step), endLabels (true), band: { from, to, color, label }, refLine: { value, label }, legendOff }
   */
  function lineChart(o) {
    o = Object.assign({}, o, { series: o.series.filter(s0 => s0.values.some(isNum)) });
    if (!o.series.length) return '';
    const w = o.w, h = o.h, fmt = o.fmt || (v => v.toFixed(2));
    const showLegend = o.series.length > 1 && !o.legendOff;
    const m = { l: o.ml || 44, r: o.endLabels === false ? 14 : (o.mr || 58), t: showLegend ? 26 : 12, b: o.xTitle ? 34 : 22 };
    const all = [];
    o.series.forEach(s => s.values.forEach(v => { if (v !== null && v !== undefined && isFinite(v)) all.push(v); }));
    if (o.band) { all.push(o.band.from, o.band.to); }
    if (o.refLine) all.push(o.refLine.value);
    let min = o.yMin !== undefined ? o.yMin : Math.min.apply(null, all), max = o.yMax !== undefined ? o.yMax : Math.max.apply(null, all);
    const pad = (max - min) * 0.08 || 0.1;
    if (o.yMin === undefined) min -= pad;
    if (o.yMax === undefined) max += pad;
    const nt = niceTicks(min, max, o.ticks || 4);
    const lo = o.yMin !== undefined ? o.yMin : nt.lo, hi = o.yMax !== undefined ? o.yMax : nt.hi;
    const iw = w - m.l - m.r, ih = h - m.t - m.b;
    const n = o.cats.length;
    const X = i => m.l + (n === 1 ? iw / 2 : iw * i / (n - 1));
    const Y = v => m.t + ih * (1 - (v - lo) / (hi - lo));
    let g = '';
    nt.ticks.filter(t => t >= lo - 1e-9 && t <= hi + 1e-9).forEach(t => {
      g += `<line x1="${m.l}" y1="${Y(t).toFixed(1)}" x2="${w - m.r + 4}" y2="${Y(t).toFixed(1)}" stroke="${C.grid}" stroke-width="1"/>`;
      g += `<text x="${m.l - 6}" y="${(Y(t) + 3).toFixed(1)}" class="ax" text-anchor="end">${esc((o.tickFmt || fmt)(t))}</text>`;
    });
    if (o.band) {
      const y1 = Y(o.band.to), y2 = Y(o.band.from);
      g += `<rect x="${m.l}" y="${y1.toFixed(1)}" width="${iw}" height="${(y2 - y1).toFixed(1)}" fill="${o.band.color || '#EEF3FC'}" opacity="0.9"/>`;
      if (o.band.label) g += `<text x="${m.l + 6}" y="${(y1 + 10).toFixed(1)}" class="an">${esc(o.band.label)}</text>`;
    }
    if (o.refLine) {
      const y = Y(o.refLine.value);
      g += `<line x1="${m.l}" y1="${y.toFixed(1)}" x2="${w - m.r + 4}" y2="${y.toFixed(1)}" stroke="${o.refLine.color || C.dim}" stroke-width="1.2" stroke-dasharray="4 3"/>`;
      if (o.refLine.label) g += `<text x="${m.l + 5}" y="${(y - 4).toFixed(1)}" class="an">${esc(o.refLine.label)}</text>`;
    }
    (o.vlines || []).forEach(vl => {
      const x = (X(vl.at - 1) + X(vl.at)) / 2;
      g += `<line x1="${x.toFixed(1)}" y1="${m.t}" x2="${x.toFixed(1)}" y2="${(m.t + ih).toFixed(1)}" stroke="${C.navy}" stroke-width="1" stroke-dasharray="3 3" opacity="0.55"/>`;
      if (vl.label) g += `<text x="${(x + 4).toFixed(1)}" y="${m.t + 11}" class="an">${esc(vl.label)}</text>`;
    });
    const every = o.every || Math.max(1, Math.ceil(n / 16));
    o.cats.forEach((c, i) => {
      if (i % every !== 0 && i !== n - 1) return;
      if (i !== n - 1 && every > 1 && n - 1 - i < every) return;
      g += `<text x="${X(i).toFixed(1)}" y="${h - m.b + 14}" class="ax" text-anchor="middle">${esc(c)}</text>`;
    });
    g += `<line x1="${m.l}" y1="${(m.t + ih).toFixed(1)}" x2="${w - m.r + 4}" y2="${(m.t + ih).toFixed(1)}" stroke="${C.axis}" stroke-width="1"/>`;
    if (o.xTitle) g += `<text x="${(m.l + iw / 2).toFixed(1)}" y="${h - 4}" class="ax" text-anchor="middle">${esc(o.xTitle)}</text>`;
    if (o.yTitle) g += `<text x="${m.l}" y="${m.t - (showLegend ? 16 : 3)}" class="ax">${esc(o.yTitle)}</text>`;
    const ends = [];
    o.series.forEach((s, k) => {
      let d = '', pen = false;
      s.values.forEach((v, i) => {
        if (v === null || v === undefined || !isFinite(v)) { pen = false; return; }
        d += (pen ? 'L' : 'M') + X(i).toFixed(1) + ' ' + Y(v).toFixed(1) + ' ';
        pen = true;
      });
      g += `<path d="${d}" fill="none" stroke="${s.color}" stroke-width="${s.width || 2}" stroke-dasharray="${dashOf(s.dash)}" stroke-linejoin="round" stroke-linecap="round"/>`;
      if (s.marker !== 'none') {
        const r = n > 20 ? 2.6 : (s.r || 4);
        s.values.forEach((v, i) => { if (v !== null && v !== undefined && isFinite(v)) g += marker(s.marker || 'circle', X(i), Y(v), s.color, r); });
      }
      if (s.pointLabels) {
        s.values.forEach((v, i) => {
          if (v === null || v === undefined || !isFinite(v)) return;
          if (s.pointLabels === 'ends' && i !== 0 && i !== n - 1) return;
          const above = s.labelBelow ? false : true;
          g += `<text x="${X(i).toFixed(1)}" y="${(Y(v) + (above ? -8 : 14)).toFixed(1)}" class="pl" text-anchor="middle">${esc(fmt(v))}</text>`;
        });
      }
      let last = -1;
      s.values.forEach((v, i) => { if (v !== null && v !== undefined && isFinite(v)) last = i; });
      if (last >= 0 && o.endLabels !== false) ends.push({ y: Y(s.values[last]), x: X(last), text: (s.label || s.name), val: fmt(s.values[last]), color: s.color });
    });
    // End labels, nudged apart.
    ends.sort((a, b) => a.y - b.y);
    for (let i = 1; i < ends.length; i++) if (ends[i].y - ends[i - 1].y < 11) ends[i].y = ends[i - 1].y + 11;
    ends.forEach(e => {
      g += `<text x="${(e.x + 8).toFixed(1)}" y="${(e.y + 3).toFixed(1)}" class="el"><tspan fill="${C.text}" font-weight="600">${esc(e.val)}</tspan></text>`;
    });
    if (showLegend) {
      const items = o.series.map(s => ({ name: s.name, color: s.color, dash: s.dash, marker: s.marker || 'circle' }));
      const width = items.reduce((a, it) => a + 24 + it.name.length * 5.1 + 16, 0) - 16;
      g += legend(items, Math.max(m.l + 150, w - m.r - width), 10);
    }
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  /** Vertical bars from zero. o: { w, h, cats, values, color, fmt, labels: 'all'|'none', yTitle, every, colors (per bar) } */
  function barChart(o) {
    const w = o.w, h = o.h, fmt = o.fmt || (v => v.toFixed(2));
    const m = { l: o.ml || 40, r: 10, t: 16, b: 22 };
    if (!o.values.some(isNum)) return '';
    const max = Math.max.apply(null, o.values.filter(isNum));
    const nt = niceTicks(0, max * 1.08, o.ticks || 4);
    const iw = w - m.l - m.r, ih = h - m.t - m.b, n = o.values.length;
    const bw = Math.min(34, iw / n * 0.62), Y = v => m.t + ih * (1 - v / nt.hi);
    let g = '';
    nt.ticks.forEach(t => {
      g += `<line x1="${m.l}" y1="${Y(t).toFixed(1)}" x2="${w - m.r}" y2="${Y(t).toFixed(1)}" stroke="${C.grid}"/>`;
      g += `<text x="${m.l - 6}" y="${(Y(t) + 3).toFixed(1)}" class="ax" text-anchor="end">${esc((o.tickFmt || fmt)(t))}</text>`;
    });
    const every = o.every || 1;
    o.values.forEach((v, i) => {
      const cx = m.l + iw * (i + 0.5) / n;
      if (isNum(v)) {
        const y = Y(v), x = cx - bw / 2, r = Math.min(4, bw / 2), b = m.t + ih;
        const col = (o.colors && o.colors[i]) || o.color || C.race;
        g += `<path d="M${x.toFixed(1)} ${b} L${x.toFixed(1)} ${(y + r).toFixed(1)} Q${x.toFixed(1)} ${y.toFixed(1)} ${(x + r).toFixed(1)} ${y.toFixed(1)} L${(x + bw - r).toFixed(1)} ${y.toFixed(1)} Q${(x + bw).toFixed(1)} ${y.toFixed(1)} ${(x + bw).toFixed(1)} ${(y + r).toFixed(1)} L${(x + bw).toFixed(1)} ${b} Z" fill="${col}"/>`;
        if (o.labels !== 'none') g += `<text x="${cx.toFixed(1)}" y="${(y - 4).toFixed(1)}" class="pl" text-anchor="middle">${esc(fmt(v))}</text>`;
      }
      if (i % every === 0 || i === n - 1) g += `<text x="${cx.toFixed(1)}" y="${h - 7}" class="ax" text-anchor="middle">${esc(o.cats[i])}</text>`;
    });
    g += `<line x1="${m.l}" y1="${m.t + ih}" x2="${w - m.r}" y2="${m.t + ih}" stroke="${C.axis}"/>`;
    if (o.yTitle) g += `<text x="${m.l}" y="${m.t - 5}" class="ax">${esc(o.yTitle)}</text>`;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  /**
   * Vertical bars around zero: below zero (faster, blue), above (slower, orange). o: { w, h, cats, values, fmt, every, yTitle, labels }
   */
  function vDiverging(o) {
    const w = o.w, h = o.h, fmt = o.fmt || (v => { const r = Math.round(v * 100) / 100; return (r > 0 ? '+' : r < 0 ? '−' : '±') + Math.abs(r).toFixed(2); });
    const m = { l: o.ml || 40, r: 10, t: 16, b: 22 };
    const vals = o.values.filter(isNum);
    if (!vals.length) return '';
    const amp = Math.max(0.1, Math.max.apply(null, vals.map(Math.abs))) * 1.15;
    const nt = niceTicks(-amp, amp, 4);
    const lo = Math.min(nt.lo, -nt.step), hi = Math.max(nt.hi, nt.step);
    const iw = w - m.l - m.r, ih = h - m.t - m.b, n = o.values.length;
    const bw = Math.min(26, iw / n * 0.62), Y = v => m.t + ih * (1 - (v - lo) / (hi - lo));
    let g = '';
    nt.ticks.forEach(t => {
      g += `<line x1="${m.l}" y1="${Y(t).toFixed(1)}" x2="${w - m.r}" y2="${Y(t).toFixed(1)}" stroke="${t === 0 ? C.axis : C.grid}"/>`;
      g += `<text x="${m.l - 6}" y="${(Y(t) + 3).toFixed(1)}" class="ax" text-anchor="end">${esc(t === 0 ? '0' : fmt(t))}</text>`;
    });
    const every = o.every || 1;
    o.values.forEach((v, i) => {
      const cx = m.l + iw * (i + 0.5) / n;
      if (isNum(v)) {
        const y0 = Y(0), y1 = Y(v), top = Math.min(y0, y1), hh = Math.max(1, Math.abs(y1 - y0));
        const col = v < 0 ? C.gainMark : C.lossMark;
        g += `<rect x="${(cx - bw / 2).toFixed(1)}" y="${top.toFixed(1)}" width="${bw.toFixed(1)}" height="${hh.toFixed(1)}" rx="${Math.min(3, bw / 3)}" fill="${col}"/>`;
        if (o.labels) g += `<text x="${cx.toFixed(1)}" y="${(v < 0 ? y1 + 11 : y1 - 4).toFixed(1)}" class="pl" text-anchor="middle">${esc(fmt(v))}</text>`;
      }
      if ((i % every === 0 && !(i !== n - 1 && every > 1 && n - 1 - i < every)) || i === n - 1) g += `<text x="${cx.toFixed(1)}" y="${h - 7}" class="ax" text-anchor="middle">${esc(o.cats[i])}</text>`;
    });
    if (o.yTitle) g += `<text x="${m.l}" y="${m.t - 5}" class="ax">${esc(o.yTitle)}</text>`;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  /** Horizontal diverging bars (gains left, losses right). o: { w, items: [{ label, value, note }], fmt, rowH, title } */
  function hDiverging(o) {
    const rowH = o.rowH || 22, w = o.w, labelW = o.labelW || 150, noteW = o.noteW || 0;
    const h = o.items.length * rowH + 22;
    if (!o.items.length) return '';
    const amp = Math.max(o.minAmp || 0.25, Math.max.apply(null, o.items.map(it => isNum(it.value) ? Math.abs(it.value) : 0))) * 1.25;
    const x0 = labelW + (w - labelW - noteW) / 2, half = (w - labelW - noteW) / 2 - 8;
    const X = v => x0 + half * v / amp;
    const fmt = o.fmt || (v => (v > 0.004 ? '+' : v < -0.004 ? '−' : '±') + Math.abs(v).toFixed(2));
    let g = `<text x="${(x0 - 8).toFixed(1)}" y="11" class="ax" text-anchor="end">← ${esc(o.leftLabel || _t('πιο γρήγορα'))}</text>` +
      `<text x="${(x0 + 8).toFixed(1)}" y="11" class="ax">${esc(o.rightLabel || _t('πιο αργά'))} →</text>`;
    o.items.forEach((it, i) => {
      const y = 20 + i * rowH, cy = y + rowH / 2;
      if (i % 2 === 0) g += `<rect x="0" y="${y}" width="${w}" height="${rowH}" fill="#F7F9FB"/>`;
      g += `<text x="6" y="${cy + 3.5}" class="tl">${esc(it.label)}</text>`;
      const v = it.value;
      if (isNum(v)) {
        const a = X(Math.min(0, v)), b = X(Math.max(0, v));
        const col = v < 0 ? C.gainMark : C.lossMark;
        g += `<rect x="${a.toFixed(1)}" y="${cy - 6}" width="${Math.max(1.5, b - a).toFixed(1)}" height="12" rx="3" fill="${col}"/>`;
        const tx = v < 0 ? a - 5 : b + 5;
        g += `<text x="${tx.toFixed(1)}" y="${cy + 3.5}" class="pv" text-anchor="${v < 0 ? 'end' : 'start'}" fill="${v < 0 ? C.gain : C.loss}">${esc(fmt(v))}</text>`;
      } else {
        g += `<text x="${(x0 + 8).toFixed(1)}" y="${cy + 3.5}" class="nt">–</text>`;
      }
      if (it.note && noteW) g += `<text x="${w - noteW + 8}" y="${cy + 3.5}" class="nt">${esc(it.note)}</text>`;
    });
    g += `<line x1="${x0.toFixed(1)}" y1="16" x2="${x0.toFixed(1)}" y2="${h - 2}" stroke="${C.axis}"/>`;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  /** Composition bars: o: { w, rows: [{ label, parts: [{ key, name, value, color }], total }], fmtT } */
  function stacked(o) {
    o = Object.assign({}, o, { rows: o.rows.map(r => Object.assign({}, r, { parts: r.parts.filter(p => isNum(p.value) && p.value > 0) }))
      .filter(r => r.parts.length && isNum(r.total) && r.total > 0) });
    if (!o.rows.length) return '';
    const w = o.w, rowH = 30, labelW = 96, totalW = 64;
    const max = Math.max.apply(null, o.rows.map(r => r.parts.reduce((a, p) => a + p.value, 0)));
    const iw = w - labelW - totalW;
    let g = '';
    o.rows.forEach((r, i) => {
      const y = i * (rowH + 10);
      g += `<text x="0" y="${y + rowH / 2 + 4}" class="tl"${i === 0 ? ' font-weight="700"' : ''}>${esc(r.label)}</text>`;
      let x = labelW;
      r.parts.forEach(p => {
        const pw = iw * p.value / max;
        g += `<rect x="${x.toFixed(1)}" y="${y}" width="${Math.max(0, pw - 2).toFixed(1)}" height="${rowH}" rx="3" fill="${p.color}"/>`;
        const ink = p.ink ? ` fill="${p.ink}"` : '';
        if (pw > 84) g += `<text x="${(x + 7).toFixed(1)}" y="${y + 13}" class="sb"${ink}>${esc(p.name)}</text><text x="${(x + 7).toFixed(1)}" y="${y + 25}" class="sv"${ink}>${esc(o.fmtT(p.value))} · ${(100 * p.value / r.total).toFixed(1)}%</text>`;
        else if (pw > 40) g += `<text x="${(x + pw / 2 - 1).toFixed(1)}" y="${y + 19}" class="sv" text-anchor="middle"${ink}>${esc(o.fmtT(p.value))}</text>`;
        else if (pw > 22) g += `<text x="${(x + pw / 2 - 1).toFixed(1)}" y="${y + 19}" class="sv" text-anchor="middle"${ink}>${(100 * p.value / r.total).toFixed(0)}%</text>`;
        x += pw;
      });
      g += `<text x="${w}" y="${y + rowH / 2 + 4}" class="tv" text-anchor="end">${esc(o.fmtT(r.total))}</text>`;
    });
    const h = o.rows.length * (rowH + 10) - 10;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  // (2.35.0) The labels over the moments of a strip side by side: each as near its moment as it can be without touching the next one
  // (a breakout near 15 m put its label over the one of 15 m). The width of a text: the widths of its letters in Inter (spaces and
  // dots narrow, digits, small and capital letters) × its size (× k, a little more for the bold ones). A label that has room stays
  // where it was (its anchor and its x).
  const textW = (t, size, k) => {
    let em = 0;
    for (const ch of String(t || '')) em += /[\s.,·:;'’()]/.test(ch) ? 0.3 : /[0-9]/.test(ch) ? 0.62 : /[A-ZΑ-ΩΆΈΉΊΌΎΏ]/.test(ch) ? 0.72 : 0.56;
    return em * size * (k || 1);
  };
  function spreadLabels(items, lo, hi, gap) {
    const want = items.map(it => it.anchor === 'start' ? it.x : it.anchor === 'end' ? it.x - it.w : it.x - it.w / 2);
    const L = want.map((v, i) => Math.min(Math.max(v, lo), hi - items[i].w));
    // The ones in the middle give way first (the first and the last stay at the ends of the strip, by their moments).
    for (let i = L.length - 2; i >= 0; i--) L[i] = Math.min(L[i], L[i + 1] - gap - items[i].w);
    L[0] = Math.max(L[0], lo);
    for (let i = 1; i < L.length; i++) L[i] = Math.max(L[i], L[i - 1] + items[i - 1].w + gap);
    return items.map((it, i) => Math.abs(L[i] - want[i]) < 0.5 ? { x: it.x, anchor: it.anchor } : { x: L[i], anchor: 'start' });
  }

  // (2.35.0) The first moment of a start: the push-off from the wall in backstroke (as the phase card and the table of the start say),
  // the block in the other strokes. s: a start (its style: the style of its first metres).
  const blockName = s => s && s.style === 'bk' ? _t('Ώθηση') : _t('Βατήρας');

  /**
   * The start along the first 15 m: block, flight, under water, swimming to 15. o: { w, s (start), pb, ref, fmt, mk } (2.36.0) mk: the
   * place of the 15 m mark in a pool in yards (16.4 yd, its label «16.4»), 15 elsewhere.
   */
  function startStrip(o) {
    const M = o.mk > 0 ? o.mk : 15, L15 = t => M === 15 ? t : t.replace(/(^|[^0-9.,])15(?![0-9]|[.,][0-9])/g, (all, pre) => pre + (Math.round(M * 10) / 10).toFixed(1));
    const w = o.w, h = 150, l = 18, r = 18, X = d => l + (w - l - r) * d / M;
    const s = o.s;
    const zones = [
      { from: 0, to: s.entryDist, name: _t('Πτήση'), color: '#DCE7F7' },
      { from: s.entryDist, to: s.bd, name: _t('Υποβρύχια φάση'), color: '#C5D8F2' },
      { from: s.bd, to: M, name: _t('Κολύμβηση'), color: '#E8EEF5' }
    ];
    let g = '';
    zones.forEach(z => {
      g += `<rect x="${X(z.from).toFixed(1)}" y="54" width="${(X(z.to) - X(z.from) - 2).toFixed(1)}" height="30" rx="4" fill="${z.color}"/>`;
      if (textW(z.name, 11, 1.08) + 6 <= X(z.to) - X(z.from)) g += `<text x="${((X(z.from) + X(z.to)) / 2).toFixed(1)}" y="73" class="zn" text-anchor="middle">${esc(z.name)}</text>`;
    });
    // Distance axis.
    for (let d = 0; d <= 15; d += 5) {
      g += `<line x1="${X(d).toFixed(1)}" y1="88" x2="${X(d).toFixed(1)}" y2="93" stroke="${C.axis}"/>`;
      g += _l`<text x="${X(d).toFixed(1)}" y="104" class="ax" text-anchor="middle">${d} μ.</text>`;
    }
    g += `<line x1="${X(0)}" y1="88" x2="${X(M)}" y2="88" stroke="${C.axis}"/>`;
    const ev = [
      { d: 0, t: s.block, top: blockName(s), sub: o.fmt(s.block) + ' s' },
      { d: s.entryDist, t: s.entryT, top: s.entryHead ? _t('Είσοδος κεφαλιού') : _t('Είσοδος'), sub: o.fmt(s.entryT) + ' s · ' + fx(s.entryDist, 2) + _t(' μ.') },
      { d: s.bd, t: s.bt, top: _t('Έξοδος'), sub: o.fmt(s.bt) + ' s · ' + fx(s.bd, 2) + _t(' μ.') },
      { d: M, t: s.t15, top: L15(_t('15 μ.')), sub: o.fmt(s.t15) + ' s' }
    ];
    const at = spreadLabels(ev.map((e, i) => ({ x: X(e.d), anchor: i === 0 ? 'start' : i === ev.length - 1 ? 'end' : 'middle',
      w: Math.max(textW(e.top, 11.5, 1.08), textW(e.sub, 10)) })), 0, w, 10);
    ev.forEach((e, i) => {
      const x = X(e.d), tx = at[i].x, anchor = at[i].anchor;
      g += `<line x1="${x.toFixed(1)}" y1="40" x2="${x.toFixed(1)}" y2="88" stroke="${C.navy}" stroke-width="1.5"/>`;
      g += `<circle cx="${x.toFixed(1)}" cy="40" r="4.5" fill="${C.navy}"/>`;
      g += `<text x="${tx.toFixed(1)}" y="16" class="et" text-anchor="${anchor}">${esc(e.top)}</text>`;
      g += `<text x="${tx.toFixed(1)}" y="30" class="es" text-anchor="${anchor}">${esc(e.sub)}</text>`;
    });
    // Speeds under the zones.
    const sp = [
      { a: 0, b: s.entryDist, v: s.sigEntryVel, txt: _t('σήμα → είσοδος') },
      { a: s.entryDist, b: s.bd, v: s.entryBoVel, txt: _t('είσοδος → έξοδος') },
      { a: s.bd, b: M, v: s.bo15Vel, txt: L15(s.bo15Slow ? _t('έξοδος → 15 μ. ⚠') : _t('έξοδος → 15 μ.')) }
    ];
    const spAt = spreadLabels(sp.map(z => ({ x: (X(z.a) + X(z.b)) / 2, anchor: 'middle', w: Math.max(textW(fx(z.v, 2) + ' m/s', 11, 1.08), textW(z.txt, 10)) })), 0, w, 10);
    sp.forEach((z, i) => {
      const cx = spAt[i].x, anchor = spAt[i].anchor;
      g += `<text x="${cx.toFixed(1)}" y="124" class="sv2" text-anchor="${anchor}">${fx(z.v, 2)} m/s</text>`;
      g += `<text x="${cx.toFixed(1)}" y="138" class="ax" text-anchor="${anchor}">${esc(z.txt)}</text>`;
    });
    if (isNum(s.kicks)) g += _l`<text x="${((X(s.entryDist) + X(s.bd)) / 2).toFixed(1)}" y="50" class="ax" text-anchor="middle">${s.kicks} δελφινισμοί</text>`;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  /** One turn from −5 to +15: approach, turn, under water, swimming. o: { w, t (turn), fmt, mk } (2.36.0: mk as startStrip) */
  function turnStrip(o) {
    const M = o.mk > 0 ? o.mk : 15, L15 = t => M === 15 ? t : t.replace(/(^|[^0-9.,])15(?![0-9]|[.,][0-9])/g, (all, pre) => pre + (Math.round(M * 10) / 10).toFixed(1));
    const w = o.w, h = 128, l = 18, r = 18, X = d => l + (w - l - r) * (d + 5) / (M + 5);
    const t = o.t;
    const zones = [
      { from: -5, to: 0, name: _t('Προσέγγιση'), color: '#E8EEF5' },
      { from: 0, to: t.bd, name: _t('Στροφή · υποβρύχια φάση'), color: '#C5D8F2' },
      { from: t.bd, to: M, name: _t('Κολύμβηση'), color: '#E8EEF5' }
    ];
    let g = '';
    zones.forEach(z => {
      g += `<rect x="${X(z.from).toFixed(1)}" y="50" width="${(X(z.to) - X(z.from) - 2).toFixed(1)}" height="28" rx="4" fill="${z.color}"/>`;
      if (textW(z.name, 11, 1.08) + 6 <= X(z.to) - X(z.from)) g += `<text x="${((X(z.from) + X(z.to)) / 2).toFixed(1)}" y="68" class="zn" text-anchor="middle">${esc(z.name)}</text>`;
    });
    for (let d = -5; d <= 15; d += 5) {
      g += `<line x1="${X(d).toFixed(1)}" y1="82" x2="${X(d).toFixed(1)}" y2="87" stroke="${C.axis}"/>`;
      g += `<text x="${X(d).toFixed(1)}" y="98" class="ax" text-anchor="middle">${d === 0 ? _t('τοίχος') : (d > 0 ? '+' : '−') + Math.abs(d) + _t(' μ.')}</text>`;
    }
    g += `<line x1="${X(-5)}" y1="82" x2="${X(M)}" y2="82" stroke="${C.axis}"/>`;
    const ev = [
      { d: -5, top: _t('−5 μ.'), sub: '' },
      { d: 0, top: _t('Τοίχος'), sub: o.fmt(t.in5) + _t(' s από −5') },
      { d: t.bd, top: _t('Έξοδος'), sub: fx(t.bd, 1) + _t(' μ.') + (isNum(t.kicks) ? ' · ' + t.kicks + _t(' δελφ.') : typeof t.kicks === 'string' && t.kicks !== '–' ? ' · ' + t.kicks + _t(' δελφ.') : '') },
      { d: M, top: L15(_t('+15 μ.')), sub: o.fmt(t.out15) + _t(' s από τοίχο') }
    ];
    const at = spreadLabels(ev.map((e, i) => ({ x: X(e.d), anchor: i === 0 ? 'start' : i === ev.length - 1 ? 'end' : 'middle',
      w: Math.max(textW(e.top, 11.5, 1.08), textW(e.sub, 10)) })), 0, w, 10);
    ev.forEach((e, i) => {
      const x = X(e.d), tx = at[i].x, anchor = at[i].anchor;
      g += `<line x1="${x.toFixed(1)}" y1="36" x2="${x.toFixed(1)}" y2="82" stroke="${C.navy}" stroke-width="1.5"/>`;
      g += `<circle cx="${x.toFixed(1)}" cy="36" r="4.5" fill="${C.navy}"/>`;
      g += `<text x="${tx.toFixed(1)}" y="13" class="et" text-anchor="${anchor}">${esc(e.top)}</text>`;
      if (e.sub) g += `<text x="${tx.toFixed(1)}" y="27" class="es" text-anchor="${anchor}">${esc(e.sub)}</text>`;
    });
    const under = [_l`στροφή ${o.fmt(t.turnTime)} s · υποβρύχια ${o.fmt(t.uw)} s${isNum(t.vUw) ? ' · ' + t.vUw.toFixed(2) + ' m/s' : ''}`];
    if (isNum(t.vBo15)) under.push(`${t.vBo15.toFixed(2)} m/s${t.bo15Slow ? ' ⚠' : ''}`);
    const uAt = spreadLabels(under.map((u, i) => ({ x: i === 0 ? (X(0) + X(t.bd)) / 2 : (X(t.bd) + X(M)) / 2, anchor: 'middle', w: textW(u, 10) })), 0, w, 10);
    under.forEach((u, i) => { g += `<text x="${uAt[i].x.toFixed(1)}" y="116" class="ax" text-anchor="${uAt[i].anchor}">${u}</text>`; });
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }


  // ---- (2nd version) scorecard bullets, the race in 50s, ΔΑΚ components

  /** One bullet: the athlete (dot), the PB (grey tick), the reference (dark tick), on a scale of the three. */
  function bullet(o) {
    if (!isNum(o.a)) return '';
    const w = o.w, h = 22, vals = [o.a, o.pb, o.ref].filter(isNum);
    let lo = Math.min(...vals), hi = Math.max(...vals);
    const pad = Math.max((hi - lo) * 0.35, Math.abs(hi) * 0.01, 0.02);
    lo -= pad; hi += pad;
    const X = v => 8 + (w - 16) * (o.better === 'lower' ? (hi - v) / (hi - lo) : (v - lo) / (hi - lo));
    let g = `<rect x="4" y="${h / 2 - 4}" width="${w - 8}" height="8" rx="4" fill="#E8EEF5"/>`;
    if (isNum(o.ref)) g += `<rect x="${(X(o.ref) - 1.5).toFixed(1)}" y="${h / 2 - 9}" width="3" height="18" rx="1.5" fill="${C.ref}"/>`;
    if (isNum(o.pb)) g += `<rect x="${(X(o.pb) - 1.5).toFixed(1)}" y="${h / 2 - 7}" width="3" height="14" rx="1.5" fill="${C.pb}"/>`;
    g += `<circle cx="${X(o.a).toFixed(1)}" cy="${h / 2}" r="7" fill="${C.race}" stroke="#fff" stroke-width="2"/>`;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  /** The race in boxes of 50: time, ΔΑΚ, coloured by the ΔΑΚ against the mean of the race (blue better, orange worse). */
  function heatStrip(o) {
    const n = o.items.length, w = o.w;
    const perRow = n <= 10 ? n : n <= 16 ? 8 : n <= 30 ? 10 : 11;
    const rows = Math.ceil(n / perRow), gap = 6, bw = (w - gap * (perRow - 1)) / perRow, bh = n > 16 ? 42 : n > 10 ? 46 : 62;
    const known = o.items.filter(it => isNum(it.dak));
    const mean = known.length ? known.reduce((s0, it) => s0 + it.dak, 0) / known.length : 0;
    const amp = Math.max(0.25, Math.max(0, ...known.map(it => Math.abs(it.dak - mean))));
    let g = '';
    o.items.forEach((it, i) => {
      const r = Math.floor(i / perRow), c = i % perRow, x = c * (bw + gap), y = r * (bh + gap);
      const d = (it.dak - mean) / amp;
      const fill = o.neutral || !isNum(d) ? '#EEF2F7' : d < 0 ? mix('#FFFFFF', '#9DBDF0', Math.min(1, -d)) : mix('#FFFFFF', '#F6C08F', Math.min(1, d));
      g += `<rect x="${x.toFixed(1)}" y="${y}" width="${bw.toFixed(1)}" height="${bh}" rx="7" fill="${fill}" stroke="${it.mark ? C.navy : '#DCE3EB'}" stroke-width="${it.mark ? 1.6 : 1}"/>`;
      const sm = n > 10;
      const xs = n > 16;
      g += `<text x="${(x + bw / 2).toFixed(1)}" y="${y + (xs ? 11 : sm ? 12 : 15)}" class="hs${sm ? ' s' : ''}" text-anchor="middle">${esc(it.label)}</text>`;
      g += `<text x="${(x + bw / 2).toFixed(1)}" y="${y + (xs ? 25.5 : sm ? 27.5 : 36)}" class="hv${sm ? ' s' : ''}" text-anchor="middle">${esc(it.time)}</text>`;
      g += _l`<text x="${(x + bw / 2).toFixed(1)}" y="${y + (xs ? 37.5 : sm ? 40.5 : 53)}" class="hd${sm ? ' s' : ''}" text-anchor="middle">ΔΑΚ ${esc(it.dakText)}</text>`;
    });
    const h = rows * (bh + gap) - gap;
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  function mix(a, b, t) {
    const p = h => [1, 3, 5].map(i => parseInt(h.slice(i, i + 2), 16));
    const A = p(a), B = p(b);
    return '#' + A.map((v, i) => Math.round(v + (B[i] - v) * t).toString(16).padStart(2, '0')).join('');
  }

  /** Vertical stacked bars from zero: o: { w, h, cats, parts: [{ name, color, values }], fmt, totalFmt, every, yTitle } */
  function vStacked(o) {
    const w = o.w, h = o.h, m = { l: 46, r: 12, t: 30, b: 26 };
    const n = o.cats.length;
    const totals = o.cats.map((_, i) => o.parts.every(p => isNum(p.values[i])) ? o.parts.reduce((s0, p) => s0 + p.values[i], 0) : NaN);
    if (!totals.some(isNum)) return '';
    const nt = niceTicks(0, Math.max(...totals.filter(isNum)) * 1.12, 4);
    const iw = w - m.l - m.r, ih = h - m.t - m.b, bw = Math.min(46, iw / n * 0.64), Y = v => m.t + ih * (1 - v / nt.hi);
    let g = '';
    nt.ticks.forEach(t => {
      g += `<line x1="${m.l}" y1="${Y(t).toFixed(1)}" x2="${w - m.r}" y2="${Y(t).toFixed(1)}" stroke="${C.grid}"/>`;
      g += `<text x="${m.l - 6}" y="${(Y(t) + 3.5).toFixed(1)}" class="ax" text-anchor="end">${esc(String(+t.toFixed(1)))}</text>`;
    });
    const every = o.every || 1;
    o.cats.forEach((c, i) => {
      const cx = m.l + iw * (i + 0.5) / n;
      let base = 0;
      if (isNum(totals[i])) o.parts.forEach((p, k) => {
        const v = p.values[i], y0 = Y(base), y1 = Y(base + v);
        g += `<rect x="${(cx - bw / 2).toFixed(1)}" y="${(y1 + (k ? 1 : 0)).toFixed(1)}" width="${bw.toFixed(1)}" height="${Math.max(1, y0 - y1 - (k ? 1 : 0)).toFixed(1)}" rx="${k === o.parts.length - 1 ? 4 : 0}" fill="${p.color}"/>`;
        base += v;
      });
      if (n <= 16 && isNum(totals[i])) g += `<text x="${cx.toFixed(1)}" y="${(Y(totals[i]) - 5).toFixed(1)}" class="pl" text-anchor="middle">${esc((o.totalFmt || (v => v.toFixed(2)))(totals[i]))}</text>`;
      if ((i % every === 0 && !(i !== n - 1 && every > 1 && n - 1 - i < every)) || i === n - 1) g += `<text x="${cx.toFixed(1)}" y="${h - 8}" class="ax" text-anchor="middle">${esc(c)}</text>`;
    });
    g += `<line x1="${m.l}" y1="${m.t + ih}" x2="${w - m.r}" y2="${m.t + ih}" stroke="${C.axis}"/>`;
    if (o.yTitle) g += `<text x="${m.l}" y="12" class="ax">${esc(o.yTitle)}</text>`;
    g += legend(o.parts.map(p => ({ name: p.name, color: p.color, kind: 'bar' })), Math.max(m.l + 160, w - m.r - o.parts.reduce((s, p) => s + 17 + p.name.length * 5.6 + 16, 0)), 14);
    return `<svg viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" class="chart">${g}</svg>`;
  }

  const ch = { C, lineChart, barChart, vDiverging, hDiverging, stacked, startStrip, turnStrip, bullet, heatStrip, vStacked, mix, esc };

  // ---------------------------------------------------------------------------------------------------------------------------
  // Numbers, recommendations and messages
  // ---------------------------------------------------------------------------------------------------------------------------
  // What the numbers of a race show against the reference (or the PB), phase by phase, and what the comparison means (2.25.0: a
  // description for the coach, never what the athlete should do; until 2.24.1 an action and a target).

  // (2.30.0) The numbers rounded half away from zero, as Kinovea shows them on the video (.NET) and as the zones of the ΔΑΚ
  // (swimDak2_): toFixed alone wrote 17.50 for a ΔΑΚ of 17.505 (its binary value is a hair under it), the video 17.51.
  const rnd = (x, k) => Math.round(Math.abs(x) * k + 1e-7) / k;
  const T = x => {
    if (x === null || x === undefined || !isFinite(x)) return '–';
    if (x < 60) return (Math.sign(x) * rnd(x, 100)).toFixed(2);
    let m = Math.floor(x / 60), s = rnd(x - m * 60, 100);
    if (s >= 60) { m++; s = 0; }
    return m + ':' + (s < 10 ? '0' : '') + s.toFixed(2);
  };
  const F = (x, n) => {
    if (x === null || x === undefined || !isFinite(x)) return '–';
    const d = n === undefined ? 2 : n;
    return (x < 0 ? '-' : '') + rnd(x, Math.pow(10, d)).toFixed(d);
  };
  const S = (x, n) => {
    if (x === null || x === undefined || !isFinite(x)) return '–';
    const k = Math.pow(10, n === undefined ? 2 : n), a = rnd(x, k);
    return (a === 0 ? '±' : x < 0 ? '−' : '+') + a.toFixed(n === undefined ? 2 : n);
  };
  const vals = (l, f) => l.map(t => typeof f === 'function' ? f(t) : t[f]);
  /** The mean of the values there are (NaN when there is none), as the averages of the sheet. */
  const avg = (l, f) => { const v = vals(l, f).filter(ok); return v.length ? v.reduce((s0, y) => s0 + y, 0) / v.length : NaN; };
  /** The sum of all the values: NaN when one of them is missing (a part is never counted as the whole); 0 for none. */
  const sum = (l, f) => { const v = vals(l, f); return v.every(ok) ? v.reduce((s0, y) => s0 + y, 0) : NaN; };
  const U = ev => ev.unit === 'yd' ? ' yd' : _t(' μ.');
  // (2.36.0) A pool in yards with the «15» of each length at the 15 m mark (Kinovea 2.49.0, race.mark15): the place of the mark in yd
  // (ev.mark, 16.4) and the place and the label of a checkpoint (16.4, 41.4 …); a checkpoint as it is elsewhere. fix15: the «15» of the
  // start or a turn in a text without values (15 yd, +15, −5/+15, 0–15) as its label.
  const markOf = ev => ev && ev.unit === 'yd' && ev.mark > 0 ? ev.mark : null;
  const MK = ev => markOf(ev) || 15;
  const dPos = (ev, d) => {
    const m = markOf(ev);
    if (!m) return d;
    const off = d - Math.floor((d + 1e-9) / ev.pool) * ev.pool;
    return Math.abs(off - 15) < 1e-9 ? d - 15 + m : d;
  };
  const dLab = (ev, d) => { const q = dPos(ev, d); return q === d ? String(d) : (Math.round(q * 10) / 10).toFixed(1); };
  const fix15 = (ev, s) => markOf(ev) ? String(s).replace(/(^|[^0-9.,{])15(?![0-9]|[.,][0-9])/g, (all, pre) => pre + dLab(ev, 15)) : s;
  const IN_STYLE = tr({ fly: 'στην πεταλούδα', bk: 'στο ύπτιο', br: 'στο πρόσθιο', fs: 'στο ελεύθερο' });
  const kicksText = n => n <= 1 ? _t('ένας δελφινισμός') : n + _t(' δελφινισμοί');
  const end = t => /[.!]$/.test(t.replace(/<[^>]+>/g, '')) ? t : t + '.';
  /** (2.23.0) A title in a sentence: lower case, the ΔΑΚ (an acronym) as it is. */
  const low = t => t.toLowerCase().replace(/δακ/g, _t('ΔΑΚ'));

  /**
   * What the race is compared with in the recommendations: the reference when it has the value of the phase, else the personal best;
   * null when neither has it (no recommendation from a comparison then). { m: the model, name: its name in the text, ref }.
   */
  function against(x, has) {
    if (has(x.ref)) return { m: x.ref, name: _t('αναφορά'), ref: true };
    if (has(x.pb)) return { m: x.pb, name: x.ev.relay ? _t('ρεκόρ ομάδας') : _t('ΑΡ'), ref: false };
    return null;
  }

  /** «value (name value)», the part in brackets only when there is something to compare with. */
  const vs = (v, name, w, n, unit) => `${F(v, n)}${unit || ''}` + (ok(w) ? ` (${name} ${F(w, n)}${unit || ''})` : '');

  /** (2.25.0) The comparison in a sentence: «την αναφορά» / «το ΑΡ» (accusative), «της αναφοράς» / «του ΑΡ» (genitive). */
  const theC = c => c.ref ? _t('την αναφορά') : _t('το ') + c.name;
  const ofC = c => c.ref ? _t('της αναφοράς') : _t('του ') + c.name;
  const nearC = c => c.ref ? _t('στην αναφορά') : _t('στο ') + c.name;
  const TheC = c => c.ref ? _t('Η αναφορά') : _t('Το ') + c.name;

  /** (2.25.0) How much a speed is above (+) or below (−) another, in % with a decimal comma. */
  const VP = (v, w) => ok(v) && ok(w) && w > 0 ? P(100 * (v - w) / w) : '–';

  /**
   * (2.25.0) Where the speed of the swimming differs from the comparison: speed = rate × cycle length, so the difference of the speed is
   * the one of the rate and the one of the cycle length (their logarithms add up). A sentence of what the numbers show, the part that
   * weighs most ('main': 'sl', 'sr' or 'both') and a short phrase for the conclusion; null without the rate and the cycle length.
   */
  function swimParts(mine, theirs, name) {
    if (!ok(mine.sl) || !ok(theirs.sl) || !ok(mine.sr) || !ok(theirs.sr) || !(theirs.sl > 0) || !(theirs.sr > 0)) return null;
    const lsl = Math.log(mine.sl / theirs.sl), lsr = Math.log(mine.sr / theirs.sr), lv = lsl + lsr;
    const sl = VP(mine.sl, theirs.sl), sr = VP(mine.sr, theirs.sr);
    const slTxt = _l`μήκος κύκλου ${F(mine.sl)} μ. (${name} ${F(theirs.sl)}, ${sl})`, srTxt = _l`συχνότητα ${F(mine.sr, 1)} (${name} ${F(theirs.sr, 1)}, ${sr})`;
    let text, main, why;
    if (lv < 0 && lsl < 0 && lsr < 0) {
      main = Math.abs(lsl) > 2 * Math.abs(lsr) ? 'sl' : Math.abs(lsr) > 2 * Math.abs(lsl) ? 'sr' : 'both';
      text = _l`Και τα δύο είναι χαμηλότερα: ${slTxt}, ${srTxt}` + (main === 'sl' ? _t(', με το μεγαλύτερο μέρος στο μήκος κύκλου.') : main === 'sr' ? _t(', με το μεγαλύτερο μέρος στη συχνότητα.') : '.');
      why = main === 'sl' ? _t('μικρότερο μήκος κύκλου') : main === 'sr' ? _t('χαμηλότερη συχνότητα') : _t('μικρότερο μήκος κύκλου και χαμηλότερη συχνότητα');
    } else if (lv < 0 && lsl < 0) {
      main = 'sl';
      text = _l`Το ${slTxt} είναι μικρότερο, και η ${srTxt} δεν το καλύπτει.`;
      why = _t('μικρότερο μήκος κύκλου');
    } else if (lv < 0) {
      main = 'sr';
      text = _l`Η ${srTxt} είναι χαμηλότερη, και το ${slTxt} δεν την καλύπτει.`;
      why = _t('χαμηλότερη συχνότητα');
    } else {
      main = lsl >= lsr ? 'sl' : 'sr';
      text = _l`Η ταχύτητα δεν είναι χαμηλότερη: ${slTxt}, ${srTxt}.`;
      why = _t('ίδια ή μεγαλύτερη ταχύτητα');
    }
    return { text, main, why };
  }

  /**
   * The phases of a race against the reference (or the PB) from the numbers: what the numbers show (facts), what the comparison means
   * (meaning: a description, never what the athlete should do; 2.25.0, the analyst's request: until 2.24.1 an action and a target), a
   * short phrase for the conclusion (why), the time it loses and how far behind it is (lost, pct), where on the course (zones).
   */
  function recommendations(x) {
    const ev = x.ev, a = x.race, b = x.pb, D = ev.distance, u = U(ev);
    const relay = ev.relay, im = ev.style === 'im';
    const recs = [];
    const real = r => r.turns.filter(t => t.kind !== 'exchange');
    const tA = real(a);
    const who = relay ? _t('ρεκόρ ομάδας') : _t('ΑΡ');

    // 1. Turns: against the reference (or the PB) on the turns both have.
    const tc = against(x, r => real(r).some(t => ok(t.inOut)));
    if (tA.length && tc) {
      const tC = real(tc.m);
      const both = tA.map((t, i) => ({ t, c: tC[i] })).filter(p => p.c && ok(p.t.inOut) && ok(p.c.inOut));
      const gap = both.reduce((s0, p) => s0 + p.t.inOut - p.c.inOut, 0);
      if (both.length && gap > 0.08) {
        const tAb = both.map(p => p.t), tCb = both.map(p => p.c);
        const head0 = _m(ev)`−5/+15 κατά μ.ο. <b>${F(avg(tAb, 'inOut'))} s</b> (${tc.name} ${F(avg(tCb, 'inOut'))}` + (tc.ref && ok(avg(real(b), 'inOut')) ? `, ${who} ${F(avg(real(b), 'inOut'))})` : ')');
        const pct = 100 * gap / tAb.reduce((s0, t) => s0 + t.inOut, 0);
        const many = both.length > 1 ? _l`${F(gap / both.length)} s σε κάθε στροφή κατά μ.ο.` : '';
        if (im) {
          const worst = both.map(p => ({ t: p.t, c: p.c, d: p.t.inOut - p.c.inOut })).sort((p, q) => q.d - p.d)[0];
          const name = t => t.styleIn === t.styleOut ? _l`στροφή ${IN_STYLE[t.styleIn]}` : `${STYLE_NAME[t.styleIn].toLowerCase()} → ${STYLE_NAME[t.styleOut].toLowerCase()}`;
          const changes = tA.filter(t => t.kind === 'change').length;
          const facts = [head0, _l`η μεγαλύτερη διαφορά στα ${worst.t.wall}${u} (${name(worst.t)}): <b>${S(worst.d)} s</b> από ${theC(tc)}`];
          if (ok(worst.t.turnTime) || ok(worst.t.bd)) facts.push(_l`εκεί: στροφή ${vs(worst.t.turnTime, _t('σύγκρ.'), worst.c.turnTime)} s · έξοδος στα ${vs(worst.t.bd, _t('σύγκρ.'), worst.c.bd, 1)}${u}`);
          const spin = ok(worst.t.turnTime) && ok(worst.c.turnTime) ? worst.t.turnTime - worst.c.turnTime : NaN;
          const meaning = (many ? many + ' ' : '') + _l`Η μεγαλύτερη διαφορά είναι στα ${worst.t.wall}${u} (${name(worst.t)}): ` +
            (spin > 0.08 ? _l`εκεί η στροφή από την επαφή ως την ώθηση κρατά ${F(spin)} s περισσότερο.` : fix15(ev, _t('εκεί ο χρόνος χάνεται κυρίως μετά την ώθηση, στην υποβρύχια φάση και ως τα +15.')));
          recs.push({ key: 'turn', title: changes === tA.length ? _t('Αλλαγές στυλ') : changes ? _t('Στροφές και αλλαγές στυλ') : _l`Στροφές (${tA.length})`, facts, meaning,
            why: spin > 0.08 ? _l`πιο αργή περιστροφή στα ${worst.t.wall}${u}` : _l`μετά την ώθηση, κυρίως στα ${worst.t.wall}${u}`, lost: gap, pct });
        } else {
          const outGap = avg(tAb, 'out15') - avg(tCb, 'out15'), inGap = avg(tAb, 'in5') - avg(tCb, 'in5');
          const bdA = avg(tA, 'bd'), bdC = avg(tCb, 'bd'), kA = avg(tA, 'kicks'), kC = avg(tCb, 'kicks');
          const trend = tA.length >= 3 ? avg(tA.slice(-2), 'inOut') - avg(tA.slice(0, 2), 'inOut') : NaN;
          const facts = [head0];
          if (ok(bdA)) facts.push(_l`έξοδος στα <b>${F(bdA, 1)}${u}</b>${ok(kA) ? _l` με ${F(kA, 1)} δελφινισμούς` : ''}` + (ok(bdC) ? ` (${tc.name} ${F(bdC, 1)}${u}${ok(kC) ? ', ' + F(kC, 1) : ''})` : ''));
          if (ok(inGap) && ok(outGap)) facts.push(_m(ev)`−5 → τοίχος ${vs(avg(tAb, 'in5'), tc.name, avg(tCb, 'in5'))} s · τοίχος → +15 ${vs(avg(tAb, 'out15'), tc.name, avg(tCb, 'out15'))} s`);
          if (trend > 0.2) facts.push(_l`οι στροφές του τέλους είναι <b>${F(trend)} s</b> πιο αργές από τις πρώτες`);
          let meaning = many;
          const after0 = !(inGap > outGap);
          if (ok(inGap) && ok(outGap)) meaning += (after0
            ? _m(ev)` Η διαφορά είναι κυρίως μετά τον τοίχο (τοίχος → +15 ${S(outGap)} s, −5 → τοίχος ${S(inGap)} s κατά μ.ο.): η ώθηση, η υποβρύχια φάση και η κολύμβηση ως τα +15.`
            : _m(ev)` Η διαφορά είναι κυρίως πριν από τον τοίχο (−5 → τοίχος ${S(inGap)} s, τοίχος → +15 ${S(outGap)} s κατά μ.ο.): η προσέγγιση και η επαφή.`);
          const shorter = ok(bdA) && ok(bdC) ? bdC - bdA : NaN;
          if (Math.abs(shorter) >= 0.3) meaning += _l` Η έξοδος γίνεται ${F(Math.abs(shorter), 1)}${u} ${shorter > 0 ? _t('νωρίτερα') : _t('αργότερα')} από ${theC(tc)}` +
            (ok(kA) && ok(kC) && Math.abs(kA - kC) >= 0.5 ? _l`, με ${F(kA, 1)} δελφινισμούς (${F(kC, 1)}).` : '.');
          if (trend > 0.2) meaning += _l` Οι στροφές του τέλους είναι ${F(trend)} s πιο αργές από τις πρώτες.`;
          if (!meaning) meaning = _m(ev)`Η σύγκριση έχει μόνο τον χρόνο −5/+15: ${P(-pct)} ταχύτητα.`;
          meaning = meaning.trim();
          const why = after0 ? _t('μετά τον τοίχο') + (shorter >= 0.3 ? _t(', με πιο κοντινή έξοδο') : '') : _t('στην προσέγγιση του τοίχου');
          recs.push({ key: 'turn', title: tA.length > 1 ? _l`Στροφές (${tA.length})` : _t('Στροφή'), facts, meaning, why, lost: gap, pct });
        }
        recs[recs.length - 1].zones = both.map(p => ({ from: p.t.wall - 5, to: dPos(ev, p.t.wall + 15), w: Math.max(0, p.t.inOut - p.c.inOut) }));
      }
    }

    // 2. Start: 15 m against the reference (or the PB).
    const s0 = a.start;
    const sc = against(x, r => ok(r.start.t15));
    const sGap = sc ? s0.t15 - sc.m.start.t15 : NaN;
    if (sGap > 0.05) {
      const c0 = sc.m.start;
      const blockLoss = s0.block - c0.block, entryLoss = c0.entryDist - s0.entryDist, bdLoss = c0.bd - s0.bd;
      const facts = [_m(ev)`15${u} σε <b>${F(s0.t15)} s</b> (${sc.name} ${F(c0.t15)}` + (sc.ref && ok(b.start.t15) ? `, ${who} ${F(b.start.t15)})` : ')')];
      if (ok(s0.block) || ok(s0.entryDist)) facts.push(`${s0.style === 'bk' ? _t('ώθηση από τον τοίχο') : _t('βατήρας')} ${vs(s0.block, sc.name, c0.block)} s` + (ok(s0.entryDist) ? _l` · είσοδος στα ${vs(s0.entryDist, sc.name, c0.entryDist)}${u}` : ''));
      if (ok(s0.bd)) facts.push(_l`έξοδος στα <b>${F(s0.bd, 1)}${u}</b>${ok(s0.kicks) ? _l`, ${s0.kicks} δελφινισμοί` : ''}` + (ok(c0.bd) ? ` (${sc.name} ${F(c0.bd, 1)}${u}${ok(c0.kicks) ? ', ' + c0.kicks : ''})` : ''));
      // What the comparison shows: which part of the start holds the difference (the same order as the facts).
      const on = s0.style === 'bk' ? _t('στην ώθηση από τον τοίχο') : _t('στον βατήρα');
      let meaning, why;
      const known = [[ok(blockLoss), s0.style === 'bk' ? _t('η ώθηση') : _t('ο βατήρας')], [ok(entryLoss), _t('η είσοδος')], [ok(bdLoss), _t('η έξοδος')]].filter(q => q[0]).map(q => q[1]);
      if (bdLoss >= 0.8) {
        meaning = _l`Η μεγαλύτερη διαφορά είναι στην υποβρύχια φάση: βγαίνει από το νερό ${F(bdLoss, 1)}${u} νωρίτερα (${F(s0.bd, 1)} έναντι ${F(c0.bd, 1)}${u})` +
          (ok(s0.kicks) && ok(c0.kicks) && s0.kicks !== c0.kicks ? _l`, με ${s0.kicks} δελφινισμούς (${c0.kicks}).` : '.');
        why = _l`έξοδος ${F(bdLoss, 1)}${u} νωρίτερα`;
      } else if (blockLoss >= 0.03) {
        meaning = _l`Η διαφορά ξεκινά ${on}: ${F(s0.block)} s έναντι ${F(c0.block)} s.`;
        why = s0.style === 'bk' ? _t('πιο αργή ώθηση από τον τοίχο') : _t('περισσότερος χρόνος στον βατήρα');
      } else if (entryLoss >= 0.15) {
        meaning = _l`Μπαίνει στο νερό ${F(entryLoss)}${u} πιο κοντά (${F(s0.entryDist)} έναντι ${F(c0.entryDist)}${u}).`;
        why = _t('πιο κοντινή είσοδος στο νερό');
      } else if (known.length) {
        const list = known.length > 1 ? known.slice(0, -1).join(', ') + _t(' και ') + known[known.length - 1] : known[0];
        meaning = end(_m(ev)`${list.charAt(0).toUpperCase() + list.slice(1)} είναι κοντά ${nearC(sc)}: η διαφορά μαζεύεται στη διαδρομή ως τα 15${u}` +
          (ok(s0.bo15Vel) && ok(c0.bo15Vel) ? _m(ev)` (έξοδος → 15: ${F(s0.bo15Vel)} έναντι ${F(c0.bo15Vel)} m/s)` : ''));
        why = fix15(ev, _t('στη διαδρομή ως τα 15')) + u;
      } else {
        meaning = end(_m(ev)`${TheC(sc)} έχει μόνο τον χρόνο στα 15${u}: δεν φαίνεται σε ποιο κομμάτι της εκκίνησης είναι η διαφορά (${P(-100 * sGap / s0.t15)} ταχύτητα ως τα 15${u})`);
        why = fix15(ev, _t('ως τα 15')) + u;
      }
      recs.push({ key: 'start', title: _t('Εκκίνηση'), facts, meaning, why, lost: sGap, pct: 100 * sGap / s0.t15 });
    }

    // 3. Swimming and ΔΑΚ: the time of the clean swimming against the reference (or the PB).
    const wc = against(x, r => ok(r.composition.swim));
    const swGap = wc ? a.composition.swim - wc.m.composition.swim : NaN;
    if (swGap > 0.1) {
      const c0 = wc.m;
      const facts = [];
      if (ok(a.avg.dak)) facts.push(_l`ΔΑΚ κατά μ.ο. <b>${F(a.avg.dak)}</b>` + [[who, b.avg.dak], [_t('αναφορά'), x.ref.avg.dak]].filter(p => ok(p[1])).map(p => `${p[0]} ${F(p[1])}`).join(', ').replace(/^(.+)$/, ' ($1)'));
      facts.push(_l`ταχύτητα κολύμβησης <b>${F(ok(a.avg.vClean) ? a.avg.vClean : NaN)} m/s</b>` + (ok(c0.avg.vClean) ? ` (${wc.name} ${F(c0.avg.vClean)})` : ''));
      if (ok(a.avg.sl)) facts.push(_l`μήκος κύκλου ${vs(a.avg.sl, wc.name, c0.avg.sl)} μ. · συχνότητα ${vs(a.avg.sr, wc.name, c0.avg.sr, 1)} · tempo ${F(a.avg.tempo)} s/κύκλο`);
      facts.push(_l`κολύμβηση (χωρίς εκκίνηση, στροφές, τερματισμό) <b>${S(swGap)} s</b> από ${wc.ref ? _t('την αναφορά') : _t('το ') + who}`);
      const parts = swimParts(a.avg, c0.avg, wc.name);
      let meaning = parts ? parts.text : (ok(a.avg.vClean) && ok(c0.avg.vClean) ? _l`Η ταχύτητα της κολύμβησης είναι ${VP(a.avg.vClean, c0.avg.vClean)} από ${ofC(wc)}.` :
        _l`Η καθαρή κολύμβηση είναι ${F(swGap)} s πιο αργή.`);
      if (ok(a.avg.dak) && ok(c0.avg.dak)) meaning += _l` Ο ΔΑΚ είναι ${F(a.avg.dak)} (${wc.name} ${F(c0.avg.dak)}): ${a.avg.dak > c0.avg.dak + 0.03 ? _t('περισσότερες χεριές και δευτερόλεπτα για την ίδια απόσταση') : _t('ίδια περίπου αποδοτικότητα')}.`;
      recs.push({ key: 'swim', title: _t('Κολύμβηση και ΔΑΚ'), facts, meaning, why: parts ? parts.why : _t('πιο αργή κολύμβηση'), lost: swGap, pct: 100 * swGap / a.composition.swim });
    }

    // 4. ΔΑΚ through the race (the second half against the first): from the race alone, beside the reference's when it has it.
    const bl = a.blocks;
    const blD = bl.filter(bk => ok(bk.dak));
    if (blD.length >= 4 && blD.length === bl.length && !im) {
      const h = Math.floor(bl.length / 2), first = bl.slice(0, h), second = bl.slice(h);
      const rise = avg(second, 'dak') - avg(first, 'dak');
      if (rise >= 0.3) {
        const rS = avg(second, 'dakStrokes') - avg(first, 'dakStrokes'), rT = avg(second, 'dakTime') - avg(first, 'dakTime');
        const fT = avg(first, 'dakTime');
        const save = second.reduce((acc, bk) => acc + (ok(bk.dakTime) && ok(fT) && bk.dakTime > 0 ? Math.max(0, bk.dakTime - fT) * (bk.winTime / bk.dakTime) : 0), 0);
        const top = bl.reduce((p, q) => q.dak > p.dak ? q : p);
        const facts = [_l`ΔΑΚ 1ου μισού <b>${F(avg(first, 'dak'))}</b> → 2ου μισού <b>${F(avg(second, 'dak'))}</b> (${S(rise)})`];
        if (ok(rS) && ok(rT)) facts.push(_l`από τις χεριές ${S(rS)} και από τον χρόνο ${S(rT)} ανά 10 μ.`);
        facts.push(_l`ο υψηλότερος ΔΑΚ στο 50άρι ${top.from}–${top.to}${u} (${F(top.dak)})`);
        let meaning = _t('Η ίδια απόσταση κοστίζει περισσότερο στο 2ο μισό') + (!(ok(rS) && ok(rT)) ? '.' : rS > rT
          ? _l`, κυρίως σε χεριές (${S(rS)} ανά 10 μ.): ο κύκλος μικραίνει.` : _l`, κυρίως σε χρόνο (${S(rT)} s ανά 10 μ.): η ταχύτητα πέφτει περισσότερο από όσο αλλάζουν οι χεριές.`);
        const rb = x.ref.blocks;
        if (rb && rb.length === bl.length && rb.every(bk => ok(bk.dak))) {
          const riseC = avg(rb.slice(h), 'dak') - avg(rb.slice(0, h), 'dak');
          meaning += _l` Στην αναφορά ο ΔΑΚ αλλάζει ${S(riseC)}.`;
        }
        recs.push({ key: 'dak', title: _t('ΔΑΚ στο 2ο μισό'), facts, meaning, why: _l`ΔΑΚ ${S(rise)} στο 2ο μισό` + (ok(rS) && ok(rT) ? (rS > rT ? _t(' (χεριές)') : _t(' (χρόνος)')) : ''),
          lost: save > 0.05 ? save : null, pct: null });
      }
    }

    // 5. Pacing (200 and longer, not the medley): the race against itself, and the reference (or the PB) when it has the 50s.
    let splits = null, pace = null;
    const allTimes = r => r.blocks.length === bl.length && r.blocks.every(bk => ok(bk.time));
    if (bl.length >= 4 && !im && allTimes(a)) {
      const pc = allTimes(x.ref) ? { m: x.ref, name: _t('αναφορά'), ref: true } : allTimes(b) ? { m: b, name: who, ref: false } : null;
      const mean = r => avg(r.blocks.slice(1), 'time');
      const half = r => { const n = Math.floor(r.blocks.length / 2); return sum(r.blocks.slice(n), 'time') - sum(r.blocks.slice(0, n), 'time'); };
      const facts = [_l`1ο 50άρι <b>${T(bl[0].time)}</b>, μ.ο. των υπολοίπων ${T(mean(a))}` + (pc ? ` (${pc.name} ${T(pc.m.blocks[0].time)} / ${T(mean(pc.m))})` : ''),
        _l`2ο μισό ${S(half(a))} s από το 1ο` + (pc ? ` (${pc.name} ${S(half(pc.m))})` : '')];
      let meaning = null, why = null;
      const dev0 = bl[0].time - mean(a);
      if (pc) {
        const dev0c = pc.m.blocks[0].time - mean(pc.m), fade = half(a) - half(pc.m);
        const lastGap = avg(bl.slice(-2), 'time') - avg(pc.m.blocks.slice(-2), 'time'), midGap = avg(bl.slice(1, -2), 'time') - avg(pc.m.blocks.slice(1, -2), 'time');
        if (dev0 - dev0c < -0.4) {
          meaning = _l`Το 1ο 50άρι είναι ${F(-dev0)} s πιο γρήγορο από τον μέσο όρο των υπολοίπων, ενώ ${pc.ref ? _t('στην αναφορά') : _t('στο ') + pc.name} ${F(-dev0c)} s: ο αθλητής ξεκινά αναλογικά πιο γρήγορα.` +
            (fade > 0.3 ? _l` Το 2ο μισό είναι ${S(half(a))} s από το 1ο (${pc.name} ${S(half(pc.m))}).` : '');
          why = _t('αναλογικά πιο γρήγορο 1ο 50άρι');
        } else if (fade > 0.6) {
          meaning = _l`Το 2ο μισό είναι ${S(half(a))} s από το 1ο, ${pc.ref ? _t('στην αναφορά') : _t('στο ') + pc.name} ${S(half(pc.m))}: στο 2ο μισό ο αθλητής χάνει ${F(fade)} s περισσότερα.`;
          why = _l`${F(fade)} s περισσότερα στο 2ο μισό`;
        } else if (bl.length >= 6 && lastGap > midGap + 0.2) {
          meaning = _l`Τα δύο τελευταία 50άρια είναι ${F(lastGap)} s πιο αργά από ${theC(pc)} κατά μ.ο., τα μεσαία ${F(midGap)} s: η διαφορά μεγαλώνει στο τέλος.`;
          why = _t('η διαφορά μεγαλώνει στο τελευταίο 100άρι');
        }
      } else if (half(a) / a.final > 0.05) {
        meaning = _l`Το 2ο μισό είναι ${S(half(a))} s πιο αργό από το 1ο (${P(100 * half(a) / a.final).replace(/^\+/, '')} του χρόνου).`;
        why = _t('πιο αργό 2ο μισό');
      }
      if (meaning) recs.push({ key: 'pace', title: _t('Ρυθμός αγώνα'), facts, meaning, why, lost: null, pct: null });
      pace = pc;
    }

    // 6. Finish: the last 5 against the reference (or the PB).
    const fc = against(x, r => ok(r.finish.last5));
    const fGap = fc ? a.finish.last5 - fc.m.finish.last5 : NaN;
    if (fGap > 0.05) {
      const c0 = fc.m.finish;
      const gapLoss = a.finish.lastGap - c0.lastGap;
      const facts = [_l`τελευταία 5${u} σε <b>${F(a.finish.last5)} s</b> (${fc.name} ${F(c0.last5)}` + (fc.ref && ok(b.finish.last5) ? `, ${who} ${F(b.finish.last5)})` : ')')];
      if (ok(a.finish.lastGap)) facts.push(_l`τελευταία χεριά → επαφή ${vs(a.finish.lastGap, fc.name, c0.lastGap)} s`);
      const meaning = ok(a.finish.lastGap) && ok(c0.lastGap) ? (gapLoss > 0.04
        ? _l`Από την τελευταία χεριά ως την επαφή περνούν ${F(a.finish.lastGap)} s (${fc.name} ${F(c0.lastGap)}): η διαφορά είναι κυρίως εκεί, στο κομμάτι χωρίς χεριά ως τον τοίχο.`
        : _l`Από την τελευταία χεριά ως την επαφή ${F(a.finish.lastGap)} s, όσο περίπου ${ofC(fc)} (${F(c0.lastGap)}): η διαφορά είναι στην ταχύτητα των τελευταίων μέτρων.`)
        : end(_l`${TheC(fc)} δεν έχει τον χρόνο της τελευταίας χεριάς: φαίνεται μόνο η ταχύτητα των τελευταίων 5${u}, ${P(-100 * fGap / a.finish.last5)}`);
      recs.push({ key: 'finish', title: _t('Τερματισμός'), facts, meaning, why: gapLoss > 0.04 ? _t('τελευταία χεριά → επαφή') : ok(gapLoss) ? _t('πιο αργά τελευταία μέτρα') : _t('τελευταία 5') + u,
        lost: fGap, pct: 100 * fGap / a.finish.last5 });
    }

    // 7. Stroke rate in the second half (100 and longer, not the medley): from the race alone, beside the reference's when it has it.
    const free = a.rows.filter(r => ok(r.sr));
    if (!im && free.length >= 4) {
      const n = free.length, early = free.slice(0, Math.max(1, Math.floor(n / 3))), late = free.slice(Math.floor(2 * n / 3), D >= 400 ? n - 2 : n);
      const drop = late.length ? avg(early, 'sr') - avg(late, 'sr') : 0;
      if (drop >= 1.8) {
        const slE = avg(early, 'sl'), slL = avg(late, 'sl'), vE = avg(early, 'vel'), vL = avg(late, 'vel');
        let meaning = _l`Η συχνότητα πέφτει ${VP(avg(late, 'sr'), avg(early, 'sr'))} από την αρχή ως το τέλος.`;
        if (ok(slE) && ok(slL)) meaning += _l` Το μήκος κύκλου ${slL >= slE - 0.02 ? _t('μένει ίδιο ή μεγαλώνει') : _t('μικραίνει κι αυτό')} (${F(slE)} → ${F(slL)} μ.)` +
          (ok(vE) && ok(vL) ? _l` και η ταχύτητα πηγαίνει από ${F(vE)} σε ${F(vL)} m/s` : '') + (slL >= slE - 0.02 ? _t(': η πτώση της ταχύτητας έρχεται από τη συχνότητα.') : '.');
        const cr = x.ref.rows.filter(r => ok(r.sr));
        if (cr.length === n) {
          const cE = avg(cr.slice(0, Math.max(1, Math.floor(n / 3))), 'sr'), cL = avg(cr.slice(Math.floor(2 * n / 3), D >= 400 ? n - 2 : n), 'sr');
          if (ok(cE) && ok(cL)) meaning += _l` Στην αναφορά: ${F(cE, 1)} → ${F(cL, 1)}.`;
        }
        recs.push({ key: 'rate', title: _t('Συχνότητα στο τέλος'), facts: [
          _l`συχνότητα στην αρχή <b>${F(avg(early, 'sr'), 1)}</b> → στο τέλος <b>${F(avg(late, 'sr'), 1)}</b> κύκλοι/λεπτό (${S(-drop, 1)})`,
          _l`tempo ${F(60 / avg(early, 'sr'))} → ${F(60 / avg(late, 'sr'))} s/κύκλο`],
          meaning, why: _l`συχνότητα ${S(-drop, 1)} στο τέλος`, lost: null, pct: null });
      }
    }

    // 8. Relays: the takeovers (the zone of 0.10–0.20 s needs nothing to compare with).
    if (relay && a.legs) {
      a.legs.slice(1).forEach((l, j) => {
        if (!(l.ex > 0.24)) return;
        const facts = [_l`επαφή → πόδια φεύγουν <b>${F(l.ex)} s</b>` + [[who, b.legs && b.legs[j + 1] ? b.legs[j + 1].ex : NaN], [_t('αναφορά'), x.ref.legs && x.ref.legs[j + 1] ? x.ref.legs[j + 1].ex : NaN]]
          .filter(p => ok(p[1])).map(p => `${p[0]} ${F(p[1])}`).join(', ').replace(/^(.+)$/, ' ($1)')];
        if (ok(l.out15)) facts.push(_m(ev)`15${u} από την επαφή σε ${F(l.out15)} s`);
        recs.push({ key: 'ex' + (j + 2), title: _l`Αλλαγή ${j + 1} → ${j + 2}`, facts, zones: [{ from: l.from - 5, to: dPos(ev, l.from + 15), w: 1 }],
          meaning: _l`Από την επαφή του ${j + 1}ου ως το ξεκίνημα του ${j + 2}ου περνούν ${F(l.ex)} s. Στις γρήγορες αλλαγές είναι 0.10–0.20 s: εδώ περίπου ${F(l.ex - 0.18)} s παραπάνω.`,
          why: _l`αλλαγή ${F(l.ex)} s`, lost: l.ex - 0.18, pct: null });
      });
    }

    // (2.24.0) Where on the course each phase loses its time against the reference (or the PB), the map of the race: the start (to 15),
    // the clean swimming of every length (15 after a wall to 5 before the next), each turn (−5/+15), the finish (the last 5), the
    // takeovers. The ΔΑΚ of the second half is the race against itself, its time is in the swimming: not on the map.
    const lengths = [];
    for (let s0 = 0; s0 < D; s0 += ev.pool) lengths.push({ from: s0, to: Math.min(D, s0 + ev.pool) });
    const swimIn = (lo, hi) => lengths.map(l => ({ from: Math.max(dPos(ev, l.from + 15), lo), to: Math.min(l.to >= D ? D - 5 : l.to - 5, hi) }))
      .filter(z => z.to > z.from).map(z => ({ from: z.from, to: z.to, w: z.to - z.from }));
    recs.forEach(r => {
      if (r.zones) return;
      if (r.key === 'start') r.zones = [{ from: 0, to: MK(ev), w: 1 }];
      else if (r.key === 'swim') r.zones = swimIn(0, D);
      else if (r.key === 'finish') r.zones = [{ from: D - 5, to: D, w: 1 }];
    });
    recs.forEach(r => {
      if (r.lost !== null && !ok(r.lost)) r.lost = null;
      if (r.pct !== null && !ok(r.pct)) r.pct = null;
    });
    // (2.24.0) The order: the phases against the reference (or the PB) by how far behind they are (%), then the others by the time
    // they lose, then the rest (until 2.23.0: by the time won if the phase came half the way to the reference).
    recs.sort((p, q) => (q.pct !== null) - (p.pct !== null) || (p.pct !== null ? q.pct - p.pct : 0) ||
      (q.lost !== null) - (p.lost !== null) || (p.lost !== null ? q.lost - p.lost : 0));
    // (2.23.0) The splits per 50: today's time with the pacing of the reference (or the PB): the same time, a better distribution.
    if (bl.length >= 4 && !im && pace && ok(pace.m.final) && ok(a.final)) splits = pace.m.blocks.map(bk => bk.time * a.final / pace.m.final);

    // (2.24.0) The level of each phase: how far its speed is behind the reference (or the PB) on the same distance, in % of the speed
    // of the race (100 × lost / time; less than 0: faster), and the time it loses there. Every phase that both have, as they are.
    const levels = [];
    const lvl = (key, title, c, mine, theirs) => {
      if (c && ok(mine) && ok(theirs) && mine > 0) levels.push({ key, title, pct: 100 * (mine - theirs) / mine, lost: mine - theirs, name: c.name, ref: !!c.ref });
    };
    if (sc) lvl('start', _t('Εκκίνηση'), sc, s0.t15, sc.m.start.t15);
    if (wc) lvl('swim', _t('Κολύμβηση'), wc, a.composition.swim, wc.m.composition.swim);
    if (tc && tA.length) {
      const pairs = tA.map((t, i) => ({ t, c: real(tc.m)[i] })).filter(q => q.c && ok(q.t.inOut) && ok(q.c.inOut));
      if (pairs.length) lvl('turn', _t('Στροφές'), tc, pairs.reduce((s1, q) => s1 + q.t.inOut, 0), pairs.reduce((s1, q) => s1 + q.c.inOut, 0));
    }
    if (fc) lvl('finish', _t('Τερματισμός'), fc, a.finish.last5, fc.m.finish.last5);

    const zones = [];
    recs.filter(r => r.lost !== null && r.lost > 0 && r.key !== 'dak').forEach(r => {
      const ws = (r.zones || []).reduce((acc, z) => acc + (z.w > 0 ? z.w : 0), 0);
      if (ws > 0) r.zones.forEach(z => { if (z.w > 0 && Math.min(D, z.to) > Math.max(0, z.from)) zones.push({ key: r.key, title: r.title, from: Math.max(0, z.from), to: Math.min(D, z.to), lost: r.lost * z.w / ws }); });
    });
    return { recs, splits, splitsFrom: pace ? pace.name : '', levels, map: { D, pool: ev.pool, u, zones } };
  }

  /** (2.24.0) A % with its sign and a decimal comma: «−7,4%», «+2,1%». */
  const P = v => (v > 0.05 ? '+' : v < -0.05 ? '−' : '') + Math.abs(v).toFixed(1).replace('.', inEnglish() ? '.' : ',') + '%';

  /** (2.24.0) Where the time of a phase is lost (the third message). */
  const IN_PHASE = tr({ start: 'στην εκκίνηση', swim: 'στην κολύμβηση', turn: 'στις στροφές', finish: 'στον τερματισμό' });

  /** The three messages of the first page. */
  function messages(x, R) {
    const ev = x.ev, a = x.race, b = x.pb, c = x.ref;
    const pbWho = ev.relay ? _t('τον καλύτερο χρόνο της ομάδας') : _t('το ατομικό ρεκόρ');
    const out = [];
    const d = a.final - b.final, dr = a.final - c.final;
    const refPart = ok(dr) ? _l`${S(dr)} s από την αναφορά (${T(c.final)})` : '';
    if (ok(d)) out.push(d < -0.005 ? _l`<b>${ev.relay ? _t('Νέος καλύτερος χρόνος ομάδας') : _t('Νέο ατομικό ρεκόρ')}: ${T(a.final)}</b>, ${S(d)} s από ${pbWho}${refPart ? _t('· ') + refPart : ''}.`
      : _l`<b>${T(a.final)}</b>: ${S(d)} s από ${pbWho} (${T(b.final)})${refPart ? _t('· ') + refPart : ''}.`);
    else if (refPart) out.push(`<b>${T(a.final)}</b>: ${refPart}.`);
    else out.push(_l`<b>${T(a.final)}</b>, μέση ταχύτητα ${F(ev.distance * a.k / a.final)} m/s.`);
    const bl = a.blocks;
    if (ok(a.avg.dak)) {
      const dPbDak = a.avg.dak - b.avg.dak, dRefDak = a.avg.dak - c.avg.dak;
      const parts = [];
      if (ok(dPbDak)) parts.push(`${dPbDak < -0.03 ? _t('καλύτερος από') : dPbDak > 0.03 ? _t('χειρότερος από') : _t('ίδιος με')} ${ev.relay ? _t('τον καλύτερο αγώνα της ομάδας') : _t('το ΑΡ')} (${F(b.avg.dak)})`);
      if (ok(dRefDak)) parts.push(dRefDak < -0.03 ? _l`καλύτερος και από την αναφορά (${F(c.avg.dak)})` : dRefDak > 0.03 ? _l`${S(dRefDak)} από την αναφορά (${F(c.avg.dak)})` : _l`ίδιος με την αναφορά (${F(c.avg.dak)})`);
      let dakMsg = _l`<b>ΔΑΚ ${F(a.avg.dak)}</b>` + (parts.length ? ': ' + parts.join(', ') + '.' : '.');
      if (bl.length >= 4 && ev.style !== 'im' && bl.every(bk => ok(bk.dak))) {
        const h = Math.floor(bl.length / 2);
        const rise = avg(bl.slice(h), 'dak') - avg(bl.slice(0, h), 'dak');
        dakMsg += rise >= 0.3 ? _l` Ανεβαίνει ${S(rise)} στο 2ο μισό.` : _t(' Σταθερός σε όλο τον αγώνα.');
      }
      out.push(dakMsg);
    } else {
      out.push(fix15(ev, _t('Ο ΔΑΚ θέλει τις χεριές του αγώνα (στα 15 → τοίχος κάθε μήκους): δεν μετρήθηκαν όλες.')));
    }
    // (2.24.0) The weakest phase against the reference (or the PB), and where the most time is lost when it is another phase: one line
    // (the first page has no room for more), the order of all the phases on page 2.
    const behind = (R.levels || []).filter(l => l.pct > 0.05);
    const weak = behind.slice().sort((p0, q0) => q0.pct - p0.pct)[0], most = behind.slice().sort((p0, q0) => q0.lost - p0.lost)[0];
    if (weak) out.push(_l`<b>Η πιο αδύνατη φάση: ${low(weak.title)}, ${P(-weak.pct)}</b> ${weak.ref ? _t('από την αναφορά') : _t('από το ') + weak.name}` +
      (most === weak ? _l`· χάνει ${F(weak.lost)}&nbsp;s.` : _l`· ${IN_PHASE[most.key]} χάνει τα περισσότερα (${F(most.lost)}&nbsp;s).`));
    else if (R.recs.length) out.push(`<b>${R.recs[0].title}</b>: ${R.recs[0].why}.`);
    else if (ok(c.final) || ok(b.final)) out.push(_t('Σε όλες τις φάσεις ο αγώνας είναι κοντά στις συγκρίσεις του.'));
    else out.push(_t('Χωρίς ΑΡ και αναφορά τα ευρήματα βγαίνουν μόνο από τον ίδιο τον αγώνα (ΔΑΚ, ρυθμός, συχνότητα).'));
    return out;
  }

  // ---------------------------------------------------------------------------------------------------------------------------
  // Pages
  // ---------------------------------------------------------------------------------------------------------------------------
  // Report templates, 2nd version: every event (50 m, 25 m, 25 yd; all styles, medley, relays), bigger type, ΔΑΚ as the main
  // index, recommendations from the numbers. Fictional data only (sim2.js).
  const W = 726;

  function chip(x, better, n, suffix) {
    if (x === null || x === undefined || !isFinite(x)) return '';
    const k = Math.pow(10, n === undefined ? 2 : n);
    const zero = Math.round(Math.abs(x) * k) === 0;
    const good = better === 'lower' ? x < 0 : better === 'higher' ? x > 0 : null;
    const cls = zero || good === null ? 'chip n' : good ? 'chip g' : 'chip l';
    return `<span class="${cls}">${S(x, n)}${suffix || ''}</span>`;
  }

  // ---- names
  /**
   * The names of the report: the event, the athlete (or the team) and the details of the race (x.details, from the race), what the
   * personal best and the reference are, and which of them there is (I.has: a missing one is compared with nothing).
   */
  function info(x) {
    const ev = x.ev, yd = ev.unit === 'yd', u = yd ? ' yd' : _t(' μ.'), uu = yd ? ' yd' : _t('μ.');
    const d = x.details || {};
    const legLen = ev.distance / 4;
    const style = ev.style === 'im' ? (ev.relay ? _t('Μικτή') : _t('Μικτή Ατομική')) : STYLE_NAME[ev.style];
    const title = ev.relay ? `4×${legLen}${uu} ${style}` : `${ev.distance}${uu} ${style}`;
    const has = { pb: ok(x.pb.final), ref: ok(x.ref.final) };
    return { ev, yd, u, uu, title, relay: ev.relay, im: ev.style === 'im', D: ev.distance, P: ev.pool,
      who: d.who || (ev.relay ? _t('Ομάδα') : _t('Αθλητής')), kind: dataT(d.kind) || (ev.relay ? _t('Ομαδικό') : ''),
      pbName: ev.relay ? _t('Ρεκόρ ομάδας') : _t('Ατομικό ρεκόρ'), pbShort: ev.relay ? _t('Ρεκ. ομάδας') : _t('ΑΡ'), refName: _t('Αναφορά'), pool: ev.poolName,
      pbLabel: d.pbLabel || '', refLabel: d.refLabel || '', competition: d.competition || '', meta: (d.meta || []).map(dataT), round: dataT(d.round || ''),
      pbFrom: d.pbFrom || null, refFrom: d.refFrom || null,
      swimmers: d.swimmers || ['', '', '', ''], has };
  }

  // ---- frame
  function band(x, I, pod) {
    const a = x.race, b = x.pb, c = x.ref;
    const subs = [];
    if (I.has.pb) subs.push(`<span>${esc(I.pbShort)} ${T(b.final)} ${chip(a.final - b.final, 'lower')}</span>`);
    if (I.has.ref) subs.push(_l`<span>Αναφ. ${T(c.final)} ${chip(a.final - c.final, 'lower')}</span>`);
    if (!subs.length && ok(a.final)) subs.push(_l`<span>μέση ταχύτητα ${F(I.D * a.k / a.final)} m/s</span>`);
    return _l`<div class="band${pod ? ' withpod' : ''}"${pod ? ` style="--zc: ${pod.color}"` : ''}>
      <div class="band-top"><span class="kicker">ΑΝΑΛΥΣΗ ΑΓΩΝΑ · RACE ANALYSIS</span>${I.round ? `<span class="proto">${esc(upper(I.round))}</span>` : ''}</div>
      <div class="band-main">
        <div class="who">
          <div class="event">${esc(I.title)}${I.kind ? ` <span class="cat">${esc(I.kind)}</span>` : ''}</div>
          <div class="name">${esc(I.who)}</div>
          <div class="meta">${I.meta.map(esc).join(' · ')}</div>
        </div>
        <div class="hero">
          <div class="hero-lab">Τελικός χρόνος</div>
          <div class="hero-time">${T(a.final)}</div>
          <div class="hero-sub">${subs.join('')}</div>
        </div>
      </div>
    </div>`;
  }
  function head(I, title) {
    return `<div class="ph"><div class="ph-l"><span class="ph-ev">${esc(I.title)}</span><span class="ph-sep">·</span>${esc(I.who)}<span class="ph-sep">·</span>${esc(I.pool)}</div><div class="ph-r">${esc(title)}</div></div>`;
  }
  let footText = _t('Kinovea Swim · Ανάλυση αγώνα');
  // (2.38.0) key: the key of the comparisons (cmpKey) in place of the name of the report, at the size fs (keyFs).
  const foot = (n, N, key, fs) => _l`<div class="pf"><span>${key ? `<span class="pf-k" style="font-size:${fs}px">${key}</span>` : esc(footText)}</span><span>Σελίδα ${n} από ${N}</span></div>`;
  const section = (t, s) => `<div class="sec"><div class="sec-t">${esc(t)}</div>${s ? `<div class="sec-s">${s}</div>` : ''}</div>`;
  // (2.27.1) The check of the breakout (Kinovea 2.41.1, the analyst's rule 1 as a check): the speed from the breakout to the 15 (+15)
  // below the swimming after it, as measured, with a ⚠ and this line.
  const slowNote = what => _l`<div class="warn">⚠ ${esc(what)}: πιο αργά από την κολύμβηση μετά (χάνει ταχύτητα στην έξοδο ή η απόσταση εξόδου μετρήθηκε πιο μακριά).</div>`;
  const page = (I, title, body, n, N, first) => `<div class="page${first ? ' p1' : ''}">${first ? '' : head(I, title)}${body}${foot(n, N, first ? '' : cmpKey(I, 'foot'), keyFs(I, N))}</div>`;
  /** (2.38.0) «Αθλητής Αναφοράς · Ευρωπαϊκό Πρωτάθλημα 2026 · 12.8.2026»: who, where and when, those there are (pbFromOf, refFromOf). */
  const fromText = o => o ? [o.who, o.where, o.when].filter(p => p).join(' · ') : '';
  /**
   * (2.38.0) The PB and the reference of the key: [name, its parts ([class, text]: the athlete, the competition, the date), its colour
   * and line in the charts] for those there are and have something to say. before: the names of before where the race has nothing to
   * say (the key of the first page).
   */
  function keyItems(I, dark, before) {
    const item = (name, o, old, col, d) => {
      // The athlete and the competition in one (a long one cut at its end: the competition before the athlete), the date apart.
      const parts = o ? [['c-w', [o.who, o.where].filter(p => p).join(' · ')], ['c-d', o.when]].filter(p => p[1]) : old ? [['c-w', old]] : [];
      return parts.length ? { name, parts, col, d } : null;
    };
    return [I.has.pb ? item(I.pbShort, I.pbFrom, before ? String(I.pbLabel || '').replace(/^PB: /, '') || I.pbName : '', dark ? K.pb : C.pb, 'dash') : null,
      I.has.ref ? item(_t('Αναφορά'), I.refFrom, before ? I.refLabel || _t('ο αγώνας σύγκρισης') : '', dark ? K.ref : C.ref, 'dot') : null].filter(q => q);
  }
  /**
   * (2.38.0) Which race the PB is (its competition and its date) and who the reference is (the athlete and the competition), the analyst:
   * «να φαίνεται … από ποιον αθλητή αναφορά την διοργάνωση και από το ατομικό ρεκόρ … από ποια διοργάνωση με ημερομηνία», big and bold.
   * mode 'slide': at the foot of the slides of the video (two lines, the line of each in the charts); 'foot': at the foot of the pages;
   * 'p1': in the key of the indicators of the first page (their marks; a long one on two lines). '' without a PB and a reference. On a
   * line too short a long competition is cut (…) before the athlete, the date never.
   */
  function cmpKey(I, mode, before) {
    return keyItems(I, mode === 'slide', before).map(it => {
      const mark = mode === 'slide' ? `<svg width="56" height="14"><line x1="4" x2="52" y1="7" y2="7" stroke="${it.col}" stroke-width="5" stroke-dasharray="${dashK(it.d)}" stroke-linecap="round"/></svg>`
        : mode === 'p1' ? `<span class="k ${it.d === 'dash' ? 'p' : 'r'}"></span>` : `<b class="ln ${it.d}" style="border-color:${it.col}"></b>`;
      return `<span class="ck"><span class="cl">${mark}<b>${esc(it.name)}</b></span><span class="cv">${it.parts.map(([c, t], i) => `<span class="${c}">${i ? '\u00a0· ' : ''}${esc(t)}</span>`).join('')}</span></span>`;
    }).join('');
  }
  /** (2.38.0) The size of the key at the foot of the pages: the biggest (10.5 to 9 px) at which it fits beside the number of the page. */
  function keyFs(I, N) {
    const items = keyItems(I, false);
    const room = 726 - 16 - textW('Σελίδα ' + N + ' από ' + N, 9) - 6;
    const width = fs => items.reduce((w, it, i) => w + (i ? 18 : 0) + 21 + textW(it.name, fs, 1.12) + 5 + textW(it.parts.map(p => p[1]).join(' · '), fs, 1.06), 0);
    return [10.5, 10, 9.5].filter(fs => width(fs) <= room)[0] || 9;
  }
  /** Capitals without the accents (as Greek is written in capitals). */
  const upper = s => String(s || '').toUpperCase().replace(/[ΆΈΉΊΌΎΏ]/g, ch0 => ({ 'Ά': 'Α', 'Έ': 'Ε', 'Ή': 'Η', 'Ί': 'Ι', 'Ό': 'Ο', 'Ύ': 'Υ', 'Ώ': 'Ω' })[ch0]);

  function tile(label, value, unit, dPb, dRef, better, n, extra, I) {
    const deltas = dPb === null && dRef === null ? '' : _l`<div class="t-d"><span>${esc(I ? I.pbShort : _t('ΑΡ'))} ${chip(dPb, better, n) || '–'}</span><span>Αναφ. ${chip(dRef, better, n) || '–'}</span></div>`;
    return `<div class="tile"><div class="t-lab">${esc(label)}</div><div class="t-val">${value}<span class="t-u">${esc(unit || '')}</span></div>${deltas}${extra ? `<div class="t-x">${extra}</div>` : ''}</div>`;
  }
  const legend3 = I => `<div class="lgrow c">${[[_t('Αυτός ο αγώνας'), C.race, ''], [I.pbName, C.pb, 'dash'], [I.refName, C.ref, 'dot']].map(([t, col, d]) => `<span class="lgi"><b class="ln ${d}" style="border-color:${col}"></b>${esc(t)}</span>`).join('')}</div>`;
  const three = (x, I, f, from) => [{ name: _t('Αυτός ο αγώνας'), color: C.race, values: from(x.race).map(f) },
    { name: I.pbName, color: C.pb, dash: 'dash', marker: 'square', values: from(x.pb).map(f) },
    { name: I.refName, color: C.ref, dash: 'dot', marker: 'diamond', values: from(x.ref).map(f) }];
  const realTurns = r => r.turns.filter(t => t.kind !== 'exchange');
  /** The time of a race at a distance (0 at the start), NaN when it has none there. */
  const tOf = (r, d) => d === 0 ? 0 : (r.byD[d] ? r.byD[d].t : NaN);
  const legLines = (x, cats) => x.ev.relay ? [1, 2, 3].map(k => ({ at: Math.round(cats.length * k / 4), label: _t('Σκέλος ') + (k + 1) })) : [];

  // ---- page 1: overview
  function scorecard(x, I) {
    const a = x.race, b = x.pb, c = x.ref, tA = realTurns(a);
    const rows = [
      [_t('ΔΑΚ (μ.ο. 50άρι)'), a.avg.dak, b.avg.dak, c.avg.dak, 'lower', v => F(v), '', true],
      [fix15(I.ev, _t('Εκκίνηση 15')) + I.u, a.start.t15, b.start.t15, c.start.t15, 'lower', v => F(v), ' s'],
      tA.length ? [fix15(I.ev, _t('Στροφή −5/+15 (μ.ο.)')), avg(tA, 'inOut'), avg(realTurns(b), 'inOut'), avg(realTurns(c), 'inOut'), 'lower', v => F(v), ' s'] : null,
      I.relay && a.legs ? [_t('Αλλαγές (μ.ο.)'), avg(a.legs.slice(1), 'ex'), b.legs ? avg(b.legs.slice(1), 'ex') : NaN, c.legs ? avg(c.legs.slice(1), 'ex') : NaN, 'lower', v => F(v), ' s'] : null,
      [_t('Ταχύτητα κολύμβησης'), a.avg.vClean, b.avg.vClean, c.avg.vClean, 'higher', v => F(v), ' m/s'],
      [_t('Μήκος κύκλου'), a.avg.sl, b.avg.sl, c.avg.sl, 'higher', v => F(v), _t(' μ.')],
      [_t('Συχνότητα · tempo'), a.avg.sr, b.avg.sr, c.avg.sr, 'none', v => F(v, 1), _t(' κύκλ./λ.'), false, ok(a.avg.tempo) ? `tempo ${F(a.avg.tempo)} s` : ''],
      [_t('Τερματισμός 5') + I.u, a.finish.last5, b.finish.last5, c.finish.last5, 'lower', v => F(v), ' s']
    ].filter(r => r && ok(r[1]));
    if (!rows.length) return _t('<div class="nt0">Δεν υπάρχουν ακόμη δείκτες: λείπουν οι χρόνοι των σημείων ελέγχου.</div>');
    return _l`<table class="sc"><thead><tr><th>Δείκτης</th><th>Αγώνας</th><th class="bh">← χειρότερα · καλύτερα →</th><th>${esc(I.pbShort)}</th><th>Αναφ.</th></tr></thead><tbody>
      ${rows.map(([lab, va, vb, vc, better, f, unit, main, sub]) => `<tr${main ? ' class="main"' : ''}><td class="l">${esc(lab)}${sub ? `<div class="sub">${esc(sub)}</div>` : ''}</td><td class="v"><b>${f(va)}</b><span class="u">${esc(unit)}</span></td>
        <td class="b">${ch.bullet({ w: 270, a: va, pb: vb, ref: vc, better: better === 'none' ? 'higher' : better })}</td><td>${chip(va - vb, better, f(1) === '1.0' ? 1 : 2) || '–'}</td><td>${chip(va - vc, better, f(1) === '1.0' ? 1 : 2) || '–'}</td></tr>`).join('')}
    </tbody></table>`;
  }

  function raceStrip(x, I) {
    const a = x.race;
    if (a.blocks.length <= 2 && !I.relay) {
      const items = a.rows.map(r => ({ label: `${dLab(I.ev, r.prevD)}–${dLab(I.ev, r.d)}`, time: F(r.seg), dak: NaN, dakText: F(r.vel) + ' m/s', mark: false }));
      return ch.heatStrip({ w: W - 26, items, neutral: true }).replace(/ΔΑΚ /g, '');
    }
    const items = a.blocks.map(bk => ({ label: `${bk.from}–${bk.to}`, time: T(bk.time), dak: bk.dak, dakText: F(bk.dak) }));
    return ch.heatStrip({ w: W - 26, items, neutral: x.ev.style === 'im' });
  }

  /** (2.23.0) The colour of the heat of the map: 0 (little time there) teal → 1 (the most) orange-red. */
  function heatColor(v, cool) {
    // (2.26.0) cool: the blues of the slides (the analyst: blue, not pink), from the dark blue (little time there) to the light.
    const st = cool ? [[0, [24, 66, 128]], [0.4, [46, 107, 214]], [0.7, [0, 170, 240]], [1, [150, 228, 255]]]
      : [[0, [31, 111, 120]], [0.4, [43, 179, 160]], [0.7, [245, 163, 92]], [1, [255, 90, 54]]];
    const x0 = Math.max(0, Math.min(1, v));
    let k = 1;
    while (k < st.length - 1 && x0 > st[k][0]) k++;
    const f = (x0 - st[k - 1][0]) / (st[k][0] - st[k - 1][0]);
    return 'rgb(' + st[k - 1][1].map((c, i) => Math.round(c + (st[k][1][i] - c) * f)).join(',') + ')';
  }

  /**
   * (2.23.0) «Πού κρύβεται ο χρόνος»: the race on its course (start → finish, every wall), each part lit by the time the phases lose
   * there against the reference (or the PB, 2.24.0: the whole of it), in seconds per metre (the most: the brightest, with a glow).
   * 'big': the map of page 2 (dark, the distances and the seconds of the hottest spots); otherwise a strip. Nothing without a zone.
   * cool (2.26.0): in the blues of the slides.
   */
  function raceMap(m, big, id, cool) {
    if (!m || !m.zones || !m.zones.length || !(m.D > 0)) return '';
    const W = big ? 640 : 220, x0 = big ? 14 : 1, lw = W - 2 * x0, H = big ? 64 : 14, ly = big ? 22 : 2, lh = big ? 18 : 10;
    const X = v => x0 + lw * v / m.D;
    const n = Math.ceil(m.D), bins = new Array(n).fill(0);
    m.zones.forEach(z => {
      const a0 = Math.max(0, Math.floor(z.from)), b0 = Math.min(n, Math.ceil(z.to));
      for (let i = a0; i < b0; i++) bins[i] += z.lost / (b0 - a0);
    });
    const max = bins.reduce((p0, q0) => Math.max(p0, q0), 0);
    if (!(max > 0)) return '';
    const segs = [];
    for (let i = 0; i < n;) {
      let j = i + 1;
      while (j < n && Math.abs(bins[j] - bins[i]) < 1e-12) j++;
      if (bins[i] > 0) segs.push({ from: i, to: Math.min(j, m.D), v: bins[i] / max });
      i = j;
    }
    const rect = (s, dy, o) => `<rect x="${X(s.from).toFixed(1)}" y="${(ly - dy).toFixed(1)}" width="${Math.max(0.8, X(s.to) - X(s.from)).toFixed(1)}" height="${(lh + 2 * dy).toFixed(1)}" fill="${heatColor(s.v, cool)}" ${o}/>`;
    let g = `<defs><filter id="${id}g" x="-50%" y="-200%" width="200%" height="500%"><feGaussianBlur stdDeviation="${big ? 3.5 : 1.6}"/></filter>` +
      `<clipPath id="${id}c"><rect x="${x0}" y="${ly}" width="${lw}" height="${lh}" rx="${lh / 2}"/></clipPath></defs>`;
    g += `<rect x="${x0}" y="${ly}" width="${lw}" height="${lh}" rx="${lh / 2}" fill="${big ? '#1B2B42' : '#E3E9F0'}"/>`;
    g += segs.filter(s => s.v > 0.5).map(s => rect(s, big ? 4 : 1.5, `opacity="${(0.7 * s.v).toFixed(2)}" filter="url(#${id}g)"`)).join('');
    g += `<g clip-path="url(#${id}c)">` + segs.map(s => rect(s, 0, `opacity="${(0.4 + 0.6 * s.v).toFixed(2)}"`)).join('') + '</g>';
    const walls = [];
    for (let w = m.pool; w < m.D - 0.5; w += m.pool) walls.push(w);
    g += walls.map(w => `<line x1="${X(w).toFixed(1)}" x2="${X(w).toFixed(1)}" y1="${ly - (big ? 4 : 0)}" y2="${ly + lh + (big ? 4 : 0)}" stroke="${big ? 'rgba(255,255,255,0.5)' : '#FFFFFF'}" stroke-width="${big ? 1.1 : 1.3}"/>`).join('');
    if (big) {
      // The distances under the walls (every k-th, at least 38 apart), the finish at the end.
      const k = Math.max(1, Math.ceil(38 / (lw * m.pool / m.D)));
      const lab = (x, t, anchor) => `<text x="${x.toFixed(1)}" y="${ly + lh + 15}" text-anchor="${anchor}" font-size="9.5" fill="#8CA0B6" font-family="Inter, sans-serif">${t}</text>`;
      g += lab(x0, '0', 'start') + walls.filter((w, i) => (i + 1) % k === 0 && X(m.D) - X(w) > 22 + 5.6 * String(m.D + m.u).length).map(w => lab(X(w), String(w), 'middle')).join('') + lab(X(m.D), m.D + m.u, 'end');
      // The seconds of the hottest spots: a turn, the start, the finish, a takeover one by one; the swimming once.
      const spots = [];
      const spread = {};
      m.zones.forEach(z => {
        if (z.key === 'swim') {
          const s = spread[z.key] || (spread[z.key] = { lost: 0, at: z, len: 0 });
          s.lost += z.lost;
          if (z.to - z.from > s.len) { s.len = z.to - z.from; s.at = z; }
        } else spots.push({ x: X((z.from + z.to) / 2), lost: z.lost, v: (z.lost / Math.max(1, z.to - z.from)) / max });
      });
      Object.keys(spread).forEach(key => { const s = spread[key]; spots.push({ x: X((s.at.from + s.at.to) / 2), lost: s.lost, v: (s.at.lost / Math.max(1, s.at.to - s.at.from)) / max }); });
      const placed = [];
      spots.filter(s => s.lost >= 0.02).sort((p0, q0) => q0.lost - p0.lost).forEach(s => {
        if (placed.length >= 5 || placed.some(q0 => Math.abs(q0.x - s.x) < 54)) return;
        placed.push(s);
      });
      g += placed.map(s => {
        const x = Math.max(x0 + 24, Math.min(X(m.D) - 24, s.x));
        return `<line x1="${s.x.toFixed(1)}" x2="${s.x.toFixed(1)}" y1="${ly - 6}" y2="${ly - 1}" stroke="${heatColor(s.v, cool)}" stroke-width="1.5"/>` +
          `<text x="${x.toFixed(1)}" y="${ly - 9}" text-anchor="middle" font-size="11" font-weight="800" fill="${s.v > 0.6 ? (cool ? '#FFFFFF' : '#FFB08A') : (cool ? '#A9D8F5' : '#E6F4F1')}" font-family="Inter, sans-serif">${S(-s.lost)} s</text>`;
      }).join('');
    }
    return `<svg class="rmap${big ? ' big' : ''}" viewBox="0 0 ${W} ${H}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
  }

  // (2.31.0) The ΔΑΚ on page 1 as on the video (Kinovea 2.44.0, the mockup «Στο PDF»): the ring of the dial in a dark box that hangs
  // from the band, in the middle of the three cards.
  const DAK_ZONE = tr(['ELITE', 'ΥΨΗΛΟ', 'ΜΕΤΡΙΟ', 'ΧΑΜΗΛΟ']), DAK_COLOR = ['#A86BFF', '#22C77A', '#FFC24B', '#FF4D42'], DAK_NONE = '#38E1FF';
  /** The two decimals of a ΔΑΚ as they are shown (as swimDak2_ and the dial of Kinovea). */
  const dak2 = v => Math.round(v * 100 + 1e-9) / 100;
  /** The zones of the race in their order (null: none), and the zone of a value: 0 ELITE … 3 ΧΑΜΗΛΟ, -1 without zones. */
  const zoneSet = z => z && ok(z.elite) && ok(z.high) && ok(z.avg) && z.elite <= z.high && z.high <= z.avg ? z : null;
  const zonesOf = x => zoneSet(x.zones);
  /** (2.33.0) The zones of leg i of a relay: the ones of the individual event of the leg that came with the race (null: none). */
  const legZonesOf = (x, i) => zoneSet(Array.isArray(x.legZones) ? x.legZones[i] : null);
  /** (2.33.0) The colours of the names of the zones on white (the colours of the zones are for the dark). */
  const DAK_INK = ['#6E35C9', '#0E8A52', '#8F6200', '#C62D24'];
  const zoneOf = (z, v) => !z || !ok(v) ? -1 : dak2(v) <= dak2(z.elite) ? 0 : dak2(v) <= dak2(z.high) ? 1 : dak2(v) <= dak2(z.avg) ? 2 : 3;

  /**
   * The ring of the dial of the ΔΑΚ (SwimReelPainter.Dial of Kinovea, the same geometry: 48 segments tilted 28° back, R = 0.37 S),
   * lit up to the value in the colours of the zones (better to the right), the marks of the PB (white) and the reference (light
   * blue), the numbers of the scale, the needle. The scale as SwimDakZones.Scale. An SVG fragment with the centre at (cx, cy).
   */
  function dakDial(o) {
    const S = o.S, GX = o.cx, GY = o.cy, TL = 28 * Math.PI / 180, PER = 2.6 * S;
    const R0 = 0.37 * S, H0 = 0.075 * S, NS = 48, A0 = -120, SW = 240, STEP = SW / NS, HW = STEP * 0.3;
    const z = o.zones;
    const colorOf = v => { const k = zoneOf(z, v); return k < 0 ? DAK_NONE : DAK_COLOR[k]; };
    let MIN, MAX;
    if (z) {
      const span = Math.max(0.6, z.avg - z.elite);
      MIN = ok(z.min) && z.min < z.elite ? z.min : Math.max(0, Math.floor((z.elite - 0.6 * span) * 2 + 1e-9) / 2);
      MAX = ok(z.max) && z.max > z.avg ? z.max : Math.ceil((z.avg + 0.6 * span) * 2 - 1e-9) / 2;
      if (MAX - MIN < 2) { MIN = Math.floor(((MIN + MAX) / 2 - 1) * 2) / 2; MAX = MIN + 2; }
    } else {
      const vals = (o.values || []).filter(v => ok(v) && v > 0 && v < 100);
      MIN = vals.length ? Math.max(0, Math.floor((vals.reduce((s0, v) => s0 + v, 0) / vals.length - 2) * 2) / 2) : 8;
      MAX = MIN + 4;
    }
    const rgb = h => [1, 3, 5].map(i => parseInt(h.substr(i, 2), 16));
    const mix = (h, f) => 'rgb(' + rgb(h).map(c => Math.round(c + ((f > 0 ? 255 : 0) - c) * Math.abs(f))).join(',') + ')';
    const P = (r, deg, zz) => {
      const a = deg * Math.PI / 180, x0 = r * Math.sin(a), y0 = -r * Math.cos(a);
      const y2 = y0 * Math.cos(TL) - zz * Math.sin(TL), z2 = y0 * Math.sin(TL) + zz * Math.cos(TL), k = PER / (PER - z2);
      return [GX + x0 * k, GY + y2 * k];
    };
    const pp = q => q[0].toFixed(1) + ',' + q[1].toFixed(1);
    const quad = (ra, rb, a1, a2, zz) => 'M' + pp(P(ra, a1, zz)) + 'L' + pp(P(rb, a1, zz)) + 'L' + pp(P(rb, a2, zz)) + 'L' + pp(P(ra, a2, zz)) + 'Z';
    const ang = v => A0 + SW * (1 - (Math.min(MAX, Math.max(MIN, v)) - MIN) / (MAX - MIN));
    const valAt = a => MAX - (a - A0) / SW * (MAX - MIN);
    const arc = r => { let d = ''; for (let k = 0; k <= 48; k++) d += (k ? 'L' : 'M') + pp(P(r, A0 + SW * k / 48, 0)); return d; };
    const has = ok(o.value), needle = has ? ang(o.value) : A0, zc = has ? colorOf(o.value) : DAK_NONE, id = o.id || 'dk';
    const G = { b2: {}, b1: {}, gl: {}, tu: {}, tl: {} };
    const add = (k, key, d) => { G[k][key] = (G[k][key] || '') + d; };
    const ri = R0 - H0 / 2, ro = R0 + H0 / 2;
    let tip = '';
    for (let i = 0; i < NS; i++) {
      const a = A0 + STEP * (i + 0.5), c = colorOf(valAt(a)), lit = has && a <= needle, isTip = lit && a + STEP > needle;
      add('b2', lit ? mix(c, -0.74) + '|1' : c + '|0.04', quad(ri, ro, a - HW, a + HW, -0.028 * S));
      add('b1', lit ? mix(c, -0.5) + '|1' : c + '|0.07', quad(ri, ro, a - HW, a + HW, -0.014 * S));
      if (isTip) {
        const p0 = P(ri, a, 0), p1 = P(ro, a, 0);
        tip = `<linearGradient id="${id}t" x1="${pp(p0).split(',')[0]}" y1="${pp(p0).split(',')[1]}" x2="${pp(p1).split(',')[0]}" y2="${pp(p1).split(',')[1]}" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="${c}"/><stop offset="1" stop-color="#FFFFFF"/></linearGradient>` +
          `<path d="${quad(R0 - H0 * 1.25, R0 + H0 * 1.25, a - HW * 3, a + HW * 3, 0)}" fill="${c}" fill-opacity="0.45"/><path d="${quad(ri, ro, a - HW, a + HW, 0)}" fill="url(#${id}t)"/>`;
      } else if (lit) {
        add('tl', c, quad(ri, ro, a - HW, a + HW, 0));
        add('gl', c + '|0.22', quad(R0 - H0 * 0.9, R0 + H0 * 0.9, a - HW * 2, a + HW * 2, 0));
      } else {
        add('tu', c + '|0.13', quad(ri, ro, a - HW, a + HW, 0));
      }
    }
    const layer = k => Object.keys(G[k]).map(key => { const q = key.split('|'); return `<path d="${G[k][key]}" fill="${q[0]}" fill-opacity="${q[1]}"/>`; }).join('');
    const lit = Object.keys(G.tl).map((c, i) => `<radialGradient id="${id}l${i}" cx="${GX}" cy="${GY}" r="${ro.toFixed(1)}" gradientUnits="userSpaceOnUse" gradientTransform="translate(${GX} ${GY}) scale(1 ${Math.cos(TL).toFixed(3)}) translate(${-GX} ${-GY})">` +
      `<stop offset="${(ri / ro).toFixed(3)}" stop-color="${mix(c, -0.22)}"/><stop offset="1" stop-color="${mix(c, 0.32)}"/></radialGradient><path d="${G.tl[c]}" fill="url(#${id}l${i})"/>`).join('');
    const mark = (v, color) => ok(v) && v >= MIN && v <= MAX ? `<path d="${quad(R0 - H0 * 0.85, R0 + H0 * 0.85, ang(v) - 0.7, ang(v) + 0.7, 0.5)}" fill="${color}"/>` : '';
    const every = MAX - MIN > 6 ? 2 : 1;
    let ticks = '';
    for (let v = Math.ceil(MIN / every) * every; v <= MAX + 1e-9; v += every) {
      const q = P(0.282 * S, ang(v), 0);
      ticks += `<text x="${q[0].toFixed(1)}" y="${(q[1] + 0.35 * o.tick).toFixed(1)}" class="dk-n" font-size="${o.tick}" text-anchor="middle">${v}</text>`;
    }
    let nd = '';
    if (has) {
      const n0 = P(0.25 * S, needle, 0.8), n1 = P(R0 + H0 * 0.62, needle, 0.8), orb = P(R0, needle, 1), rr = 0.035 * S;
      nd = `<linearGradient id="${id}n" x1="${n0[0].toFixed(1)}" y1="${n0[1].toFixed(1)}" x2="${n1[0].toFixed(1)}" y2="${n1[1].toFixed(1)}" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#FFFFFF" stop-opacity="0"/><stop offset="0.6" stop-color="#FFFFFF" stop-opacity="0.88"/><stop offset="1" stop-color="${zc}"/></linearGradient>` +
        `<radialGradient id="${id}o" cx="${orb[0].toFixed(1)}" cy="${orb[1].toFixed(1)}" r="${rr.toFixed(1)}" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#FFFFFF"/><stop offset="0.32" stop-color="${zc}" stop-opacity="0.95"/><stop offset="0.7" stop-color="${zc}" stop-opacity="0"/></radialGradient>` +
        `<path d="${quad(0.25 * S + 6, R0 + H0 * 0.62, needle - 2.4, needle + 2.4, 0.8)}" fill="${zc}" fill-opacity="0.35"/><path d="${quad(0.25 * S, R0 + H0 * 0.62, needle - 0.8, needle + 0.8, 0.8)}" fill="url(#${id}n)"/>` +
        `<circle cx="${orb[0].toFixed(1)}" cy="${orb[1].toFixed(1)}" r="${rr.toFixed(1)}" fill="url(#${id}o)"/>`;
    }
    return { color: zc, zone: has ? zoneOf(z, o.value) : -1,
      svg: `<path d="${arc(0.235 * S)}" fill="none" stroke="#38E1FF" stroke-opacity="0.34" stroke-width="1.1" stroke-dasharray="1.2 4" stroke-linecap="round"/>` +
        `<path d="${arc(0.465 * S)}" fill="none" stroke="#38E1FF" stroke-opacity="0.1" stroke-width="1"/>` +
        layer('b2') + layer('b1') + layer('gl') + layer('tu') + lit + tip + mark(o.pb, '#FFFFFF') + mark(o.ref, '#38E1FF') + nd + ticks };
  }

  /**
   * (2.31.0) The box of the ΔΑΚ of page 1 (null: a relay, or a race without a ΔΑΚ: the card as before): its dial with the mean of the
   * race, the zones of the race and its PB and reference, the colour of its zone (also the line under the band).
   */
  function podOf(x, I) {
    const dak = x.race.avg.dak;
    if (I.relay || !ok(dak)) return null;
    const z = zonesOf(x);
    // The box: 258 × 156 under the 4 px of the line of the band; the dial of the video at 190 (232 at 1280), its centre 77 from the top.
    const d = dakDial({ S: 190, cx: 141, cy: 77, value: dak, zones: z, pb: x.pb.avg.dak, ref: x.ref.avg.dak, values: x.race.blocks.map(bk => bk.dak), tick: 8, id: 'pod' });
    return { d, z, color: d.color, zone: d.zone };
  }

  /** The box: one shape with the band (its corners curve into it), its line under it, the dial, the value, the zone, the PB and the reference. */
  function podHtml(x, I, pod) {
    const a = x.race, b = x.pb, c = x.ref, dak = a.avg.dak;
    // The shape in the coordinates of the box (282 × 164: the 258 of the box and 12 on each side for the curves into the band; the 4 px
    // of the line of the band on top): the line of the band goes on down its sides and under it, in the colours of the line of the band
    // (its gradient as on the page: the box starts 256 px from the left edge of the page).
    const body = 'M0,0 H282 V2 A12,12 0 0 0 270,14 V144 A16,16 0 0 1 254,160 H28 A16,16 0 0 1 12,144 V14 A12,12 0 0 0 0,2 Z';
    const pipe = 'M0,2 A12,12 0 0 1 12,14 V144 A16,16 0 0 0 28,160 H254 A16,16 0 0 0 270,144 V14 A12,12 0 0 1 282,2';
    const zc = pod.color;
    const grad = `<linearGradient id="podp" x1="-256" y1="0" x2="538" y2="0" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#00C8FF"/><stop offset="0.27" stop-color="#2E6BD6"/>` +
      `<stop offset="0.4" stop-color="${zc}"/><stop offset="0.6" stop-color="${zc}"/><stop offset="0.73" stop-color="#2E6BD6"/><stop offset="1" stop-color="#E65100"/></linearGradient>` +
      `<radialGradient id="podh" cx="141" cy="77" r="128" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="${zc}" stop-opacity="${pod.z ? 0.26 : 0.14}"/><stop offset="1" stop-color="${zc}" stop-opacity="0"/></radialGradient>` +
      `<clipPath id="podc"><path d="${body}"/></clipPath>`;
    const svg = `<svg class="pod-g" width="282" height="164" viewBox="0 0 282 164" xmlns="http://www.w3.org/2000/svg"><defs>${grad}</defs>` +
      `<path d="${body}" fill="${C.ink}"/><g clip-path="url(#podc)"><rect x="0" y="0" width="282" height="164" fill="url(#podh)"/></g>` +
      `<path d="${pipe}" fill="none" stroke="url(#podp)" stroke-width="8" stroke-opacity="0.16" stroke-linejoin="round"/>` +
      `<path d="${pipe}" fill="none" stroke="url(#podp)" stroke-width="4" stroke-linejoin="round"/>${pod.d.svg}</svg>`;
    const zone = pod.zone >= 0 ? `<div class="pod-z" style="color: ${zc}; background: ${zc}29">${DAK_ZONE[pod.zone]}</div>` : _t('<div class="pod-z none">ΧΩΡΙΣ ΖΩΝΕΣ</div>');
    const n = a.blocks.filter(bk => ok(bk.dak)).length;
    const caption = n > 1 ? _l`ΜΕΣΟΣ ΟΡΟΣ · ${n} × 50` : _t('ΟΛΟ ΤΟ 50');
    const legs = [[I.pbShort, b.avg.dak, '#FFFFFF'], [_t('Αναφ.'), c.avg.dak, '#38E1FF']].filter(p => ok(p[1]))
      .map(p => `<span class="pod-k"><i style="background: ${p[2]}"></i>${esc(p[0])} ${F(p[1])} ${chip(dak - p[1], 'lower')}</span>`).join('');
    return _l`<div class="pod">${svg}<div class="pod-r"><div class="pod-t">ΔΑΚ</div><div class="pod-v">${F(dak)}</div>${zone}</div>` +
      `<div class="pod-c">${caption}</div><div class="pod-l">${legs || _t('χωρίς ΑΡ και αναφορά για σύγκριση')}</div></div>`;
  }

  /**
   * (2.33.0) The four dials of a relay on page 1 in place of the three cards (the analyst: «τους ΔΑΚ με το στροφόμετρο στο PDF»; the band
   * keeps the team's best and the reference beside the time): the box of page 1 across the page, hanging from the band, with the dial of
   * each swimmer: the mean ΔΑΚ of his leg on the zones of the individual event of his leg (as the dial of the video in his leg). No
   * marks of a best on them (the best of the team is of the whole race). Null when no leg has a ΔΑΚ (the cards as before).
   */
  const PODS_W = 181.5, PODS_H = 150;
  function podsOf(x, I) {
    const a = x.race;
    if (!I.relay || !a.legs || a.legs.length !== 4 || !a.legs.some(l => ok(l.dak))) return null;
    return a.legs.map((l, i) => {
      const z = legZonesOf(x, i);
      const d = dakDial({ S: 164, cx: 12 + PODS_W * (i + 0.5), cy: 66, value: l.dak, zones: z, values: a.blocks.filter(bk => bk.leg === i).map(bk => bk.dak), tick: 7, id: 'pd' + i });
      return { i, l, z, d };
    });
  }

  /** The box of the four dials: one shape with the band (its corners curve into it), its line around it, a dial in each quarter. */
  function podsHtml(x, I, pods) {
    const W0 = 750, H0 = PODS_H;
    const body = `M0,0 H${W0} V2 A12,12 0 0 0 ${W0 - 12},14 V${H0 - 16} A16,16 0 0 1 ${W0 - 28},${H0} H28 A16,16 0 0 1 12,${H0 - 16} V14 A12,12 0 0 0 0,2 Z`;
    const pipe = `M0,2 A12,12 0 0 1 12,14 V${H0 - 16} A16,16 0 0 0 28,${H0} H${W0 - 28} A16,16 0 0 0 ${W0 - 12},${H0 - 16} V14 A12,12 0 0 1 ${W0},2`;
    // The line of the band goes on down its sides and under it, in its colours (the box starts 22 px from the left edge of the page).
    const grad = '<linearGradient id="pdsp" x1="-22" y1="0" x2="772" y2="0" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#00C8FF"/><stop offset="0.6" stop-color="#2E6BD6"/><stop offset="1" stop-color="#E65100"/></linearGradient>' +
      pods.map(p => `<radialGradient id="pdsh${p.i}" cx="${(12 + PODS_W * (p.i + 0.5)).toFixed(1)}" cy="66" r="96" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="${p.d.color}" stop-opacity="${p.z ? 0.24 : 0.12}"/><stop offset="1" stop-color="${p.d.color}" stop-opacity="0"/></radialGradient>`).join('') +
      `<clipPath id="pdsc"><path d="${body}"/></clipPath>`;
    const seps = [1, 2, 3].map(k => `<line x1="${(12 + PODS_W * k).toFixed(1)}" x2="${(12 + PODS_W * k).toFixed(1)}" y1="18" y2="${H0 - 16}" stroke="#FFFFFF" stroke-opacity="0.09"/>`).join('');
    const svg = `<svg class="pods-g" width="${W0}" height="${H0 + 4}" viewBox="0 0 ${W0} ${H0 + 4}" xmlns="http://www.w3.org/2000/svg"><defs>${grad}</defs>` +
      `<path d="${body}" fill="${C.ink}"/><g clip-path="url(#pdsc)">${pods.map(p => `<rect x="0" y="0" width="${W0}" height="${H0}" fill="url(#pdsh${p.i})"/>`).join('')}</g>` +
      `<path d="${pipe}" fill="none" stroke="url(#pdsp)" stroke-width="8" stroke-opacity="0.16" stroke-linejoin="round"/>` +
      `<path d="${pipe}" fill="none" stroke="url(#pdsp)" stroke-width="4" stroke-linejoin="round"/>${seps}${pods.map(p => p.d.svg).join('')}</svg>`;
    const im = x.ev.style === 'im';
    const cells = pods.map(p => {
      const zone = p.d.zone >= 0 ? `<div class="pod-z" style="color: ${p.d.color}; background: ${p.d.color}29">${DAK_ZONE[p.d.zone]}</div>` : _t('<div class="pod-z none">ΧΩΡΙΣ ΖΩΝΕΣ</div>');
      const n = x.race.blocks.filter(bk => bk.leg === p.i && ok(bk.dak)).length;
      return _l`<div class="pds-c" style="left: ${(PODS_W * p.i).toFixed(1)}px"><div class="pds-r"><div class="pod-t">ΔΑΚ</div><div class="pod-v pds-v">${F(p.l.dak)}</div>${zone}</div>
        <div class="pds-t">${legDot(p.i)}ΣΚΕΛΟΣ ${p.i + 1}${im ? ' · ' + upper(STYLE_NAME[p.l.style]) : ''}${n > 1 ? ` · ${n} × 50` : ''}</div>
        <div class="pds-n">${esc(legName(x, I, p.i)) || '&nbsp;'}</div></div>`;
    }).join('');
    return `<div class="pods">${svg}${cells}</div>`;
  }

  /** (2.33.0) The name of the swimmer of leg i of a relay ('' when not known). */
  const legName = (x, I, i) => (I.swimmers || [])[i] || (x.relay && x.relay.legs[i] ? x.relay.legs[i].name : '') || '';

  /** The three cards under the band: the ΔΑΚ, the race against the PB (or the reference), the weakest phase (2.24.0). */
  function heroCards(x, I, R, pod, pods) {
    const a = x.race, b = x.pb, c = x.ref;
    const dak = a.avg.dak;
    const cmp = [[I.pbShort, b.avg.dak], [_t('Αναφ.'), c.avg.dak]].filter(p => ok(p[1])).map(p => `${esc(p[0])} ${F(p[1])} ${chip(dak - p[1], 'lower')}`).join(' · ');
    const dakCard = ok(dak)
      ? _l`<div class="hc dak"><div class="hc-lab">ΔΑΚ · ο βασικός δείκτης</div><div class="hc-val">${F(dak)}</div>
        <div class="hc-sub">${cmp || _t('χωρίς ΑΡ και αναφορά για σύγκριση')}</div>
        <div class="hc-x">χεριές + δευτερόλεπτα ανά 10 μ. · όσο μικρότερος τόσο καλύτερα</div></div>`
      : _m(I.ev)`<div class="hc dak"><div class="hc-lab">ΔΑΚ · ο βασικός δείκτης</div><div class="hc-val">–</div>
        <div class="hc-sub">θέλει τις χεριές από τα 15 ως τον τοίχο κάθε μήκους</div><div class="hc-x">χεριές + δευτερόλεπτα ανά 10 μ.</div></div>`;
    let second;
    if (I.has.pb) {
      second = `<div class="hc"><div class="hc-lab">${a.final < b.final ? (I.relay ? _t('Νέο ρεκόρ ομάδας') : _t('Νέο ατομικό ρεκόρ')) : _t('Από το ') + I.pbShort}</div><div class="hc-val">${S(a.final - b.final)}<span class="hc-u"> s</span></div>
        <div class="hc-sub">${T(b.final)} → ${T(a.final)}</div><div class="hc-x">${I.has.ref ? _l`από την αναφορά ${S(a.final - c.final)} s (${T(c.final)})` : esc(fromText(I.pbFrom) || I.pbLabel)}</div></div>`;
    } else if (I.has.ref) {
      second = _l`<div class="hc"><div class="hc-lab">Από την αναφορά</div><div class="hc-val">${S(a.final - c.final)}<span class="hc-u"> s</span></div>
        <div class="hc-sub">${T(c.final)} → ${T(a.final)}</div><div class="hc-x">${esc(fromText(I.refFrom) || I.refLabel)}</div></div>`;
    } else {
      second = _l`<div class="hc"><div class="hc-lab">Μέση ταχύτητα</div><div class="hc-val">${F(I.D * a.k / a.final)}<span class="hc-u"> m/s</span></div>
        <div class="hc-sub">${T(a.final)} στα ${I.D}${I.u}</div><div class="hc-x">χωρίς ΑΡ και αναφορά στην ανάλυση</div></div>`;
    }
    let third;
    const lv = R.levels || [];
    const weak = lv.filter(l => l.pct > 0.05).sort((p0, q0) => q0.pct - p0.pct)[0];
    if (weak) {
      const len = weak.title.length + P(-weak.pct).length;
      third = _l`<div class="hc aim"><div class="hc-lab">Η πιο αδύνατη φάση</div><div class="hc-val hc-word${len > 18 ? ' xl' : len > 14 ? ' l' : ''}">${esc(weak.title)} <span class="hc-pct">${P(-weak.pct)}</span></div>
        <div class="hc-sub">${lv.filter(l => l !== weak).map((l, i, all) => `<span class="nw">${esc(low(l.title))} <b>${P(-l.pct)}</b>${i < all.length - 1 ? ' ·' : ''}</span>`).join(' ')}</div>
        <div class="hc-x">ταχύτητα ${lv.every(l => l.ref) ? _t('απέναντι στην αναφορά') : _t('απέναντι στη σύγκριση')} · σελίδα 2</div></div>`;
    } else {
      third = _l`<div class="hc aim"><div class="hc-lab">Κολύμβηση</div><div class="hc-val">${F(a.avg.vClean)}<span class="hc-u"> m/s</span></div>
        <div class="hc-sub">συχνότητα ${F(a.avg.sr, 1)} · μήκος κύκλου ${F(a.avg.sl)} μ.</div><div class="hc-x">καθαρή κολύμβηση (χωρίς εκκίνηση, στροφές, τερματισμό)</div></div>`;
    }
    // (2.33.0) A relay: the four dials in place of the cards.
    if (pods) return `<div class="heros withpods">${podsHtml(x, I, pods)}</div>`;
    // (2.31.0) With the box of the ΔΑΚ in the middle: the PB, the ΔΑΚ, the weakest phase (the order of the 3 messages).
    if (pod) return `<div class="heros withpod">${second}${podHtml(x, I, pod)}${third}</div>`;
    return `<div class="heros">${dakCard}${second}${third}</div>`;
  }

  /**
   * Who the PB and the reference are (under the indicators). (2.38.0) Only without them: who they are is in the key over the indicators
   * (cmpKey), bigger.
   */
  function compareNote(I) {
    if (I.has.pb || I.has.ref) return '';
    return `<div class="cmpn">${I.relay ? _t('Χωρίς ρεκόρ ομάδας και αναφορά στην ανάλυση: οι δείκτες χωρίς σύγκριση.') : _t('Χωρίς ΑΡ και αναφορά στην ανάλυση: οι δείκτες χωρίς σύγκριση.')}</div>`;
  }

  function pageOverview(x, I, R, n, N) {
    const a = x.race;
    const msgs = messages(x, R);
    const strip = section(a.blocks.length <= 2 && !I.relay ? _t('Ο αγώνας ανά τμήμα') : _t('Ο αγώνας ανά 50άρι'), a.blocks.length <= 2 && !I.relay ? _t('Ο χρόνος και η ταχύτητα κάθε τμήματος.')
      : (x.ev.style === 'im' ? _t('Ο χρόνος και ο ΔΑΚ κάθε 50άρι (ο ΔΑΚ συγκρίνεται μόνο μέσα στο ίδιο στυλ).') : _t('Ο χρόνος και ο ΔΑΚ κάθε 50άρι· μπλε: ΔΑΚ καλύτερος από τον μέσο όρο του αγώνα, πορτοκαλί: χειρότερος.'))) + `<div class="box">${raceStrip(x, I)}</div>`;
    const key = _l`<span class="kk"><span class="k a"></span>αγώνας${I.has.pb ? ` <span class="k p"></span>${esc(I.pbShort)}` : ''}${I.has.ref ? _t(' <span class="k r"></span>αναφορά') : ''}</span>`;
    const against0 = [I.has.pb ? (I.relay ? _t('το ρεκόρ της ομάδας') : _t('το ατομικό ρεκόρ (ΑΡ)')) : '', I.has.ref ? _t('την αναφορά') : ''].filter(t => t).join(_t(' και '));
    const pod = podOf(x, I), pods = pod ? null : podsOf(x, I);
    // (2.35.0) «δίπλα στο ατομικό ρεκόρ (ΑΡ) και στην αναφορά» (ήταν «δίπλα στο το ατομικό ρεκόρ (ΑΡ) και την αναφορά»).
    const beside0 = inEnglish() ? against0 : against0.replace(/(^| και )το /g, '$1στο ').replace(/(^| και )την /g, '$1στην ');
    // (2.38.0) With a PB or a reference: who they are in the key (the competition and the date of the PB, the athlete and the competition
    // of the reference), bigger, in place of the sentence.
    const k1 = cmpKey(I, 'p1', true);
    const sub = k1 ? `<span class="k1"><span class="kk"><span class="k a"></span>${_t('αγώνας')}</span>${k1}<span class="kx">${_t('μπλε: καλύτερα, πορτοκαλί: χειρότερα.')}</span></span>`
      : key + (against0 ? _t(' Κάθε δείκτης δίπλα ') + beside0 + _t('· μπλε: καλύτερα, πορτοκαλί: χειρότερα.') : _t(' Οι δείκτες του αγώνα.'));
    const body = band(x, I, pod) + heroCards(x, I, R, pod, pods) + section(_t('Οι δείκτες του αγώνα'), sub) +
      `<div class="box">${scorecard(x, I)}${compareNote(I)}</div>` + strip + section(_t('Τα 3 βασικά μηνύματα'), '') +
      `<div class="msgs">${msgs.map((m, i) => `<div class="msg"><span class="num">${i + 1}</span><div>${m}</div></div>`).join('')}</div>`;
    return page(I, '', body, n, N, true);
  }

  // ---- page 2: the phases against the reference (2.25.0: what the comparison means; until 2.24.1 recommendations)
  function pageRecs(x, I, R, n, N) {
    const a = x.race;
    const list = R.recs.slice(0, 5);
    const lv = R.levels || [];
    const against1 = !lv.length ? '' : lv.every(l => l.ref) ? _t('την αναφορά') : lv.every(l => !l.ref) ? _t('το ') + lv[0].name : _t('τη σύγκριση');
    // The bars: the speed of each phase as a % of the one it is compared with (85% to 105%, the line: the same speed).
    const lo = 85, hi = 105, at = v => Math.max(3, Math.min(100, 100 * (v - lo) / (hi - lo)));
    const map = raceMap(R.map, true, 'rm2');
    const top = lv.length ? _l`<div class="aim-card map"><div class="ac-head"><div class="ac-lab">Υστέρηση ανά φάση</div>
      <div class="ac-txt">Η ταχύτητα κάθε φάσης απέναντι στ${inEnglish() ? against1 : against1.slice(1)}· η γραμμή: ίδια ταχύτητα.</div></div>
      <div class="ac-bars">${lv.map(l => `<div class="acb"><span class="acb-t">${esc(l.title)}</span><span class="acb-bar"><i class="${l.pct <= 0.05 ? 'up' : ''}" style="width:${at(100 - l.pct).toFixed(1)}%"></i><b style="left:${at(100).toFixed(1)}%"></b></span><span class="acb-v">${P(-l.pct)}${l.pct > 0.05 ? `<small> · ${F(l.lost)} s</small>` : ''}</span></div>`).join('')}</div>
      ${map ? _l`<div class="ac-lab ac-sub">Πού χάνεται ο χρόνος</div>${map}` : ''}</div>` : '';
    const badge = r => r.pct !== null ? _l`<span class="rc-g l">${P(-r.pct)} · χάνει ${F(r.lost)} s</span>`
      : r.lost !== null ? _l`<span class="rc-g l">χάνει ${F(r.lost)} s${r.key === 'dak' ? _t(' στο 2ο μισό') : ''}</span>`
        : `<span class="rc-g n">${r.key === 'rate' ? _t('συχνότητα') : _t('ρυθμός')}</span>`;
    const cards = list.map((r, i) => _l`<div class="rc">
      <div class="rc-h"><span class="rc-n">${i + 1}</span><span class="rc-t">${esc(r.title)}</span>${badge(r)}</div>
      <div class="rc-b"><div class="rc-col"><div class="rc-l">Τι δείχνουν τα νούμερα</div><ul>${r.facts.map(f => `<li>${f}</li>`).join('')}</ul></div>
        <div class="rc-col"><div class="rc-l">Τι σημαίνει</div><div class="rc-a">${r.meaning}</div></div></div>
    </div>`).join('');
    const how = lv.length ? _l`Με σειρά υστέρησης: πόσο % πιο αργή είναι κάθε φάση από ${against1} στην ίδια απόσταση, πόσος χρόνος χάνεται εκεί και τι σημαίνει.`
      : _t('Από τα νούμερα του ίδιου του αγώνα.');
    const body = section(_t('Τι δείχνει η σύγκριση ανά φάση'), how) + top + cards;
    return page(I, _t('Σύγκριση ανά φάση'), body, n, N);
  }

  // ---- the conclusion (2.25.0, the analyst's request)
  /**
   * What the data showed over the whole race, for the coach to read and decide what to change with the athlete: the result against the
   * reference (else the PB), where the difference is (the start, the clean swimming, the turns, the takeovers, the finish: they make up
   * the whole race, so their differences make up the whole gap), how the race went (the halves or the legs, the swimming speed from the
   * stroke rate and the cycle length, the ΔΑΚ and the rate through the race) and the findings in the order of the time they hold. A
   * description, never what the athlete should do. Without a PB and a reference, the race against itself.
   */
  function conclusion(x, I, R) {
    const a = x.race, u = I.u, uu = I.uu;
    const cm = ok(x.ref.final) ? { m: x.ref, name: _t('αναφορά'), ref: true } : ok(x.pb.final) ? { m: x.pb, name: I.pbShort, ref: false } : null;
    const recOf = key => R.recs.find(r => r.key === key) || null;
    let html = '';

    // The result.
    const total = cm ? a.final - cm.m.final : NaN;
    const lines = [];
    if (I.has.ref) lines.push(_l`από την αναφορά <b>${S(a.final - x.ref.final)} s</b> (${T(x.ref.final)})`);
    if (I.has.pb) lines.push(_l`από ${I.relay ? _t('το ρεκόρ της ομάδας') : _t('το ΑΡ')} <b>${S(a.final - x.pb.final)} s</b> (${T(x.pb.final)})`);
    html += `<div class="cc"><div class="cc-big">${cm ? S(total) + '<small> s</small>' : T(a.final)}</div><div class="cc-txt">` +
      (cm ? `<b>${T(a.final)}</b> · ${lines.join(' · ')}.` : _l`<b>${T(a.final)}</b>, μέση ταχύτητα ${F(I.D * a.k / a.final)} m/s. Χωρίς ΑΡ και αναφορά: ό,τι δείχνει ο ίδιος ο αγώνας.`) +
      `</div></div>`;

    // Where the difference is: the parts of the race, each against the comparison.
    const parts = [['start', _t('Εκκίνηση'), `0–${dLab(I.ev, 15)}${uu}`], ['swim', _t('Κολύμβηση'), _t('χωρίς εκκίνηση, στροφές, τερματισμό')], ['turn', I.relay ? _t('Στροφές') : _t('Στροφές'),
      fix15(I.ev, _t('−5 ως +15 κάθε τοίχου'))], ['exchange', _t('Αλλαγές'), fix15(I.ev, _t('−5 ως +15 κάθε αλλαγής'))], ['finish', _t('Τερματισμός'), _l`τελευταία 5${uu}`]]
      .map(([key, title, sub]) => ({ key, title, sub, mine: a.composition[key], theirs: cm ? cm.m.composition[key] : NaN }))
      .filter(p0 => ok(p0.mine) && p0.mine > 0);
    parts.forEach(p0 => { p0.gap = p0.mine - p0.theirs; p0.pct = ok(p0.gap) ? 100 * p0.gap / p0.mine : NaN; });
    const compared = parts.filter(p0 => ok(p0.gap));
    if (cm && compared.length) {
      const sumGap = compared.reduce((s0, p0) => s0 + p0.gap, 0);
      const behind = compared.filter(p0 => p0.gap > 0.005), behindSum = behind.reduce((s0, p0) => s0 + p0.gap, 0);
      const color = { start: '#123B8A', swim: '#E07A2E', turn: '#0E8A7E', exchange: '#5A8EDC', finish: '#7A4FB5' };
      const share = behindSum > 0 ? `<div class="share">${behind.map(p0 => `<i style="width:${(100 * p0.gap / behindSum).toFixed(1)}%;background:${color[p0.key]}">${100 * p0.gap / behindSum >= 18 ? esc(p0.title) + ' ' + Math.round(100 * p0.gap / behindSum) + '%' : 100 * p0.gap / behindSum >= 6 ? Math.round(100 * p0.gap / behindSum) + '%' : ''}</i>`).join('')}</div>` +
        _l`<div class="share-n">Το μερίδιο κάθε φάσης στον χρόνο που χάνεται${compared.length === parts.length && Math.abs(sumGap - total) < 0.02 ? '' : _t(' (όπου υπάρχει σύγκριση)')}.</div>` : '';
      html += section(_t('Πού βρίσκεται η διαφορά'), _l`Κάθε φάση απέναντι ${cm.ref ? _t('στην αναφορά') : _t('στο ') + cm.name}: όλες μαζί είναι όλος ο αγώνας, άρα και όλη η διαφορά.`) +
        _l`<div class="box"><table class="tbl"><thead><tr><th>Φάση</th><th>Αγώνας</th><th>${esc(cm.ref ? _t('Αναφ.') : cm.name)}</th><th>Διαφορά</th><th>Ταχύτητα</th></tr></thead><tbody>
        ${parts.map(p0 => `<tr><td class="l">${p0.gap > 0.005 ? `<span class="dot" style="background:${color[p0.key]}"></span>` : ''}<b>${esc(p0.title)}</b> <span class="sub-i">${esc(p0.sub)}</span></td><td>${T(p0.mine)}</td><td>${T(p0.theirs)}</td><td>${chip(p0.gap, 'lower') || '–'}</td><td>${ok(p0.pct) ? chip(-p0.pct, 'higher', 1, '%').replace('.', inEnglish() ? '.' : ',') : '–'}</td></tr>`).join('')}
        <tr class="tot"><td class="l"><b>Αγώνας</b></td><td><b>${T(a.final)}</b></td><td>${T(cm.m.final)}</td><td>${chip(total, 'lower') || '–'}</td><td></td></tr>
        </tbody></table>${share}</div>`;
    }

    // How the race went.
    const told = [];
    const bl = a.blocks;
    if (I.relay && a.legs && a.legs.every(l => ok(l.split))) {
      const cl = cm && cm.m.legs && cm.m.legs.every(l => ok(l.split)) ? cm.m.legs : null;
      told.push(_l`<b>Τα σκέλη:</b> ${a.legs.map((l, i) => _l`${i + 1}ο ${T(l.split)}` + (cl ? ` (${S(l.split - cl[i].split)})` : '')).join(' · ')}` +
        (cl ? _l`. Τη μεγαλύτερη διαφορά από ${theC(cm)} την έχει το ${a.legs.reduce((p0, l, i) => l.split - cl[i].split > p0.d ? { i, d: l.split - cl[i].split } : p0, { i: 0, d: -Infinity }).i + 1}ο σκέλος.` : '.'));
    } else if (bl.length >= 2 && bl.every(bk => ok(bk.time))) {
      const h = Math.floor(bl.length / 2), h1 = sum(bl.slice(0, h), 'time'), h2 = sum(bl.slice(h), 'time');
      let t0 = _l`<b>Τα δύο μισά:</b> ${T(h1)} και ${T(h2)} (${S(h2 - h1)} s στο 2ο).`;
      const cb = cm ? cm.m.blocks : null;
      if (cb && cb.length === bl.length && cb.every(bk => ok(bk.time))) {
        const c1 = sum(cb.slice(0, h), 'time'), c2 = sum(cb.slice(h), 'time'), d1 = h1 - c1, d2 = h2 - c2;
        t0 += _l` Από ${theC(cm)}: ${S(d1)} s στο 1ο μισό, ${S(d2)} s στο 2ο` + (d2 > d1 + 0.2 ? _t(': η διαφορά μεγαλώνει στο 2ο μισό.') : d1 > d2 + 0.2 ? _t(': η διαφορά είναι κυρίως στο 1ο μισό.') : _t(': η διαφορά μοιράζεται στα δύο μισά.'));
      }
      told.push(t0);
    }
    if (cm && ok(a.avg.vClean) && ok(cm.m.avg.vClean)) {
      const sp = swimParts(a.avg, cm.m.avg, cm.ref ? _t('αναφ.') : cm.name);
      told.push(_l`<b>Η κολύμβηση:</b> ${F(a.avg.vClean)} m/s (${cm.ref ? _t('αναφ.') : cm.name} ${F(cm.m.avg.vClean)}, ${VP(a.avg.vClean, cm.m.avg.vClean)}).` + (sp ? ' ' + sp.text : '') +
        (ok(a.avg.dak) && ok(cm.m.avg.dak) ? _l` ΔΑΚ ${F(a.avg.dak)} (${F(cm.m.avg.dak)}).` : ''));
    } else if (ok(a.avg.vClean)) {
      told.push(_l`<b>Η κολύμβηση:</b> ${F(a.avg.vClean)} m/s, συχνότητα ${F(a.avg.sr, 1)}, μήκος κύκλου ${F(a.avg.sl)} μ.` + (ok(a.avg.dak) ? _l`, ΔΑΚ ${F(a.avg.dak)}.` : '.'));
    }
    ['pace', 'dak', 'rate'].forEach(key => { const r = recOf(key); if (r) told.push(`<b>${esc(r.title)}:</b> ${r.meaning}`); });
    if (told.length) html += section(_t('Πώς πήγε ο αγώνας'), '') + `<div class="cn">${told.map(t0 => `<p>${t0}</p>`).join('')}</div>`;

    // The findings in the order of the time they hold, then what is as the comparison or better.
    const items = [];
    compared.filter(p0 => p0.gap > 0.05).sort((p0, q0) => q0.gap - p0.gap).forEach(p0 => {
      const r = recOf(p0.key === 'exchange' ? 'ex2' : p0.key);
      items.push(_l`<b>${esc(p0.title)}: ${S(p0.gap)} s</b> (${P(-p0.pct)} ταχύτητα)` + (r && r.why ? ` — ${end(esc(r.why))}` : '.'));
    });
    R.recs.filter(r => r.pct === null && ['pace', 'dak', 'rate'].includes(r.key)).forEach(r => items.push(`<b>${esc(r.title)}</b> — ${end(esc(r.why))}`));
    R.recs.filter(r => /^ex\d/.test(r.key)).forEach(r => items.push(`<b>${esc(r.title)}</b> — ${end(esc(r.why))}`));
    const fine = compared.filter(p0 => p0.gap <= 0.05);
    if (fine.length && cm) items.push(`<b>${fine.length === compared.length ? _t('Όλες οι φάσεις είναι ίδιες ή καλύτερες από') : _t('Ίδια ή καλύτερα από')} ${theC(cm)}:</b> ` +
      fine.map(p0 => `${low(p0.title)} ${S(p0.gap)} s`).join(' · ') + '.');
    const top = compared.filter(p0 => p0.gap > 0.05).sort((p0, q0) => q0.gap - p0.gap)[0];
    const closing = top && total > 0.05 ? _l`Από τη διαφορά των ${F(total)} s, τα ${F(top.gap)} s (${Math.round(100 * top.gap / total)}%) είναι ${IN_PHASE[top.key] || _t('στις αλλαγές')}.` : '';
    if (items.length) html += section(_t('Συνοπτικά'), _t('Με τη σειρά του χρόνου που χάνεται: τι δείχνουν τα νούμερα, για να αποφασίσει ο προπονητής τι θα αλλάξει.')) +
      `<div class="msgs">${items.slice(0, 7).map((m0, i) => `<div class="msg"><span class="num">${i + 1}</span><div>${m0}</div></div>`).join('')}</div>` +
      (closing ? `<div class="cmpn concl">${closing}</div>` : '');
    return html;
  }

  function pageConclusion(x, I, R, n, N) {
    return page(I, _t('Συμπέρασμα'), section(_t('Τι έδειξε ο αγώνας'), _t('Όλη η κούρσα με μια ματιά: από τα νούμερα των προηγούμενων σελίδων.')) + conclusion(x, I, R), n, N);
  }

  /**
   * (2.31.0) The zone of the race on the page of the ΔΑΚ: its zone and the limits of its event (the zones that came with the race, as on
   * the video and in the box of page 1), or that the event has no zones yet. Empty for a relay or without a ΔΑΚ.
   */
  function zoneLine(x, I) {
    const dak = x.race.avg.dak;
    if (I.relay || !ok(dak)) return '';
    const z = zonesOf(x);
    // One line (the page of the 400 IM has no room for two).
    if (!z) return _t('<li>Χωρίς ζώνες: οι ζώνες ενός αγωνίσματος βγαίνουν από 10 αναλύσεις μας και πάνω.</li>');
    return _l`<li>Ζώνη <b>${DAK_ZONE[zoneOf(z, dak)]}</b> (μ.ο. ${F(dak)})${z.n > 0 ? _l` από ${z.n} αναλύσεις μας στο αγώνισμα` : ''}: ELITE ως ${F(z.elite)} · ΥΨΗΛΟ ως ${F(z.high)} · ` +
      _l`ΜΕΤΡΙΟ ως ${F(z.avg)}.</li>`;
  }

  /**
   * (2.33.0) The zones of the legs of a relay on the page of the ΔΑΚ: the zones of the individual event of each leg (one line when the
   * legs have the same), or that they have none yet. Empty for another race.
   */
  function zoneLineRelay(x, I) {
    const a = x.race;
    if (!I.relay || !a.legs) return '';
    const zs = a.legs.map((l, i) => legZonesOf(x, i));
    const L = I.D / 4, ev = st => `${L}${I.uu} ${STYLE_NAME[st].toLowerCase()}`;
    if (!zs.some(z => z)) return _l`<li>Χωρίς ζώνες: οι ζώνες ενός σκέλους βγαίνουν από 10 αναλύσεις μας και πάνω στο ατομικό αγώνισμα του σκέλους (π.χ. ${ev(a.legs[0].style)}).</li>`;
    const limits = z => _l`ELITE ως ${F(z.elite)} · ΥΨΗΛΟ ως ${F(z.high)} · ΜΕΤΡΙΟ ως ${F(z.avg)}`;
    const same = zs.every(z => z && z.elite === zs[0].elite && z.high === zs[0].high && z.avg === zs[0].avg) && a.legs.every(l => l.style === a.legs[0].style);
    if (same) return _l`<li>Οι ζώνες των σκελών από τις αναλύσεις μας στο ατομικό ${ev(a.legs[0].style)}${zs[0].n > 0 ? ` (${zs[0].n})` : ''}: ${limits(zs[0])}.</li>`;
    return _l`<li>Οι ζώνες κάθε σκέλους από τις αναλύσεις μας στο ατομικό αγώνισμά του (ELITE / ΥΨΗΛΟ / ΜΕΤΡΙΟ ως): ` +
      a.legs.map((l, i) => `${i + 1} ${esc(STYLE_NAME[l.style].toLowerCase())} ${zs[i] ? `${F(zs[i].elite)} / ${F(zs[i].high)} / ${F(zs[i].avg)}` : '–'}`).join(' · ') + '.</li>';
  }

  /** (2.33.0) The zone of the ΔΑΚ of leg i as a chip in its colour, and the swimmer (the tiles of the page of the ΔΑΚ). */
  function legZoneHtml(x, I, i, v) {
    const k = zoneOf(legZonesOf(x, i), v), name = family(legName(x, I, i));
    return (k >= 0 ? `<span class="dzc" style="color: ${DAK_INK[k]}; background: ${DAK_COLOR[k]}33">${DAK_ZONE[k]}</span>` : _t('<span class="dzc none">χωρίς ζώνες</span>')) + (name ? ` ${esc(name)}` : '');
  }

  // ---- page 3: ΔΑΚ
  function pageDak(x, I, n, N) {
    const a = x.race, b = x.pb, c = x.ref, bl = a.blocks;
    let body = '';
    // The example of how it is made: the first 50 with its parts.
    const ex = bl.find(bk => ok(bk.dakStrokes) && ok(bk.dakTime) && bk.dakTime > 0) || bl.find(bk => ok(bk.dak)) || bl[0];
    const div = ex.winTime / ex.dakTime;
    const exName = ex === bl[0] ? _t('Στο 1ο 50άρι') : _l`Στο 50άρι ${ex.from}–${ex.to}${I.u}`;
    const exLine = ok(div) ? _l`<li>${exName}: (<b>${F(ex.winStrokes, 1)}</b> χεριές + <b>${F(ex.winTime)}</b> s) ÷ ${F(div, div % 1 ? 2 : 1)} = <b>${F(ex.dak)}</b>.</li>` : '';
    const how = _m(I.ev)`<div class="ins dakx"><div class="ins-t">Πώς βγαίνει ο ΔΑΚ</div><ul>
      <li>ΔΑΚ = (χεριές + δευτερόλεπτα από τα 15${I.u} ως τον τοίχο) ÷ μέτρα του παραθύρου ÷ 10${I.P === 25 ? _t(', σε κάθε μήκος του 50άρι') : ''}.</li>
      ${exLine}
      <li>Όσο μικρότερος, τόσο λιγότερες χεριές και λιγότερος χρόνος για την ίδια απόσταση: πιο αποδοτικό κολύμπι.</li>${zoneLine(x, I)}</ul></div>`;
    const withWho = [I.has.pb ? _t('στο ') + I.pbShort : '', I.has.ref ? _t('στην αναφορά') : ''].filter(t => t).join(_t(' και '));
    if (bl.length === 1) {
      body += section(_t('ΔΑΚ'), _t('Ο βασικός δείκτης του αγώνα') + (withWho ? _t(', δίπλα ') + withWho : '') + '.');
      body += `<div class="tiles">${tile(_t('ΔΑΚ'), F(a.avg.dak), '', a.avg.dak - b.avg.dak, a.avg.dak - c.avg.dak, 'lower', 2, null, I)}
        ${tile(_t('Χεριές στο παράθυρο'), F(ex.winStrokes, 1), '', ex.winStrokes - b.blocks[0].winStrokes, ex.winStrokes - c.blocks[0].winStrokes, 'lower', 1, null, I)}
        ${tile(_t('Χρόνος στο παράθυρο'), F(ex.winTime), ' s', ex.winTime - b.blocks[0].winTime, ex.winTime - c.blocks[0].winTime, 'lower', 2, null, I)}
        ${tile(_t('Ταχύτητα κολύμβησης'), F(a.avg.vClean), ' m/s', a.avg.vClean - b.avg.vClean, a.avg.vClean - c.avg.vClean, 'higher', 2, null, I)}</div>`;
      const who3 = [[a, _t('Αυτός ο αγώνας')], [b, I.pbName], [c, I.refName]].filter((p, i) => i === 0 || ok(p[0].blocks[0] && p[0].blocks[0].dakStrokes));
      const parts3 = ch.vStacked({ w: W - 26, h: 260, cats: who3.map(p => p[1]), totalFmt: v => F(v),
        parts: [{ name: _t('Χεριές ανά 10 μ.'), color: C.p1, values: who3.map(p => p[0].blocks[0].dakStrokes) }, { name: _t('Δευτερόλεπτα ανά 10 μ.'), color: '#F2A65A', values: who3.map(p => p[0].blocks[0].dakTime) }] });
      if (parts3) {
        body += section(_t('Από τι αποτελείται'), _t('Το μέρος των χεριών και το μέρος του χρόνου') + (who3.length > 1 ? _t(', δίπλα ') + withWho : '') + '.');
        body += `<div class="box">${parts3}</div>`;
      }
      body += how;
    } else {
      const h = Math.floor(bl.length / 2);
      const known = bl.filter(bk => ok(bk.dak));
      const best = known.reduce((p, q) => q.dak < p.dak ? q : p), worst = known.reduce((p, q) => q.dak > p.dak ? q : p);
      const rise = bl.every(bk => ok(bk.dak)) ? avg(bl.slice(h), 'dak') - avg(bl.slice(0, h), 'dak') : NaN;
      const mixedStyles = x.ev.style === 'im';
      const byStyle = mixedStyles ? ['fly', 'bk', 'br', 'fs'].map(st => ({ st, a: bl.filter(z => z.style === st), b: b.blocks.filter(z => z.style === st), c: c.blocks.filter(z => z.style === st) }))
        .filter(g => g.a.length).sort((p, q) => bl.indexOf(p.a[0]) - bl.indexOf(q.a[0])) : null;
      body += section(_t('ΔΑΚ: ο βασικός δείκτης'), _t('Ο ΔΑΚ κάθε 50άρι') + (withWho ? _t(' δίπλα ') + withWho : '') + (mixedStyles ? _t('· σε κάθε στυλ συγκρίνεται με το ίδιο στυλ.') : '.') +
        (I.relay && a.legs ? _t(' Κάθε σκέλος με τη ζώνη του, από το ατομικό αγώνισμα του σκέλους.') : ''));
      // (2.33.0) A relay: the ΔΑΚ of each leg with its zone (the zones of the individual event of the leg, as the dial of the video).
      const legDakOf = (m, i) => m.legs && m.legs[i] ? m.legs[i].dak : NaN;
      if (I.relay && a.legs) body += `<div class="tiles">${a.legs.map((l, i) => tile(mixedStyles ? `${i + 1} · ${STYLE_NAME[l.style]}` : _l`ΔΑΚ · Σκέλος ${i + 1}`, F(l.dak), '',
        l.dak - legDakOf(b, i), l.dak - legDakOf(c, i), 'lower', 2, legZoneHtml(x, I, i, l.dak), I)).join('')}</div>`;
      else if (mixedStyles) body += `<div class="tiles">${byStyle.map(g => tile(_t('ΔΑΚ · ') + STYLE_NAME[g.st], F(avg(g.a, 'dak')), '', avg(g.a, 'dak') - avg(g.b, 'dak'), avg(g.a, 'dak') - avg(g.c, 'dak'), 'lower', 2, null, I)).join('')}</div>`;
      else body += `<div class="tiles">${tile(_t('ΔΑΚ μ.ο.'), F(a.avg.dak), '', a.avg.dak - b.avg.dak, a.avg.dak - c.avg.dak, 'lower', 2, null, I)}
        ${tile(_t('Καλύτερο 50άρι'), F(best.dak), '', null, null, 'none', 2, `${best.from}–${best.to}${I.u}`, I)}
        ${tile(_t('Χειρότερο 50άρι'), F(worst.dak), '', null, null, 'none', 2, `${worst.from}–${worst.to}${I.u}`, I)}
        ${tile(_t('2ο μισό − 1ο'), S(rise), '', null, null, 'none', 2, !ok(rise) ? _t('λείπει ΔΑΚ κάποιου 50άρι') : rise >= 0.3 ? _t('ανεβαίνει στο 2ο μισό') : _t('σταθερός'), I)}</div>`;
      const cats = bl.map(bk => String(bk.to));
      const mid = bl.length > 4 && bl.length <= 8;
      const lower = I.relay ? 0.88 : 1;
      body += `<div class="box">${ch.lineChart({ w: W - 26, h: Math.round((bl.length > 16 ? 215 : mid ? 196 : 230) * lower), cats, fmt: v => F(v), yTitle: _t('ΔΑΚ'), xTitle: _t('50άρι (') + I.uu.trim() + ')', every: bl.length > 16 ? 2 : 1,
        series: three(x, I, bk => bk.dak, r => r.blocks), vlines: legLines(x, cats) })}</div>`;
      const partsBl = ch.vStacked({ w: W - 26, h: Math.round((bl.length > 16 ? 200 : mid ? 178 : 215) * lower), cats, every: bl.length > 16 ? 2 : 1, totalFmt: v => F(v),
        parts: [{ name: _t('Χεριές ανά 10 μ.'), color: C.p1, values: bl.map(bk => bk.dakStrokes) }, { name: _t('Δευτερόλεπτα ανά 10 μ.'), color: '#F2A65A', values: bl.map(bk => bk.dakTime) }] });
      if (partsBl) body += section(_t('Από τι αποτελείται ο ΔΑΚ'), _t('Σε κάθε 50άρι: χεριές ανά 10 μ. και δευτερόλεπτα ανά 10 μ.· έτσι φαίνεται αν ανεβαίνει από τις χεριές ή από τον χρόνο.')) + `<div class="box">${partsBl}</div>`;
      const first = bl.slice(0, h), second = bl.slice(h);
      const rS = avg(second, 'dakStrokes') - avg(first, 'dakStrokes'), rT = avg(second, 'dakTime') - avg(first, 'dakTime');
      const styleGaps = mixedStyles ? byStyle.map(g => ({ g, d: avg(g.a, 'dak') - avg(g.c, 'dak') })).filter(p => ok(p.d)) : [];
      const worstStyle = styleGaps.length ? styleGaps.sort((p, q) => q.d - p.d)[0].g : null;
      const lines = [];
      if (mixedStyles) {
        if (worstStyle) lines.push(_l`<li>Η μεγαλύτερη διαφορά από την αναφορά στο <b>${esc(STYLE_NAME[worstStyle.st].toLowerCase())}</b>: ${F(avg(worstStyle.a, 'dak'))} έναντι ${F(avg(worstStyle.c, 'dak'))} (${S(avg(worstStyle.a, 'dak') - avg(worstStyle.c, 'dak'))}).</li>`);
        lines.push(_l`<li>${byStyle.map(g => `${esc(STYLE_NAME[g.st])} ${F(avg(g.a, 'dak'))}`).join(' · ')}: κάθε στυλ έχει τη δική του κλίμακα ΔΑΚ (π.χ. το πρόσθιο έχει λιγότερες χεριές).</li>`);
      } else {
        if (ok(rise)) lines.push(_l`<li>1ο μισό <b>${F(avg(first, 'dak'))}</b> → 2ο μισό <b>${F(avg(second, 'dak'))}</b> (${S(rise)})` + (ok(rS) && ok(rT) ? _l`: από τις χεριές ${S(rS)}, από τον χρόνο ${S(rT)} ανά 10 μ.` : '') + '</li>');
        if (known.length >= 2) lines.push(_l`<li>Το καλύτερο 50άρι στα ${best.from}–${best.to}${I.u} (${F(best.dak)}), το χειρότερο στα ${worst.from}–${worst.to}${I.u} (${F(worst.dak)}).</li>`);
        if (known.length < bl.length) lines.push(_l`<li>Χωρίς ΔΑΚ τα 50άρια όπου λείπουν χεριές ή χρόνοι (${bl.filter(bk => !ok(bk.dak)).map(bk => bk.from + '–' + bk.to).join(', ')}).</li>`);
      }
      if (zoneLine(x, I)) lines.push(zoneLine(x, I));
      if (zoneLineRelay(x, I)) lines.push(zoneLineRelay(x, I));
      if (ok(div)) lines.push(_m(I.ev)`<li>ΔΑΚ = (χεριές + δευτερόλεπτα από τα 15${I.u} ως τον τοίχο) ÷ μέτρα/10· ${exName.toLowerCase().replace(_t('στο '), _t('στο '))} (${F(ex.winStrokes, 1)} + ${F(ex.winTime)}) ÷ ${F(div, div % 1 ? 2 : 1)} = ${F(ex.dak)}.</li>`);
      body += _l`<div class="ins"><div class="ins-t">Τι λέει ο ΔΑΚ</div><ul>${lines.join('')}</ul></div>`;
      if (bl.length <= 8) body += `<div class="box">${dakTable(x, I)}</div>`;
    }
    return page(I, _t('ΔΑΚ'), body, n, N);
  }

  function dakTable(x, I) {
    const a = x.race, b = x.pb, c = x.ref, bl = a.blocks;
    const step = bl.length > 16 ? 2 : 1;
    const rows = [];
    for (let i = 0; i < bl.length; i += step) {
      const g = bl.slice(i, i + step), gb = b.blocks.slice(i, i + step), gc = c.blocks.slice(i, i + step);
      rows.push({ from: g[0].from, to: g[g.length - 1].to, dak: avg(g, 'dak'), dPb: avg(g, 'dak') - avg(gb, 'dak'), dRef: avg(g, 'dak') - avg(gc, 'dak'),
        strokes: sum(g, 'winStrokes'), time: sum(g, 'winTime'), v: avg(g, 'vClean'), sr: avg(g, 'sr'), sl: avg(g, 'sl'), style: g[0].style });
    }
    return _l`<table class="tbl${rows.length > 10 ? ' sm' : ''}"><thead><tr><th>${step > 1 ? _t('100άρι') : _t('50άρι')}</th>${I.im || (I.relay && x.ev.style === 'im') ? _t('<th>Στυλ</th>') : ''}<th>ΔΑΚ</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th><th>Χεριές<br>παραθύρου</th><th>Χρόνος<br>παραθύρου</th><th>Ταχύτητα<br>m/s</th><th>Συχνότητα</th><th>Μήκος<br>κύκλου</th></tr></thead><tbody>
      ${rows.map(r => `<tr><td class="l">${r.from}–${r.to}</td>${I.im || (I.relay && x.ev.style === 'im') ? `<td class="l">${esc(STYLE_NAME[r.style])}</td>` : ''}<td class="dk"><b>${F(r.dak)}</b></td><td>${chip(r.dPb, 'lower')}</td><td>${chip(r.dRef, 'lower')}</td>
        <td>${F(r.strokes, 1)}</td><td>${F(r.time)}</td><td>${F(r.v)}</td><td>${F(r.sr, 1)}</td><td>${F(r.sl)}</td></tr>`).join('')}
      <tr class="tot"><td class="l">Μ.ο.</td>${I.im || (I.relay && x.ev.style === 'im') ? '<td></td>' : ''}<td class="dk"><b>${F(a.avg.dak)}</b></td><td>${chip(a.avg.dak - b.avg.dak, 'lower')}</td><td>${chip(a.avg.dak - c.avg.dak, 'lower')}</td><td></td><td></td><td>${F(a.avg.vClean)}</td><td>${F(a.avg.sr, 1)}</td><td>${F(a.avg.sl)}</td></tr>
    </tbody></table>`;
  }

  // ---- composition and phases
  function groups(x) {
    const a = x.race, ev = x.ev, D = ev.distance, P = ev.pool;
    const unit = ev.relay ? D / 4 : D <= 200 ? 50 * (P === 25 && D >= 200 ? 2 : 1) : D <= 500 ? 100 : D <= 1000 ? 200 : 500;
    const out = [];
    const add = (label, pick) => {
      // A phase of a race is the sum of its parts: none missing (NaN otherwise, never a part as the whole).
      const t = r => { const l = r.phases.filter(pick); return l.length && l.every(p => ok(p.t)) ? l.reduce((s0, p) => s0 + p.t, 0) : NaN; };
      out.push({ label, a: t(x.race), pb: t(x.pb), ref: t(x.ref) });
    };
    const u = ev.unit === 'yd' ? ' yd' : _t(' μ.');
    add(fix15(ev, _t('Εκκίνηση 0–15')) + u, p => p.kind === 'start');
    for (let s0 = 0; s0 < D; s0 += unit) {
      const e = s0 + unit;
      const lab = ev.relay ? _l`Σκέλος ${s0 / unit + 1}` : `${s0}–${e}${u}`;
      const swims = a.phases.filter(p => p.kind === 'swim' && p.from >= s0 && p.to <= e + 1e-9);
      const swimLab = ev.relay ? _l`Κολύμβηση · ${lab}` : swims.length === 1 ? _l`Κολύμβηση ${swims[0].from}–${swims[0].to}${u}` : _l`Κολύμβηση στα ${s0}–${e}${u}`;
      add(swimLab, p => p.kind === 'swim' && p.from >= s0 && p.to <= e + 1e-9);
      const walls = a.turns.filter(t => t.kind !== 'exchange' && t.wall > s0 && t.wall < e).length;
      if (walls) add(`${walls > 1 ? _t('Στροφές') : _t('Στροφή')} · ${lab}`, p => p.kind === 'turn' && p.wall > s0 && p.wall < e);
      if (ev.relay && e < D) add(_l`Αλλαγή ${s0 / unit + 1} → ${s0 / unit + 2}`, p => p.kind === 'exchange' && p.wall === e);
      if (!ev.relay && unit <= 50 && e < D && P === 50) add(_l`Στροφή ${e}${u}`, p => p.kind === 'turn' && p.wall === e);
    }
    add(_t('Τερματισμός 5') + u, p => p.kind === 'finish');
    return out.filter(g => g.a > 0);
  }

  function compositionChart(x, I) {
    const parts = cmp => [
      { name: _t('Εκκίνηση'), value: cmp.start, color: C.p1 }, { name: _t('Κολύμβηση'), value: cmp.swim, color: C.p2 },
      { name: _t('Στροφές'), value: cmp.turn, color: C.p3 }, { name: _t('Αλλαγές'), value: cmp.exchange, color: '#8E5BB0' }, { name: _t('Τερματισμός'), value: cmp.finish, color: C.p4 }
    ].filter(p => p.value > 0);
    // A race whose phases are not all there is not drawn (its bar would not add up to its time).
    const whole = r => ['start', 'swim', 'turn', 'exchange', 'finish'].every(k => ok(r.composition[k]));
    const rows = [[x.race, _t('Αυτός ο αγώνας')], [x.pb, I.pbName], [x.ref, I.refName]].filter(p => whole(p[0]) && ok(p[0].final))
      .map(p => ({ label: p[1], parts: parts(p[0].composition), total: p[0].final }));
    const chart = ch.stacked({ w: W - 26, fmtT: v => T(v) + ' s', rows });
    if (!chart) return '';
    const lg = parts(x.race.composition).map(p => `<span class="lgi"><i style="background:${p.color}"></i>${esc(p.name)}</span>`).join('');
    return chart + `<div class="lgrow">${lg}</div>`;
  }

  /** What the phases are compared with in the bars: the PB, else the reference (null: nothing). */
  function phaseBase(I) {
    return I.has.pb ? { key: 'pb', name: I.pbShort, other: I.has.ref ? 'ref' : null, otherName: _t('Αναφ.') }
      : I.has.ref ? { key: 'ref', name: _t('την αναφορά'), other: null } : null;
  }

  function phaseBars(x, I, gs, rowH) {
    const pb = phaseBase(I);
    if (!pb) return '';
    const items = gs.map(g => ({ label: g.label, value: g.a - g[pb.key], note: pb.other ? `${pb.otherName} ${S(g.a - g[pb.other])}` : '' }));
    const text = pb.key === 'pb' ? _t('Διαφορά κάθε φάσης από το ') + I.pbShort + _t(' (μπάρες)') + (pb.other ? _t(' και από την αναφορά (δεξιά).') : '.') : _t('Διαφορά κάθε φάσης από την αναφορά.');
    return section(_t('Πού κερδήθηκε και πού χάθηκε χρόνος'), text) +
      `<div class="box tight">${ch.hDiverging({ w: W - 26, items, labelW: 190, noteW: pb.other ? 100 : 0, rowH })}</div>`;
  }

  function phaseTable(x, I) {
    const gs = groups(x);
    const best = I.has.pb ? sum(gs, g => Math.min(g.a, g.pb)) : NaN;
    return _l`<table class="tbl${gs.length > 10 ? ' sm' : ''}"><thead><tr><th>Φάση</th><th>Αγώνας</th><th>${esc(I.pbShort)}</th><th>Αναφορά</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th><th>Καλύτερη</th></tr></thead><tbody>
      ${gs.map(g => `<tr><td class="l">${esc(g.label)}</td><td><b>${T(g.a)}</b></td><td>${T(g.pb)}</td><td>${T(g.ref)}</td><td>${chip(g.a - g.pb, 'lower') || '–'}</td><td>${chip(g.a - g.ref, 'lower') || '–'}</td><td>${T(ok(g.pb) ? Math.min(g.a, g.pb) : NaN)}</td></tr>`).join('')}
      <tr class="tot"><td class="l">Σύνολο</td><td><b>${T(x.race.final)}</b></td><td>${T(x.pb.final)}</td><td>${T(x.ref.final)}</td><td>${chip(x.race.final - x.pb.final, 'lower') || '–'}</td><td>${chip(x.race.final - x.ref.final, 'lower') || '–'}</td><td><b>${T(best)}</b></td></tr>
    </tbody></table>`;
  }

  function pageComposition(x, I, n, N) {
    const gs = groups(x);
    const best = I.has.pb ? sum(gs, g => Math.min(g.a, g.pb)) : NaN;
    let body = '';
    const comp = compositionChart(x, I);
    if (comp) body += section(_t('Σύνθεση του χρόνου'), fix15(I.ev, _t('Πού πήγε ο χρόνος: εκκίνηση (0–15), καθαρή κολύμβηση, στροφές (−5/+15)')) + (I.relay ? _t(', αλλαγές') : '') + _t(' και τερματισμός (τελευταία 5).')) + `<div class="box">${comp}</div>`;
    body += phaseBars(x, I, gs, gs.length > 10 ? 20.5 : 25);
    body += section(_t('Σύγκριση ανά φάση'), '');
    body += `<div class="box">${phaseTable(x, I)}</div>`;
    if (ok(best) && ok(x.race.final)) body += _l`<div class="ins"><div class="ins-t">Ο χρόνος με τις καλύτερες φάσεις</div><ul><li>${best < x.race.final - 0.005
      ? _l`Με την καλύτερη κάθε φάσης από αυτόν τον αγώνα και το ${I.pbShort}: <b>${T(best)}</b> (${S(best - x.race.final)} s), ο χρόνος που ${I.relay ? _t('η ομάδα έχει') : _t('ο αθλητής έχει')} ήδη δείξει ότι μπορεί.`
      : _l`Σε κάθε φάση αυτός ο αγώνας ήταν καλύτερος από το ${I.pbShort}` + (I.has.ref ? _t('· το επόμενο βήμα είναι οι φάσεις με τη μεγαλύτερη διαφορά από την αναφορά.') : '.')}</li></ul></div>`;
    return page(I, _t('Σύνθεση και φάσεις'), body, n, N);
  }

  // ---- speed (50 / 100)
  function pageSpeed(x, I, n, N) {
    const a = x.race, b = x.pb, c = x.ref, D = I.D;
    // (2.36.0) The segments with the «15» of a pool in yards with mark15 as 16.4 (dLab).
    const cats = a.rows.map(r => `${dLab(I.ev, r.prevD)}–${dLab(I.ev, r.d)}`);
    let body = section(_t('Καμπύλη ταχύτητας'), _t('Μέση ταχύτητα κάθε τμήματος· τα τμήματα εκκίνησης, στροφής και τερματισμού περιέχουν πτήση, υποβρύχια φάση ή γλίστρημα.'));
    body += `<div class="box">${ch.lineChart({ w: W - 26, h: 240, cats, fmt: v => v.toFixed(2), yTitle: 'm/s', xTitle: _t('τμήμα (') + I.uu.trim() + ')', every: cats.length > 12 ? 2 : 1,
      series: three(x, I, r => r.vel, r => r.rows) })}</div>`;
    const free = a.rows.filter(r => r.isFree && ok(r.vel));
    const vmax = free.length ? free.reduce((p, q) => q.vel > p.vel ? q : p) : null, vlast = free.length ? free[free.length - 1] : null;
    const drop = vmax && vlast && vmax !== vlast ? tile(_t('Πτώση ταχύτητας'), ((vmax.vel - vlast.vel) / vmax.vel * 100).toFixed(1), '%', null, null, 'none', 1,
      D === 100 ? `${dLab(I.ev, vmax.prevD)}–${dLab(I.ev, vmax.d)} → ${dLab(I.ev, vlast.prevD)}–${dLab(I.ev, vlast.d)}${I.u}` : _t('από το πιο γρήγορο τμήμα στο τελευταίο'), I) : '';
    if (D === 100 && a.blocks.length >= 2) {
      const h1 = a.blocks[0].time, h2 = a.blocks[1].time;
      const bb = r => r.blocks.length >= 2 ? [r.blocks[0].time, r.blocks[1].time] : [NaN, NaN];
      const [b1, b2] = bb(b), [c1, c2] = bb(c);
      body += `<div class="tiles">${tile(_t('1ο 50άρι'), T(h1), ' s', h1 - b1, h1 - c1, 'lower', 2, null, I)}
        ${tile(_t('2ο 50άρι'), T(h2), ' s', h2 - b2, h2 - c2, 'lower', 2, null, I)}
        ${tile(_t('Διαφορά 2ου − 1ου'), S(h2 - h1), ' s', (h2 - h1) - (b2 - b1), (h2 - h1) - (c2 - c1), 'lower', 2, null, I)}
        ${drop}</div>`;
    } else if (vmax) {
      const at = (r, d) => r.byD[d] ? r.byD[d].vel : NaN;
      body += `<div class="tiles">${tile(_t('Μέγιστη ταχύτητα'), F(vmax.vel), ' m/s', vmax.vel - at(b, vmax.d), vmax.vel - at(c, vmax.d), 'higher', 2, `${dLab(I.ev, vmax.prevD)}–${dLab(I.ev, vmax.d)}${I.u}`, I)}
        ${vlast !== vmax ? tile(_t('Τελευταίο τμήμα'), F(vlast.vel), ' m/s', vlast.vel - at(b, vlast.d), vlast.vel - at(c, vlast.d), 'higher', 2, `${dLab(I.ev, vlast.prevD)}–${dLab(I.ev, vlast.d)}${I.u}`, I) : ''}
        ${drop}
        ${tile(_t('Τελευταία 5') + I.u, F(a.finish.vLast5), ' m/s', a.finish.vLast5 - b.finish.vLast5, a.finish.vLast5 - c.finish.vLast5, 'higher', 2, null, I)}</div>`;
    }
    const comp = compositionChart(x, I);
    if (comp) body += section(_t('Σύνθεση του χρόνου'), fix15(I.ev, _t('Εκκίνηση (0–15), καθαρή κολύμβηση, στροφές (−5/+15) και τερματισμός (τελευταία 5).'))) + `<div class="box">${comp}</div>`;
    body += phaseBars(x, I, groups(x), 25);
    return page(I, D === 100 ? _t('Ρυθμός, ταχύτητα, σύνθεση') : _t('Ταχύτητα και σύνθεση'), body, n, N);
  }

  // ---- pace (200 and longer, relays)
  /**
   * (2.37.0) The pace of a race from its 50s, the same on the page of the pace, on its slide and on the slide at a glance: the two
   * halves (h1, h2), the mean 50 from the 2nd (the 1st has the start), the type (negative, even, even with a strong finish, positive).
   */
  function paceOf(bl) {
    const nb = bl.length, hh = Math.floor(nb / 2), h1 = sum(bl.slice(0, hh), 'time'), h2 = sum(bl.slice(hh), 'time');
    const mean = avg(bl.slice(1), 'time'), rel = (h2 - h1) / (h1 + h2);
    const type = !ok(rel) ? '–' : rel < -0.002 ? _t('Αρνητικός') : rel < 0.012 ? (bl[nb - 1].time < mean - 0.3 ? _t('Σταθερός, δυνατό τέλος') : _t('Σταθερός')) : _t('Θετικός');
    return { h1, h2, mean, rel, type };
  }

  function pagePace(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref, D = I.D, bl = a.blocks;
    const cats = bl.map(bk => String(bk.to));
    const mixed = I.im;
    const withWho = [I.has.pb ? _t('στο ') + I.pbShort : '', I.has.ref ? _t('στην αναφορά') : ''].filter(t => t).join(_t(' και '));
    let body = section(_t('Ρυθμός ανά 50άρι'), mixed ? _t('Ο χρόνος κάθε 50άρι') + (withWho ? _t(', δίπλα ') + withWho : '') + '.' : _l`Ο χρόνος κάθε 50άρι· η διακεκομμένη γραμμή είναι ο μέσος όρος από το 2ο 50άρι.`);
    const mean = avg(bl.slice(1), 'time');
    body += `<div class="box">${ch.lineChart({ w: W - 26, h: 240, cats, fmt: v => T(v), yTitle: 's / 50', xTitle: _t('50άρι (') + I.uu.trim() + ')', every: bl.length > 16 ? 2 : 1,
      refLine: mixed || I.relay || !ok(mean) ? null : { value: mean, label: _t('μ.ο.') }, series: three(x, I, bk => bk.time, r => r.blocks), vlines: legLines(x, cats) })}</div>`;
    // The medley and the relays against the PB (or the reference): their 50s are not alike; the others against their own mean.
    const vsKey = I.has.pb ? 'pb' : I.has.ref ? 'ref' : null;
    const vsRace = vsKey ? x[vsKey] : null;
    const dev = mixed || I.relay ? (vsRace ? bl.map((bk, i) => bk.time - vsRace.blocks[i].time) : null) : bl.map((bk, i) => i === 0 ? NaN : bk.time - mean);
    const devChart = dev ? ch.vDiverging({ w: W - 26, h: 150, cats, values: dev, labels: bl.length <= 10, every: bl.length > 16 ? 2 : 1, yTitle: 's' }) : '';
    if (devChart) {
      body += section(mixed || I.relay ? _t('Διαφορά από ') + (vsKey === 'pb' ? _t('το ') + I.pbShort : _t('την αναφορά')) + _t(' ανά 50άρι') : _t('Απόκλιση από τον μέσο όρο'), _t('Κάτω από το μηδέν πιο γρήγορα (μπλε), πάνω πιο αργά (πορτοκαλί).'));
      body += `<div class="box">${devChart}</div>`;
    }
    if (!mixed && !I.relay) {
      const pc = paceOf(bl), h1 = pc.h1, h2 = pc.h2, type = pc.type;
      const timed = bl.slice(1).filter(bk => ok(bk.time));
      const sd = Math.sqrt(avg(timed, bk => (bk.time - mean) * (bk.time - mean)));
      const fast = timed.length ? timed.reduce((p, q) => q.time < p.time ? q : p) : null, slow = timed.length ? timed.reduce((p, q) => q.time > p.time ? q : p) : null;
      const last2 = sum(bl.slice(-2), 'time');
      body += `<div class="tiles">${tile(_t('Ρυθμός αγώνα'), `<span class="t-word">${type}</span>`, '', null, null, 'none', 2, ok(h2 - h1) ? _l`2ο μισό ${S(h2 - h1)} s` : _t('λείπει χρόνος 50άρι'), I)}
        ${tile(_t('Διακύμανση 50άρι'), ok(sd / mean) ? (100 * sd / mean).toFixed(1) : '–', '%', null, null, 'none', 1, _l`τυπική απόκλιση ${F(sd)} s`, I)}
        ${fast ? tile(_t('Πιο γρήγορο / αργό'), `${T(fast.time)}<span class="t-u"> / </span>${T(slow.time)}`, '', null, null, 'none', 2, _l`στα ${fast.to} και ${slow.to}${I.u}`, I) : ''}
        ${tile(_t('Τελευταίο 100άρι'), T(last2), ' s', last2 - sum(b.blocks.slice(-2), 'time'), last2 - sum(c.blocks.slice(-2), 'time'), 'lower', 2, null, I)}</div>`;
    }
    if (R.splits && !I.relay) {
      const k = bl.length > 16 ? 2 : 1;
      const rows = [];
      for (let i = 0; i < bl.length; i += k) rows.push({ from: bl[i].from, to: bl[Math.min(bl.length, i + k) - 1].to, a: sum(bl.slice(i, i + k), 'time'), t: R.splits.slice(i, i + k).reduce((p, q) => p + q, 0) });
      const per = Math.ceil(rows.length / 2);
      const dmax = rows.reduce((m0, r) => Math.max(m0, Math.abs(r.t - r.a)), 0);
      const dbar = dd => dmax > 0 ? `<span class="db"><i class="${dd < 0 ? 'f' : 's'}" style="width:${Math.round(15 * Math.min(1, Math.abs(dd) / dmax))}px"></i></span>` : '';
      const table = list => _l`<table class="tbl${rows.length > 16 ? ' sm' : ''}"><thead><tr><th>${k > 1 ? _t('100άρι') : _t('50άρι')}</th><th>Αγώνας</th><th>Κατανομή</th><th>Διαφορά</th></tr></thead><tbody>
        ${list.map(r => `<tr><td class="l">${r.from}–${r.to}</td><td>${T(r.a)}</td><td class="aimv"><b>${T(r.t)}</b></td><td class="dv">${dbar(r.t - r.a)}${chip(r.t - r.a, 'lower')}</td></tr>`).join('')}</tbody></table>`;
      // (2.25.0) What the distribution of the comparison would make of today's time, described (until 2.24.1 «καλύτερη κατανομή»).
      const byRef = R.splitsFrom === _t('αναφορά');
      body += section(_t('Ο ίδιος χρόνος με την κατανομή ') + (byRef ? _t('της αναφοράς') : _t('του ') + I.pbShort), _l`Ο σημερινός χρόνος (${T(a.final)}) μοιρασμένος στα 50άρια όπως τον μοιράζει ` +
        (byRef ? _t('η αναφορά') : _t('το ') + I.pbShort) + _t(': μπλε όπου ') + (byRef ? _t('η αναφορά πηγαίνει') : _t('το ') + I.pbShort + _t(' πηγαίνει')) + _t(' αναλογικά πιο γρήγορα, πορτοκαλί όπου πιο συγκρατημένα.'));
      body += `<div class="two"><div class="box">${table(rows.slice(0, per))}</div><div class="box">${table(rows.slice(per))}</div></div>`;
    } else {
      const per100 = [];
      const step = I.relay || I.im ? I.D / 4 : 100;
      for (let s = 0; s < D; s += step) {
        const e = s + step, t = r => tOf(r, e) - tOf(r, s);
        per100.push({ s, e, a: t(a), pb: t(b), ref: t(c), lab: I.relay ? _l`Σκέλος ${s / step + 1}` : I.im ? STYLE_NAME[IM_ORDER[s / step]] : '' });
      }
      body += section(I.relay ? _t('Χρόνοι ανά σκέλος') : I.im ? _t('Χρόνοι ανά στυλ') : _t('Χρόνοι ανά 100'), '');
      const head0 = I.relay ? _t('Σκέλος') : I.im ? _t('Στυλ') : _t('100άρι');
      if (per100.length <= 8) {
        body += _l`<div class="box"><table class="tbl"><thead><tr><th>${head0}</th><th>Χρόνος</th><th>Σωρευτικός</th><th>${esc(I.pbShort)}</th><th>Δ ${esc(I.pbShort)}</th><th>Αναφ.</th><th>Δ Αναφ.</th></tr></thead><tbody>
          ${per100.map(p => `<tr><td class="l">${p.s}–${p.e}${p.lab ? ' · ' + esc(p.lab) : ''}</td><td><b>${T(p.a)}</b></td><td>${T(tOf(a, p.e))}</td><td>${T(p.pb)}</td><td>${chip(p.a - p.pb, 'lower') || '–'}</td><td>${T(p.ref)}</td><td>${chip(p.a - p.ref, 'lower') || '–'}</td></tr>`).join('')}
          </tbody></table></div>`;
      } else {
        // The long races: two tables side by side, the differences only.
        const half = Math.ceil(per100.length / 2);
        const table = list => _l`<table class="tbl sm"><thead><tr><th>${head0}</th><th>Χρόνος</th><th>Σωρευτικός</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
          ${list.map(p => `<tr><td class="l">${p.s}–${p.e}</td><td><b>${T(p.a)}</b></td><td>${T(tOf(a, p.e))}</td><td>${chip(p.a - p.pb, 'lower') || '–'}</td><td>${chip(p.a - p.ref, 'lower') || '–'}</td></tr>`).join('')}</tbody></table>`;
        body += `<div class="two"><div class="box">${table(per100.slice(0, half))}</div><div class="box">${table(per100.slice(half))}</div></div>`;
      }
    }
    return page(I, _t('Ρυθμός αγώνα'), body, n, N);
  }

  // ---- strokes
  function pageStrokes(x, I, n, N) {
    const a = x.race, b = x.pb, c = x.ref, P = I.P, lengths = I.D / P;
    const pattern = x.race.pattern || [];
    let body = '';
    const charts = (cats, get, every, vl, h) => ['vel', 'sr', 'sl'].map((f, i) => `<div class="box">${ch.lineChart({ w: W - 26, h: h || 175, cats, every,
      fmt: v => f === 'sr' ? v.toFixed(1) : v.toFixed(2), yTitle: [_t('Ταχύτητα (m/s)'), _t('Συχνότητα (κύκλοι/λεπτό)'), _t('Μήκος κύκλου (μ.)')][i], series: get(f), vlines: vl })}</div>`).join('');
    if (P === 50 && pattern.length === 4) {
      // 15 · 25 · 45 · 50: the 1st and the 2nd 25 of every 50.
      const cats = a.blocks.map(bk => String(bk.to));
      const pair = f => [{ name: _t('1ο 25άρι (15–25)'), color: C.first25, values: a.blocks.map(bk => bk.first25 ? bk.first25[f] : null) },
        { name: _t('2ο 25άρι (25–45)'), color: C.second25, marker: 'square', values: a.blocks.map(bk => bk.second25 ? bk.second25[f] : null) }];
      body += section(_t('Χεριές ανά 25άρι'), _t('Σε κάθε 50άρι: 1ο 25άρι = 15→25, 2ο 25άρι = 25→45 (καθαρή κολύμβηση). Ταχύτητα = συχνότητα × μήκος κύκλου.'));
      body += charts(cats, pair, 1, legLines(x, cats), 165);
      body += section(_t('Ανά 50άρι: 1ο και 2ο 25άρι'), '');
      body += _l`<div class="box"><table class="tbl sm"><thead><tr><th rowspan="2">50άρι</th><th rowspan="2">Χρόνος</th><th colspan="4" class="g1">1ο 25άρι · 15→25</th><th colspan="4" class="g2">2ο 25άρι · 25→45</th><th rowspan="2">ΔΑΚ</th></tr>
        <tr><th class="g1">m/s</th><th class="g1">κύκλ./λ.</th><th class="g1">tempo</th><th class="g1">μήκος</th><th class="g2">m/s</th><th class="g2">κύκλ./λ.</th><th class="g2">tempo</th><th class="g2">μήκος</th></tr></thead><tbody>
        ${a.blocks.map(bk => { const f = bk.first25 || {}, s = bk.second25 || {}; return `<tr><td class="l">${bk.from}–${bk.to}${I.im || I.relay ? ' · ' + esc(STYLE_NAME[bk.style]) : ''}</td><td><b>${T(bk.time)}</b></td>
          <td>${F(f.vel)}</td><td>${F(f.sr, 1)}</td><td>${F(f.tempo)}</td><td>${F(f.sl)}</td><td>${F(s.vel)}</td><td>${F(s.sr, 1)}</td><td>${F(s.tempo)}</td><td>${F(s.sl)}</td><td class="dk"><b>${F(bk.dak)}</b></td></tr>`; }).join('')}
        </tbody></table></div>`;
    } else if ((P === 50 && pattern.length === 5) || (P === 25 && lengths <= 16)) {
      const free = r => r.rows.filter(q => q.isFree);
      const cats = free(a).map(r => `${dLab(I.ev, r.prevD)}–${dLab(I.ev, r.d)}`);
      // (2.36.0) A pool in yards with mark15: from the 15 m mark (16.4) and the rate from all the cycles of the length.
      body += section(_t('Ταχύτητα, συχνότητα και μήκος κύκλου'), fix15(I.ev, _t('Στην καθαρή κολύμβηση (15 μετά τον τοίχο ως 5 πριν τον επόμενο)')) + (P === 25 ? _t(', σε κάθε μήκος') : '') + _t(': ταχύτητα = συχνότητα × μήκος κύκλου.') +
        (markOf(I.ev) ? _t(' Η συχνότητα από όλους τους κύκλους του μήκους.') : ''));
      body += charts(cats, f => three(x, I, r => r[f], free), cats.length > 12 ? 2 : 1, legLines(x, cats), cats.length > 12 ? 146 : cats.length > 8 ? 160 : 170);
      body += section(_t('Οι χεριές ανά τμήμα'), '');
      body += _l`<div class="box"><table class="tbl${cats.length > 10 ? ' sm' : ''}"><thead><tr><th>Τμήμα</th>${I.im || I.relay ? _t('<th>Στυλ</th>') : ''}<th>Χρόνος</th><th>Ταχύτητα<br>m/s</th><th>Χεριές</th><th>Συχνότητα</th><th>Tempo<br>s/κύκλο</th><th>Μήκος<br>κύκλου</th><th>SI<br>m²/s</th><th>Δ ταχ.<br>${esc(I.pbShort)}</th></tr></thead><tbody>
        ${free(a).map(r => `<tr><td class="l">${dLab(I.ev, r.prevD)}–${dLab(I.ev, r.d)}</td>${I.im || I.relay ? `<td class="l">${esc(STYLE_NAME[r.style])}</td>` : ''}<td>${F(r.seg)}</td><td><b>${F(r.vel)}</b></td><td>${F(r.strokes, 1)}</td><td>${F(r.sr, 1)}</td><td>${F(r.tempo)}</td><td>${F(r.sl)}</td><td>${F(r.si)}</td><td>${chip(r.vel - (b.byD[r.d] ? b.byD[r.d].vel : NaN), 'higher') || '–'}</td></tr>`).join('')}
        </tbody></table></div>`;
    } else {
      const cats = a.blocks.map(bk => String(bk.to));
      body += section(_t('Χεριές ανά 50άρι'), _t('Στην καθαρή κολύμβηση κάθε 50άρι. Ταχύτητα = συχνότητα × μήκος κύκλου.'));
      body += charts(cats, f => three(x, I, bk => bk[f === 'vel' ? 'vClean' : f], r => r.blocks), cats.length > 16 ? 2 : 1, legLines(x, cats), 185);
      const per = I.relay ? I.D / 4 : I.D <= 800 ? 200 : 500;
      const parts = [];
      for (let s = 0; s < I.D; s += per) {
        const bl = a.blocks.filter(bk => bk.from >= s && bk.to <= s + per);
        parts.push({ s, e: s + per, v: avg(bl, 'vClean'), sr: avg(bl, 'sr'), tempo: avg(bl, 'tempo'), sl: avg(bl, 'sl'), si: avg(bl, 'si'), dak: avg(bl, 'dak') });
      }
      body += section(I.relay ? _t('Μέσοι όροι ανά σκέλος') : _l`Μέσοι όροι ανά ${per}${I.u}`, '');
      body += _l`<div class="box"><table class="tbl"><thead><tr><th>Μέρος</th><th>Ταχύτητα m/s</th><th>Συχνότητα</th><th>Tempo s/κύκλο</th><th>Μήκος κύκλου</th><th>SI</th><th>ΔΑΚ</th></tr></thead><tbody>
        ${parts.map(p => `<tr><td class="l">${p.s}–${p.e}${I.relay ? _t(' · Σκέλος ') + (p.s / per + 1) : ''}</td><td><b>${F(p.v)}</b></td><td>${F(p.sr, 1)}</td><td>${F(p.tempo)}</td><td>${F(p.sl)}</td><td>${F(p.si)}</td><td class="dk"><b>${F(p.dak)}</b></td></tr>`).join('')}
        </tbody></table></div>`;
    }
    return page(I, _t('Χεριές: συχνότητα, tempo, μήκος κύκλου'), body, n, N);
  }

  // ---- start and finish (and the single turn of the 100 / the 50 of the 25 m pool)
  function startTable(x, I) {
    const a = x.race.start, b = x.pb.start, c = x.ref.start;
    const bk = a.style === 'bk';
    const rows = [
      [_t('Αντίδραση (πρώτη κίνηση)'), 'reaction', 's', 'lower', 2],
      [bk ? _t('Ώθηση από τον τοίχο') : _t('Χρόνος στον βατήρα'), 'block', 's', 'lower', 2],
      [_t('Πτήση ως την είσοδο'), 'flight', 's', 'none', 2],
      [a.entryHead ? _t('Απόσταση εισόδου (κεφάλι)') : _t('Απόσταση εισόδου (χέρια)'), 'entryDist', I.uu.trim(), 'higher', 2],
      [a.entryHead ? _t('Ταχύτητα εισόδου (κεφάλι)') : _t('Ταχύτητα εισόδου (χέρια)'), 'entryVel', 'm/s', 'higher', 2],
      [a.style === 'br' ? _t('Δελφινισμός στο υποβρύχιο') : _t('Υποβρύχιοι δελφινισμοί'), 'kicks', '', 'none', 0],
      [_t('Χρόνος ως την έξοδο'), 'bt', 's', 'none', 2],
      [_t('Απόσταση εξόδου (κεφάλι)'), 'bd', I.uu.trim(), 'higher', 2],
      [_t('Ταχύτητα είσοδος → έξοδος'), 'entryBoVel', 'm/s', 'higher', 2],
      [fix15(I.ev, a.bo15Slow ? _t('Ταχύτητα έξοδος → 15 ⚠') : _t('Ταχύτητα έξοδος → 15')), 'bo15Vel', 'm/s', 'higher', 2],
      [fix15(I.ev, _t('Χρόνος 15')) + I.u, 't15', 's', 'lower', 2]
    ];
    return _l`<table class="tbl sm"><thead><tr><th>Εκκίνηση</th><th>Αγώνας</th><th>${esc(I.pbShort)}</th><th>Αναφορά</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
      ${rows.map(([lab, k, u, better, d]) => `<tr${k === 't15' ? ' class="tot"' : ''}><td class="l">${esc(lab)}</td><td><b>${F(a[k], d)}</b> <span class="dim">${esc(u)}</span></td><td>${F(b[k], d)}</td><td>${F(c[k], d)}</td><td>${chip(a[k] - b[k], better, d)}</td><td>${chip(a[k] - c[k], better, d)}</td></tr>`).join('')}
    </tbody></table>`;
  }

  function finishTiles(x, I) {
    const a = x.race.finish, b = x.pb.finish, c = x.ref.finish;
    return `<div class="tiles">${tile(_t('Τελευταία 5') + I.u, T(a.last5), ' s', a.last5 - b.last5, a.last5 - c.last5, 'lower', 2, null, I)}
      ${tile(_t('Τελ. χεριά → επαφή'), F(a.lastGap), ' s', a.lastGap - b.lastGap, a.lastGap - c.lastGap, 'lower', 2, null, I)}
      ${tile(_t('Ταχύτητα τελ. 5') + I.u, F(a.vLast5), ' m/s', a.vLast5 - b.vLast5, a.vLast5 - c.vLast5, 'higher', 2, null, I)}
      ${ok(a.lastX) ? tile(_l`Τελευταία ${a.lastX}` + I.u, T(a.lastXt), ' s', a.lastXt - b.lastXt, a.lastXt - c.lastXt, 'lower', 2, null, I) : ''}</div>`;
  }

  function pageStart(x, I, n, N) {
    const a = x.race;
    const tA = realTurns(a);
    // (2.36.0) The «15» of a pool in yards with mark15: the 15 m mark at 16.4 yd (fix15, _m, MK).
    const ev = I.ev, M = MK(ev);
    let body = section(I.relay ? _t('Εκκίνηση (1ο σκέλος)') : _t('Εκκίνηση'), fix15(ev, _t('Από το σήμα ως τα 15: χρόνοι από το σήμα, αποστάσεις από τον τοίχο της εκκίνησης.')));
    // The strip of the start along the 15: with the entry and the breakout measured on the video (in their order).
    const st = a.start;
    if (ok(st.entryDist) && ok(st.bd) && st.entryDist > 0 && st.bd > st.entryDist && st.bd < M) body += `<div class="box">${ch.startStrip({ w: W - 26, s: st, fmt: v => F(v), mk: markOf(ev) }).replace(/ μ\.</g, I.yd ? ' yd<' : _t(' μ.<'))}</div>`;
    body += `<div class="box">${startTable(x, I)}${st.bo15Slow ? slowNote(fix15(ev, _t('Έξοδος → 15')) + I.u) : ''}</div>`;
    const single = tA.length === 1 && !I.relay;
    if (single) {
      const t = tA[0], tb = realTurns(x.pb)[0], tc = realTurns(x.ref)[0];
      body += section(_l`Στροφή στα ${t.wall}${I.u}`, fix15(ev, _t('Από 5 πριν ως 15 μετά τον τοίχο.')));
      if (ok(t.bd) && t.bd > 0 && t.bd < M) body += `<div class="box">${ch.turnStrip({ w: W - 26, t: Object.assign({}, t, { bd: t.bd }), fmt: v => F(v), mk: markOf(ev) }).replace(/ μ\.</g, I.yd ? ' yd<' : _t(' μ.<'))}${t.bo15Slow ? slowNote(fix15(ev, _t('Έξοδος → +15')) + I.u) : ''}</div>`;
      const kicksNote = ok(t.kicks) ? _l`${t.kicks} δελφ.` + [[I.pbShort, tb.kicks], [_t('αναφ.'), tc.kicks]].filter(p => ok(p[1])).map(p => `${p[0]} ${p[1]}`).join(', ').replace(/^(.+)$/, ' ($1)') : null;
      body += `<div class="tiles">${tile(fix15(ev, '−5/+15'), F(t.inOut), ' s', t.inOut - tb.inOut, t.inOut - tc.inOut, 'lower', 2, null, I)}
        ${tile(_t('Στροφή'), F(t.turnTime), ' s', t.turnTime - tb.turnTime, t.turnTime - tc.turnTime, 'lower', 2, t.kind === 'flip' ? _t('τελευταία χεριά → πόδια φεύγουν') : _t('επαφή → πόδια φεύγουν'), I)}
        ${tile(_t('Απόσταση εξόδου'), F(t.bd, 1), I.u, t.bd - tb.bd, t.bd - tc.bd, 'higher', 1, kicksNote, I)}
        ${tile(fix15(ev, _t('Τοίχος → +15')), F(t.out15), ' s', t.out15 - tb.out15, t.out15 - tc.out15, 'lower', 2, null, I)}</div>`;
    } else {
      const sp = st => [{ name: blockName(st), value: st.block, color: '#123B8A' }, { name: _t('Πτήση'), value: st.flight, color: '#2E6BD6' },
        { name: _t('Υποβρύχια'), value: st.bt - st.entryT, color: '#5A8EDC' }, { name: fix15(ev, _t('Ως τα 15')), value: st.t15 - st.bt, color: '#A9C4EE', ink: '#123B8A' }];
      // Only a start whose four phases are all measured (its bar adds up to its 15).
      const whole = st0 => sp(st0).every(p => ok(p.value) && p.value > 0) && ok(st0.t15);
      const startRows = [[a.start, _t('Αυτός ο αγώνας')], [x.pb.start, I.pbName], [x.ref.start, I.refName]].filter(p => whole(p[0]))
        .map(p => ({ label: p[1], parts: sp(p[0]), total: p[0].t15 }));
      const phases0 = whole(a.start) ? ch.stacked({ w: W - 26, fmtT: v => F(v) + ' s', rows: startRows }) : '';
      if (phases0) {
        body += section(_t('Η εκκίνηση σε φάσεις'), fix15(ev, _t('Ο χρόνος ως τα 15 στις φάσεις της εκκίνησης')) + (startRows.length > 1 ? _t(', δίπλα ') + [I.has.pb && whole(x.pb.start) ? _t('στο ') + I.pbShort : '', I.has.ref && whole(x.ref.start) ? _t('στην αναφορά') : ''].filter(t0 => t0).join(_t(' και ')) : '') + '.');
        body += `<div class="box">${phases0}</div>`;
      }
    }
    body += section(I.relay ? _t('Τερματισμός (4ο σκέλος)') : _t('Τερματισμός'), _t('Τα τελευταία μέτρα ως την επαφή.'));
    body += finishTiles(x, I);
    return page(I, single ? _t('Εκκίνηση, στροφή, τερματισμός') : _t('Εκκίνηση και τερματισμός'), body, n, N);
  }

  // ---- turns
  function pageTurns(x, I, n, N) {
    const a = x.race, b = x.pb, c = x.ref;
    const tA = realTurns(a), tB = realTurns(b), tC = realTurns(c);
    const nT = tA.length;
    const ev = I.ev;
    let body = section(_l`Στροφές (${nT})`, fix15(ev, _t('Από 5 πριν ως 15 μετά τον τοίχο, με τα γεγονότα στη σειρά που γίνονται. Στροφή: τελευταία χεριά → πόδια φεύγουν (τούμπα) ή επαφή → πόδια φεύγουν (ανοιχτή).')));
    const kindCol = I.im || (I.relay && x.ev.style === 'im');
    const kindName = t => t.kind === 'change' ? `${STYLE_NAME[t.styleIn]} → ${STYLE_NAME[t.styleOut]}` : t.kind === 'flip' ? _t('Τούμπα') : _t('Ανοιχτή');
    if (nT <= 16) {
      body += _m(ev)`<div class="box"><table class="tbl${nT > 8 ? ' sm' : ''}"><thead><tr><th>Τοίχος</th>${kindCol ? _t('<th>Είδος</th>') : ''}<th>−5 →<br>τοίχος</th><th>Στροφή</th><th>Υποβρύχια</th><th>Δελφ.</th><th>Έξοδος</th><th>Τοίχος<br>→ +15</th><th>−5/+15</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
        ${tA.map((t, i) => `<tr><td class="l"><b>${t.wall}</b></td>${kindCol ? `<td class="l sm">${esc(kindName(t))}</td>` : ''}<td>${F(t.in5)}</td><td>${F(t.turnTime)}</td><td>${F(t.uw)}</td><td>${F(t.kicks, 0)}</td><td>${F(t.bd, 1)}${t.bo15Slow ? ' ⚠' : ''}</td><td>${F(t.out15)}</td><td><b>${F(t.inOut)}</b></td><td>${chip(t.inOut - (tB[i] ? tB[i].inOut : NaN), 'lower') || '–'}</td><td>${chip(t.inOut - (tC[i] ? tC[i].inOut : NaN), 'lower') || '–'}</td></tr>`).join('')}
        <tr class="tot"><td class="l">Μ.ο.</td>${kindCol ? '<td></td>' : ''}<td>${F(avg(tA, 'in5'))}</td><td>${F(avg(tA, 'turnTime'))}</td><td>${F(avg(tA, 'uw'))}</td><td>${F(avg(tA, 'kicks'), 1)}</td><td>${F(avg(tA, 'bd'), 1)}</td><td>${F(avg(tA, 'out15'))}</td><td><b>${F(avg(tA, 'inOut'))}</b></td><td>${chip(avg(tA, 'inOut') - avg(tB, 'inOut'), 'lower') || '–'}</td><td>${chip(avg(tA, 'inOut') - avg(tC, 'inOut'), 'lower') || '–'}</td></tr>
        </tbody></table></div>`;
    } else {
      const step = I.relay ? I.D / 4 : I.D <= 800 ? 100 : 200;
      const rows = [];
      for (let s = 0; s < I.D; s += step) {
        const pick = r => realTurns(r).filter(t => t.wall > s && t.wall <= s + step);
        const la = pick(a);
        if (!la.length) continue;
        rows.push({ s, e: s + step, n: la.length, inOut: avg(la, 'inOut'), in5: avg(la, 'in5'), out15: avg(la, 'out15'), bd: avg(la, 'bd'), kicks: avg(la, 'kicks'), turn: avg(la, 'turnTime'),
          dPb: avg(la, 'inOut') - avg(pick(b), 'inOut'), dRef: avg(la, 'inOut') - avg(pick(c), 'inOut') });
      }
      body += _m(ev)`<div class="box"><table class="tbl"><thead><tr><th>Μέρος</th><th>Στροφές</th><th>−5 → τοίχος</th><th>Στροφή</th><th>Δελφ.</th><th>Έξοδος</th><th>Τοίχος → +15</th><th>−5/+15</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
        ${rows.map(r => `<tr><td class="l">${r.s}–${r.e}</td><td>${r.n}</td><td>${F(r.in5)}</td><td>${F(r.turn)}</td><td>${F(r.kicks, 1)}</td><td>${F(r.bd, 1)}</td><td>${F(r.out15)}</td><td><b>${F(r.inOut)}</b></td><td>${chip(r.dPb, 'lower')}</td><td>${chip(r.dRef, 'lower')}</td></tr>`).join('')}
        <tr class="tot"><td class="l">Όλες</td><td>${nT}</td><td>${F(avg(tA, 'in5'))}</td><td>${F(avg(tA, 'turnTime'))}</td><td>${F(avg(tA, 'kicks'), 1)}</td><td>${F(avg(tA, 'bd'), 1)}</td><td>${F(avg(tA, 'out15'))}</td><td><b>${F(avg(tA, 'inOut'))}</b></td><td>${chip(avg(tA, 'inOut') - avg(tB, 'inOut'), 'lower')}</td><td>${chip(avg(tA, 'inOut') - avg(tC, 'inOut'), 'lower')}</td></tr>
        </tbody></table></div>`;
    }
    // (2.27.1) The turns whose breakout → +15 was slower than the swimming after it (⚠, Kinovea 2.41.1).
    const slowWalls = tA.filter(t => t.bo15Slow).map(t => t.wall);
    if (slowWalls.length) body += slowNote(fix15(ev, slowWalls.length === 1 ? _t('Έξοδος → +15 στη στροφή ') : _t('Έξοδος → +15 στις στροφές ')) + slowWalls.join(', '));
    const cats = tA.map(t => String(t.wall));
    const every = nT > 32 ? 4 : nT > 16 ? 2 : 1;
    const ser = f => three(x, I, t => t[f], r => realTurns(r));
    const h = nT > 8 ? 175 : 190;
    const inOutChart = ch.lineChart({ w: W - 26, h, cats, every, fmt: v => v.toFixed(2), yTitle: fix15(ev, '−5/+15 (s)'), series: ser('inOut'), xTitle: _t('τοίχος (') + I.uu.trim() + ')' });
    const bdChart = ch.lineChart({ w: W - 26, h, cats, every, fmt: v => v.toFixed(1), yTitle: _t('Απόσταση εξόδου (') + I.uu.trim() + ')', series: ser('bd'), xTitle: _t('τοίχος (') + I.uu.trim() + ')' });
    if (inOutChart || bdChart) {
      body += section(_t('Οι στροφές μέσα στον αγώνα'), fix15(ev, _t('Πώς αλλάζουν από στροφή σε στροφή: ο χρόνος −5/+15')) + (bdChart ? _t(' και η απόσταση εξόδου.') : '.'));
      if (inOutChart) body += `<div class="box">${inOutChart}</div>`;
      if (bdChart) body += `<div class="box">${bdChart}</div>`;
    }
    const oneKind = tA.every(t => t.kind === tA[0].kind && t.styleOut === tA[0].styleOut);
    if (nT <= 7 && oneKind && ok(avg(tA, 'bd')) && avg(tA, 'bd') < MK(ev)) {
      const m = {};
      ['in5', 'out15', 'bd', 'turnTime', 'uw', 'vUw', 'vBo15', 'inOut'].forEach(k => { m[k] = avg(tA, k); });
      m.kicks = F(avg(tA, 'kicks'), 1);
      const others = [[I.pbShort, avg(tB, 'inOut')], [_t('αναφορά'), avg(tC, 'inOut')]].filter(p0 => ok(p0[1])).map(p0 => `${p0[0]} ${F(p0[1])}`).join(', ');
      body += section(_t('Η μέση στροφή του αγώνα'), _m(ev)`Οι μέσοι όροι των ${nT} στροφών: −5/+15 σε ${F(m.inOut)} s${others ? ' (' + others + ')' : ''}.`);
      body += `<div class="box">${ch.turnStrip({ w: W - 26, t: m, fmt: v => F(v), mk: markOf(ev) }).replace(/ μ\.</g, I.yd ? ' yd<' : _t(' μ.<'))}</div>`;
    }
    return page(I, _t('Στροφές'), body, n, N);
  }

  // ---- IM: by style
  function pageStyles(x, I, n, N) {
    const a = x.race, b = x.pb, c = x.ref, D = I.D, q = D / 4;
    const legs = IM_ORDER.map((st, i) => {
      const s = i * q, e = s + q, t = r => tOf(r, e) - tOf(r, s);
      const fr = r => r.rows.filter(z => z.isFree && z.prevD >= s && z.d <= e && ok(z.sr) && ok(z.seg) && z.seg > 0);
      const w = (r, f) => { const l = fr(r); let cyc = 0, ct = 0, cd = 0; l.forEach(z => { cyc += z.sr * z.seg / 60; ct += z.seg; cd += (dPos(I.ev, z.d) - dPos(I.ev, z.prevD)) * r.k; });
        if (!(ct > 0)) return NaN; return f === 'v' ? cd / ct : f === 'sr' ? cyc * 60 / ct : cd / cyc; };
      const bl = r => r.blocks.filter(bk => bk.from >= s && bk.to <= e);
      return { st, s, e, a: t(a), pb: t(b), ref: t(c), v: w(a, 'v'), sr: w(a, 'sr'), sl: w(a, 'sl'), vPb: w(b, 'v'), vRef: w(c, 'v'), dak: avg(bl(a), 'dak'), dakRef: avg(bl(c), 'dak') };
    });
    const withWho = [I.has.pb ? _t('το ') + I.pbShort : '', I.has.ref ? _t('την αναφορά') : ''].filter(t0 => t0).join(_t(' και '));
    let body = section(_t('Ανά στυλ'), _l`Ο χρόνος κάθε ${q}${I.u} της μικτής` + (withWho ? _l` και η διαφορά του από ${withWho}.` : '.'));
    body += `<div class="tiles">${legs.map(l => tile(STYLE_NAME[l.st], T(l.a), ' s', l.a - l.pb, l.a - l.ref, 'lower', 2, _l`ΔΑΚ ${F(l.dak)}` + (ok(l.dakRef) ? _l` (αναφ. ${F(l.dakRef)})` : ''), I)).join('')}</div>`;
    const share = r => IM_ORDER.map((st, i) => ({ name: STYLE_NAME[st], value: tOf(r, (i + 1) * q) - tOf(r, i * q), color: ['#123B8A', '#2E6BD6', '#5A8EDC', '#A9C4EE'][i], ink: i === 3 ? '#123B8A' : undefined }));
    const whole = r => share(r).every(p0 => ok(p0.value) && p0.value > 0) && ok(r.final);
    const shareChart = ch.stacked({ w: W - 26, fmtT: v => T(v) + ' s', rows: [[a, _t('Αυτός ο αγώνας')], [b, I.pbName], [c, I.refName]].filter(p0 => whole(p0[0])).map(p0 => ({ label: p0[1], parts: share(p0[0]), total: p0[0].final })) });
    if (shareChart && whole(a)) body += section(_t('Πώς μοιράζεται ο χρόνος στα στυλ'), '') + `<div class="box">${shareChart}</div>`;
    const vsKey = I.has.ref ? 'ref' : I.has.pb ? 'pb' : null;
    if (vsKey) {
      body += section(_t('Διαφορά από ') + (vsKey === 'ref' ? _t('την αναφορά') : _t('το ') + I.pbShort) + _t(' ανά στυλ'), '');
      body += `<div class="box tight">${ch.hDiverging({ w: W - 26, items: legs.map(l => ({ label: `${STYLE_NAME[l.st]} (${l.s}–${l.e})`, value: l.a - l[vsKey], note: vsKey === 'ref' && I.has.pb ? `${I.pbShort} ${S(l.a - l.pb)}` : '' })), labelW: 190, noteW: vsKey === 'ref' && I.has.pb ? 100 : 0, rowH: 27 })}</div>`;
    }
    body += section(_t('Κολύμβηση ανά στυλ'), _t('Στην καθαρή κολύμβηση κάθε στυλ.'));
    body += _l`<div class="box"><table class="tbl"><thead><tr><th>Στυλ</th><th>Χρόνος</th><th>Ταχύτητα m/s</th><th>Δ ταχ. ${esc(I.pbShort)}</th><th>Δ ταχ. Αναφ.</th><th>Συχνότητα</th><th>Tempo</th><th>Μήκος κύκλου</th><th>ΔΑΚ</th></tr></thead><tbody>
      ${legs.map(l => `<tr><td class="l"><b>${esc(STYLE_NAME[l.st])}</b></td><td>${T(l.a)}</td><td><b>${F(l.v)}</b></td><td>${chip(l.v - l.vPb, 'higher') || '–'}</td><td>${chip(l.v - l.vRef, 'higher') || '–'}</td><td>${F(l.sr, 1)}</td><td>${F(60 / l.sr)}</td><td>${F(l.sl)}</td><td class="dk"><b>${F(l.dak)}</b></td></tr>`).join('')}
    </tbody></table></div>`;
    return page(I, _t('Μικτή: ανά στυλ'), body, n, N);
  }

  // ---- relays: legs and takeovers
  function pageLegs(x, I, n, N, withExchanges) {
    const a = x.race, b = x.pb, c = x.ref;
    const legOf = (r, i) => r.legs && r.legs[i] ? r.legs[i] : null;
    const split = (r, i) => legOf(r, i) ? legOf(r, i).split : NaN;
    const cols = [I.has.pb ? 'pb' : '', I.has.ref ? 'ref' : ''].filter(k => k);
    const name = k => k === 'pb' ? I.pbShort : _t('Αναφ.');
    let body = section(_t('Τα σκέλη'), _t('Ο χρόνος κάθε σκέλους (από την επαφή του προηγούμενου), ο ΔΑΚ και η κολύμβησή του') +
      (cols.length ? _t(', δίπλα ') + cols.map(k => k === 'pb' ? _t('στο ρεκόρ της ομάδας') : _t('στην αναφορά')).join(_t(' και ')) : '') + '.');
    body += _l`<div class="box"><table class="tbl sm"><thead><tr><th>Σκέλος</th><th>Στυλ</th><th>Χρόνος</th><th>Σωρευτικός</th>${cols.map(k => _l`<th>${esc(name(k))}</th><th>Δ ${esc(name(k))}</th>`).join('')}<th>ΔΑΚ</th><th>Συχνότητα</th><th>Μήκος<br>κύκλου</th></tr></thead><tbody>
      ${a.legs.map((l, i) => `<tr><td class="l"><b>${i + 1}</b> · ${l.from}–${l.to}${I.swimmers[i] ? ' · ' + esc(I.swimmers[i]) : ''}</td><td class="l">${esc(STYLE_NAME[l.style])}</td><td><b>${T(l.split)}</b></td><td>${T(l.cum)}</td>${cols.map(k => `<td>${T(split(x[k], i))}</td><td>${chip(l.split - split(x[k], i), 'lower') || '–'}</td>`).join('')}<td class="dk"><b>${F(l.dak)}</b></td><td>${F(l.sr, 1)}</td><td>${F(l.sl)}</td></tr>`).join('')}
      <tr class="tot"><td class="l">Ομάδα</td><td></td><td><b>${T(a.final)}</b></td><td></td>${cols.map(k => `<td>${T(x[k].final)}</td><td>${chip(a.final - x[k].final, 'lower') || '–'}</td>`).join('')}<td class="dk"><b>${F(a.avg.dak)}</b></td><td>${F(a.avg.sr, 1)}</td><td>${F(a.avg.sl)}</td></tr>
    </tbody></table></div>`;
    if (cols.length) {
      const k0 = cols[0];
      const chart = ch.vDiverging({ w: W - 26, h: 140, cats: a.legs.map((l, i) => _l`Σκέλος ${i + 1}`), values: a.legs.map((l, i) => l.split - split(x[k0], i)), labels: true, yTitle: 's' });
      if (chart) {
        body += section(_t('Κάθε σκέλος σε σχέση με ') + (k0 === 'pb' ? _t('το ρεκόρ της ομάδας') : _t('την αναφορά')), _t('Κάτω από το μηδέν πιο γρήγορα (μπλε), πάνω πιο αργά (πορτοκαλί).'));
        body += `<div class="box">${chart}</div>`;
      }
    }
    // (2.28.0) The exchanges have their own page when they are measured (pageExchanges).
    if (!withExchanges) return page(I, _t('Τα σκέλη'), body, n, N);
    body += section(_t('Οι αλλαγές'), _t('Επαφή του κολυμβητή που φτάνει → τα πόδια του επόμενου φεύγουν από τον βατήρα (επιτρέπεται ως −0.03 s). Ζώνη-στόχος 0.10–0.20 s.'));
    const exOf = (r, i) => legOf(r, i) ? legOf(r, i).ex : NaN;
    body += _m(I.ev)`<div class="box"><table class="tbl"><thead><tr><th>Αλλαγή</th><th>Επαφή → πόδια<br>φεύγουν</th><th>${esc(I.pbShort)}</th><th>Αναφορά</th><th>15 από<br>την επαφή</th><th>Έξοδος</th><th>Δελφ.</th><th>Πάνω από 0.20 s</th></tr></thead><tbody>
      ${a.legs.slice(1).map((l, j) => { const t = a.turns.find(z => z.kind === 'exchange' && z.wall === l.from) || {};
        const zone = !ok(l.ex) ? '–' : l.ex > 0.2 ? `<span class="chip l">${F(l.ex - 0.2)} s</span>` : _t('<span class="chip g">στη ζώνη</span>');
        return `<tr><td class="l">${j + 1} → ${j + 2} (${l.from}${I.u})</td><td><b>${F(l.ex)}</b> s</td><td>${F(exOf(b, j + 1))}</td><td>${F(exOf(c, j + 1))}</td><td>${F(l.out15)}</td><td>${F(t.bd, 1)}</td><td>${F(t.kicks, 0)}</td><td>${zone}</td></tr>`; }).join('')}
      <tr class="tot"><td class="l">Σύνολο πάνω από 0.20</td><td colspan="7" class="l"><b>${F(a.legs.slice(1).reduce((s0, l) => s0 + (ok(l.ex) ? Math.max(0, l.ex - 0.2) : 0), 0))} s</b>${ok(a.start.block) ? _l` · 1ο σκέλος: αντίδραση ${F(a.start.block)} s` : ''}</td></tr>
    </tbody></table></div>`;
    const exChart = ch.barChart({ w: W - 26, h: 132, cats: a.legs.slice(1).map((l, j) => `${j + 1} → ${j + 2}`), values: a.legs.slice(1).map(l => l.ex), fmt: v => F(v) + ' s', yTitle: 's',
      colors: a.legs.slice(1).map(l => l.ex > 0.2 ? C.lossMark : C.gainMark) });
    if (exChart) body += `<div class="box">${exChart}</div>`;
    return page(I, _t('Σκέλη και αλλαγές'), body, n, N);
  }

  // ---- (2.28.0) relays: the exchanges with their snapshots, the starts against the individual bests
  /** The colours of the four swimmers of a relay (their dots, as on the HUD of Kinovea). */
  const LEG_COLORS = ['#E85454', '#F2C230', '#4D94FF', '#3DDC96'];
  /** The zones of an exchange (as Kinovea's SwimRelay): 0 not valid (before −0.03), 1 risk, 2 the target 0.10–0.20, 3 slow, 4 very slow. */
  const exZone = t => t < -0.03 - 1e-9 ? 0 : t < 0.10 - 1e-9 ? 1 : t <= 0.20 + 1e-9 ? 2 : t <= 0.35 + 1e-9 ? 3 : 4;
  const EX_ZONE_COLORS = ['#E5484D', '#2E6BD6', '#1FA97A', '#E0A020', '#E57B22'];
  /** What the time of an exchange says (as on the HUD): in the target, how much above or below it, not valid. */
  function exVerdict(t) {
    const z = exZone(t);
    if (z === 0) return _t('άκυρη: πριν από το −0.03');
    if (z === 1) return _l`${F(0.10 - t)} s κάτω από τη ζώνη · ρίσκο`;
    if (z === 2) return _t('στη ζώνη 0.10–0.20');
    return _l`${F(t - 0.20)} s πάνω από τη ζώνη${z === 4 ? _t(' · αργή') : ''}`;
  }
  const legDot = i => `<i class="rl-dot" style="background:${LEG_COLORS[i % 4]}"></i>`;
  const family = name => String(name || '').trim().split(/\s+/)[0] || '';

  /** (2.32.0) What is known of exchange i (1–3): its time, the names, the official time, the team's best, the start of the next leg. */
  function exchangeOf(x, I, i) {
    const a = x.race, b = x.pb, rl = x.relay, l = a.legs[i];
    const name = k => I.swimmers[k] || (rl && rl.legs[k].name) || '';
    const t = ok(l.ex) ? l.ex : (rl ? rl.exchanges[i - 1].ex : NaN);
    const e = rl ? rl.exchanges[i - 1] : { touchSnap: '', offSnap: '', entryDist: NaN };
    const turn = a.turns.find(z => z.kind === 'exchange' && z.wall === l.from) || {};
    const officialEx = rl ? rl.legs[i].officialEx : NaN;
    const pbEx = b.legs && b.legs[i] ? b.legs[i].ex : NaN;
    const names = name(i - 1) || name(i) ? `${legDot(i - 1)}${esc(family(name(i - 1)) || _t('Σκέλος ') + i)} → ${legDot(i)}${esc(family(name(i)) || _t('Σκέλος ') + (i + 1))}` : '';
    const extra = [ok(officialEx) ? _t('επίσημη ') + F(officialEx) : '', ok(pbEx) ? `${esc(I.pbShort).toLowerCase()} ${F(pbEx)}` : ''].filter(s0 => s0).join(' · ');
    // The start of the next leg from the touch (its signal): the entry of the head (its flight, its distance), the breakout, the kicks, the 15.
    const boT = ok(turn.turnTime) && ok(turn.uw) ? turn.turnTime + turn.uw : NaN;
    const entry = ok(turn.entT) ? _l`είσοδος ${F(turn.entT)} s${ok(turn.flight) ? _l` (πτήση ${F(turn.flight)})` : ''}${ok(e.entryDist) ? ` · ${F(e.entryDist, 1)}${I.u}` : ''}`
      : ok(e.entryDist) ? _l`είσοδος ${F(e.entryDist, 1)}${I.u}` : '';
    const breakout = ok(boT) || ok(turn.bd) ? _l`έξοδος ${[ok(boT) ? F(boT) + ' s' : '', ok(turn.bd) ? F(turn.bd, 1) + I.u : ''].filter(s0 => s0).join(' · ')}` : '';
    const out = [entry, breakout, ok(turn.kicks) ? _l`${F(turn.kicks, 0)} δελφ.` : '', ok(l.out15) ? _m(I.ev)`15${I.u} από την επαφή ${F(l.out15)} s` : ''].filter(s0 => s0).join(' · ');
    return { i, l, t, e, turn, names, extra, out, touch: a.legs[i - 1].cum };
  }

  function pageExchanges(x, I, n, N, withLegs) {
    const a = x.race, rl = x.relay;
    const name = i => I.swimmers[i] || (rl && rl.legs[i].name) || '';
    const officialEx = i => rl ? rl.legs[i].officialEx : NaN;
    const exOf = i => ok(a.legs[i].ex) ? a.legs[i].ex : (rl && i > 0 ? rl.exchanges[i - 1].ex : NaN);
    let body = section(_t('Οι κολυμβητές'), _t('Η σειρά της ομάδας και ο χρόνος κάθε σκέλους (από την επαφή του προηγούμενου).'));
    const over = a.legs.slice(1).reduce((s0, l, j) => s0 + (ok(exOf(j + 1)) ? Math.max(0, exOf(j + 1) - 0.2) : 0), 0);
    // (Without the page of the legs: their ΔΑΚ and their swimming here.)
    const more = withLegs ? _t('<th>ΔΑΚ</th><th>Συχνότητα</th><th>Μήκος<br>κύκλου</th>') : '';
    const moreOf = l => withLegs ? `<td class="dk"><b>${F(l.dak)}</b></td><td>${F(l.sr, 1)}</td><td>${F(l.sl)}</td>` : '';
    body += _l`<div class="box"><table class="tbl sm"><thead><tr><th>Σκέλος</th><th style="text-align:left">Κολυμβητής</th>${I.relay && x.ev.style === 'im' ? _t('<th style="text-align:left">Στυλ</th>') : ''}<th>Χρόνος</th><th>Σωρευτικός</th>${more}<th>Αλλαγή<br>(βίντεο)</th><th>Αλλαγή<br>(επίσημη)</th></tr></thead><tbody>
      ${a.legs.map((l, i) => `<tr><td class="l"><b>${i + 1}</b> · ${l.from}–${l.to}</td><td class="l">${legDot(i)}${esc(name(i)) || '–'}</td>${I.relay && x.ev.style === 'im' ? `<td class="l">${esc(STYLE_NAME[l.style])}</td>` : ''}<td><b>${T(l.split)}</b></td><td>${T(l.cum)}</td>${moreOf(l)}
        <td>${i === 0 ? (ok(a.start.block) ? _t('αντ. ') + F(a.start.block) : '–') : `<b>${F(exOf(i))}</b>`}</td><td>${F(officialEx(i))}</td></tr>`).join('')}
      <tr class="tot"><td class="l">Ομάδα</td><td></td>${I.relay && x.ev.style === 'im' ? '<td></td>' : ''}<td><b>${T(a.final)}</b></td><td></td>${withLegs ? `<td class="dk"><b>${F(a.avg.dak)}</b></td><td>${F(a.avg.sr, 1)}</td><td>${F(a.avg.sl)}</td>` : ''}<td colspan="2" class="l">πάνω από 0.20: <b>${F(over)} s</b></td></tr>
    </tbody></table></div>`;
    // (2.32.0) The three exchanges side by side with their numbers; the frames of their two moments on their own pages after this one.
    const snaps = rl && rl.exchanges.some(e => e.touchSnap || e.offSnap);
    body += section(_t('Οι αλλαγές'), _t('Επαφή του κολυμβητή που φτάνει → τα πόδια του επόμενου φεύγουν από τον βατήρα (επιτρέπεται ως −0.03 s). Ζώνη-στόχος 0.10–0.20 s.') +
      (snaps ? _t(' Τα καρέ του βίντεο κάθε αλλαγής στη σελίδα της, μετά από αυτή.') : ''));
    body += `<div class="xc3">${a.legs.slice(1).map((l, j) => {
      const xc = exchangeOf(x, I, j + 1), t = xc.t;
      return _l`<div class="xs"><div class="xc-t">Αλλαγή ${j + 1} → ${j + 2} <small>· ${l.from}${I.u}</small></div>
        ${xc.names ? `<div class="xc-n">${xc.names}</div>` : ''}
        <div class="xc-v">${ok(t) ? F(t) : '–'}<small> s</small></div>
        ${ok(t) ? `<span class="zone z${exZone(t)}">${exVerdict(t)}</span>` : ''}
        ${xc.extra ? `<div class="xc-x">${xc.extra}</div>` : ''}${xc.out ? `<div class="xc-x">${xc.out}</div>` : ''}</div>`;
    }).join('')}</div>`;
    const exs = a.legs.slice(1).map((l, j) => exOf(j + 1));
    const chart = ch.barChart({ w: W - 26, h: 120, cats: a.legs.slice(1).map((l, j) => `${j + 1} → ${j + 2}`), values: exs.map(v => ok(v) ? Math.max(0, v) : NaN),
      fmt: v => F(v) + ' s', yTitle: 's', colors: exs.map(v => ok(v) ? EX_ZONE_COLORS[exZone(v)] : C.pb) });
    if (chart) body += `<div class="box">${chart}</div>`;
    return page(I, _t('Οι αλλαγές της σκυτάλης'), body, n, N);
  }

  /** (2.32.0) The scale of the time of an exchange (as the graphic of the video): its zones from −0.08 to 0.50 s and where it is. */
  const EX_SCALE = { from: -0.08, to: 0.50, ends: [-0.03, 0.10, 0.20, 0.35], colors: ['#F7C7CA', '#CFDDF6', '#BDEBD6', '#FFE2B5', '#F9D2B2'] };
  function exScale(t) {
    const S0 = EX_SCALE, span = S0.to - S0.from, pct = v => Math.max(0, Math.min(100, (v - S0.from) / span * 100));
    const edges = [S0.from].concat(S0.ends, [S0.to]);
    const bands = S0.colors.map((c0, k) => `<span style="width:${(pct(edges[k + 1]) - pct(edges[k])).toFixed(2)}%;background:${c0}"></span>`).join('');
    const mark = ok(t) ? `<b style="left:${pct(t).toFixed(2)}%"></b>` : '';
    // The limits of the zones with the minus sign, as the graphic of the video writes them (not the start of the scale: the −0.03 is
    // close to it), the end of the scale at the right.
    const ticks = edges.slice(1).map((v, k) => k === edges.length - 2 ? `<span style="right:0">${F(v)} s</span>`
      : `<span style="left:${pct(v).toFixed(2)}%;transform:translateX(-50%)">${v < 0 ? '−' : ''}${F(Math.abs(v))}</span>`).join('');
    return `<div class="xp-sc"><div class="xp-bands">${bands}</div>${mark}</div><div class="xp-ticks">${ticks}</div>`;
  }

  /**
   * (2.32.0) Exchange i (1–3) on its own page (the mockup «μία αλλαγή ανά σελίδα»): its time, its zone on the scale, the official time,
   * the team's best and the start of the next leg from the touch, then the two frames of the video across the page: the touch (the
   * signal of the next leg) and the feet off the block ({{SNAP:id}}, put in by Kinovea).
   */
  function pageExchange(x, I, i, n, N) {
    const xc = exchangeOf(x, I, i), l = xc.l, t = xc.t;
    let body = _l`<div class="sec"><div class="sec-t">Αλλαγή ${i} → ${i + 1} <span class="sec-u">· ${l.from}${I.u}</span></div><div class="sec-s">Επαφή → πόδια φεύγουν (επιτρέπεται ως −0.03 s) · ζώνη-στόχος 0.10–0.20 s · τα δύο καρέ του βίντεο σε όλο το πλάτος.</div></div>`;
    body += `<div class="xp"><div>${xc.names ? `<div class="xc-n">${xc.names}</div>` : ''}<div class="xc-v">${ok(t) ? F(t) : '–'}<small> s</small></div>
        ${ok(t) ? `<span class="zone z${exZone(t)}">${exVerdict(t)}</span>` : ''}</div>
      <div class="xp-r">${exScale(t)}${xc.extra ? `<div class="xc-x">${xc.extra}</div>` : ''}${xc.out ? `<div class="xc-x">${xc.out}</div>` : ''}</div></div>`;
    const big = (id, color, caption, note) => `<div class="xp-ph">${id ? `<div class="im"><img src="{{SNAP:${esc(id)}}}" alt=""></div>` : _t('<div class="im none">χωρίς στιγμιότυπο</div>')}
      <div class="xc-cap"><i style="background:${color}"></i>${caption}${note ? ` <span>${note}</span>` : ''}</div></div>`;
    body += big(xc.e.touchSnap, '#00C8FF', _l`Επαφή · ${T(xc.touch)}`, _l`(πέρασμα ${l.from}${I.u} · το σήμα του σκέλους ${i + 1})`);
    body += big(xc.e.offSnap, '#E57B22', _l`Πόδια φεύγουν · ${ok(t) ? S(t) + ' s' : '–'}`, ok(t) ? (t < 0 ? _t('πριν από την επαφή') : _t('μετά την επαφή')) : '');
    return page(I, _l`Αλλαγή ${i} → ${i + 1}`, body, n, N);
  }

  /**
   * The start of each swimmer in the relay and in his individual best (x.relay.legs[i].pb): to the 15 from the signal in the first leg
   * (both normal starts), from the touch before him in the others against from the signal in his best; split into the exchange (or
   * the reaction) and the dive (feet off the block → 15); the breakout, the kicks, the speeds feet → breakout and breakout → 15, the
   * time of the leg against his best.
   */
  function relayStartOf(x, i) {
    const a = x.race, k = a.k || 1;
    if (i === 0) {
      const s = a.start, uw = s.bt - s.block;
      return { react: s.block, to15: s.t15, dive: s.t15 - s.block, bd: s.bd, kicks: s.kicks, leg: a.legs[0].split,
        uwV: uw > 0 && ok(s.bd) ? s.bd * k / uw : NaN, boV: ok(s.bo15Vel) ? s.bo15Vel : (ok(s.bd) && s.t15 > s.bt ? ((a.mk || 15) - s.bd) * k / (s.t15 - s.bt) : NaN) };
    }
    const l = a.legs[i], t = a.turns.find(z => z.kind === 'exchange' && z.wall === l.from) || {};
    const react = l.ex, to15 = l.out15, bt = react + t.uw;
    return { react, to15, dive: to15 - react, bd: t.bd, kicks: t.kicks, leg: l.split,
      uwV: t.uw > 0 && ok(t.bd) ? t.bd * k / t.uw : NaN, boV: ok(t.vBo15) ? t.vBo15 : (ok(t.bd) && to15 > bt ? ((a.mk || 15) - t.bd) * k / (to15 - bt) : NaN) };
  }

  function pbStartOf(model) {
    if (!model) return null;
    const s = model.start, k = model.k || 1, uw = s.bt - s.block;
    return { react: s.block, to15: s.t15, dive: s.t15 - s.block, bd: s.bd, kicks: s.kicks, leg: model.final,
      uwV: uw > 0 && ok(s.bd) ? s.bd * k / uw : NaN, boV: ok(s.bo15Vel) ? s.bo15Vel : (ok(s.bd) && s.t15 > s.bt ? ((model.mk || 15) - s.bd) * k / (s.t15 - s.bt) : NaN) };
  }

  function pageRelayStart(x, I, n, N) {
    const a = x.race, rl = x.relay;
    const legLen = I.D / 4;
    const starts = a.legs.map((l, i) => ({ r: relayStartOf(x, i), p: pbStartOf(rl.legs[i].pb), leg: rl.legs[i] }));
    const most = Math.max.apply(null, [].concat.apply([], starts.map(s => [s.r.to15, s.p ? s.p.to15 : NaN])).filter(ok).concat([1]));
    const PX = 300 / most;
    const event = st => `${legLen} ${(STYLE_NAME[st] || '').toLowerCase()}`;
    let body = section(_t('Η εκκίνηση στη σκυτάλη και στο ατομικό ρεκόρ'), _l`Κάθε κολυμβητής με το ατομικό του ρεκόρ στο ίδιο αγώνισμα (${event(a.legs[0].style)}${I.relay && x.ev.style === 'im' ? _t(', το στυλ του σκέλους του') : ''}), ` +
      _m(I.ev)`από τις αναλύσεις του και όχι μεταγενέστερο. Στα σκέλη 2–4 η εκκίνηση μετρά από την επαφή του προηγούμενου, στο ατομικό από το σήμα. Η βουτιά: από τα πόδια που φεύγουν από τον βατήρα ως τα 15${I.u}`);
    body += _m(I.ev)`<div class="rs-key"><i style="background:#00C8FF"></i>αντίδραση (σήμα → πόδια) ή αλλαγή (επαφή → πόδια) <i style="background:${C.navy};margin-left:12px"></i>βουτιά: πόδια φεύγουν → 15${I.u} <span style="margin-left:12px">δεξιά: ως τα 15${I.u} (s)</span></div>`;
    const bar = (s, exchange) => {
      if (!s || !ok(s.to15)) return '<div class="rs-bar"><span class="t">–</span></div>';
      const rw = Math.max(0, (ok(s.react) ? s.react : 0) * PX), dw = Math.max(0, (ok(s.dive) ? s.dive : s.to15) * PX);
      const label = exchange ? _l`<span class="rs-lab" style="left:0">αλλαγή ${F(s.react)}</span>` : '';
      return `<div class="rs-bar">${label}<span class="r" style="width:${rw.toFixed(1)}px">${rw >= 28 ? F(s.react) : ''}</span><span class="d" style="width:${dw.toFixed(1)}px">${dw >= 34 ? F(s.dive) : ''}</span><span class="t">${F(s.to15)}</span></div>`;
    };
    const diff = (r, p, nn) => ok(r) && ok(p) ? S(r - p, nn) : '–';
    let gainAll = 0, gainEx = 0, gainDive = 0, counted = 0;
    starts.forEach((s, i) => {
      const r = s.r, p = s.p, leg = s.leg;
      const who = leg.name || I.swimmers[i] || _l`Σκέλος ${i + 1}`;
      const pbLine = p ? _l`ατομικό ρεκόρ: ${event(a.legs[i].style)} <b>${T(p.leg)}</b>${leg.pbCompetition ? ' · ' + esc(leg.pbCompetition) : ''}` : '';
      let verdict;
      if (!p || !ok(p.to15) || !ok(r.to15)) {
        verdict = leg.athleteId ? _l`Χωρίς ατομικό ρεκόρ στο ${event(a.legs[i].style)} στις αναλύσεις του: μόνο η σκυτάλη.` : _t('Ο κολυμβητής δεν είναι από το KOE App: μόνο η σκυτάλη.');
      } else if (i === 0) {
        const d = r.to15 - p.to15;
        const word = Math.abs(d) < 0.005 ? _t('<span class="chip n">ίδια</span>') : d > 0 ? _l`<span class="chip l">${F(d)} s πιο αργή</span>` : _l`<span class="chip g">${F(-d)} s πιο γρήγορη</span>`;
        verdict = _m(I.ev)`${word} Κανονική εκκίνηση (σήμα): ως τα 15${I.u} ${Math.abs(d) < 0.005 ? _t('όσο') : d > 0 ? _t('πιο αργή από') : _t('πιο γρήγορη από')} το ατομικό του· αντίδραση ${diff(r.react, p.react)}, βουτιά ${diff(r.dive, p.dive)} s.`;
      } else {
        const g = p.to15 - r.to15, gEx = p.react - r.react, gDive = p.dive - r.dive;
        if (ok(g) && ok(gEx) && ok(gDive)) { gainAll += g; gainEx += gEx; gainDive += gDive; counted++; }
        const word = g >= 0 ? _l`<span class="chip g">κερδίζει ${F(g)} s</span>` : _l`<span class="chip l">χάνει ${F(-g)} s</span>`;
        const dive = gDive < -0.005 ? _l`, αλλά <b class="loss">στη βουτιά χάνει ${F(-gDive)} s</b> από το ατομικό του.` : _l`, ${F(gDive)} από τη βουτιά.`;
        verdict = _m(I.ev)`${word} ως τα 15${I.u}: ${F(gEx)} από την αλλαγή αντί για αντίδραση${dive}`;
      }
      const rows = [[_t('Έξοδος') + I.u.replace(' ', ' (') + ')', r.bd, p ? p.bd : NaN, 1], [_t('Δελφινισμοί'), r.kicks, p ? p.kicks : NaN, 0],
        [_t('Πόδια → έξοδος (m/s)'), r.uwV, p ? p.uwV : NaN, 2], [_m(I.ev)`Έξοδος → 15${I.u} (m/s)`, r.boV, p ? p.boV : NaN, 2], [_t('Σκέλος / ατομικό'), r.leg, p ? p.leg : NaN, -1]];
      body += _l`<div class="rs"><div class="rs-h"><div class="rs-n">${i + 1} · ${esc(who)}</div><div class="rs-pb">${pbLine}</div></div>
        <div class="rs-b"><div><div class="rs-row"><span class="lab">Σκυτάλη</span>${bar(r, i > 0)}</div><div class="rs-row"><span class="lab">Ατομικό</span>${bar(p, false)}</div>
          <div class="rs-txt">${verdict}</div></div>
        <table class="rs-tbl"><thead><tr><th></th><th>Σκυτάλη</th><th>Ατομικό</th><th>Διαφ.</th></tr></thead><tbody>
          ${rows.map(q => `<tr><td class="l">${q[0]}</td><td><b>${q[3] < 0 ? T(q[1]) : F(q[1], q[3])}</b></td><td>${q[3] < 0 ? T(q[2]) : F(q[2], q[3])}</td><td>${diff(q[1], q[2], q[3] < 0 ? 2 : q[3])}</td></tr>`).join('')}
        </tbody></table></div></div>`;
    });
    if (counted) {
      const part = (g0, what) => g0 >= 0 ? _l`${F(g0)} από ${what}` : _l`χάνουν ${F(-g0)} ${what.replace(/^τις /, _t('στις '))}`;
      body += _m(I.ev)`<div class="rs-sum"><b>Σκέλη ${counted === 3 ? '2–4' : _t('με ατομικό ρεκόρ')}:</b> ως τα 15${I.u} ${gainAll >= 0 ? _t('κερδίζουν') : _t('χάνουν')} μαζί <b>${F(Math.abs(gainAll))} s</b> ` +
        _l`${gainAll >= 0 ? _t('από') : _t('σε σχέση με')} τα ατομικά τους· ${part(gainEx, _t('τις αλλαγές'))}${gainDive >= 0 === gainEx >= 0 ? _t(' και ') : _t(', ενώ ')}${part(gainDive, _t('τις βουτιές'))}.</div>`;
    }
    return page(I, _t('Η εκκίνηση στη σκυτάλη'), body, n, N);
  }

  // ---- appendix
  function appendixTable(x, I) {
    const a = x.race, b = x.pb, c = x.ref;
    const rows = a.rows;
    if (rows.length <= 20) {
      return _l`<div class="box"><table class="tbl sm"><thead><tr><th>Πέρασμα</th><th>Χρόνος</th><th>Τμήμα</th><th>m/s</th><th>Χεριές</th><th>Συχνότητα</th><th>Μήκος κύκλου</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
        ${rows.map(r => `<tr class="${r.isFree ? '' : 'phase'}"><td class="l"><b>${dLab(I.ev, r.d)}</b></td><td><b>${T(r.t)}</b></td><td>${F(r.seg)}</td><td>${F(r.vel)}</td><td>${r.isFree ? F(r.strokes, 1) : ''}</td><td>${r.sr ? F(r.sr, 1) : ''}</td><td>${r.sl ? F(r.sl) : ''}</td><td>${chip(r.t - tOf(b, r.d), 'lower') || '–'}</td><td>${chip(r.t - tOf(c, r.d), 'lower') || '–'}</td></tr>`).join('')}
        </tbody></table></div>`;
    }
    if (rows.length <= 66) {
      const cols = rows.length > 40 ? 3 : 2, per = Math.ceil(rows.length / cols);
      let html = '<div class="cols">';
      for (let k = 0; k < cols; k++) html += _l`<div class="box"><table class="tbl xs"><thead><tr><th>Πέρασμα</th><th>Χρόνος</th><th>Τμήμα</th>${cols === 2 ? '<th>m/s</th>' : ''}<th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
        ${rows.slice(k * per, (k + 1) * per).map(r => `<tr class="${r.isFree ? '' : 'phase'}"><td class="l"><b>${dLab(I.ev, r.d)}</b></td><td><b>${T(r.t)}</b></td><td>${F(r.seg)}</td>${cols === 2 ? `<td>${F(r.vel)}</td>` : ''}<td>${chip(r.t - tOf(b, r.d), 'lower') || '–'}</td><td>${chip(r.t - tOf(c, r.d), 'lower') || '–'}</td></tr>`).join('')}</tbody></table></div>`;
      return html + '</div>';
    }
    // Long races in 25 pools: one row per length.
    const P = I.P, n = I.D / P;
    const len = [];
    for (let L = 0; L < n; L++) {
      const e = (L + 1) * P, s0 = L * P, t = r => tOf(r, e) - tOf(r, s0);
      const clean = a.rows.find(r => r.isFree && r.prevD === s0 + 15);
      len.push({ L: L + 1, e, cum: tOf(a, e), split: t(a), v: clean ? clean.vel : NaN, sr: clean ? clean.sr : NaN, dPb: tOf(a, e) - tOf(b, e), dRef: tOf(a, e) - tOf(c, e) });
    }
    const cols = 2, per = Math.ceil(len.length / cols);
    let html = '<div class="cols">';
    for (let k = 0; k < cols; k++) html += _m(I.ev)`<div class="box"><table class="tbl xs"><thead><tr><th>Μήκος</th><th>Σωρευτικός</th><th>Μήκος (s)</th><th>m/s 15–20</th><th>Συχν.</th><th>Δ ${esc(I.pbShort)}</th><th>Δ Αναφ.</th></tr></thead><tbody>
      ${len.slice(k * per, (k + 1) * per).map(r => `<tr><td class="l"><b>${r.L}</b> · ${r.e}</td><td><b>${T(r.cum)}</b></td><td>${F(r.split)}</td><td>${F(r.v)}</td><td>${F(r.sr, 1)}</td><td>${chip(r.dPb, 'lower') || '–'}</td><td>${chip(r.dRef, 'lower') || '–'}</td></tr>`).join('')}</tbody></table></div>`;
    return html + '</div>';
  }

  function cumChart(x, I, h) {
    const a = x.race, b = x.pb, c = x.ref;
    const pts = a.blocks.length <= 2 ? a.rows.map(r => r.d) : a.blocks.map(bk => bk.to);
    if (!I.has.pb && !I.has.ref) return '';
    return section(_t('Διαφορά χρόνου σε κάθε πέρασμα'), _t('Πόσο μπροστά (κάτω από το μηδέν) ή πίσω (πάνω) ήταν ') + (I.relay ? _t('η ομάδα') : _t('ο αθλητής')) + _t(' σε κάθε σημείο του αγώνα.')) +
      `<div class="box">${ch.lineChart({ w: W - 26, h, cats: pts.map(d => dLab(I.ev, d)), fmt: v => S(v), tickFmt: v => (v > 0 ? '+' : v < 0 ? '−' : '') + Math.abs(v).toFixed(1),
        refLine: { value: 0, label: '' }, yTitle: 's', every: pts.length > 24 ? 2 : 1, xTitle: _t('απόσταση (') + I.uu.trim() + ')',
        series: [{ name: _t('από το ') + I.pbShort, color: C.race, values: pts.map(d => tOf(a, d) - tOf(b, d)) }, { name: _t('από την αναφορά'), color: C.ref, dash: 'dot', marker: 'diamond', values: pts.map(d => tOf(a, d) - tOf(c, d)) }] })}</div>`;
  }

  function glossary(I) {
    const list = [
      [_t('ΔΑΚ'), _m(I.ev)`ο βασικός δείκτης: (χεριές + δευτερόλεπτα από τα 15${I.u} ως τον τοίχο) ανά 10 μ., σε κάθε 50άρι· όσο μικρότερος, τόσο πιο αποδοτικό το κολύμπι.`],
      [_t('Καθαρή κολύμβηση'), _m(I.ev)`τα τμήματα χωρίς εκκίνηση, στροφές και τερματισμό: από 15 μετά τον τοίχο ως 5 πριν τον επόμενο.`],
      [_t('Συχνότητα'), _t('κύκλοι χεριών ανά λεπτό (κύκλος = δύο χεριές στο ελεύθερο και στο ύπτιο, μία στην πεταλούδα και στο πρόσθιο).')],
      ['Tempo', _t('δευτερόλεπτα ανά κύκλο χεριών (60 ÷ συχνότητα), όπως το δίνει ένα tempo trainer.')],
      [_t('Μήκος κύκλου'), _t('μέτρα ανά κύκλο χεριών· ταχύτητα = συχνότητα × μήκος κύκλου.')],
      ['SI', _t('δείκτης κολύμβησης = ταχύτητα × μήκος κύκλου· μεγαλύτερος = πιο αποδοτική κολύμβηση.')],
      [fix15(I.ev, _t('Στροφή −5/+15')), fix15(I.ev, _t('ο χρόνος από 5 πριν ως 15 μετά τον τοίχο.'))],
      // (2.36.0) A pool in yards with mark15: what the 16.4 is.
      markOf(I.ev) ? [dLab(I.ev, 15) + ' yd', _t('το σημάδι των 15 μ. στην πισίνα των γιαρδών (16.4 yd = 15 μ.): εκεί μετρούνται η εκκίνηση και οι στροφές, όπως στα μέτρα.')] : null,
      I.relay ? [_t('Αλλαγή'), _t('επαφή του κολυμβητή που φτάνει → πόδια του επόμενου φεύγουν (ως −0.03 s επιτρέπεται).')] : [_t('Ρυθμός αγώνα'), _t('πώς μοιράζεται ο χρόνος στα 50άρια: σταθερός, θετικός (πιο αργό 2ο μισό), αρνητικός (πιο γρήγορο 2ο μισό).')],
      [I.pbShort, I.relay ? _t('ο καλύτερος χρόνος της ομάδας, από αγώνα με ανάλυση.') : _t('ατομικό ρεκόρ: ο καλύτερος χρόνος του αθλητή, από αγώνα με ανάλυση.')],
      [_t('Αναφορά'), _t('ο αγώνας σύγκρισης που διαλέγει ο αναλυτής (π.χ. ένας τελικός).')]
    ];
    return section(_t('Επεξήγηση όρων'), '') + `<div class="gloss">${list.filter(q => q).map(([k, v]) => `<div><b>${esc(k)}</b>: ${esc(v)}</div>`).join('')}</div>`;
  }

  function pagesAppendix(x, I, startN, N) {
    const a = x.race;
    const big = a.rows.length > 40 || (I.D <= 100 && !I.relay && a.rows.length > 10);
    const t1 = section(a.rows.length > 66 ? _t('Ανά μήκος') : _t('Όλα τα περάσματα'), a.rows.length > 66 ? fix15(I.ev, _t('Ο σωρευτικός χρόνος σε κάθε τοίχο, ο χρόνος του μήκους και η ταχύτητα της καθαρής κολύμβησης (15–20).'))
      : _t('Ο χρόνος σε κάθε πέρασμα. Με απαλό πορτοκαλί τα τμήματα εκκίνησης, στροφής και τερματισμού.')) + appendixTable(x, I);
    const small = I.D <= 100 && !I.relay;
    const phase = small ? section(_t('Σύγκριση ανά φάση'), '') + `<div class="box">${phaseTable(x, I)}</div>` : '';
    if (!big) return [page(I, _t('Περάσματα, σύγκριση, όροι'), t1 + phase + cumChart(x, I, 190) + glossary(I), startN, N)];
    if (small) return [page(I, _t('Περάσματα και φάσεις'), t1 + phase, startN, N), page(I, _t('Σύγκριση και όροι'), cumChart(x, I, 250) + glossary(I), startN + 1, N)];
    return [page(I, a.rows.length > 66 ? _t('Ανά μήκος') : _t('Περάσματα'), t1, startN, N), page(I, _t('Σύγκριση και όροι'), phase + cumChart(x, I, 230) + glossary(I), startN + 1, N)];
  }

  // ---- the document
  /** The pages of the report, those with something to show (a page of the strokes needs strokes, the ΔΑΚ a ΔΑΚ, ...). */
  function plan(x, I, R0) {
    const a = x.race;
    const tA = realTurns(a);
    const P = [];
    // (2.25.0) The pages of the short analysis by their kind (SHORT_PAGES).
    const add = (kind, f) => { f.kind = kind; P.push(f); };
    add('overview', (R, n, N) => pageOverview(x, I, R, n, N));
    if (R0.recs.length) add('phases', (R, n, N) => pageRecs(x, I, R, n, N));
    // (2.25.0) The conclusion of the whole race right after the phases (in the short analysis too).
    add('conclusion', (R, n, N) => pageConclusion(x, I, R, n, N));
    if (a.blocks.some(bk => ok(bk.dak))) add('dak', (R, n, N) => pageDak(x, I, n, N));
    // (2.28.0) A relay: its exchanges on their own page (with the snapshots of their two moments), and each swimmer's start against his
    // individual best when there is one.
    const exPage = I.relay && !!x.relay && a.legs && a.legs.slice(1).some(l => ok(l.ex));
    // Without the team's best and a reference the legs have nothing to be compared with: their values go to the page of the exchanges.
    const legsPage = I.relay && a.legs && a.legs.some(l => ok(l.split)) && (!exPage || I.has.pb || I.has.ref);
    if (legsPage) add('legs', (R, n, N) => pageLegs(x, I, n, N, !exPage));
    if (exPage) add('exchanges', (R, n, N) => pageExchanges(x, I, n, N, !legsPage));
    // (2.32.0) Each exchange with the frames of its two moments on its own page, the frames across the page (the mockup «μία αλλαγή ανά
    // σελίδα»: the analyst, «στο pdf τα screenshots να βγαίνουν πολύ μεγαλύτερα»).
    if (exPage) x.relay.exchanges.forEach((e, j) => { if (e.touchSnap || e.offSnap) add('exchange', (R, n, N) => pageExchange(x, I, j + 1, n, N)); });
    if (x.relay && x.relay.legs.some(l => l.pb && ok(l.pb.start.t15))) add('relayStart', (R, n, N) => pageRelayStart(x, I, n, N));
    if (I.D <= 100 && !I.relay) add('speed', (R, n, N) => pageSpeed(x, I, n, N));
    else add('composition', (R, n, N) => pageComposition(x, I, n, N));
    if (I.im && !I.relay && a.rows.some(r => ok(r.t))) add('styles', (R, n, N) => pageStyles(x, I, n, N));
    if ((I.D >= 200 || I.relay) && a.blocks.length >= 2 && a.blocks.filter(bk => ok(bk.time)).length >= 2) add('pace', (R, n, N) => pagePace(x, I, R, n, N));
    if (a.rows.some(r => ok(r.sr))) add('strokes', (R, n, N) => pageStrokes(x, I, n, N));
    add('start', (R, n, N) => pageStart(x, I, n, N));
    if ((tA.length >= 2 || (I.relay && tA.length >= 1)) && tA.some(t => ok(t.inOut))) add('turns', (R, n, N) => pageTurns(x, I, n, N));
    return P;
  }

  /** (2.25.0) The pages of the short analysis: the race at a glance, the phases against the reference, the conclusion, the ΔΑΚ. */
  const SHORT_PAGES = ['overview', 'phases', 'conclusion', 'dak'];

  /**
   * The whole report (x: { ev, race, pb, ref, details }, see fromScript): { html, pages, title }. opts.short: only the pages of the
   * short analysis (SHORT_PAGES; until 2.24.1 the first three: the race at a glance, the recommendations, the ΔΑΚ), without the appendix.
   */
  function document(x, opts) {
    opts = opts || {};
    const I = info(x);
    footText = _t('Kinovea Swim · Ανάλυση αγώνα') + (I.competition ? ' · ' + I.competition : '');
    const R = recommendations(x);
    let P = plan(x, I, R);
    if (opts.short) P = P.filter(f => SHORT_PAGES.indexOf(f.kind) >= 0);
    const extra = opts.short ? 0 : (x.race.rows.length > 40 || (I.D <= 100 && !I.relay && x.race.rows.length > 10) ? 2 : 1);
    const N = P.length + extra;
    const pages = P.map((f, i) => f(R, i + 1, N));
    if (extra) pagesAppendix(x, I, P.length + 1, N).forEach(p => pages.push(p));
    const title = [I.title, I.who, I.competition].filter(s => s).join(' · ');
    return { html: `<!doctype html><html lang="${inEnglish() ? 'en' : 'el'}"><head><meta charset="utf-8"><title>${esc(title)}</title><style>${CSS}</style></head><body>${pages.join('\n')}</body></html>`,
      pages: N, title, I, x, R };
  }

  // ---------------------------------------------------------------------------------------------------------------------------
  // The model of the pages from the analysis of the script (swimAnalyze_), in the shape of report_templates/sim2.js analyse
  // ---------------------------------------------------------------------------------------------------------------------------
  /** A number of the analysis; NaN when there is none, so that a missing value is never a 0 in a sum or a difference. */
  function num(v) {
    if (v === null || v === undefined || v === '' || typeof v === 'boolean') return NaN;
    const n = Number(v);
    return isFinite(n) ? n : NaN;
  }
  function ok(v) { return typeof v === 'number' && isFinite(v); }

  /**
   * The model of one race: its analysis by the script (an = swimAnalyze_(race)) and the values Kinovea sends with it (race.manual: the
   * distances measured on the video, the speeds of the phases of the start and the turns), with the same priorities as the sheet of the
   * report (a value typed or sent by Kinovea before the script's own). An estimate (≈) is not a measurement: not used.
   */
  function analyse(race, an) {
    const D = race.distance, P = race.pool, k = race.k || 1, relay = !!race.relay;
    // (2.36.0) The distances in the pool (yards with mark15: the «15» of each length at 16.4 yd), as swimAnalyze_.
    const pos = d => typeof swimPos_ === 'function' ? swimPos_(race, d) : d;
    const legLen = relay ? D / 4 : D;
    const m = race.manual || {};
    const mn = key => num(m[key]);
    const pick = (key, auto) => ok(mn(key)) ? mn(key) : num(auto);
    const styleAt = d => swimStyleAt_(race, d);
    const legOf = d => relay ? Math.max(0, Math.min(3, Math.floor((d - 1e-6) / legLen))) : 0;

    const rows = (an.rows || []).map(r => {
      const sr = num(r.sr), vel = num(r.vel), sl = num(r.sl);
      return { d: r.d, prevD: r.prevD, t: num(r.t), seg: num(r.segTime), vel, isFree: !!r.isFree, style: r.style, ppc: r.ppc || PPC(r.style),
        strokes: num(r.strokes), sr, sl, dps: num(r.dps), tempo: sr > 0 ? 60 / sr : NaN, si: vel * sl, leg: legOf(r.d) };
    });
    const byD = {};
    rows.forEach(r => { byD[r.d] = r; });
    const tAt = d => d === 0 ? 0 : (byD[d] ? byD[d].t : NaN);
    const inRange = (r, a, b) => r.prevD >= a - 1e-9 && r.d <= b + 1e-9;

    // The 50s (swimBlocks50_), with the parts of the ΔΑΚ: the strokes and the seconds of its windows (15 after each wall of the 50 to
    // the next wall) per 10 m. The ΔΑΚ itself is the script's.
    const blocks = (an.blocks || []).map(b0 => {
      const b = b0.from, e = b0.to;
      let wS = 0, wT = 0, width = 0, whole = true;
      for (let w = b; w < e - 1e-9; w += P) {
        const a15 = w + 15, aw = Math.min(w + P, e);
        const win = rows.filter(r => inRange(r, a15, aw));
        const tt = tAt(aw) - tAt(a15);
        if (!win.length || !ok(tt) || aw <= a15 || win.some(r => !ok(r.strokes))) { whole = false; break; }
        wS += win.reduce((s, r) => s + r.strokes, 0);
        wT += tt;
        width += pos(aw) - pos(a15);
      }
      const dak = num(b0.dak), div = width * k / 10;
      const parts = whole && ok(dak) && div > 0;
      let cd = 0, ct = 0;
      rows.forEach(r => { if (inRange(r, b, e) && ok(r.sr) && ok(r.seg) && r.seg > 0) { ct += r.seg; cd += (pos(r.d) - pos(r.prevD)) * k; } });
      const sr = num(b0.sr), sl = num(b0.sl), vClean = ct > 0 ? cd / ct : NaN;
      return { from: b, to: e, time: num(b0.time), cum: num(b0.cum), strokes: num(b0.strokes), swolf: num(b0.swolf), dak,
        dakStrokes: parts ? wS / div : NaN, dakTime: parts ? wT / div : NaN, winStrokes: parts ? wS : NaN, winTime: parts ? wT : NaN,
        sr, sl, dps: num(b0.dps), vel: num(b0.vel), vClean, tempo: sr > 0 ? 60 / sr : NaN, si: vClean * sl, style: b0.style || styleAt(e), leg: legOf(e),
        first25: P === 50 ? rows.find(r => r.isFree && r.prevD === b + 15 && r.d === b + 25) || null : null,
        second25: P === 50 ? rows.find(r => r.isFree && r.prevD === b + 25 && r.d === b + 45) || null : null };
    });

    // The start, as the row of the start of the sheet (swimInputPlan_).
    const s0 = an.start || {};
    const startDist = m.underwaterEstimated ? NaN : mn('underwaterDist');
    const startB = pick('underwaterTime', s0.underwaterTime);
    const bd = ok(mn('breakoutDist')) ? mn('breakoutDist') : startDist;
    // (2.27.0) The entry of the head (Kinovea 2.41.0: manual.entryHead, entryDistHead, entryVelHead); an analysis of before: the hands'.
    const entryHead = m.entryHead === true;
    const entryDist = entryHead ? mn('entryDistHead') : mn('entryDistHands');
    const start = {
      entryHead,
      reaction: mn('reaction'),
      block: pick('blockTime', s0.blockTime),
      flight: pick('flightTime', s0.flightTime),
      entryT: pick('entryTime', s0.entryTime),
      entryDist,
      entryVel: entryHead ? mn('entryVelHead') : mn('entryVelHands'),
      sigEntryVel: mn('sigEntryVel'),
      kicks: pick('kicks', s0.kicks),
      bt: startB,
      bd,
      uwDist: bd - entryDist,
      entryBoVel: mn('entryBreakoutVel'),
      sigBoVel: ok(mn('signalBreakoutVel')) ? mn('signalBreakoutVel') : (ok(startDist) && startB > 0 ? startDist * k / startB : NaN),
      t15: num(s0.t15),
      bo15Vel: mn('breakout15Vel'),
      // (2.27.1) The check of the breakout (Kinovea 2.41.1): slower to the 15 than the swimming after it (⚠).
      bo15Slow: m.breakout15Slow === true,
      style: styleAt(Math.min(D, 1))
    };

    // The turns (exchanges in a relay), with the values of the sheet (a value typed in Kinovea before the script's).
    const turns = (an.turns || []).map(t0 => {
      const w = t0.wall, mt = (m.turns && m.turns[String(w)]) || {};
      const kind = t0.exchange ? 'exchange' : t0.styleIn !== t0.styleOut ? 'change' : t0.flip ? 'flip' : 'open';
      const turnTime = ok(num(mt.turnTime)) ? num(mt.turnTime) : num(t0.turnTime);
      return { wall: w, kind, styleIn: t0.styleIn, styleOut: t0.styleOut, in5: num(t0.in5), out15: num(t0.out15), inOut: num(t0.inOut), turnTime,
        uw: ok(num(mt.underwaterTime)) ? num(mt.underwaterTime) : num(t0.underwaterTime),
        kicks: ok(num(mt.kicks)) ? num(mt.kicks) : num(t0.kicks),
        bd: mt.underwaterEstimated ? NaN : num(mt.underwaterDist),
        vUw: num(mt.uwSpeed), vBo15: num(mt.bo15Speed), bo15Slow: mt.bo15Slow === true, lastGap: num(t0.lastStrokeGap), leg: legOf(w + 1),
        ex: kind === 'exchange' ? turnTime : NaN,
        // (2.32.0, Kinovea 2.46.0) An exchange: the entry of the head of the next swimmer from the touch (the start of his leg) and his flight.
        entT: kind === 'exchange' ? num(t0.entryTime) : NaN, flight: kind === 'exchange' ? num(t0.flightTime) : NaN };
    });
    const turnAt = {};
    turns.forEach(t => { turnAt[t.wall] = t; });

    // The finish.
    const f0 = an.finish || {};
    const last5 = num(f0.last5);
    const lastX = [15, 25, 35].find(x0 => D - x0 > 0 && byD[D - x0] && ok(byD[D - x0].t)) || NaN;
    const finish = { last5, lastGap: num(f0.lastStrokeGap), lastX, lastXt: ok(lastX) ? tAt(D) - tAt(D - lastX) : NaN,
      vLast5: last5 > 0 ? 5 * k / last5 : NaN, style: styleAt(D) };

    // The phases (as swimV2Phases_): the start (0–15), the clean swimming, the turns or the exchanges (−5/+15), the finish (last 5).
    const span = (a, b) => tAt(b) - tAt(a);
    const phases = [{ kind: 'start', from: 0, to: 15, t: span(0, 15) }];
    let prev = 15;
    for (let w = P; w < D - 1e-9; w += P) {
      const tn = turnAt[w];
      phases.push({ kind: 'swim', from: prev, to: w - 5, t: span(prev, w - 5), style: styleAt(w) });
      const to = Math.min(w + 15, D - 5);
      phases.push({ kind: tn && tn.kind === 'exchange' ? 'exchange' : 'turn', from: w - 5, to, wall: w, t: span(w - 5, to) });
      prev = to;
    }
    phases.push({ kind: 'swim', from: prev, to: D - 5, t: span(prev, D - 5), style: styleAt(D) });
    phases.push({ kind: 'finish', from: D - 5, to: D, t: span(D - 5, D) });
    const phaseSum = kd => { const l = phases.filter(x0 => x0.kind === kd); return l.length ? (l.every(x0 => ok(x0.t)) ? l.reduce((a, x0) => a + x0.t, 0) : NaN) : 0; };
    const composition = { start: phaseSum('start'), swim: phaseSum('swim'), turn: phaseSum('turn'), exchange: phaseSum('exchange'), finish: phaseSum('finish') };

    // The averages of the clean swimming (as the summary of swimAnalyze_), the ΔΑΚ and the turns.
    let cyc = 0, ct = 0, cd = 0;
    rows.forEach(r => { if (ok(r.sr) && ok(r.seg) && r.seg > 0) { cyc += r.sr * r.seg / 60; ct += r.seg; cd += (pos(r.d) - pos(r.prevD)) * k; } });
    const avgOf = (l, f) => { const v = l.map(f).filter(ok); return v.length ? v.reduce((a, b) => a + b, 0) / v.length : NaN; };
    const sum0 = an.summary || {};
    const average = { sr: ct > 0 ? cyc * 60 / ct : num(sum0.avgSr), sl: cyc > 0 ? cd / cyc : num(sum0.avgSl), vClean: ct > 0 ? cd / ct : NaN };
    average.tempo = average.sr > 0 ? 60 / average.sr : NaN;
    average.si = average.vClean * average.sl;
    average.dak = ok(num(sum0.avgDak)) ? num(sum0.avgDak) : avgOf(blocks, b => b.dak);
    average.dakStrokes = avgOf(blocks, b => b.dakStrokes);
    average.dakTime = avgOf(blocks, b => b.dakTime);
    const realT = turns.filter(t => t.kind !== 'exchange');
    average.turnInOut = avgOf(realT, t => t.inOut);

    // The legs of a relay.
    let legs = null;
    if (relay) {
      legs = [0, 1, 2, 3].map(i => {
        const from = i * legLen, to = from + legLen;
        const bl = blocks.filter(b => b.from >= from - 1e-9 && b.to <= to + 1e-9);
        let c2 = 0, t2 = 0, d2 = 0;
        rows.forEach(r => { if (inRange(r, from, to) && ok(r.sr) && ok(r.seg) && r.seg > 0) { c2 += r.sr * r.seg / 60; t2 += r.seg; d2 += (pos(r.d) - pos(r.prevD)) * k; } });
        const ex = i > 0 ? turnAt[from] : null;
        return { leg: i, style: styleAt(to), from, to, split: tAt(to) - tAt(from), cum: tAt(to), dak: avgOf(bl, b => b.dak),
          sr: t2 > 0 ? c2 * 60 / t2 : NaN, sl: c2 > 0 ? d2 / c2 : NaN, vClean: t2 > 0 ? d2 / t2 : NaN, ex: ex ? ex.ex : NaN, out15: ex ? ex.out15 : NaN,
          reaction: i === 0 ? start.block : NaN, t15: i === 0 ? start.t15 : (ex ? ex.out15 : NaN) };
      });
    }
    const cps = rows.map(r => r.d);
    const model = { rows, byD, blocks, start, finish, phases, composition, avg: average, final: num(f0.tFinish !== undefined ? f0.tFinish : sum0.finalTime),
      turns, cps, legs, k, legLen, pattern: cps.filter(d => d <= P + 1e-9) };
    // (2.36.0) A pool in yards with mark15: the place of the «15» (16.4 yd) for the speeds to it.
    if (pos(15) !== 15) model.mk = pos(15);
    return model;
  }

  /** A race to compare with that is not there (no PB, no reference): the shape of 'like', every number missing. */
  function blank(like) {
    const nan = o => {
      if (o === null || o === undefined) return o;
      if (Array.isArray(o)) return o.map(nan);
      if (typeof o === 'number') return NaN;
      if (typeof o !== 'object') return o;
      const out = {};
      Object.keys(o).forEach(key => {
        // The places (distances, walls, kinds) stay: the rows of the race and of the blank one line up.
        const keep = ['d', 'prevD', 'from', 'to', 'wall', 'leg', 'kind', 'style', 'styleIn', 'styleOut', 'isFree', 'ppc', 'lastX'];
        out[key] = keep.indexOf(key) >= 0 ? o[key] : nan(o[key]);
      });
      return out;
    };
    const b = nan({ rows: like.rows, blocks: like.blocks, start: like.start, finish: like.finish, phases: like.phases, composition: like.composition,
      avg: like.avg, turns: like.turns, legs: like.legs });
    b.byD = {};
    b.rows.forEach(r => { b.byD[r.d] = r; });
    b.final = NaN; b.cps = like.cps; b.k = like.k; b.legLen = like.legLen; b.pattern = like.pattern;
    return b;
  }

  /**
   * A race to compare with, on the rows of the race: its values at the same distances (a reference with other checkpoints has NaN where
   * it has no time), so that every comparison is at the same place.
   */
  function aligned(model, like, D) {
    const out = blank(like);
    out.final = model.final;
    out.rows.forEach((r, i) => { const o = model.byD[r.d]; if (o && o.prevD === r.prevD) out.rows[i] = o; else if (o) out.rows[i] = Object.assign({}, r, { t: o.t }); });
    out.byD = {};
    out.rows.forEach(r => { out.byD[r.d] = r; });
    out.blocks = like.blocks.map(b => model.blocks.find(o => o.from === b.from && o.to === b.to) || blank({ blocks: [b] }).blocks[0]);
    out.turns = like.turns.map(t => model.turns.find(o => o.wall === t.wall) || Object.assign({}, t, { in5: NaN, out15: NaN, inOut: NaN, turnTime: NaN, uw: NaN, kicks: NaN, bd: NaN, vUw: NaN, vBo15: NaN, lastGap: NaN, ex: NaN }));
    ['start', 'finish', 'composition', 'avg', 'phases', 'legs'].forEach(key => { out[key] = model[key]; });
    if (like.phases && model.phases && like.phases.length !== model.phases.length) out.phases = blank({ phases: like.phases }).phases;
    // (2.24.1) The last metres at the distance of the race's own (its last 15, else 25 or 35), from the times of the PB or the reference
    // there, NaN without them: each race chose its own, and a final with no time 15 before the finish (15, 25, 45, 50, 65, 75, 95, 100)
    // gave its last 25 against the race's last 15 (a −4.41 s «better» in blue).
    const lastX = like.finish.lastX;
    const at = d => model.byD[d] && ok(model.byD[d].t) ? model.byD[d].t : NaN;
    out.finish = Object.assign({}, model.finish, { lastX, lastXt: ok(lastX) ? at(D) - at(D - lastX) : NaN });
    return out;
  }

  /**
   * The model of the pages from the script: the race and its analysis, the personal best and the reference of the report
   * (swimComparisons_: { pb: { race, analysis, label }, elite: { race, analysis, label } }), the names of the race.
   */
  /** (2.38.0) A date in a text («31.7.2024», «2024-07-31»): kept apart, so that it is never cut. */
  const DATE_RE = /^(\d{1,2}[./-]\d{1,2}[./-]\d{2,4}|\d{4}-\d{1,2}-\d{1,2})$/;

  /** (2.38.0) The race of the PB: its competition (else its place) and its date ({ who, where, when }; null without them). */
  function pbFromOf(pb) {
    const r = pb.race || {}, s = v => String(v === null || v === undefined ? '' : v).trim();
    const where = dataT(s(r.competition) || s(r.location)), when = s(r.date);
    return where || when ? { who: '', where, when } : null;
  }

  /**
   * (2.38.0) The reference: its athlete, its competition and its date (swimRefWho_: those of its analysis, or the name and the source of
   * the sheet «Elite αναφορές»), without the parts of the competition its name already has ("EJC 2025 Final – 1ος" with "EJC 2025 ·
   * Final · 5.7.2025": EJC 2025 Final – 1ος · 5.7.2025); the date of the source kept apart. Without swimRefWho_: its name.
   */
  function refFromOf(el) {
    const w = el.who || {}, s = v => String(v === null || v === undefined ? '' : v).trim();
    const who = s(w.athlete) || s(el.label), low = who.toLowerCase(), seen = {};
    const parts = [s(w.competition), s(w.date)].join(' · ').split(/\s+·\s+/).map(s)
      .filter(p => { const k = p.toLowerCase(); if (!p || seen[k] || low.indexOf(k) >= 0) return false; seen[k] = true; return true; });
    const when = parts.filter(p => DATE_RE.test(p))[0] || '';
    const where = parts.filter(p => p !== when).map(dataT).join(' · ');
    return who || where || when ? { who: dataT(who), where, when } : null;
  }

  function fromScript(race, analysis, comparisons) {
    const cmp = comparisons || {};
    const yd = race.poolUnit === 'yd';
    const ev = { distance: race.distance, pool: race.pool, unit: yd ? 'yd' : 'm', style: race.style, relay: !!race.relay,
      poolName: race.pool === 50 ? _t('Πισίνα 50μ.') : yd ? _t('Πισίνα 25 γιάρδες') : _t('Πισίνα 25μ.') };
    // (2.36.0) A pool in yards with the «15» of each length at the 15 m mark (Kinovea 2.49.0): its place in yd (16.4).
    if (typeof swimYdMark_ === 'function' && swimYdMark_(race)) ev.mark = swimPos_(race, 15);
    const a = analyse(race, analysis);
    // (2.27.0) The entry of the head (Kinovea 2.41.0) is compared only with an entry of the head, the hands' only with the hands': in the
    // other analysis the values that depend on it are left out (–).
    const sameEntry = o => {
      if (o && o.start && o.start.entryHead !== a.start.entryHead)
        ['entryT', 'flight', 'entryDist', 'entryVel', 'sigEntryVel', 'entryBoVel', 'uwDist'].forEach(k => { o.start[k] = NaN; });
      return o;
    };
    const other = c => c && c.race && c.analysis ? sameEntry(aligned(analyse(c.race, c.analysis), a, race.distance)) : blank(a);
    const gender = String(race.gender || race.category || '').trim();
    const meta = [race.competition, race.location, race.date, race.pool === 50 ? _t('Πισίνα 50μ.') : yd ? _t('Πισίνα 25yd') : _t('Πισίνα 25μ.'), race.round, race.lane ? _t('Διαδρομή ') + race.lane : '']
      .map(s => String(s || '').trim()).filter(s => s);
    const relay = relayOf(race, a, cmp);
    // (2.31.0) The zones of the ΔΑΚ of the event that came with the race (Kinovea 2.44.0, race.dakZones): the ones of the dial of the video.
    // (2.33.0) And the zones of each leg of a relay that came with the race (Kinovea 2.47.0: the dial of the video in each leg), the race
    // and its analysis (each leg as its own race on the slides).
    return { ev, race: a, pb: other(cmp.pb), ref: other(cmp.elite), relay, zones: race.dakZones || null,
      legZones: Array.isArray(race.legDakZones) ? race.legDakZones : null, src: { race, analysis },
      details: { who: race.athlete || '', kind: gender || (race.relay ? _t('Ομαδικό') : ''), competition: String(race.competition || '').trim(), club: race.relay ? '' : String(race.club || '').trim(),
        round: String(race.round || '').trim(), meta, pbLabel: cmp.pb ? String(cmp.pb.label || '') : '', refLabel: cmp.elite ? String(cmp.elite.label || '') : '',
        pbFrom: cmp.pb ? pbFromOf(cmp.pb) : null, refFrom: cmp.elite ? refFromOf(cmp.elite) : null,
        swimmers: relay && relay.legs.some(l => l.name) ? relay.legs.map(l => l.name) : null } };
  }

  /**
   * (2.28.0) A relay with its swimmers (Kinovea 2.42.0, race.relayLegs): each swimmer (his name, his athlete of the KOE App, his
   * official leg and exchange) with his individual personal best of the event of his leg (swimRelayPbs_: same stroke, the distance of
   * the leg, the same pool, not later than the race), and the exchanges with the ids of the snapshots of their two moments. Null for
   * another race.
   */
  function relayOf(race, a, cmp) {
    const legsIn = Array.isArray(race.relayLegs) ? race.relayLegs : [], exIn = Array.isArray(race.relayExchanges) ? race.relayExchanges : [];
    if (!race.relay || !a.legs || (!legsIn.length && !exIn.length)) return null;
    const pbs = Array.isArray(cmp.relayPbs) ? cmp.relayPbs : [];
    const legs = [1, 2, 3, 4].map(n => {
      const l = legsIn.find(o => o.leg === n) || null;
      const p = pbs[n - 1];
      let pb = null;
      try { pb = p && p.race && p.analysis ? analyse(p.race, p.analysis) : null; } catch (e) { pb = null; }
      return { n, name: l ? String(l.athlete || '') : '', athleteId: l ? String(l.athleteId || '') : '', style: a.legs[n - 1].style,
        official: l ? num(l.official) : NaN, officialEx: l ? num(l.officialExchange) : NaN, pb,
        pbCompetition: p && p.race ? String(p.race.competition || '').trim() : '', pbDate: p && p.race ? String(p.race.date || '').trim() : '' };
    });
    const exchanges = [1, 2, 3].map(n => {
      const e = exIn.find(o => o.n === n) || {};
      return { n, touchSnap: e.touchSnap || '', offSnap: e.offSnap || '', ex: num(e.ex), official: num(e.official), entryDist: num(e.entryDist) };
    });
    return { legs, exchanges };
  }

  /**
   * (2.33.0) Leg i (0–3) of a relay as its own race (the analyst: the slides «ως ξεχωριστά 100άρια»): the rows, the 50s and the turns of
   * the leg with their distances from its wall and their times from its start (the signal for the first, the touch of the one before
   * for the others: the times of the pages of the legs and the exchanges), its start from its wall (the exchange: the feet off the block
   * after the touch, the entry of the head, the kicks, the breakout, the 15) and its finish (the last 5 to the touch at its end), as the
   * analysis of an individual race of the distance of the leg (analyse), with the zones of its leg: { x, I } as the pages have them.
   * Null without the analysis or the time of its start.
   */
  function legX(x, I, i) {
    const src = x.src, a = x.race;
    if (!src || !src.race || !src.analysis || !a.legs || !a.legs[i] || !ok(a.legs[i].split)) return null;
    const race = src.race, an = src.analysis, L = a.legLen, from = i * L, to = from + L;
    const tAt = d => d === 0 ? 0 : (a.byD[d] ? a.byD[d].t : NaN);
    const t0 = tAt(from);
    if (!ok(t0)) return null;
    const shift = v => ok(num(v)) ? num(v) - t0 : v;
    const m = race.manual || {}, turnsM = m.turns || {};
    const rows = (an.rows || []).filter(r => r.prevD >= from - 1e-9 && r.d <= to + 1e-9).map(r => Object.assign({}, r, { d: r.d - from, prevD: r.prevD - from, t: shift(r.t) }));
    const blocks = (an.blocks || []).filter(b => b.from >= from - 1e-9 && b.to <= to + 1e-9).map(b => Object.assign({}, b, { from: b.from - from, to: b.to - from, cum: shift(b.cum) }));
    const turns = (an.turns || []).filter(t => !t.exchange && t.wall > from + 1e-9 && t.wall < to - 1e-9).map(t => Object.assign({}, t, { wall: t.wall - from }));
    const mt = {};
    Object.keys(turnsM).forEach(w => { const wn = Number(w); if (wn > from + 1e-9 && wn < to - 1e-9) mt[String(wn - from)] = turnsM[w]; });
    const exAt = w => a.turns.find(z => z.kind === 'exchange' && z.wall === w) || null;
    let start, manual;
    if (i === 0) {
      start = an.start || {};
      manual = Object.assign({}, m, { turns: mt });
    } else {
      // The start of the leg is its exchange (the values of the pages of the exchanges, the ones typed in Kinovea first).
      const e = exAt(from) || {}, ex = x.relay ? x.relay.exchanges[i - 1] : null;
      const block = ok(a.legs[i].ex) ? a.legs[i].ex : (ex ? ex.ex : NaN);
      start = { blockTime: block, flightTime: e.flight, entryTime: e.entT, kicks: e.kicks, underwaterTime: ok(block) && ok(e.uw) ? block + e.uw : NaN, t15: e.out15 };
      manual = { turns: mt, entryHead: true, entryDistHead: ex ? ex.entryDist : NaN, underwaterDist: e.bd, breakout15Vel: e.vBo15 };
    }
    const f0 = an.finish || {}, e1 = exAt(to);
    const finish = i === 3 ? { last5: f0.last5, lastStrokeGap: f0.lastStrokeGap, tFinish: shift(f0.tFinish !== undefined ? f0.tFinish : (an.summary || {}).finalTime) }
      : { last5: e1 ? e1.in5 : NaN, lastStrokeGap: e1 ? e1.lastGap : NaN, tFinish: tAt(to) - t0 };
    const legRace = { distance: L, pool: race.pool, poolUnit: race.poolUnit, k: race.k, relay: false, style: a.legs[i].style, manual };
    if (race.mark15 !== undefined) legRace.mark15 = race.mark15;
    const am = analyse(legRace, { rows, blocks, start, turns, finish, summary: { avgDak: a.legs[i].dak, finalTime: tAt(to) - t0 } });
    const d = x.details || {};
    const evL = { distance: L, pool: x.ev.pool, unit: x.ev.unit, style: a.legs[i].style, relay: false, poolName: x.ev.poolName };
    if (markOf(x.ev)) evL.mark = x.ev.mark;
    const xl = { ev: evL, race: am, pb: blank(am), ref: blank(am),
      relay: null, zones: legZonesOf(x, i), details: { who: legName(x, I, i) || _t('Σκέλος ') + (i + 1), kind: d.kind || '', competition: d.competition || '', club: '', round: d.round || '',
        meta: d.meta || [], pbLabel: '', refLabel: '', swimmers: null } };
    return { x: xl, I: info(xl), from, to, t0 };
  }

  // ---------------------------------------------------------------------------------------------------------------------------
  // (2.26.0) Slides: the pages as a presentation, and the posts for the social media
  // ---------------------------------------------------------------------------------------------------------------------------
  // The pages of the report as slides (16:9, 1920 × 1080) at the end of the video of the race, 3 s each, in the order of the pages;
  // and the posts for the social media of the federation (4:5, 1080 × 1350): the race's own numbers only (no PB, no reference, no
  // conclusion). The same model and the same numbers as the pages. Dark, as the band of the first page; the logo of the federation and
  // a frame of the video are put in by Kinovea when it renders them ({{LOGO}}, {{FRAME}}: the data of the two images).

  /** The colours of the slides, on the dark of the band: the race, the PB, the reference; better (blue) and worse (orange). */
  const K = {
    race: '#47A3FF', pb: '#9AA7B8', ref: '#E9EEF5', grid: 'rgba(255,255,255,0.10)', axis: 'rgba(255,255,255,0.30)', text: '#FFFFFF',
    soft: '#C9D6E3', dim: '#8CA0B6', gain: '#4C8DFF', loss: '#FF9A4D', accent: '#5CC8FF', teal: '#5FE3C9', cyan: '#00C8FF', bg: '#0E1D33',
    phase: { start: '#4F86E8', swim: '#F08A3E', turn: '#24B3A1', exchange: '#8DB7F2', finish: '#A07CDB' },
    phaseName: tr({ start: 'Εκκίνηση', swim: 'Κολύμβηση', turn: 'Στροφές', exchange: 'Αλλαγές', finish: 'Τερματισμός' })
  };
  const dashK = d => d === 'dash' ? '16 10' : d === 'dot' ? '2 9' : '';

  /**
   * A line chart on the dark (the slides): one y axis, the categories on x, up to three series (the race solid, the PB dashed, the
   * reference dotted), the value of each at its end, a reference line (the mean). fs: the size of the type.
   */
  function slLine(o) {
    const fs = o.fs || 24, padL = fs * 3.6, padR = o.end === false ? fs * 1.2 : fs * 4.4, padT = fs * 1.2, padB = fs * 2.3;
    const iw = o.w - padL - padR, ih = o.h - padT - padB;
    const vals = [];
    o.series.forEach(s => s.values.forEach(v => { if (ok(v)) vals.push(v); }));
    if (o.ref && ok(o.ref.value)) vals.push(o.ref.value);
    if (!vals.length || !o.cats.length) return '';
    const mn = Math.min.apply(null, vals), mx = Math.max.apply(null, vals);
    const pad = (mx - mn) * 0.15 || Math.abs(mx) * 0.04 || 1;
    const tk = niceTicks(mn - pad, mx + pad, o.ticks || 4);
    const n = o.cats.length;
    const X = i => padL + (n === 1 ? iw / 2 : iw * i / (n - 1));
    const Y = v => padT + ih * (1 - (v - tk.lo) / (tk.hi - tk.lo));
    const fmt = o.fmt || (v => F(v));
    let g = '';
    tk.ticks.forEach(t => {
      g += `<line x1="${padL}" x2="${(padL + iw).toFixed(1)}" y1="${Y(t).toFixed(1)}" y2="${Y(t).toFixed(1)}" stroke="${K.grid}" stroke-width="1.5"/>` +
        `<text x="${(padL - fs * 0.5).toFixed(1)}" y="${(Y(t) + fs * 0.33).toFixed(1)}" text-anchor="end" font-size="${(fs * 0.8).toFixed(1)}" fill="${K.dim}">${o.tick ? o.tick(t) : fmt(t)}</text>`;
    });
    const every = o.every || 1;
    o.cats.forEach((c, i) => {
      if (i !== n - 1 && (i % every !== 0 || n - 1 - i < Math.max(1, every * 0.75))) return;
      g += `<text x="${X(i).toFixed(1)}" y="${(padT + ih + fs * 1.45).toFixed(1)}" text-anchor="middle" font-size="${(fs * 0.8).toFixed(1)}" fill="${K.dim}">${esc(c)}</text>`;
    });
    if (o.xTitle) g += `<text x="${(padL + iw).toFixed(1)}" y="${(padT + ih + fs * 2.25).toFixed(1)}" text-anchor="end" font-size="${(fs * 0.7).toFixed(1)}" fill="${K.dim}">${esc(o.xTitle)}</text>`;
    if (o.ref && ok(o.ref.value)) {
      const y = Y(o.ref.value).toFixed(1);
      g += `<line x1="${padL}" x2="${(padL + iw).toFixed(1)}" y1="${y}" y2="${y}" stroke="${K.soft}" stroke-width="2" stroke-dasharray="10 8" opacity="0.7"/>` +
        (o.end === false ? `<text x="${(padL + iw).toFixed(1)}" y="${(Number(y) - fs * 0.45).toFixed(1)}" text-anchor="end" font-size="${(fs * 0.75).toFixed(1)}" fill="${K.soft}">${esc(o.ref.label)} ${fmt(o.ref.value)}</text>`
          : `<text x="${(padL + 6).toFixed(1)}" y="${(Number(y) - fs * 0.45).toFixed(1)}" font-size="${(fs * 0.75).toFixed(1)}" fill="${K.soft}">${esc(o.ref.label)} ${fmt(o.ref.value)}</text>`);
    }
    const ends = [];
    o.series.forEach(s => {
      const w = s.width || 5;
      const pts = s.values.map((v, i) => ok(v) ? [X(i), Y(v)] : null);
      let d = '', pen = false;
      pts.forEach(p => { if (!p) { pen = false; return; } d += (pen ? 'L' : 'M') + p[0].toFixed(1) + ' ' + p[1].toFixed(1); pen = true; });
      if (!d) return;
      g += `<path d="${d}" fill="none" stroke="${s.color}" stroke-width="${w}" stroke-dasharray="${dashK(s.dash)}" stroke-linecap="round" stroke-linejoin="round"/>`;
      if (s.dots !== false && (!o.dotsMax || n <= o.dotsMax)) pts.forEach(p => { if (p) g += `<circle cx="${p[0].toFixed(1)}" cy="${p[1].toFixed(1)}" r="${(w * 1.35).toFixed(1)}" fill="${s.color}" stroke="${K.bg}" stroke-width="3"/>`; });
      let li = -1;
      s.values.forEach((v, i) => { if (ok(v)) li = i; });
      if (li >= 0 && o.end !== false) ends.push({ y: Y(s.values[li]), x: X(li), text: fmt(s.values[li]), color: s.main ? K.text : s.color, bold: !!s.main });
    });
    // The values at the end, apart from each other.
    ends.sort((p, q) => p.y - q.y);
    for (let i = 1; i < ends.length; i++) if (ends[i].y - ends[i - 1].y < fs * 1.05) ends[i].y = ends[i - 1].y + fs * 1.05;
    ends.forEach(e => { g += `<text x="${(e.x + fs * 0.7).toFixed(1)}" y="${(e.y + fs * 0.35).toFixed(1)}" font-size="${(fs * (e.bold ? 0.95 : 0.85)).toFixed(1)}" font-weight="${e.bold ? 800 : 600}" fill="${e.color}">${e.text}</text>`; });
    return `<svg class="slc" viewBox="0 0 ${o.w} ${o.h}" width="${o.w}" height="${o.h}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
  }

  /** The legend of the slides: the race, the PB, the reference, those that are there. */
  function slLegend(I, which) {
    const items = [[_t('Αυτός ο αγώνας'), K.race, ''], I.has.pb && which !== 'race' ? [I.pbName, K.pb, 'dash'] : null, I.has.ref && which !== 'race' ? [I.refName, K.ref, 'dot'] : null].filter(q => q);
    return `<div class="sl-lg">${items.map(([t, col, d]) => `<span><svg width="54" height="14"><line x1="4" x2="50" y1="7" y2="7" stroke="${col}" stroke-width="5" stroke-dasharray="${dashK(d)}" stroke-linecap="round"/></svg>${esc(t)}</span>`).join('')}</div>`;
  }

  /** A chip of the slides (as the chips of the band: blue better, orange worse). */
  const sChip = (x, better, n, suffix) => chip(x, better, n, suffix);

  /** «ΑΡ 1:48.78 +0.42 · Αναφ. 1:45.71 +3.49»: the comparisons that are there, of a value of the race. */
  function slVs(I, va, vb, vc, better, fmt, n) {
    const out = [];
    if (I.has.pb && ok(vb)) out.push(`<span>${esc(I.pbShort)} ${fmt(vb)} ${sChip(va - vb, better, n)}</span>`);
    if (I.has.ref && ok(vc)) out.push(_l`<span>Αναφ. ${fmt(vc)} ${sChip(va - vc, better, n)}</span>`);
    return out.length ? `<div class="sl-vs">${out.join('')}</div>` : '';
  }

  /** The frame of a slide: the strip of colours, the event and the athlete, the logo, the title, the body, the counter. */
  function slFrame(kind, I, title, sub, body, n, N, cls, seconds) {
    // (2.37.0) seconds: how long the slide stays in the video (Kinovea 2.50.0 reads data-seconds; without it 3 s).
    // (2.38.0) key: who the PB and the reference are, at the foot of the slides of the video that compare (not the slide at a glance, a
    // leg of a relay or an exchange: the race's own numbers), in place of the name of the report: two lines, big.
    const key = kind === 'v' && ['gl', 'lgs', 'xsl'].indexOf(cls) < 0 ? cmpKey(I, 'slide') : '';
    return `<section class="sl ${kind}${cls ? ' ' + cls : ''}"${seconds ? ` data-seconds="${seconds}"` : ''}>
      <div class="sl-strip"></div>
      <div class="sl-top"><div class="sl-ev"><b>${esc(I.title)}</b>${I.kind ? ` <span class="sl-cat">${esc(I.kind)}</span>` : ''}<i>·</i>${esc(I.who)}</div><img class="sl-logo" src="{{LOGO}}" alt=""></div>
      ${title ? `<div class="sl-hd"><h1><span class="tmark"></span>${esc(title)}</h1>${sub ? `<p>${sub}</p>` : ''}</div>` : ''}
      <div class="sl-bd">${body}</div>
      <div class="sl-ft${key ? ' k2' : ''}">${key ? `<span class="sl-k">${key}</span>` : `<span>${esc(footText)}</span>`}<span class="sl-n">${n} / ${N}</span></div>
    </section>`;
  }

  /** At most 'max' groups of the 50s (the 50s themselves when they are few): from, to, time, ΔΑΚ (mean), strokes. */
  function slGroups(bl, max) {
    const k = Math.max(1, Math.ceil(bl.length / max));
    const out = [];
    for (let i = 0; i < bl.length; i += k) {
      const part = bl.slice(i, i + k);
      out.push({ from: part[0].from, to: part[part.length - 1].to, time: sum(part, 'time'), dak: avg(part, 'dak'), strokes: sum(part, 'strokes'),
        sr: avg(part, 'sr'), sl: avg(part, 'sl'), vClean: avg(part, 'vClean'), cum: part[part.length - 1].cum, n: part.length });
    }
    return out;
  }

  // ---- 16:9: the pages
  function vOverview(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref;
    const subs = [];
    if (I.has.pb) subs.push(`<span>${esc(I.pbShort)} ${T(b.final)} ${sChip(a.final - b.final, 'lower')}</span>`);
    if (I.has.ref) subs.push(_l`<span>Αναφ. ${T(c.final)} ${sChip(a.final - c.final, 'lower')}</span>`);
    if (!subs.length && ok(a.final)) subs.push(_l`<span>μέση ταχύτητα ${F(I.D * a.k / a.final)} m/s</span>`);
    const head = _l`<div class="ov-top"><span class="kick">ΑΝΑΛΥΣΗ ΑΓΩΝΑ · RACE ANALYSIS</span>${I.round ? `<span class="pill">${esc(upper(I.round))}</span>` : ''}</div>
      <div class="ov-main"><div class="ov-who"><div class="ov-ev">${esc(I.title)}${I.kind ? ` <span>${esc(I.kind)}</span>` : ''}</div><div class="ov-name">${esc(I.who)}</div>
        <div class="ov-meta">${I.meta.map(esc).join(' · ')}</div></div>
        <div class="ov-time"><div class="lab">Τελικός χρόνος</div><div class="big">${T(a.final)}</div><div class="ov-subs">${subs.join('')}</div></div></div>`;
    // The three cards of the first page.
    const dak = a.avg.dak;
    const dakCmp = [[I.pbShort, b.avg.dak], [_t('Αναφ.'), c.avg.dak]].filter(p => ok(p[1])).map(p => `<span>${esc(p[0])} ${F(p[1])} ${sChip(dak - p[1], 'lower')}</span>`).join('');
    const card1 = _l`<div class="hc2 dak"><div class="lab">ΔΑΚ · ο βασικός δείκτης</div><div class="val">${F(dak)}</div><div class="sub">${dakCmp || _t('χεριές + δευτερόλεπτα ανά 10 μ.')}</div></div>`;
    let card2;
    if (I.has.pb) card2 = `<div class="hc2"><div class="lab">${a.final < b.final ? (I.relay ? _t('Νέο ρεκόρ ομάδας') : _t('Νέο ατομικό ρεκόρ')) : _t('Από το ') + esc(I.pbShort)}</div><div class="val">${S(a.final - b.final)}<small> s</small></div><div class="sub">${T(b.final)} → ${T(a.final)}</div></div>`;
    else if (I.has.ref) card2 = _l`<div class="hc2"><div class="lab">Από την αναφορά</div><div class="val">${S(a.final - c.final)}<small> s</small></div><div class="sub">${T(c.final)} → ${T(a.final)}</div></div>`;
    else card2 = _l`<div class="hc2"><div class="lab">Μέση ταχύτητα</div><div class="val">${F(I.D * a.k / a.final)}<small> m/s</small></div><div class="sub">${T(a.final)} στα ${I.D}${I.u}</div></div>`;
    const lv = R.levels || [];
    const weak = lv.filter(l => l.pct > 0.05).sort((p0, q0) => q0.pct - p0.pct)[0];
    const card3 = weak
      ? _l`<div class="hc2 aim"><div class="lab">Η πιο αδύνατη φάση</div><div class="val word">${esc(weak.title)} <b>${P(-weak.pct)}</b></div><div class="sub">${lv.filter(l => l !== weak).map(l => `<span>${esc(low(l.title))} ${P(-l.pct)}</span>`).join('')}</div></div>`
      : _l`<div class="hc2 aim"><div class="lab">Κολύμβηση</div><div class="val">${F(a.avg.vClean)}<small> m/s</small></div><div class="sub"><span>συχνότητα ${F(a.avg.sr, 1)}</span><span>μήκος κύκλου ${F(a.avg.sl)} μ.</span></div></div>`;
    // The race by its 50s (or its parts), with the ΔΑΚ: blue better than the race's own mean, orange worse.
    let strip, stripLab;
    if (a.blocks.length <= 2 && !I.relay) {
      stripLab = _t('Ο αγώνας ανά τμήμα · ο χρόνος και η ταχύτητα');
      strip = a.rows.map(r => `<div class="st"><div class="st-l">${dLab(I.ev, r.prevD)}–${dLab(I.ev, r.d)}</div><div class="st-v">${F(r.seg)}</div><div class="st-d">${F(r.vel)} m/s</div></div>`).join('');
    } else {
      const gs = slGroups(a.blocks, 8), mean = avg(gs, 'dak'), im = x.ev.style === 'im';
      stripLab = _l`Ο αγώνας ανά ${gs[0] && gs[0].n > 1 ? _t('τμήμα') : _t('50άρι')} · χρόνος και ΔΑΚ${im ? '' : _t(' · μπλε καλύτερος, πορτοκαλί χειρότερος από τον μ.ο.')}`;
      strip = gs.map(gp => _l`<div class="st${!im && ok(gp.dak) && ok(mean) ? (gp.dak < mean - 0.05 ? ' g' : gp.dak > mean + 0.05 ? ' l' : '') : ''}"><div class="st-l">${gp.from}–${gp.to}</div><div class="st-v">${T(gp.time)}</div><div class="st-d">ΔΑΚ ${F(gp.dak)}</div></div>`).join('');
    }
    const body = head + `<div class="hc2s">${card1}${card2}${card3}</div><div class="sl-sub2">${stripLab}</div><div class="strip">${strip}</div>`;
    return slFrame('v', I, '', '', body, n, N, 'ov');
  }

  function vPhases(x, I, R, n, N) {
    const lv = R.levels || [];
    const against1 = lv.every(l => l.ref) ? _t('την αναφορά') : lv.every(l => !l.ref) ? _t('το ') + lv[0].name : _t('τη σύγκριση');
    const lo = 85, hi = 105, at = v => Math.max(3, Math.min(100, 100 * (v - lo) / (hi - lo)));
    const bars = `<div class="pb2">${lv.map(l => `<div class="pb2-r"><span class="t">${esc(l.title)}</span><span class="bar"><i class="${l.pct <= 0.05 ? 'up' : ''}" style="width:${at(100 - l.pct).toFixed(1)}%"></i><b style="left:${at(100).toFixed(1)}%"></b></span><span class="v">${P(-l.pct)}${l.pct > 0.05 ? _l`<small>χάνει ${F(l.lost)} s</small>` : ''}</span></div>`).join('')}</div>`;
    const map = raceMap(R.map, true, 'slm', true);
    const body = bars + (map ? _l`<div class="sl-sub2">Πού χάνεται ο χρόνος</div><div class="mapw">${map}</div>` : '');
    return slFrame('v', I, _t('Σύγκριση ανά φάση'), _l`Η ταχύτητα κάθε φάσης απέναντι στ${inEnglish() ? against1 : against1.slice(1)} στην ίδια απόσταση · η λευκή γραμμή: ίδια ταχύτητα`, body, n, N, 'ph');
  }

  function vConclusion(x, I, R, n, N) {
    const a = x.race;
    const cm = ok(x.ref.final) ? { m: x.ref, name: _t('αναφορά'), ref: true } : ok(x.pb.final) ? { m: x.pb, name: I.pbShort, ref: false } : null;
    if (!cm) {
      // Without a PB and a reference: the race against itself (the two halves, the swimming).
      const bl = a.blocks, h = Math.floor(bl.length / 2);
      const h1 = sum(bl.slice(0, h), 'time'), h2 = sum(bl.slice(h), 'time');
      const tiles = [[_t('Τα δύο μισά'), ok(h1) && ok(h2) ? `${T(h1)} · ${T(h2)}` : '–', ok(h2 - h1) ? _l`2ο μισό ${S(h2 - h1)} s` : ''],
        [_t('Κολύμβηση'), `${F(a.avg.vClean)}<small> m/s</small>`, _l`συχνότητα ${F(a.avg.sr, 1)} · μήκος κύκλου ${F(a.avg.sl)} μ.`],
        [_t('ΔΑΚ'), F(a.avg.dak), _t('μ.ο. 50άρι')]];
      return slFrame('v', I, _t('Συμπέρασμα'), _t('Χωρίς ΑΡ και αναφορά: ό,τι δείχνει ο ίδιος ο αγώνας'), `<div class="tl3">${tiles.map(([l, v, s]) => `<div class="tl"><div class="lab">${l}</div><div class="val">${v}</div><div class="sub">${s}</div></div>`).join('')}</div>`, n, N, 'cc2');
    }
    const parts = ['start', 'swim', 'turn', 'exchange', 'finish'].map(key => ({ key, title: K.phaseName[key], mine: a.composition[key], theirs: cm.m.composition[key] }))
      .filter(p0 => ok(p0.mine) && p0.mine > 0);
    parts.forEach(p0 => { p0.gap = p0.mine - p0.theirs; p0.pct = ok(p0.gap) ? 100 * p0.gap / p0.mine : NaN; });
    const compared = parts.filter(p0 => ok(p0.gap));
    const total = a.final - cm.m.final;
    const behind = compared.filter(p0 => p0.gap > 0.005), behindSum = behind.reduce((s0, p0) => s0 + p0.gap, 0);
    const share = behindSum > 0 ? `<div class="share2">${behind.map(p0 => { const pc = 100 * p0.gap / behindSum; return `<i style="width:${pc.toFixed(1)}%;background:${K.phase[p0.key]}">${pc >= 16 ? esc(p0.title) + ' ' + Math.round(pc) + '%' : pc >= 6 ? Math.round(pc) + '%' : ''}</i>`; }).join('')}</div>` : '';
    const lines = [];
    if (I.has.ref) lines.push(_l`από την αναφορά <b>${S(a.final - x.ref.final)} s</b> (${T(x.ref.final)})`);
    if (I.has.pb) lines.push(_l`από ${I.relay ? _t('το ρεκόρ της ομάδας') : _t('το ΑΡ')} <b>${S(a.final - x.pb.final)} s</b> (${T(x.pb.final)})`);
    const top = `<div class="cc2-top"><div class="big">${S(total)}<small> s</small></div><div class="txt"><b>${T(a.final)}</b><br>${lines.join('<br>')}</div></div>`;
    const tiles = `<div class="parts">${parts.map(p0 => `<div class="part"><div class="lab"><i style="background:${K.phase[p0.key]}"></i>${esc(p0.title)}</div><div class="val ${ok(p0.gap) && p0.gap > 0.005 ? 'l' : 'g'}">${ok(p0.gap) ? S(p0.gap) + '<small> s</small>' : '–'}</div><div class="sub">${T(p0.mine)} · ${cm.ref ? _t('αναφ.') : esc(cm.name)} ${T(p0.theirs)}</div></div>`).join('')}</div>`;
    const topPart = compared.filter(p0 => p0.gap > 0.05).sort((p0, q0) => q0.gap - p0.gap)[0];
    const IN = { start: _t('στην εκκίνηση'), swim: _t('στην κολύμβηση'), turn: _t('στις στροφές'), exchange: _t('στις αλλαγές'), finish: _t('στον τερματισμό') };
    const closing = topPart && total > 0.05 ? _l`Από τη διαφορά των ${F(total)} s, τα ${F(topPart.gap)} s (${Math.round(100 * topPart.gap / total)}%) είναι ${IN[topPart.key]}.` : '';
    const body = top + (share ? _l`<div class="sl-sub2">Το μερίδιο κάθε φάσης στον χρόνο που χάνεται</div>${share}` : '') + tiles + (closing ? `<div class="closing">${closing}</div>` : '');
    return slFrame('v', I, _t('Συμπέρασμα'), _l`Πού βρίσκεται η διαφορά από ${cm.ref ? _t('την αναφορά') : _t('το ') + esc(cm.name)}: εκκίνηση, κολύμβηση, στροφές, τερματισμός μαζί είναι όλος ο αγώνας`, body, n, N, 'cc2');
  }

  /** The ΔΑΚ of the 50s as bars (its two parts: the strokes and the seconds per 10 m), the means of the PB and the reference as lines. */
  function slDakBars(x, I, w, h, fs, withCmp) {
    const a = x.race, gs = slGroups(a.blocks, 8);
    const parts = a.blocks.length === gs.length;
    const vals = gs.map(gp => gp.dak).filter(ok);
    const lines = withCmp ? [[I.pbShort, x.pb.avg.dak, K.pb, 'dash'], [_t('Αναφ.'), x.ref.avg.dak, K.ref, 'dot']].filter(q => ok(q[1])) : [];
    if (!vals.length) return '';
    const top = Math.max.apply(null, vals.concat(lines.map(q => q[1])));
    const tk = niceTicks(0, top * 1.12, 4);
    const padL = fs * 2.4, padR = lines.length ? fs * 5.2 : fs, padT = fs * 1.6, padB = fs * 2.2, iw = w - padL - padR, ih = h - padT - padB;
    const Y = v => padT + ih * (1 - v / tk.hi);
    const bw = Math.min(fs * 5, iw / gs.length * 0.58), X = i => padL + iw * (i + 0.5) / gs.length;
    let g = '';
    tk.ticks.forEach(t => { g += `<line x1="${padL}" x2="${padL + iw}" y1="${Y(t).toFixed(1)}" y2="${Y(t).toFixed(1)}" stroke="${K.grid}" stroke-width="1.5"/><text x="${padL - fs * 0.5}" y="${(Y(t) + fs * 0.33).toFixed(1)}" text-anchor="end" font-size="${fs * 0.8}" fill="${K.dim}">${t}</text>`; });
    const mean = avg(gs, 'dak');
    gs.forEach((gp, i) => {
      if (!ok(gp.dak)) return;
      const x0 = X(i) - bw / 2;
      const bk = parts ? a.blocks[i] : null;
      if (bk && ok(bk.dakStrokes) && ok(bk.dakTime)) {
        const yS = Y(bk.dakStrokes), yT = Y(bk.dakStrokes + bk.dakTime);
        g += `<rect x="${x0.toFixed(1)}" y="${yS.toFixed(1)}" width="${bw.toFixed(1)}" height="${(Y(0) - yS).toFixed(1)}" fill="#2F6FD8"/>`;
        g += `<rect x="${x0.toFixed(1)}" y="${yT.toFixed(1)}" width="${bw.toFixed(1)}" height="${(yS - yT - 3).toFixed(1)}" rx="6" fill="#F08A3E"/>`;
        g += `<text x="${X(i).toFixed(1)}" y="${((yS + Y(0)) / 2 + fs * 0.3).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.75}" fill="#FFFFFF" font-weight="700">${F(bk.dakStrokes)}</text>`;
        g += `<text x="${X(i).toFixed(1)}" y="${((yT + yS) / 2 + fs * 0.3).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.75}" fill="#0B111A" font-weight="700">${F(bk.dakTime)}</text>`;
      } else {
        g += `<rect x="${x0.toFixed(1)}" y="${Y(gp.dak).toFixed(1)}" width="${bw.toFixed(1)}" height="${(Y(0) - Y(gp.dak)).toFixed(1)}" rx="6" fill="#F08A3E"/>`;
      }
      const col = x.ev.style === 'im' || !ok(mean) ? K.text : gp.dak < mean - 0.05 ? K.accent : gp.dak > mean + 0.05 ? K.loss : K.text;
      g += `<text x="${X(i).toFixed(1)}" y="${(Y(gp.dak) - fs * 0.45).toFixed(1)}" text-anchor="middle" font-size="${fs * 1.15}" font-weight="800" fill="${col}">${F(gp.dak)}</text>`;
      g += `<text x="${X(i).toFixed(1)}" y="${(Y(0) + fs * 1.4).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.8}" fill="${K.dim}">${gp.from}–${gp.to}</text>`;
    });
    const labs = lines.map(([name, v, col]) => ({ y: Y(v), name, v, col })).sort((p0, q0) => p0.y - q0.y);
    for (let i = 1; i < labs.length; i++) if (labs[i].y - labs[i - 1].y < fs * 0.95) labs[i].y = labs[i - 1].y + fs * 0.95;
    lines.forEach(([name, v, col, d]) => {
      g += `<line x1="${padL}" x2="${padL + iw}" y1="${Y(v).toFixed(1)}" y2="${Y(v).toFixed(1)}" stroke="${col}" stroke-width="3" stroke-dasharray="${dashK(d)}" stroke-linecap="round"/>`;
    });
    labs.forEach(l => { g += `<text x="${padL + iw + fs * 0.4}" y="${(l.y + fs * 0.33).toFixed(1)}" font-size="${fs * 0.75}" fill="${l.col}">${esc(l.name)} ${F(l.v)}</text>`; });
    g += `<line x1="${padL}" x2="${padL + iw}" y1="${Y(0)}" y2="${Y(0)}" stroke="${K.axis}" stroke-width="2"/>`;
    return `<svg class="slc" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
  }

  function vDak(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref, gs = slGroups(a.blocks, 8).filter(gp => ok(gp.dak));
    const best = gs.length ? gs.reduce((p0, q0) => q0.dak < p0.dak ? q0 : p0) : null, worst = gs.length ? gs.reduce((p0, q0) => q0.dak > p0.dak ? q0 : p0) : null;
    const left = _l`<div class="dk-l"><div class="lab">μ.ο. 50άρι</div><div class="dk-big">${F(a.avg.dak)}</div>${slVs(I, a.avg.dak, b.avg.dak, c.avg.dak, 'lower', v => F(v))}
      ${best && worst && best !== worst ? _l`<div class="dk-bw"><div><span>καλύτερο</span><b>${F(best.dak)}</b><em>${best.from}–${best.to}${I.u}</em></div><div><span>χειρότερο</span><b>${F(worst.dak)}</b><em>${worst.from}–${worst.to}${I.u}</em></div></div>` : ''}
      <div class="dk-key"><span><i style="background:#2F6FD8"></i>χεριές ανά 10 μ.</span><span><i style="background:#F08A3E"></i>δευτερόλεπτα ανά 10 μ.</span></div></div>`;
    const body = `<div class="dk">${left}<div class="dk-r">${slDakBars(x, I, 1160, 640, 30, true)}</div></div>`;
    return slFrame('v', I, _t('ΔΑΚ · ο βασικός δείκτης'), _t('Χεριές + δευτερόλεπτα ανά 10 μ. κάθε 50άρι, από τα 15 μ. ως τον τοίχο · όσο μικρότερος, τόσο καλύτερα'), body, n, N, 'dkp');
  }

  function vComposition(x, I, R, n, N) {
    const keys = ['start', 'swim', 'turn', 'exchange', 'finish'];
    const rows = [[_t('Αυτός ο αγώνας'), x.race], I.has.pb ? [I.pbName, x.pb] : null, I.has.ref ? [I.refName, x.ref] : null].filter(q => q && keys.some(k0 => ok(q[1].composition[k0]) && q[1].composition[k0] > 0));
    const span = Math.max.apply(null, rows.map(([, m]) => keys.reduce((s0, k0) => s0 + (ok(m.composition[k0]) ? m.composition[k0] : 0), 0)));
    const bars = rows.map(([name, m], i) => {
      const segs = keys.filter(k0 => ok(m.composition[k0]) && m.composition[k0] > 0).map(k0 => {
        const t = m.composition[k0], wpc = 100 * t / span;
        return `<i style="width:${wpc.toFixed(2)}%;background:${K.phase[k0]}">${wpc >= 14 ? `<span>${esc(K.phaseName[k0])}</span><b>${T(t)}</b>` : wpc >= 7 ? `<b>${T(t)}</b>` : ''}</i>`;
      }).join('');
      return `<div class="cp-r${i === 0 ? ' main' : ''}"><div class="cp-n">${esc(name)}</div><div class="cp-b">${segs}</div><div class="cp-t">${T(m.final)}</div></div>`;
    }).join('');
    const legend = `<div class="cp-lg">${keys.filter(k0 => ok(x.race.composition[k0]) && x.race.composition[k0] > 0).map(k0 => `<span><i style="background:${K.phase[k0]}"></i>${esc(K.phaseName[k0])}${k0 === 'start' || k0 === 'finish' ? ' ' + T(x.race.composition[k0]) : ''}</span>`).join('')}</div>`;
    // Where time was won and lost, phase by phase, as on the page: against the PB (the reference beside it), else the reference.
    const pb = phaseBase(I);
    let div = '';
    const gs = pb ? groups(x) : [];
    if (pb && gs.length <= 16) {
      const items = gs.map(g0 => ({ label: g0.label, v: g0.a - g0[pb.key], o: pb.other ? g0.a - g0[pb.other] : NaN }));
      const w = 1728, h = 300, fs = 24, top = fs * 1.5, bottom = fs * 3.1, ih = h - top - bottom;
      const m0 = Math.max.apply(null, items.map(it => ok(it.v) ? Math.abs(it.v) : 0).concat([0.05]));
      const zero = top + ih / 2, Yh = v => ih / 2 * Math.min(1, Math.abs(v) / m0);
      const cw = w / items.length, bw = Math.min(fs * 3.2, cw * 0.5);
      let g = `<line x1="0" x2="${w}" y1="${zero}" y2="${zero}" stroke="${K.axis}" stroke-width="2"/>`;
      items.forEach((it, i) => {
        const cx = cw * (i + 0.5);
        if (ok(it.v)) {
          const hh = Math.max(3, Yh(it.v)), up = it.v > 0;
          g += `<rect x="${(cx - bw / 2).toFixed(1)}" y="${(up ? zero - hh : zero).toFixed(1)}" width="${bw.toFixed(1)}" height="${hh.toFixed(1)}" rx="5" fill="${up ? '#F08A3E' : '#4C8DFF'}"/>`;
          g += `<text x="${cx.toFixed(1)}" y="${(up ? zero - hh - fs * 0.45 : zero + hh + fs * 1.05).toFixed(1)}" text-anchor="middle" font-size="${fs}" font-weight="800" fill="${up ? K.loss : K.accent}">${S(it.v)}</text>`;
        }
        const sp = it.label.indexOf(' ');
        const l1 = sp > 0 ? it.label.slice(0, sp) : it.label, l2 = sp > 0 ? it.label.slice(sp + 1) : '';
        g += `<text x="${cx.toFixed(1)}" y="${(h - bottom + fs * 1.5).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.85}" font-weight="700" fill="${K.soft}">${esc(l1)}</text>`;
        if (l2) g += `<text x="${cx.toFixed(1)}" y="${(h - bottom + fs * 2.6).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.8}" fill="${K.dim}">${esc(l2)}</text>`;
      });
      div = _l`<div class="sl-sub2">Πού κερδήθηκε και πού χάθηκε χρόνος · από ${pb.key === 'pb' ? _t('το ') + esc(I.pbShort) : _t('την αναφορά')} (μπλε κέρδος, πορτοκαλί απώλεια)</div>` +
        `<svg class="slc" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
    }
    return slFrame('v', I, _t('Σύνθεση του χρόνου'), _m(I.ev)`Εκκίνηση 0–15${I.u}, καθαρή κολύμβηση, στροφές −5/+15${I.u}, τερματισμός (τελευταία 5${I.u})`, bars + legend + div, n, N, 'cp');
  }

  function vSpeed(x, I, R, n, N) {
    const a = x.race, cats = a.rows.map(r => dLab(I.ev, r.d));
    const s3 = [{ values: a.rows.map(r => r.vel), color: K.race, main: true }];
    if (I.has.pb) s3.push({ values: x.pb.rows.map(r => r.vel), color: K.pb, dash: 'dash', width: 4 });
    if (I.has.ref) s3.push({ values: x.ref.rows.map(r => r.vel), color: K.ref, dash: 'dot', width: 4 });
    const chart = slLine({ w: 1728, h: 600, fs: 28, cats, series: s3, xTitle: _t('απόσταση (') + I.uu.trim() + ')', every: cats.length > 14 ? 2 : 1 });
    return slFrame('v', I, _t('Ταχύτητα ανά τμήμα'), _t('Η μέση ταχύτητα κάθε τμήματος (m/s), από την εκκίνηση ως τον τερματισμό'), chart + slLegend(I), n, N, 'sp');
  }

  function vPace(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref, bl = a.blocks, cats = bl.map(bk => String(bk.to));
    const mean = avg(bl.slice(1), 'time');
    const s3 = [{ values: bl.map(bk => bk.time), color: K.race, main: true }];
    if (I.has.pb) s3.push({ values: b.blocks.map(bk => bk.time), color: K.pb, dash: 'dash', width: 4 });
    if (I.has.ref) s3.push({ values: c.blocks.map(bk => bk.time), color: K.ref, dash: 'dot', width: 4 });
    const chart = slLine({ w: 1120, h: 640, fs: 28, cats, series: s3, fmt: v => T(v), tick: v => T(v), xTitle: _t('50άρι (') + I.uu.trim() + ')', every: Math.max(1, Math.ceil(bl.length / 10)), dotsMax: 24,
      ref: I.im || I.relay || !ok(mean) ? null : { value: mean, label: _t('μ.ο.') } });
    let tiles = '';
    if (!I.im && !I.relay) {
      const pc = paceOf(bl), h1 = pc.h1, h2 = pc.h2, type = pc.type;
      const timed = bl.slice(1).filter(bk => ok(bk.time));
      const sd = Math.sqrt(avg(timed, bk => (bk.time - mean) * (bk.time - mean)));
      const fast = timed.length ? timed.reduce((p0, q0) => q0.time < p0.time ? q0 : p0) : null, slow = timed.length ? timed.reduce((p0, q0) => q0.time > p0.time ? q0 : p0) : null;
      const last2 = sum(bl.slice(-2), 'time');
      tiles = [[_t('Ρυθμός αγώνα'), type, ok(h2 - h1) ? _l`2ο μισό ${S(h2 - h1)} s` : ''], [_t('Διακύμανση 50άρι'), ok(sd / mean) ? (100 * sd / mean).toFixed(1) + '<small> %</small>' : '–', _l`τυπική απόκλιση ${F(sd)} s`],
        fast ? [_t('Πιο γρήγορο / αργό'), `${T(fast.time)}<small> / </small>${T(slow.time)}`, _l`στα ${fast.to} και ${slow.to}${I.u}`] : null,
        [_t('Τελευταίο 100άρι'), T(last2) + '<small> s</small>', slVs(I, last2, sum(b.blocks.slice(-2), 'time'), sum(c.blocks.slice(-2), 'time'), 'lower', v => T(v))]]
        .filter(q => q).map(([l, v, s]) => `<div class="tl"><div class="lab">${l}</div><div class="val">${v}</div><div class="sub">${s}</div></div>`).join('');
    }
    const body = `<div class="pc"><div class="pc-l">${chart}${slLegend(I)}</div><div class="pc-r">${tiles}</div></div>`;
    return slFrame('v', I, _t('Ρυθμός αγώνα'), _t('Ο χρόνος κάθε 50άρι') + (I.im || I.relay ? '' : _t(' · η διακεκομμένη: ο μέσος όρος από το 2ο 50άρι')), body, n, N, 'pcp');
  }

  /** The clean swimming of the segments (the rows with a rate): the speed, the rate and the cycle length of the race, the PB, the reference. */
  function slSwimRows(m) { return m.rows.filter(r => ok(r.sr)); }

  function vStrokes(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref;
    const rowsA = slSwimRows(a);
    const cats = rowsA.map(r => dLab(I.ev, r.d));
    const pick = (m, f) => { const by = {}; slSwimRows(m).forEach(r => { by[r.d] = f(r); }); return rowsA.map(r => ok(by[r.d]) ? by[r.d] : NaN); };
    const panel = (title, unit, f, va, vb, vc, better, nd) => {
      const s3 = [{ values: rowsA.map(f), color: K.race, main: true, width: 4 }];
      if (I.has.pb) s3.push({ values: pick(b, f), color: K.pb, dash: 'dash', width: 3, dots: false });
      if (I.has.ref) s3.push({ values: pick(c, f), color: K.ref, dash: 'dot', width: 3, dots: false });
      return `<div class="sk"><div class="lab">${esc(title)}</div><div class="val">${F(va, nd)}<small> ${unit}</small></div>${slVs(I, va, vb, vc, better, v => F(v, nd), nd)}
        ${slLine({ w: 540, h: 420, fs: 22, cats, series: s3, fmt: v => F(v, nd), end: false, every: Math.max(1, Math.ceil(cats.length / 6)) })}</div>`;
    };
    const body = `<div class="sks">${panel(_t('Ταχύτητα κολύμβησης'), 'm/s', r => r.vel, a.avg.vClean, b.avg.vClean, c.avg.vClean, 'higher', 2)}
      ${panel(_t('Συχνότητα'), _t('κύκλ./λ.'), r => r.sr, a.avg.sr, b.avg.sr, c.avg.sr, 'none', 1)}
      ${panel(_t('Μήκος κύκλου'), _t('μ.'), r => r.sl, a.avg.sl, b.avg.sl, c.avg.sl, 'higher', 2)}</div>` + slLegend(I);
    return slFrame('v', I, _t('Χεριές'), _t('Η καθαρή κολύμβηση: 15 μ. μετά τον τοίχο ως 5 μ. πριν τον επόμενο · ταχύτητα = συχνότητα × μήκος κύκλου'), body, n, N, 'skp');
  }

  function slStartTrack(s, I, w, fs, first) {
    // (2.33.0) first: the name of its first moment (the block; the exchange of a leg of a relay).
    const f0 = first || (s && s.style === 'bk' ? 'Ώθηση' : 'Βατήρας');
    // (2.36.0) M: the place of the «15» (16.4 yd in a pool in yards with mark15).
    const M = MK(I.ev);
    const h = fs * 7.4, x0 = fs * 1.2, x1 = w - fs * 1.6, Xd = d => x0 + (x1 - x0) * d / M, yT = fs * 3.3, th = fs * 1.5;
    const ev = [{ d: 0, t: s.block, name: f0 }, ok(s.entryDist) ? { d: s.entryDist, t: s.entryT, name: 'Είσοδος' } : null,
      ok(s.bd) ? { d: s.bd, t: s.bt, name: 'Έξοδος' } : null, { d: M, t: s.t15, name: dLab(I.ev, 15) + I.u }].filter(q => q);
    let g = `<rect x="${x0}" y="${yT}" width="${x1 - x0}" height="${th}" rx="${th / 2}" fill="rgba(255,255,255,0.08)"/>`;
    // (2.33.0) The name of a stretch from its two ends: without the entry the stretch to the breakout is the flight and the under water
    // together (a leg of a relay whose entry is not marked), not the flight alone.
    const nameOf = (A, B) => A.name === f0 ? (B.name === 'Είσοδος' ? 'Πτήση' : B.name === 'Έξοδος' ? 'Πτήση + υποβρύχια' : fix15(I.ev, _t('Ως τα 15')) + I.u)
      : A.name === 'Είσοδος' ? (B.name === 'Έξοδος' ? 'Υποβρύχια φάση' : 'Υποβρύχια + κολύμβηση') : 'Κολύμβηση';
    const shortOf = { 'Πτήση + υποβρύχια': 'Πτ. + υποβρ.', 'Υποβρύχια + κολύμβηση': 'Υποβρ. + κολ.' };
    const cols = { 'Πτήση': '#5A8EDC', 'Υποβρύχια φάση': '#2BB3A0', 'Κολύμβηση': '#F08A3E', 'Πτήση + υποβρύχια': '#4AA2C8', 'Υποβρύχια + κολύμβηση': '#9AA27A' };
    const vel = { 'Πτήση': s.sigEntryVel, 'Υποβρύχια φάση': s.entryBoVel, 'Κολύμβηση': s.bo15Vel }, vs = [];
    for (let i = 0; i < ev.length - 1; i++) {
      const A = ev[i], B = ev[i + 1], nm = nameOf(A, B), xa = Xd(A.d), xb = Xd(B.d);
      g += `<rect x="${(xa + 3).toFixed(1)}" y="${yT}" width="${Math.max(2, xb - xa - 6).toFixed(1)}" height="${th}" rx="${th / 2}" fill="${cols[nm] || '#5A8EDC'}"/>`;
      const label = nm === 'Υποβρύχια φάση' && ok(s.kicks) ? _l`${_t(nm)} · ${s.kicks} δελφ.` : _t(nm);
      if (xb - xa > fs * 4) g += `<text x="${((xa + xb) / 2).toFixed(1)}" y="${(yT + th * 0.5 + fs * 0.33).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.8}" font-weight="800" fill="#0B111A">${esc(xb - xa > fs * 9 ? label : _t(shortOf[nm] || nm.split(' ')[0]))}</text>`;
      if (ok(vel[nm])) vs.push({ x: (xa + xb) / 2, v: vel[nm] });
    }
    // (2.35.0) The speeds under the stretches and the moments over them side by side (spreadLabels).
    const vAt = spreadLabels(vs.map(q => ({ x: q.x, anchor: 'middle', w: textW(F(q.v), fs * 0.95, 1.08) + textW(' m/s', fs * 0.7) })), 0, w, fs * 0.6);
    vs.forEach((q, i) => { g += `<text x="${vAt[i].x.toFixed(1)}" y="${(yT + th + fs * 1.75).toFixed(1)}" text-anchor="${vAt[i].anchor}" font-size="${fs * 0.95}" font-weight="800" fill="#FFFFFF">${F(q.v)} <tspan font-size="${fs * 0.7}" font-weight="600" fill="${K.dim}">m/s</tspan></text>`; });
    const valOf = e => F(e.t) + ' s' + (e.d > 0 && e.d < M ? ' · ' + F(e.d) + I.u : '');
    const at = spreadLabels(ev.map((e, i) => ({ x: Xd(e.d), anchor: i === 0 ? 'start' : i === ev.length - 1 ? 'end' : 'middle',
      w: Math.max(textW(upper(_t(e.name)), fs * 0.8, 1.04), textW(valOf(e), fs * 1.05, 1.08)) })), 0, w, fs * 0.6);
    ev.forEach((e, i) => {
      const xx = Xd(e.d), tx = at[i].x, anchor = at[i].anchor;
      g += `<line x1="${xx.toFixed(1)}" x2="${xx.toFixed(1)}" y1="${yT - fs * 0.5}" y2="${yT + th + fs * 0.5}" stroke="#FFFFFF" stroke-width="3"/>`;
      g += `<text x="${tx.toFixed(1)}" y="${(yT - fs * 1.75).toFixed(1)}" text-anchor="${anchor}" font-size="${fs * 0.8}" fill="${K.dim}" font-weight="700">${esc(upper(_t(e.name)))}</text>`;
      g += `<text x="${tx.toFixed(1)}" y="${(yT - fs * 0.6).toFixed(1)}" text-anchor="${anchor}" font-size="${fs * 1.05}" fill="#FFFFFF" font-weight="800">${F(e.t)} s${e.d > 0 && e.d < M ? ` <tspan fill="${K.cyan}">· ${F(e.d)}${I.u}</tspan>` : ''}</text>`;
    });
    return `<svg class="slc" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
  }

  function vStart(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref, s = a.start, f = a.finish;
    const t = (lab, v, unit, vb, vc, better, nd) => `<div class="tl"><div class="lab">${lab}</div><div class="val">${F(v, nd)}<small> ${unit}</small></div>${slVs(I, v, vb, vc, better, q => F(q, nd), nd)}</div>`;
    const startTiles = [ok(s.block) ? t(blockName(s), s.block, 's', b.start.block, c.start.block, 'lower') : '',
      ok(s.entryDist) ? t(_t('Είσοδος'), s.entryDist, _t('μ.'), b.start.entryDist, c.start.entryDist, 'higher') : '',
      ok(s.kicks) ? _l`<div class="tl"><div class="lab">Δελφινισμοί</div><div class="val">${F(s.kicks, 0)}</div>${slVs(I, s.kicks, b.start.kicks, c.start.kicks, 'none', q => F(q, 0), 0)}</div>` : '',
      ok(s.bd) ? t(_t('Έξοδος'), s.bd, _t('μ.'), b.start.bd, c.start.bd, 'higher') : '',
      t(dLab(I.ev, 15) + I.u, s.t15, 's', b.start.t15, c.start.t15, 'lower')].join('');
    const finTiles = [t(_t('Τελευταία 5') + I.u, f.last5, 's', b.finish.last5, c.finish.last5, 'lower'),
      ok(f.lastGap) ? t(_t('Τελ. χεριά → επαφή'), f.lastGap, 's', b.finish.lastGap, c.finish.lastGap, 'lower') : '',
      ok(f.vLast5) ? t(_t('Ταχύτητα τελ. 5') + I.u, f.vLast5, 'm/s', b.finish.vLast5, c.finish.vLast5, 'higher') : '',
      ok(f.lastXt) ? t(_l`Τελευταία ${f.lastX}${I.u}`, f.lastXt, 's', b.finish.lastXt, c.finish.lastXt, 'lower') : ''].join('');
    const body = _l`<div class="trk">${slStartTrack(s, I, 1728, 28)}</div><div class="tl5">${startTiles}</div><div class="sl-sub2">Τερματισμός</div><div class="tl4">${finTiles}</div>`;
    return slFrame('v', I, _t('Εκκίνηση και τερματισμός'), _m(I.ev)`Από το σήμα ως τα 15${I.u}: οι χρόνοι από το σήμα, οι αποστάσεις από τον τοίχο`, body, n, N, 'stp');
  }

  function vTurns(x, I, R, n, N) {
    const a = x.race, tA = realTurns(a), tB = realTurns(x.pb), tC = realTurns(x.ref);
    const mean = avg(tA, 'inOut');
    const foot = _l`<div class="tr-m"><span>Μέσος όρος <b>${F(mean)} s</b></span>${slVs(I, mean, avg(tB, 'inOut'), avg(tC, 'inOut'), 'lower', v => F(v))}</div>`;
    const title = _l`Στροφές (${tA.length})`, sub = _m(I.ev)`Από 5${I.u} πριν ως 15${I.u} μετά τον τοίχο: η άφιξη, η στροφή και η έξοδος`;
    if (tA.length > 3) {
      // Many turns: each one in the race (the −5/+15), as the chart of the page, and the numbers of all of them.
      const cats = tA.map(t => String(t.wall));
      const s3 = [{ values: tA.map(t => t.inOut), color: K.race, main: true }];
      if (I.has.pb) s3.push({ values: tA.map((t, i) => tB[i] ? tB[i].inOut : NaN), color: K.pb, dash: 'dash', width: 4, dots: false });
      if (I.has.ref) s3.push({ values: tA.map((t, i) => tC[i] ? tC[i].inOut : NaN), color: K.ref, dash: 'dot', width: 4, dots: false });
      const chart = slLine({ w: 1180, h: 560, fs: 26, cats, series: s3, xTitle: _t('τοίχος (') + I.uu.trim() + ')', every: Math.max(1, Math.ceil(cats.length / 10)), ticks: 4, dotsMax: 24 });
      const timed = tA.filter(t => ok(t.inOut));
      const best = timed.length ? timed.reduce((p0, q0) => q0.inOut < p0.inOut ? q0 : p0) : null, worst = timed.length ? timed.reduce((p0, q0) => q0.inOut > p0.inOut ? q0 : p0) : null;
      const tiles = [[_t('Μέσος όρος'), `${F(mean)}<small> s</small>`, slVs(I, mean, avg(tB, 'inOut'), avg(tC, 'inOut'), 'lower', v => F(v))],
        best ? [_t('Η καλύτερη'), `${F(best.inOut)}<small> s</small>`, _l`στα ${best.wall}${I.u}`] : null, worst ? [_t('Η πιο αργή'), `${F(worst.inOut)}<small> s</small>`, _l`στα ${worst.wall}${I.u}`] : null,
        [_t('Έξοδος · δελφινισμοί'), `${F(avg(tA, 'bd'))}<small>${I.u}</small> · ${F(avg(tA, 'kicks'), 1)}`, _t('μέσοι όροι')]].filter(q => q)
        .map(([l, v, s0]) => `<div class="tl"><div class="lab">${l}</div><div class="val">${v}</div><div class="sub">${s0}</div></div>`).join('');
      return slFrame('v', I, title, sub, `<div class="pc"><div class="pc-l">${chart}${slLegend(I)}</div><div class="pc-r">${tiles}</div></div>`, n, N, 'pcp');
    }
    const max = Math.max.apply(null, tA.map(t => ok(t.in5) && ok(t.out15) ? t.in5 + t.out15 : ok(t.inOut) ? t.inOut : 0).concat([1]));
    const row = (t, i) => {
      const cmp = slVs(I, t.inOut, tB[i] ? tB[i].inOut : NaN, tC[i] ? tC[i].inOut : NaN, 'lower', v => F(v));
      const w5 = ok(t.in5) ? 100 * t.in5 / max : 0, w15 = ok(t.out15) ? 100 * t.out15 / max : 0;
      return `<div class="tr"><div class="tr-w">${t.wall}<small>${I.u}</small></div>
        <div class="tr-b"><i class="in" style="width:${w5.toFixed(1)}%">${F(t.in5)}</i><i class="out" style="width:${w15.toFixed(1)}%">${F(t.out15)}</i></div>
        <div class="tr-t"><div>${F(t.inOut)}<small> s</small></div>${cmp}</div>
        <div class="tr-x"><span>${ok(t.bd) ? F(t.bd) + '<small>' + I.u + '</small>' : '–'}</span><span>${ok(t.kicks) ? F(t.kicks, 0) : '–'}</span><span>${ok(t.uw) ? F(t.uw) + '<small> s</small>' : '–'}</span></div></div>`;
    };
    const head = _m(I.ev)`<div class="tr h"><div>τοίχος</div><div class="tr-hb"><span><i class="in"></i>−5 → τοίχος</span><span><i class="out"></i>τοίχος → +15</span></div><div>−5 / +15</div><div class="tr-x"><span>έξοδος</span><span>δελφ.</span><span>υποβρύχια</span></div></div>`;
    return slFrame('v', I, title, sub, `<div class="trs${tA.length > 3 ? ' c4' : ''}">${head}${tA.map(row).join('')}</div>` + foot, n, N, 'trp');
  }

  function vSplits(x, I, R, n, N) {
    const a = x.race, D = I.D, step = D <= 400 ? 50 : D <= 800 ? 100 : 200;
    const rows = [];
    for (let s0 = 0; s0 < D; s0 += step) {
      const e = Math.min(D, s0 + step), split = tOf(a, e) - tOf(a, s0);
      const halves = step === 50 ? [tOf(a, s0 + 25) - tOf(a, s0), tOf(a, e) - tOf(a, s0 + 25)] : [];
      const bls = a.blocks.filter(bk => bk.from >= s0 - 1e-9 && bk.to <= e + 1e-9);
      rows.push({ s0, e, cum: tOf(a, e), split, halves, v: split > 0 ? (e - s0) * a.k / split : NaN, strokes: sum(bls, 'strokes'), dak: avg(bls, 'dak'),
        pb: tOf(x.pb, e) - tOf(x.pb, s0), ref: tOf(x.ref, e) - tOf(x.ref, s0) });
    }
    const size = rows.length <= 4 ? ' xl' : rows.length <= 6 ? '' : ' sm';
    const tbl = _l`<table class="spl${size}"><thead><tr><th>${step}άρι</th><th>Χρόνος</th><th>Ενδιάμεσος</th>${step === 50 ? '<th>25 + 25</th>' : ''}<th>m/s</th><th>Χεριές</th><th>ΔΑΚ</th>${I.has.pb ? _l`<th>Δ ${esc(I.pbShort)}</th>` : ''}${I.has.ref ? _t('<th>Δ Αναφ.</th>') : ''}</tr></thead><tbody>
      ${rows.map(r => `<tr><td class="l">${r.s0}–${r.e}</td><td class="c">${T(r.cum)}</td><td class="b">${T(r.split)}</td>${step === 50 ? `<td>${r.halves.every(ok) ? `${F(r.halves[0])} + ${F(r.halves[1])}` : '–'}</td>` : ''}<td>${F(r.v)}</td><td>${ok(r.strokes) ? F(r.strokes, 0) : '–'}</td><td>${F(r.dak)}</td>${I.has.pb ? `<td>${sChip(r.split - r.pb, 'lower') || '–'}</td>` : ''}${I.has.ref ? `<td>${sChip(r.split - r.ref, 'lower') || '–'}</td>` : ''}</tr>`).join('')}
      </tbody></table>`;
    return slFrame('v', I, _t('Περάσματα'), _l`Ο χρόνος, ο ενδιάμεσος και η ταχύτητα ανά ${step}${I.u}`, tbl, n, N, 'spp');
  }

  function vLegs(x, I, R, n, N) {
    const a = x.race, legs = a.legs || [];
    const cl = I.has.ref && x.ref.legs ? x.ref.legs : I.has.pb && x.pb.legs ? x.pb.legs : null;
    const cname = I.has.ref ? _t('Αναφ.') : esc(I.pbShort);
    const tiles = legs.map((l, i) => _l`<div class="tl"><div class="lab">Σκέλος ${i + 1} · ${esc(STYLE_NAME[l.style] || '')}</div>${(I.swimmers || [])[i] ? `<div class="who">${esc(I.swimmers[i])}</div>` : ''}
      <div class="val">${T(l.split)}</div>${cl && ok(cl[i].split) ? `<div class="sub">${cname} ${T(cl[i].split)} ${sChip(l.split - cl[i].split, 'lower')}</div>` : ''}
      <div class="more"><span><em>${i > 0 ? _t('αλλαγή') : _t('βατήρας')}</em>${i > 0 ? (ok(l.ex) ? F(l.ex) + ' s' : '–') : (ok(l.reaction) ? F(l.reaction) + ' s' : '–')}</span><span><em>ΔΑΚ</em>${F(l.dak)}</span><span><em>κολύμβηση</em>${F(l.vClean)} m/s</span></div></div>`).join('');
    return slFrame('v', I, _t('Τα σκέλη'), _t('Ο χρόνος κάθε σκέλους, η αλλαγή, ο ΔΑΚ και η ταχύτητα της κολύμβησης'), `<div class="tl4 fill">${tiles}</div>`, n, N, 'lgp');
  }

  function vStyles(x, I, R, n, N) {
    const a = x.race, step = I.D / 4;
    const tiles = [0, 1, 2, 3].map(i => {
      const s0 = i * step, e = s0 + step, t = m => tOf(m, e) - tOf(m, s0);
      const bl = a.blocks.filter(bk => bk.from >= s0 - 1e-9 && bk.to <= e + 1e-9);
      return _l`<div class="tl"><div class="lab">${esc(STYLE_NAME[IM_ORDER[i]])} · ${s0}–${e}${I.u}</div><div class="val">${T(t(a))}</div>${slVs(I, t(a), t(x.pb), t(x.ref), 'lower', v => T(v))}
        <div class="more"><span><em>ΔΑΚ</em>${F(avg(bl, 'dak'))}</span><span><em>συχνότητα</em>${F(avg(bl, 'sr'), 1)}</span><span><em>μήκος κύκλου</em>${F(avg(bl, 'sl'))} μ.</span></div></div>`;
    }).join('');
    return slFrame('v', I, _t('Ανά στυλ'), _t('Ο χρόνος, ο ΔΑΚ, η συχνότητα και το μήκος κύκλου κάθε στυλ της μικτής'), `<div class="tl4 fill">${tiles}</div>`, n, N, 'lgp');
  }

  // ---- (2.33.0) a relay as the races of its legs (16:9 and 4:5)
  /** The colours of the zones of an exchange on the dark (as the HUD of Kinovea): not valid, risk, the target, slow, very slow. */
  const EX_DARK = ['#FF545C', '#4D94FF', '#3DEBA0', '#FFBE5C', '#FF8040'];
  /** The time of exchange i (1–3): measured on the video (the analysis), else as Kinovea sent it. */
  const exTimeOf = (x, i) => ok(x.race.legs[i].ex) ? x.race.legs[i].ex : (x.relay && x.relay.exchanges[i - 1] ? x.relay.exchanges[i - 1].ex : NaN);
  /** The dot of a swimmer's colour on the slides. */
  const sDot = i => `<i class="ldot" style="background:${LEG_COLORS[i % 4]}"></i>`;
  /** A zone of the ΔΑΚ as a chip on the dark. */
  const sZone = (z, v) => { const k = zoneOf(z, v); return k >= 0 ? `<span class="szc" style="color:${DAK_COLOR[k]};background:${DAK_COLOR[k]}2E">${DAK_ZONE[k]}</span>` : ''; };
  /** What the time of an exchange says, as a chip on the dark (short: in a tile). */
  const sEx = (t, short) => {
    if (!ok(t)) return '';
    const z = exZone(t);
    const say = !short ? exVerdict(t) : z === 0 ? _t('άκυρη') : z === 1 ? _l`${F(0.10 - t)} κάτω · ρίσκο` : z === 2 ? _t('στη ζώνη') : _l`+${F(t - 0.20)} πάνω`;
    return `<span class="xz z${z}">${say}</span>`;
  };

  /** The dial of the ΔΑΚ on a slide (the ring of the PDF and the video): the value and the zone in its middle. S: its size. */
  function slDial(v, z, values, S, id) {
    const W = Math.round(S * 0.86), H = Math.round(S * 0.6), cx = W / 2, cy = Math.round(S * 0.4);
    const d = dakDial({ S, cx, cy, value: v, zones: z, values, tick: Math.round(S * 0.044), id });
    const zone = d.zone >= 0 ? DAK_ZONE[d.zone] : _t('ΧΩΡΙΣ ΖΩΝΕΣ'), zc = d.zone >= 0 ? d.color : '#8CA0B6';
    const f = q => (S * q).toFixed(1);
    return `<svg class="sdl" viewBox="0 0 ${W} ${H}" width="${W}" height="${H}" xmlns="http://www.w3.org/2000/svg">${d.svg}` +
      _l`<text x="${cx}" y="${f(0.29)}" text-anchor="middle" font-size="${f(0.04)}" font-weight="800" letter-spacing="${f(0.014)}" fill="#7CC8D6">ΔΑΚ</text>` +
      `<text x="${cx}" y="${f(0.45)}" text-anchor="middle" font-size="${f(0.15)}" font-weight="600" fill="#FFFFFF" class="sdv">${ok(v) ? F(v) : '–'}</text>` +
      `<rect x="${(cx - S * 0.14).toFixed(1)}" y="${f(0.485)}" width="${f(0.28)}" height="${f(0.062)}" rx="${f(0.031)}" fill="${zc}" fill-opacity="${d.zone >= 0 ? 0.2 : 0.1}"/>` +
      `<text x="${cx}" y="${f(0.529)}" text-anchor="middle" font-size="${f(0.036)}" font-weight="800" letter-spacing="${f(0.01)}" fill="${zc}">${zone}</text></svg>`;
  }

  /** The scale of the time of an exchange on the dark (as the graphic of the video and the pages): its zones, the target, the time. */
  function slExScale(t, w, fs) {
    const S0 = EX_SCALE, span = S0.to - S0.from, X = v => fs * 0.6 + (w - fs * 1.2) * (Math.max(S0.from, Math.min(S0.to, v)) - S0.from) / span;
    const edges = [S0.from].concat(S0.ends, [S0.to]);
    const y = fs * 1.3, h = fs * 0.62, H = y + h + fs * 1.5;
    let g = edges.slice(0, -1).map((v, k) => `<rect x="${X(v).toFixed(1)}" y="${y}" width="${(X(edges[k + 1]) - X(v)).toFixed(1)}" height="${h}" fill="${EX_DARK[k]}" fill-opacity="0.85"/>`).join('');
    g += `<rect x="${X(0.10).toFixed(1)}" y="${(y - fs * 0.22).toFixed(1)}" width="${(X(0.20) - X(0.10)).toFixed(1)}" height="${(h + fs * 0.44).toFixed(1)}" fill="none" stroke="#FFFFFF" stroke-width="${(fs * 0.1).toFixed(1)}"/>`;
    edges.slice(1).forEach((v, k) => {
      const last = k === edges.length - 2;
      g += `<text x="${X(v).toFixed(1)}" y="${(y + h + fs * 1.15).toFixed(1)}" text-anchor="${last ? 'end' : 'middle'}" font-size="${(fs * 0.78).toFixed(1)}" fill="#8CA0B6" font-weight="700">${v < 0 ? '−' : ''}${F(Math.abs(v))}${last ? ' s' : ''}</text>`;
    });
    if (ok(t)) {
      const mx = X(t).toFixed(1);
      g += `<line x1="${mx}" x2="${mx}" y1="${(y - fs * 0.5).toFixed(1)}" y2="${(y + h + fs * 0.3).toFixed(1)}" stroke="#FFFFFF" stroke-width="${(fs * 0.16).toFixed(1)}" stroke-linecap="round"/>` +
        `<path d="M${(X(t) - fs * 0.36).toFixed(1)},${(y - fs * 0.95).toFixed(1)} L${(X(t) + fs * 0.36).toFixed(1)},${(y - fs * 0.95).toFixed(1)} L${mx},${(y - fs * 0.45).toFixed(1)} Z" fill="#FFFFFF"/>`;
    }
    return `<svg class="slc" viewBox="0 0 ${w} ${H.toFixed(0)}" width="${w}" height="${H.toFixed(0)}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
  }

  /** The team: the event, the time, and the four swimmers with the time of each leg, its exchange and its ΔΑΚ with its zone. */
  function vRelayOverview(x, I, R, n, N) {
    const a = x.race, b = x.pb, c = x.ref;
    const subs = [];
    if (I.has.pb) subs.push(`<span>${esc(I.pbShort)} ${T(b.final)} ${sChip(a.final - b.final, 'lower')}</span>`);
    if (I.has.ref) subs.push(_l`<span>Αναφ. ${T(c.final)} ${sChip(a.final - c.final, 'lower')}</span>`);
    if (!subs.length && ok(a.final)) subs.push(_l`<span>μέση ταχύτητα ${F(I.D * a.k / a.final)} m/s</span>`);
    const head = _l`<div class="ov-top"><span class="kick">ΑΝΑΛΥΣΗ ΑΓΩΝΑ · RACE ANALYSIS</span>${I.round ? `<span class="pill">${esc(upper(I.round))}</span>` : ''}</div>
      <div class="ov-main rlm"><div class="ov-who"><div class="ov-ev">${esc(I.title)}${I.kind ? ` <span>${esc(I.kind)}</span>` : ''}</div><div class="ov-name">${esc(I.who)}</div>
        <div class="ov-meta">${I.meta.map(esc).join(' · ')}</div></div>
        <div class="ov-time"><div class="lab">Τελικός χρόνος</div><div class="big">${T(a.final)}</div><div class="ov-subs">${subs.join('')}</div></div></div>`;
    const tiles = a.legs.map((l, i) => {
      const ex = i > 0 ? exTimeOf(x, i) : NaN;
      return _l`<div class="tl"><div class="lab">${sDot(i)}Σκέλος ${i + 1} · ${esc(STYLE_NAME[l.style])}</div><div class="who">${esc(legName(x, I, i)) || '&nbsp;'}</div>
        <div class="val">${T(l.split)}</div><div class="sub">${i === 0 ? _t('από το σήμα') : _t('από την επαφή')} · σωρευτικός ${T(l.cum)}</div>
        <div class="more"><span><em>${i > 0 ? _t('αλλαγή') : _t('βατήρας')}</em>${i > 0 ? (ok(ex) ? `<b class="xv z${exZone(ex)}">${F(ex)} s</b>` : '–') : (ok(l.reaction) ? F(l.reaction) + ' s' : '–')}</span>
          <span><em>ΔΑΚ</em><b>${F(l.dak)}${sZone(legZonesOf(x, i), l.dak)}</b></span></div></div>`;
    }).join('');
    return slFrame('v', I, '', '', head + `<div class="tl4 fill rlo">${tiles}</div>`, n, N, 'ov rlv');
  }

  /** The numbers of leg i as its own race (both shapes): its time, its start or exchange, the 15, the breakout, its arrival, its 50s. */
  function legParts(x, I, i) {
    const L = legX(x, I, i);
    if (!L) return null;
    const am = L.x.race, IL = L.I, l = x.race.legs[i], s = am.start, first = i === 0;
    const prev = first ? '' : legName(x, I, i - 1);
    const t = (lab, v, unit, sub, cls) => `<div class="tl${cls ? ' ' + cls : ''}"><div class="lab">${lab}</div><div class="val">${v}${unit ? `<small> ${unit}</small>` : ''}</div>${sub ? `<div class="sub">${sub}</div>` : ''}</div>`;
    const ex = first ? NaN : exTimeOf(x, i);
    const tiles = [first ? t(blockName(s), F(s.block), 's', _t('από το σήμα ως τα πόδια')) : t(_t('Αλλαγή'), F(ex), 's', sEx(ex, true)),
      t(dLab(IL.ev, 15) + IL.u, F(s.t15), 's', first ? _t('από το σήμα') : _t('από την επαφή')),
      t(_t('Έξοδος'), ok(s.bd) ? F(s.bd, 1) : '–', ok(s.bd) ? IL.uu.trim() : '', ok(s.kicks) ? _l`${F(s.kicks, 0)} δελφινισμοί` : ''),
      t(i === 3 ? _t('Τερματισμός') : _t('Άφιξη'), F(am.finish.last5), 's', _l`τελευταία 5${IL.u} ως την ${i === 3 ? _t('επαφή') : _t('αλλαγή')}`)];
    const turns = realTurns(am);
    const strip = am.blocks.map(bk => _l`<div class="st"><div class="st-l">${bk.from}–${bk.to}${IL.u}</div><div class="st-v">${T(bk.time)}</div><div class="st-d">ΔΑΚ ${F(bk.dak)}</div></div>`).join('') +
      (turns.length === 1 ? turns.map(tn => _m(IL.ev)`<div class="st t"><div class="st-l">Στροφή ${tn.wall}${IL.u}</div><div class="st-v">${F(tn.inOut)}</div><div class="st-d">−5 / +15 s</div></div>`).join('')
        : turns.length > 1 ? _m(IL.ev)`<div class="st t"><div class="st-l">Στροφές (${turns.length})</div><div class="st-v">${F(avg(turns, 'inOut'))}</div><div class="st-d">−5 / +15 s · μ.ο.</div></div>` : '');
    const swim = _l`<div class="lg-sw"><span><em>συχνότητα</em>${F(am.avg.sr, 1)}</span><span><em>μήκος κύκλου</em>${F(am.avg.sl)}<small> μ.</small></span><span><em>κολύμβηση</em>${F(am.avg.vClean)}<small> m/s</small></span></div>`;
    // The swimming as three more parts of the strip (the slide).
    const swimSt = _l`<div class="st w"><div class="st-l">Συχνότητα</div><div class="st-v">${F(am.avg.sr, 1)}</div><div class="st-d">κύκλοι / λεπτό</div></div>` +
      _l`<div class="st w"><div class="st-l">Μήκος κύκλου</div><div class="st-v">${F(am.avg.sl)}</div><div class="st-d">μέτρα</div></div>` +
      _l`<div class="st w"><div class="st-l">Κολύμβηση</div><div class="st-v">${F(am.avg.vClean)}</div><div class="st-d">m/s</div></div>`;
    const name = legName(x, I, i);
    return { L, am, IL, l, s, first, prev, tiles, strip, swim, swimSt, name,
      title: _l`Σκέλος ${i + 1}${name ? ' · ' + name : ''}`,
      sub: `${IL.title} · ${first ? _t('από το σήμα εκκίνησης') : _l`από την επαφή ${prev ? _l`του ${esc(prev)}` : _t('του προηγούμενου')} (το σήμα του σκέλους)`}`,
      time: _l`<div class="lg-t"><div class="lab">${sDot(i)}Χρόνος σκέλους</div><div class="big${T(l.split).length > 6 ? ' long' : ''}">${T(l.split)}</div><div class="sub">σωρευτικός ${T(l.cum)}<br>${F(IL.D * am.k / l.split)} m/s</div></div>`,
      dial: S => slDial(l.dak, legZonesOf(x, i), am.blocks.map(bk => bk.dak), S, 'lg' + i + '_' + S),
      zoneNote: (() => { const z = legZonesOf(x, i); return z ? _l`ζώνες ${IL.title.toLowerCase()}${z.n > 0 ? _l` · ${z.n} αναλύσεις μας` : ''}` : _t('χωρίς ζώνες ακόμη για το ') + IL.title.toLowerCase(); })() };
  }

  /** (16:9) Leg i as its own race: its time, its start or exchange and its track to the 15, its 50s, its dial of the ΔΑΚ, its swimming. */
  function vLeg(x, I, i, n, N) {
    const P = legParts(x, I, i);
    const body = `<div class="lg"><div class="lg-top">${P.time}<div class="tl4">${P.tiles.join('')}</div><div class="lg-r">${P.dial(380)}<div class="lg-dc">${esc(P.zoneNote)}</div></div></div>
      <div class="trk">${slStartTrack(P.s, P.IL, 1728, 24, P.first ? blockName(P.s) : _t('Αλλαγή'))}</div><div class="strip">${P.strip}${P.swimSt}</div></div>`;
    return slFrame('v', I, P.title, P.sub, body, n, N, 'lgs');
  }

  /** The two frames of exchange i (the touch, the feet off the block): {{SNAP:id}}, put in by Kinovea. */
  function exPhotos(x, I, xc, i) {
    const t = xc.t, l = xc.l;
    const ph = (id, color, cap, note) => `<div class="xph"><div class="im">${id ? `<img src="{{SNAP:${esc(id)}}}" alt="">` : _t('<span>χωρίς στιγμιότυπο</span>')}</div>
      <div class="cap"><i style="background:${color}"></i>${cap}${note ? ` <em>${note}</em>` : ''}</div></div>`;
    return ph(xc.e.touchSnap, '#00C8FF', _l`Επαφή · ${T(xc.touch)}`, _l`πέρασμα ${l.from}${I.u} · το σήμα του σκέλους ${i + 1}`) +
      ph(xc.e.offSnap, '#FF8040', _l`Πόδια φεύγουν · ${ok(t) ? S(t) + ' s' : '–'}`, ok(t) ? (t < 0 ? _t('πριν από την επαφή') : _t('μετά την επαφή')) : '');
  }

  /** The names of an exchange on the dark: the one who arrives → the next one, with their colours. */
  const exNames = (x, I, i) => `${sDot(i - 1)}${esc(legName(x, I, i - 1) || _t('Σκέλος ') + i)} <span class="arr">→</span> ${sDot(i)}${esc(legName(x, I, i) || _t('Σκέλος ') + (i + 1))}`;

  /** (16:9) Exchange i (1–3): its time on the scale of its zones, what is known of it, its two frames side by side. */
  function vExchange(x, I, i, n, N) {
    const xc = exchangeOf(x, I, i), t = xc.t;
    const more = [xc.extra, xc.out].filter(q => q).join(' · ');
    const body = `<div class="xs-top"><div class="xs-t"><div class="big">${ok(t) ? F(t) : '–'}<small> s</small></div>${sEx(t)}</div>
      <div class="xs-r">${slExScale(t, 1220, 28)}${more ? `<div class="xs-x">${more}</div>` : ''}</div></div><div class="xph2">${exPhotos(x, I, xc, i)}</div>`;
    return slFrame('v', I, _l`Αλλαγή ${i} → ${i + 1} · ${xc.l.from}${I.u}`, _l`<span class="xs-n">${exNames(x, I, i)}</span> · επαφή → πόδια φεύγουν (επιτρέπεται ως −0.03 s) · ζώνη-στόχος 0.10–0.20 s`, body, n, N, 'xsl');
  }

  /** (4:5) The four swimmers of the team: the time of each leg, its exchange (the block of the first), its ΔΑΚ with its zone. */
  function sRelayTeam(x, I, n, N) {
    const a = x.race;
    const rows = a.legs.map((l, i) => {
      const ex = i > 0 ? exTimeOf(x, i) : NaN;
      return _l`<div class="srt-r"><div class="srt-h"><span>${sDot(i)}Σκέλος ${i + 1} · ${esc(STYLE_NAME[l.style])}</span><b>${esc(legName(x, I, i)) || '&nbsp;'}</b></div>
        <div class="srt-v">${T(l.split)}</div>
        <div class="srt-x"><span><em>${i > 0 ? _t('αλλαγή') : _t('βατήρας')}</em>${i > 0 ? (ok(ex) ? `<b class="xv z${exZone(ex)}">${F(ex)} s</b>` : '–') : (ok(l.reaction) ? F(l.reaction) + ' s' : '–')}</span>
          <span><em>ΔΑΚ</em><b>${F(l.dak)}</b>${sZone(legZonesOf(x, i), l.dak)}</span></div></div>`;
    }).join('');
    return slFrame('s', I, _t('Οι κολυμβητές'), _t('Ο χρόνος κάθε σκέλους από την επαφή του προηγούμενου, η αλλαγή και ο ΔΑΚ με τη ζώνη του'), `<div class="srt">${rows}</div>`, n, N, 'srtp');
  }

  /** (4:5) Leg i as its own race: its time and its dial, its start or exchange, the 15, the breakout, its arrival, its 50s, its swimming. */
  function sLeg(x, I, i, n, N) {
    const P = legParts(x, I, i);
    const body = `<div class="slg-top">${P.time}<div class="slg-d">${P.dial(400)}<div class="lg-dc">${esc(P.zoneNote)}</div></div></div>
      <div class="tl6">${P.tiles.join('')}</div><div class="strip">${P.strip}</div>${P.swim}`;
    return slFrame('s', I, P.title, P.sub, body, n, N, 'slgp');
  }

  /** (4:5) Exchange i: its time and its zone, the scale, its two frames one under the other. */
  function sExchange(x, I, i, n, N) {
    const xc = exchangeOf(x, I, i), t = xc.t;
    const body = `<div class="sxs-top"><div class="xs-t"><div class="big">${ok(t) ? F(t) : '–'}<small> s</small></div>${sEx(t)}</div>${slExScale(t, 560, 24)}</div>
      <div class="xph1">${exPhotos(x, I, xc, i)}</div>`;
    return slFrame('s', I, _l`Αλλαγή ${i} → ${i + 1} · ${xc.l.from}${I.u}`, `<span class="xs-n">${exNames(x, I, i)}</span>`, body, n, N, 'sxsp');
  }

  /**
   * (2.33.0) The slides of a relay (the analyst: «να αναλύουν την κούρσα ως ξεχωριστά 100άρια ή 50άρια ή 200άρια, με τις αλλαγές όμως
   * σε κάθε σκέλος και τις φωτογραφίες»): the team; each leg as its own race, each exchange with its two frames before the leg it starts;
   * the passings of the team last. The posts: the cover, the team, the legs and the exchanges the same way. Short: the team and the legs.
   * Null when a leg cannot be made (the slides of the pages, as before).
   */
  function relaySlides(x, I, R, opts) {
    const a = x.race;
    if (!I.relay || !a.legs || a.legs.length !== 4 || [0, 1, 2, 3].some(i => !legX(x, I, i))) return null;
    const framed = i => !!(x.relay && x.relay.exchanges[i - 1] && (x.relay.exchanges[i - 1].touchSnap || x.relay.exchanges[i - 1].offSnap));
    const V = [['overview', (n, N) => vRelayOverview(x, I, R, n, N)]];
    const P = [(n, N) => sCover(x, I, n, N), (n, N) => sRelayTeam(x, I, n, N)];
    [0, 1, 2, 3].forEach(i => {
      if (i > 0 && framed(i) && !opts.short) {
        V.push(['exchange', (n, N) => vExchange(x, I, i, n, N)]);
        P.push((n, N) => sExchange(x, I, i, n, N));
      }
      V.push(['leg', (n, N) => vLeg(x, I, i, n, N)]);
      P.push((n, N) => sLeg(x, I, i, n, N));
    });
    if (!opts.short) V.push(['splits', (n, N) => vSplits(x, I, R, n, N)]);
    return { video: V.map((v, k) => v[1](k + 1, V.length)), kinds: V.map(v => v[0]), social: P.map((f, k) => f(k + 1, P.length)) };
  }

  // ---- (2.37.0) The race at a glance: one slide with all of the race, after the first one (the analyst: «μια διαφάνεια η οποία θα
  // παίζει μετά την εισαγωγική και θα έχει όλα τα στοιχεία του αγώνα. Περάσματα μήκος χεριάς συχνότητα, ταχύτητες ΔΑΚ, pacing τα
  // πάντα»): the final time, the ΔΑΚ, the pace, the start, the turns and the finish in tiles; the race by its parts in a table (the
  // passings, the pace, the speed, the strokes, the rate, the cycle length, the ΔΑΚ); the speed of every segment as a chart. The race's
  // own numbers only (it is also a post), the same numbers as the pages.

  /**
   * The parts of the race for the slide at a glance. mode 'seg': the segments of a 50 (0–15 … the last 5); '25': the 25s of a 100 (the
   * ΔΑΚ of their 50 once for the two, span); '50': the 50s; 'group': their groups beyond 400 (100s, 200s: slGroups). Each part: from, to
   * (labels), time, cum, v (m/s), strokes, sr, sl, dak, span, style, n (the 50s in it, 0 for less than a 50).
   */
  function glParts(x, I) {
    const a = x.race, ev = I.ev, k = a.k || 1;
    const inR = (r, s0, e) => r.prevD >= s0 - 1e-9 && r.d <= e + 1e-9;
    if (a.blocks.length <= 1) {
      return { mode: 'seg', parts: a.rows.map(r => ({ from: dLab(ev, r.prevD), to: dLab(ev, r.d), time: r.seg, cum: r.t, v: r.vel, strokes: r.strokes,
        sr: r.sr, sl: r.sl, dak: NaN, span: 1, style: r.style, n: 0 })) };
    }
    if (I.D <= 100) {
      const parts = [];
      for (let s0 = 0; s0 < I.D - 1e-9; s0 += 25) {
        const e = s0 + 25, rs = a.rows.filter(r => inR(r, s0, e)), time = tOf(a, e) - tOf(a, s0);
        // The rate and the cycle length of the clean swimming in it, as those of a 50 (swimBlocks50_): its cycles from the rate of each segment.
        let cyc = 0, ct = 0, cd = 0;
        rs.forEach(r => { if (ok(r.sr) && ok(r.seg) && r.seg > 0) { const c = r.sr * r.seg / 60; cyc += c; ct += r.seg; cd += (dPos(ev, r.d) - dPos(ev, r.prevD)) * k; } });
        const bk = a.blocks.find(b0 => b0.from <= s0 + 1e-9 && b0.to >= e - 1e-9);
        const first = bk && Math.abs(bk.from - s0) < 1e-9;
        parts.push({ from: String(s0), to: String(e), time, cum: tOf(a, e), v: time > 0 ? (dPos(ev, e) - dPos(ev, s0)) * k / time : NaN,
          strokes: rs.length ? sum(rs, 'strokes') : NaN, sr: ct > 0 ? cyc * 60 / ct : NaN, sl: cyc > 0 ? cd / cyc : NaN,
          dak: first ? bk.dak : NaN, span: !bk ? 1 : first ? 2 : 0, style: rs.length ? rs[rs.length - 1].style : '', n: 0 });
      }
      if (parts.every(p0 => ok(p0.time))) return { mode: '25', parts };
    }
    const gs = slGroups(a.blocks, 8);
    return { mode: gs.length && gs[0].n > 1 ? 'group' : '50', parts: gs.map((gp, i) => ({ from: String(gp.from), to: String(gp.to), time: gp.time, cum: gp.cum,
      v: gp.time > 0 ? (gp.to - gp.from) * k / gp.time : NaN, strokes: gp.strokes, sr: gp.sr, sl: gp.sl, dak: gp.dak, span: 1,
      style: gp.n === 1 ? a.blocks[i].style : '', n: gp.n })) };
  }

  /** The tiles of the slide at a glance: the final time, the ΔΑΚ, the pace (the swimming in a 50 and the medley), the start, the turns, the finish. */
  function glTiles(x, I) {
    const a = x.race, s = a.start, f = a.finish, tA = realTurns(a), bl = a.blocks;
    const out = [{ cls: 'gt', lab: _t('Τελικός χρόνος'), val: T(a.final), sub: [_l`μέση ταχύτητα ${F(I.D * a.k / a.final)} m/s`] }];
    const dk = bl.filter(bk => ok(bk.dak));
    const best = dk.length ? dk.reduce((p0, q0) => q0.dak < p0.dak ? q0 : p0) : null, worst = dk.length ? dk.reduce((p0, q0) => q0.dak > p0.dak ? q0 : p0) : null;
    out.push({ cls: 'gdak', lab: _t('ΔΑΚ · μ.ο. 50άρι'), val: F(a.avg.dak),
      sub: best && worst && best !== worst && !I.im ? [_l`καλύτερο ${F(best.dak)}`, _l`χειρότερο ${F(worst.dak)}`] : [_t('χεριές + δευτ. ανά 10 μ.')] });
    const swim = { cls: 'gsw', lab: _t('Κολύμβηση'), val: `${F(a.avg.vClean)}<small> m/s</small>`, sub: [_l`συχνότητα ${F(a.avg.sr, 1)} κύκλ./λ.`, _l`μήκος κύκλου ${F(a.avg.sl)} μ.`] };
    if (I.im || bl.length < 2) out.push(swim);
    else if (bl.length === 2) out.push({ cls: 'gp', lab: _t('2ο 50άρι'), val: `${S(bl[1].time - bl[0].time)}<small> s</small>`, sub: [_t('από το 1ο 50άρι'), `${T(bl[0].time)} → ${T(bl[1].time)}`] });
    else {
      const pc = paceOf(bl);
      out.push({ cls: 'gp', lab: _t('Ρυθμός αγώνα'), val: esc(pc.type), word: true, sub: [_l`2ο μισό ${S(pc.h2 - pc.h1)} s`] });
    }
    out.push({ cls: 'gst', lab: fix15(I.ev, _t('Εκκίνηση · 15')) + I.u, val: `${F(s.t15)}<small> s</small>`,
      sub: [ok(s.block) ? blockName(s) + ' ' + F(s.block) + ' s' : '', ok(s.bd) ? _l`έξοδος ${F(s.bd)}${I.u}` : ''].filter(q => q) });
    if (tA.length) out.push({ cls: 'gtn', lab: _m(I.ev)`Στροφές · −5/+15`, val: `${F(avg(tA, 'inOut'))}<small> s</small>`,
      sub: [tA.length === 1 ? _t('1 στροφή') : _l`μ.ο. ${tA.length} στροφών`, ok(avg(tA, 'bd')) ? _l`έξοδος ${F(avg(tA, 'bd'))}${I.u}` : ''].filter(q => q) });
    out.push({ cls: 'gfn', lab: _t('Τερματισμός · 5') + I.u, val: `${F(f.last5)}<small> s</small>`,
      sub: [ok(f.vLast5) ? F(f.vLast5) + ' m/s' : '', ok(f.lastGap) ? _l`χεριά → επαφή ${F(f.lastGap)} s` : ''].filter(q => q) });
    if (out.length < 6 && out.indexOf(swim) < 0) out.splice(3, 0, swim);
    if (out.length < 6) out.push({ cls: 'gsk', lab: _t('Χεριές'), val: ok(sum(bl, 'strokes')) ? F(sum(bl, 'strokes'), 0) : '–', sub: [_t('σε όλο τον αγώνα')] });
    return out;
  }

  /** A number of strokes: whole, or with its half (a segment). */
  const nStrokes = v => !ok(v) ? '–' : Math.abs(v - Math.round(v)) < 1e-6 ? F(v, 0) : F(v, 1);

  /**
   * The table of the slide at a glance: each part with its time, the time to its end, its pace (the 50s: the difference of each from the
   * mean 50 from the 2nd, as the slide of the pace; a 50, a 100 and the medley: the speed), the speed, the strokes, the rate, the cycle
   * length and the ΔΑΚ; the race in its last row. post: the 4:5 (without the column of the speed).
   */
  function glTable(x, I, G, post) {
    const a = x.race, P0 = G.parts, mode = G.mode;
    const delta = !(mode === 'seg' || mode === '25' || I.im);
    const pc = paceOf(a.blocks), meanV = I.D * a.k / a.final, dakMean = avg(P0.filter(p0 => ok(p0.dak)), 'dak');
    const withDak = mode !== 'seg', withV = delta && !post;
    let paceCell;
    if (delta) {
      // The difference of a part (its 50s) from the mean 50 from the 2nd: blue faster, orange slower; the first (the start in it) as far
      // as the bar goes.
      const ds = P0.map(p0 => ok(p0.time) && p0.n > 0 ? p0.time / p0.n - pc.mean : NaN);
      const sc = 1.2 * Math.max(0.25, Math.max.apply(null, ds.slice(1).filter(ok).map(Math.abs).concat([0])));
      paceCell = (p0, i) => {
        const dv = ds[i];
        if (!ok(dv)) return '<td class="gpc">–</td>';
        const w = Math.min(1, Math.abs(dv) / sc) * 50, cls = Math.round(Math.abs(dv) * 100) === 0 ? 'n' : dv < 0 ? 'g' : 'l';
        return `<td class="gpc"><span class="pbr"><span class="trk2"><i class="${cls}${Math.abs(dv) > sc ? ' x' : ''}" style="left:${(dv < 0 ? 50 - w : 50).toFixed(1)}%;width:${w.toFixed(1)}%"></i><b></b></span><em class="${cls}">${S(dv)}</em></span></td>`;
      };
    } else {
      const vs = P0.map(p0 => p0.v).filter(ok), vmax = Math.max.apply(null, vs), vmin = Math.min.apply(null, vs);
      paceCell = p0 => ok(p0.v) ? `<td class="gpc"><span class="pbr sp"><span class="trk2"><i style="left:0;width:${(30 + 70 * (p0.v - vmin) / Math.max(1e-9, vmax - vmin)).toFixed(1)}%"></i></span><em>${F(p0.v)}</em></span></td>` : '<td class="gpc">–</td>';
    }
    const head0 = { seg: _t('Τμήμα'), '25': _t('25άρι'), '50': _t('50άρι'), group: _t('Τμήμα') }[mode];
    const heads = [head0, mode === 'seg' ? _t('Χρόνος') : _t('Ενδιάμεσος'), _t('Σύνολο'), delta ? (post ? _t('Ρυθμός') : _t('Ρυθμός · Δ από μ.ο. 50άρι')) : _t('Ταχύτητα (m/s)'),
      withV ? 'm/s' : null, _t('Χεριές'), post ? _t('Συχν.') : _t('Συχνότητα'), post ? _t('Κύκλος') : _t('Μήκος κύκλου'), withDak ? _t('ΔΑΚ') : null].filter(h0 => h0 !== null);
    // The ΔΑΚ: blue better than the mean of the parts, orange worse (as the strip of the first slide); not in the medley.
    const dakCls = v => I.im || !ok(v) || !ok(dakMean) ? '' : v < dakMean - 0.05 ? ' gb' : v > dakMean + 0.05 ? ' gw' : '';
    const body = P0.map((p0, i) => `<tr><td class="l">${p0.from}–${p0.to}${I.im && p0.style ? `<em>${esc(STYLE_NAME[p0.style] || '')}</em>` : ''}</td>
      <td class="b">${mode === 'seg' ? F(p0.time) : T(p0.time)}</td><td class="c">${T(p0.cum)}</td>${paceCell(p0, i)}${withV ? `<td>${F(p0.v)}</td>` : ''}
      <td>${nStrokes(p0.strokes)}</td><td>${ok(p0.sr) ? F(p0.sr, 1) : ''}</td><td>${ok(p0.sl) ? F(p0.sl) : ''}</td>
      ${withDak && p0.span ? `<td class="gdk${dakCls(p0.dak)}"${p0.span > 1 ? ` rowspan="${p0.span}"` : ''}>${F(p0.dak)}</td>` : ''}</tr>`).join('');
    const foot = `<tr><td class="l">${_t('Αγώνας')}</td><td></td><td class="b">${T(a.final)}</td>
      <td class="gpc"><span class="mo">${delta ? _l`μ.ο. 50άρι ${T(pc.mean)}` : _l`μ.ο. ${F(meanV)}`}</span></td>${withV ? `<td>${F(meanV)}</td>` : ''}
      <td>${nStrokes(sum(a.blocks, 'strokes'))}</td><td>${F(a.avg.sr, 1)}</td><td>${F(a.avg.sl)}</td>${withDak ? `<td class="gdk">${F(a.avg.dak)}</td>` : ''}</tr>`;
    const size = P0.length <= 4 ? ' xl' : P0.length <= 6 ? '' : ' sm';
    return `<table class="glt${size}${delta ? '' : ' spm'}"><thead><tr>${heads.map((h0, i) => `<th${i === 3 ? ' class="gpc"' : ''}>${esc(h0)}</th>`).join('')}</tr></thead><tbody>${body}</tbody><tfoot>${foot}</tfoot></table>`;
  }

  /**
   * The speed of the race as a chart, the mean speed of the race as a line: of every segment from the signal to the finish (the start and
   * each push-off as its peaks); of every 50 in a long race (more than 24 segments: the segments would be a saw). { title, svg }.
   */
  function glSpeed(x, I, w, h, fs) {
    const a = x.race, by50 = a.rows.length > 24 && a.blocks.length >= 2;
    const cats = by50 ? a.blocks.map(bk => String(bk.to)) : a.rows.map(r => dLab(I.ev, r.d));
    const values = by50 ? a.blocks.map(bk => ok(bk.time) && bk.time > 0 ? (bk.to - bk.from) * a.k / bk.time : NaN) : a.rows.map(r => r.vel);
    return { title: by50 ? _t('Ταχύτητα ανά 50άρι') : _t('Ταχύτητα ανά τμήμα'), by50,
      svg: slLine({ w, h, fs, cats, series: [{ values, color: K.race, main: true, width: 4 }], ref: { value: I.D * a.k / a.final, label: _t('μέση') },
        xTitle: _t('απόσταση (') + I.uu.trim() + ')', every: Math.max(1, Math.ceil(cats.length / 6)), end: false, dotsMax: 32 }) };
  }

  const glTileHtml = t => `<div class="gk ${t.cls}"><div class="lab">${esc(t.lab)}</div><div class="val${t.word ? ' w' : ''}">${t.val}</div>${t.sub.map(l0 => `<div class="sub">${l0}</div>`).join('')}</div>`;
  const glBy = mode => ({ seg: _t('ανά τμήμα'), '25': _t('ανά 25άρι'), '50': _t('ανά 50άρι'), group: _t('ανά τμήμα') })[mode];

  /** The seconds of the slide at a glance in the video (Kinovea 2.50.0: data-seconds of its section; the others 3 s). */
  const GLANCE_SECONDS = 8;

  function vGlance(x, I, R, n, N) {
    const G = glParts(x, I);
    const sp = glSpeed(x, I, 480, 430, 21);
    const chart = `<div class="gl-c"><div class="lab">${sp.title}<small> m/s</small></div><div class="chw">${sp.svg}</div>
      <div class="sub">${sp.by50 ? _t('Η μέση ταχύτητα κάθε 50άρι, με την εκκίνηση και τις στροφές του') : _t('Οι κορυφές: η εκκίνηση και η ώθηση από κάθε τοίχο')}</div></div>`;
    const body = `<div class="gl-k">${glTiles(x, I).map(glTileHtml).join('')}</div><div class="gl-m"><div class="gl-tw">${glTable(x, I, G, false)}</div>${chart}</div>`;
    return slFrame('v', I, _t('Ο αγώνας με μια ματιά'), _l`Όλη η κούρσα σε μία διαφάνεια: περάσματα, ρυθμός, ταχύτητα, χεριές και ΔΑΚ ${glBy(G.mode)} · εκκίνηση, στροφές, τερματισμός`, body, n, N, 'gl', GLANCE_SECONDS);
  }

  function sGlance(x, I, n, N) {
    const G = glParts(x, I), rows = G.parts.length;
    // The height of the chart: the room the table leaves (the type of the slides is Kinovea's own, the same on every computer).
    const ch = rows <= 4 ? (I.im ? 158 : 194) : rows === 5 ? 214 : rows === 6 ? 159 : rows === 7 ? 200 : 157;
    const sp = glSpeed(x, I, 900, ch, 22);
    const body = `<div class="gl-k s3">${glTiles(x, I).map(glTileHtml).join('')}</div><div class="gl-tw">${glTable(x, I, G, true)}</div>
      <div class="gl-c s"><div class="lab">${sp.title}<small> m/s</small></div><div class="chw">${sp.svg}</div></div>`;
    return slFrame('s', I, _t('Ο αγώνας με μια ματιά'), _l`Όλη η κούρσα σε μία εικόνα · ${glBy(G.mode)}`, body, n, N, 'gl gls');
  }

  // ---- 4:5: the posts (the race's own numbers only)
  function sCover(x, I, n, N) {
    const a = x.race, d = x.details || {};
    const where = [d.competition, (d.meta || []).find(m0 => /^\d{1,2}\.\d{1,2}\.\d{4}$/.test(m0)) || ''].filter(q => q).map(esc).join(' · ');
    return _l`<section class="sl s cover">
      <div class="sl-strip"></div>
      <div class="cv-top"><img class="cv-logo" src="{{LOGO}}" alt=""><div class="cv-kick">ΑΝΑΛΥΣΗ ΑΓΩΝΑ<br><span>RACE ANALYSIS</span></div></div>
      <div class="cv-frame"><div class="cv-img"></div>${I.round ? `<span class="pill">${esc(upper(I.round))}${(d.meta || []).find(m0 => /^Διαδρομή/.test(m0)) ? ' · ' + esc(upper((d.meta || []).find(m0 => /^Διαδρομή/.test(m0)))) : ''}</span>` : ''}</div>
      <div class="cv-ev">${esc(I.title)}${I.kind ? ` <span>${esc(I.kind)}</span>` : ''}</div>
      <div class="cv-name">${esc(I.who)}</div>
      ${d.club ? `<div class="cv-club">${esc(d.club)}</div>` : ''}
      <div class="cv-time"><div class="lab">Τελικός χρόνος</div><div class="big">${T(a.final)}</div></div>
      <div class="cv-where">${where}</div>
      <div class="sl-ft"><span>${esc(footText)}</span><span class="sl-n">${n} / ${N}</span></div>
    </section>`;
  }

  function sSplits(x, I, n, N) {
    // The shortest step with at most 4 (to 100) or 6 parts, all of them timed: 25, 50, 100, … (the 25s of a 50 beside it).
    const a = x.race, D = I.D, want = D <= 100 ? 4 : 6;
    const timedAt = st => { for (let d = st; d <= D + 1e-9; d += st) if (!ok(tOf(a, d))) return false; return true; };
    const step = [25, 50, 75, 100, 150, 200, 250, 275, 300, 400, 500].find(st => D % st === 0 && D / st <= want && timedAt(st)) || D;
    const rows = [];
    for (let s0 = 0; s0 < D; s0 += step) {
      const e = Math.min(D, s0 + step), split = tOf(a, e) - tOf(a, s0);
      const halves = step === 50 && ok(tOf(a, s0 + 25)) ? [tOf(a, s0 + 25) - tOf(a, s0), tOf(a, e) - tOf(a, s0 + 25)] : [];
      rows.push({ s0, e, split, cum: tOf(a, e), halves, v: split > 0 ? (e - s0) * a.k / split : NaN });
    }
    const vs = rows.map(r => r.v).filter(ok), vmax = Math.max.apply(null, vs), vmin = Math.min.apply(null, vs);
    const list = rows;
    const big = list.length <= 4 ? ' big' : list.length <= 5 ? '' : ' sm';
    const body = `<div class="ss${big}">${list.map(r => _l`<div class="ss-r"><div class="ss-d">${r.e}<small>${I.u}</small></div>
      <div class="ss-m"><div class="ss-v">${T(r.split)}${r.halves.length && r.halves.every(ok) ? `<em>${F(r.halves[0])} + ${F(r.halves[1])}</em>` : ''}</div>
        <div class="ss-bar"><span class="tr0"><i style="width:${ok(r.v) ? (35 + 65 * (r.v - vmin) / Math.max(1e-9, vmax - vmin)).toFixed(1) : 0}%"></i></span><span class="vv">${F(r.v)} <small>m/s</small></span></div></div>
      <div class="ss-c"><small>σύνολο</small>${T(r.cum)}</div></div>`).join('')}</div>`;
    return slFrame('s', I, _t('Περάσματα'), _l`Ο ενδιάμεσος κάθε ${step}${I.u}${rows.some(r => r.halves.length) ? _t(' (τα δύο 25άρια)') : ''}, η ταχύτητά του και ο χρόνος ως εκεί`, body, n, N, 'ssp');
  }

  function sSpeed(x, I, n, N) {
    const a = x.race;
    // (2.26.1) Every segment from the signal to the finish, the start (0–15) first, as the PDF and the slide of the video have them (the
    // analyst: «δεν είχε την ταχύτητα της εκκίνησης»); the start also in its own tile.
    const rows = a.rows;
    const cats = rows.map(r => dLab(I.ev, r.d));
    const mean = I.D * a.k / a.final;
    const chart = slLine({ w: 936, h: 640, fs: 26, cats, series: [{ values: rows.map(r => r.vel), color: K.race, main: true, width: 5 }], ref: { value: mean, label: _t('μέση') },
      xTitle: _t('απόσταση (') + I.uu.trim() + ')', every: Math.max(1, Math.ceil(cats.length / 7)), end: false });
    const s15 = a.rows.find(r => r.prevD === 0);
    const tiles = [[_t('Μέση ταχύτητα'), `${F(mean)}<small> m/s</small>`, _l`${I.D}${I.u} σε ${T(a.final)}`], [_t('Κολύμβηση'), `${F(a.avg.vClean)}<small> m/s</small>`, _t('χωρίς εκκίνηση, στροφές, τερματισμό')],
      s15 && ok(s15.vel) ? [_t('Εκκίνηση'), `${F(s15.vel)}<small> m/s</small>`, _l`0–${dLab(I.ev, s15.d)}${I.u} σε ${F(s15.seg)} s`] : null].filter(q => q)
      .map(([l, val, s0]) => `<div class="tl"><div class="lab">${l}</div><div class="val">${val}</div><div class="sub">${s0}</div></div>`).join('');
    return slFrame('s', I, _t('Ταχύτητα'), _l`Η ταχύτητα κάθε τμήματος (m/s) από το σήμα ως τον τερματισμό· οι κορυφές: η εκκίνηση και η ώθηση από κάθε τοίχο`,
      `<div class="chw">${chart}</div><div class="tl3">${tiles}</div>`, n, N, 'spd');
  }

  function sStart(x, I, n, N) {
    const s = x.race.start;
    const t = (lab, v, unit, nd, sub) => ok(v) ? `<div class="tl"><div class="lab">${lab}</div><div class="val">${F(v, nd)}<small> ${unit}</small></div>${sub ? `<div class="sub">${sub}</div>` : ''}</div>` : '';
    const tiles = [t(blockName(s), s.block, 's', 2, _t('από το σήμα ως τα πόδια')), t(_t('Είσοδος'), s.entryDist, _t('μ.'), 2, ok(s.entryT) ? _l`στα ${F(s.entryT)} s` : ''), t(_t('Δελφινισμοί'), s.kicks, '', 0, _t('υποβρύχια')),
      t(_t('Έξοδος'), s.bd, _t('μ.'), 2, ok(s.bt) ? _l`στα ${F(s.bt)} s` : ''), t(dLab(I.ev, 15) + I.u, s.t15, 's', 2, _t('από το σήμα')), t(fix15(I.ev, _t('Έξοδος → 15')) + I.u, s.bo15Vel, 'm/s', 2, _t('ταχύτητα'))].join('');
    return slFrame('s', I, _t('Εκκίνηση'), _m(I.ev)`Από το σήμα ως τα 15${I.u}`, `<div class="trk">${slStartTrack(s, I, 936, 24)}</div><div class="tl6">${tiles}</div>`, n, N, 'sst');
  }

  function sTurns(x, I, n, N) {
    const tA = realTurns(x.race);
    const mean = avg(tA, 'inOut');
    if (tA.length > 4) {
      const cats = tA.map(t => String(t.wall));
      const chart = slLine({ w: 936, h: 620, fs: 26, cats, series: [{ values: tA.map(t => t.inOut), color: K.race, main: true, width: 5 }], ref: { value: mean, label: _t('μ.ο.') },
        xTitle: _t('τοίχος (') + I.uu.trim() + ')', every: Math.max(1, Math.ceil(cats.length / 7)), end: false, dotsMax: 24 });
      const timed = tA.filter(t => ok(t.inOut));
      const best = timed.length ? timed.reduce((p0, q0) => q0.inOut < p0.inOut ? q0 : p0) : null;
      const tiles = [[_t('Μέσος όρος'), `${F(mean)}<small> s</small>`, _l`${tA.length} στροφές`], best ? [_t('Η καλύτερη'), `${F(best.inOut)}<small> s</small>`, _l`στα ${best.wall}${I.u}`] : null,
        [_t('Έξοδος'), `${F(avg(tA, 'bd'))}<small>${I.u}</small>`, _l`${F(avg(tA, 'kicks'), 1)} δελφινισμοί`]].filter(q => q)
        .map(([l, v, s0]) => `<div class="tl"><div class="lab">${l}</div><div class="val">${v}</div><div class="sub">${s0}</div></div>`).join('');
      return slFrame('s', I, _t('Στροφές'), _m(I.ev)`Ο χρόνος από 5${I.u} πριν ως 15${I.u} μετά από κάθε τοίχο`, `<div class="chw">${chart}</div><div class="tl3">${tiles}</div>`, n, N, 'spd');
    }
    const body = _l`<div class="stn${tA.length <= 3 ? ' big' : ''}">${tA.map((t, i) => _m(I.ev)`<div class="stn-r"><div class="stn-h"><span>Στροφή ${i + 1}</span><em>${t.wall}${I.u}</em></div>
      <div class="stn-v">${F(t.inOut)}<small> s</small><em>−5 → +15${I.u}</em></div>
      <div class="stn-x"><span><b>${ok(t.bd) ? F(t.bd) : '–'}</b><small>${I.u}</small> έξοδος</span><span><b>${ok(t.kicks) ? F(t.kicks, 0) : '–'}</b> δελφινισμοί</span><span><b>${ok(t.uw) ? F(t.uw) : '–'}</b><small> s</small> υποβρύχια</span></div></div>`).join('')}</div>
      <div class="stn-m">Μέσος όρος <b>${F(mean)} s</b></div>`;
    return slFrame('s', I, _t('Στροφές'), _m(I.ev)`Από 5${I.u} πριν ως 15${I.u} μετά τον τοίχο`, body, n, N, 'stt');
  }

  function sStrokes(x, I, n, N) {
    const a = x.race, gs = slGroups(a.blocks, 8);
    const cols = [[_t('Χεριές'), gp => ok(gp.strokes) ? F(gp.strokes, 0) : '–'], [_t('Συχνότητα'), gp => F(gp.sr, 1)], [_t('Μήκος κύκλου'), gp => F(gp.sl)]];
    const tbl = `<div class="sstw"><table class="sst2"><thead><tr><th>${gs.length && gs[0].n > 1 ? _t('τμήμα') : _t('50άρι')}</th>${cols.map(([h0]) => `<th>${h0}</th>`).join('')}</tr></thead><tbody>
      ${gs.map(gp => `<tr><td class="l">${gp.from}–${gp.to}</td>${cols.map(([, f]) => `<td>${f(gp)}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
    const tiles = [[_t('Συχνότητα'), _l`${F(a.avg.sr, 1)}<small> κύκλ./λ.</small>`], [_t('Μήκος κύκλου'), _l`${F(a.avg.sl)}<small> μ.</small>`], [_t('Ταχύτητα'), `${F(a.avg.vClean)}<small> m/s</small>`]]
      .map(([l, v]) => _l`<div class="tl"><div class="lab">${l}</div><div class="val">${v}</div><div class="sub">μ.ο. καθαρής κολύμβησης</div></div>`).join('');
    return slFrame('s', I, _t('Χεριές'), _t('Συχνότητα (κύκλοι το λεπτό) και μήκος κύκλου (μέτρα ανά κύκλο χεριών): ταχύτητα = συχνότητα × μήκος κύκλου'), `<div class="tl3">${tiles}</div>` + tbl, n, N, 'ssk');
  }

  function sDak(x, I, n, N) {
    const a = x.race;
    const body = _l`<div class="sdk"><div><div class="lab">ΔΑΚ · μ.ο. 50άρι</div><div class="dk-big">${F(a.avg.dak)}</div></div><div class="dk-key"><span><i style="background:#2F6FD8"></i>χεριές ανά 10 μ.</span><span><i style="background:#F08A3E"></i>δευτερόλεπτα ανά 10 μ.</span></div></div>
      <div class="chw">${slDakBars(x, I, 936, 640, 28, false)}</div>`;
    return slFrame('s', I, _t('ΔΑΚ'), _t('Ο δείκτης της ΚΟΕ: χεριές + δευτερόλεπτα ανά 10 μ. κάθε 50άρι · όσο μικρότερος, τόσο πιο αποδοτική η κολύμβηση'), body, n, N, 'sdkp');
  }

  /**
   * The slides of a report (x as for document): { html, video: n, social: n } — the sections of the 16:9 slides (class "v") and of the
   * 4:5 posts (class "s"), each its own size, one under the other; Kinovea renders each section as a picture. opts.short: the slides of
   * the pages of the short analysis.
   */
  function slides(x, opts) {
    opts = opts || {};
    const I = info(x);
    footText = _t('Kinovea Swim · Ανάλυση αγώνα') + (I.competition ? ' · ' + I.competition : '');
    const R = recommendations(x);
    const title = [I.title, I.who, I.competition].filter(s0 => s0).join(' · ');
    const wrap = (video, social) => `<!doctype html><html lang="${inEnglish() ? 'en' : 'el'}"><head><meta charset="utf-8"><title>${esc(title)}</title><style>${SLIDE_CSS}</style></head><body>${video.join('\n')}\n${social.join('\n')}</body></html>`;
    // (2.33.0) A relay: each leg as its own race, each exchange with its two frames.
    const rl = relaySlides(x, I, R, opts);
    if (rl) return { html: wrap(rl.video, rl.social), video: rl.video.length, social: rl.social.length, kinds: rl.kinds };
    let kinds = plan(x, I, R).map(f => f.kind);
    if (opts.short) kinds = kinds.filter(k0 => SHORT_PAGES.indexOf(k0) >= 0);
    else kinds.push('splits');
    // (2.37.0) The race at a glance right after the first slide (also in the short one).
    if (kinds[0] === 'overview') kinds.splice(1, 0, 'glance');
    const V = { overview: vOverview, glance: vGlance, phases: vPhases, conclusion: vConclusion, dak: vDak, legs: vLegs, speed: vSpeed, composition: vComposition,
      styles: vStyles, pace: vPace, strokes: vStrokes, start: vStart, turns: vTurns, splits: vSplits };
    kinds = kinds.filter(k0 => V[k0] && (k0 !== 'phases' || (R.levels || []).length));
    const video = kinds.map((k0, i) => V[k0](x, I, R, i + 1, kinds.length));
    // The posts: the race's own numbers.
    const a = x.race;
    const S0 = [sCover, sGlance, sSplits, a.rows.some(r => ok(r.vel)) ? sSpeed : null, sStart, realTurns(a).length ? sTurns : null,
      a.rows.some(r => ok(r.sr)) ? sStrokes : null, a.blocks.some(bk => ok(bk.dak)) && !I.im ? sDak : null].filter(f => f);
    const social = S0.map((f, i) => f(x, I, i + 1, S0.length));
    return { html: wrap(video, social), video: video.length, social: social.length, kinds };
  }

  // ---------------------------------------------------------------------------------------------------------------------------
  // (2.39.0) The slides of a technique analysis (the starts and the turns of a training video), as the analyst asked («να βγαίνουν
  // και να παίζουν και στο τέλος του βίντεο»), in the style of the slides of a race (the mockups of 05.12.2026): at the end of the video
  // (16:9) the analysis at a glance (the tiles of the PDF with the previous analysis and elite, the evaluation), the best start and the
  // best turn with their strips and their speed by 5, the attempts, the snapshots with their angles and the evaluation; for the social
  // media of the federation (4:5) a cover, the best start, the best turn, the attempts and the snapshots, with the analysis's own numbers
  // only. The numbers come ready from the Apps Script (SwimRaceAnalysis.gs swimTechSlideData_: the same as the PDF of the technique,
  // the tiles as its tiles, the attempts as its table of the attempts); the frames of the snapshots are put in by Kinovea
  // ({{SNAP:id}}), the frame of the cover too ({{FRAME}}: the entry of the best start, else the touch of the best turn).
  // ---------------------------------------------------------------------------------------------------------------------------

  /** The seconds of each slide of a technique analysis in the video (Kinovea 2.50.0 reads data-seconds; at most 20). */
  const TECH_SECONDS = { glance: 8, start: 6, turn: 6, attempts: 6, snaps: 6, eval: 8 };
  /** The colours of the stretches of the strips (as the strip of the start of a race). */
  const TECH_ZONE = { flight: '#5A8EDC', uw: '#2BB3A0', swim: '#F08A3E', approach: '#8DB7F2', mixed: '#4AA2C8', late: '#9AA27A' };

  /** The names of a technique analysis on its slides: the athlete, the style and the category, the foot, the unit of the pool. */
  function techInfo(t) {
    const ev = t.ev || { unit: 'm', pool: 25, mark: null };
    const yd = ev.unit === 'yd';
    return { ev, u: U(ev), uu: yd ? 'yd' : _t('μ.'), who: t.athlete || '', title: _t('Τεχνική ανάλυση'),
      kind: [t.styleName, t.gender].filter(s0 => s0).join(' '), foot: [_t('Kinovea Swim · Τεχνική ανάλυση'), t.where, t.date].filter(s0 => s0).join(' · ') };
  }

  /** The frame of a slide of a technique analysis (as slFrame: the strip, the event and the athlete, the logo, the title, the counter). */
  function tFrame(kind, I, title, sub, body, n, N, cls, seconds) {
    return `<section class="sl ${kind}${cls ? ' ' + cls : ''}"${seconds ? ` data-seconds="${seconds}"` : ''}>
      <div class="sl-strip"></div>
      <div class="sl-top"><div class="sl-ev"><b>${esc(I.title)}</b>${I.kind ? ` <span class="sl-cat">${esc(I.kind)}</span>` : ''}${I.who ? `<i>·</i>${esc(I.who)}` : ''}</div><img class="sl-logo" src="{{LOGO}}" alt=""></div>
      ${title ? `<div class="sl-hd"><h1><span class="tmark"></span>${esc(title)}</h1>${sub ? `<p>${sub}</p>` : ''}</div>` : ''}
      <div class="sl-bd">${body}</div>
      <div class="sl-ft"><span>${esc(I.foot)}</span><span class="sl-n">${n} / ${N}</span></div>
    </section>`;
  }

  /** A Δ of the PDF of the technique as a chip, its colour as there: g better (blue), r worse (orange), n the same or no «better». */
  const tChip = (d, st, n) => d === null || d === undefined || !isFinite(d) ? '' : `<span class="chip ${st === 'g' ? 'g' : st === 'r' ? 'l' : 'n'}">${S(d, n)}</span>`;

  /** The lines of a tile with the previous analysis and elite, as the tiles of the PDF: «12/11 0.72 −0.02». */
  function tVs(tl) {
    const line = o => o ? `<span>${esc(o.label)} ${o.v === null ? '–' : F(o.v, tl.n)} ${tChip(o.d, o.st, tl.n)}</span>` : '';
    const out = [line(tl.prev), line(tl.elite)].filter(s0 => s0);
    return out.length ? `<div class="sl-vs">${out.join('')}</div>` : '';
  }

  /** A time of a moment of a strip: «−2.62 s» (a minus, not a hyphen). */
  const tSec = v => (v < 0 && Math.round(Math.abs(v) * 100) > 0 ? '−' : '') + F(Math.abs(v)) + ' s';

  /** The name, the unit and the line under a value of the tiles at a glance (the tiles of the PDF). head: the entry of the head. */
  function tMeta(I, kind, key, head) {
    const M15 = dLab(I.ev, 15);
    const T = {
      blockTime: [_t('Αποδέσμευση'), 's', _t('από το σήμα')],
      t15: [_l`Στα ${M15}${I.u}`, 's', _t('από το σήμα')],
      entryDist: [head ? _t('Είσοδος κεφαλιού') : _t('Είσοδος'), I.uu, _l`${I.uu} από τον τοίχο`],
      kicks: [_t('Δελφινισμοί'), '', _t('υποβρύχιοι')],
      breakoutDist: [_t('Έξοδος'), I.uu, _l`${I.uu} από τον τοίχο`],
      turnTime: [_t('Χρόνος στροφής'), 's', _t('τελ. χεριά → αποκόλληση')],
      out15: [_l`Τοίχος → +${M15}${I.u}`, 's', _t('από την επαφή')],
      inOut15: [_l`−5 → +${M15}${I.u}`, 's', _t('όλη η στροφή')]
    };
    return T[key] || [key, '', ''];
  }

  /** The value that made an attempt the best (as the panel of Kinovea): its short name. */
  function tBestName(I, kind, key) {
    const M15 = dLab(I.ev, 15);
    const T = { t15: M15 + I.u, t10: '10' + I.u, t5: '5' + I.u, blockTime: _t('αποδέσμευση'), inOut15: `−5 → +${M15}${I.u}`, out15: _l`τοίχος → +${M15}${I.u}`,
      inOut10: `−5 → +10${I.u}`, out10: _l`τοίχος → +10${I.u}`, turnTime: _t('χρόνος στροφής') };
    return T[key] || '';
  }

  /** «3 εκκινήσεις και 2 στροφές». */
  function tCount(t) {
    const s0 = t.starts.length, s1 = t.turns.length;
    return [s0 ? (s0 === 1 ? _t('1 εκκίνηση') : _l`${s0} εκκινήσεις`) : '', s1 ? (s1 === 1 ? _t('1 στροφή') : _l`${s1} στροφές`) : ''].filter(q => q).join(_t(' και '));
  }

  /**
   * A strip of a technique slide, as the strip of the start of a race (slStartTrack): from 'from' to 'to' (the start 0 → 15, a turn
   * −5 → +15), the moments over it (their names, their times, the distance from the wall in cyan), the stretches on it with their
   * colours and names (a name only where it fits), the speed of each under it; the labels apart from each other (spreadLabels). o: { w,
   * fs, from, to, moments: [{ d, t, name, dist, wall }], stretch(A, B) → { name, short, color, v } }.
   */
  function tTrack(I, o) {
    const fs = o.fs, w = o.w, h = fs * 7.4, x0 = fs * 1.2, x1 = w - fs * 1.6, yT = fs * 3.3, th = fs * 1.5;
    const Xd = d => x0 + (x1 - x0) * (d - o.from) / (o.to - o.from);
    const ms = o.moments.filter(e => ok(e.d) && ok(e.t) && e.d >= o.from - 1e-9 && e.d <= o.to + 1e-9);
    let g = `<rect x="${x0}" y="${yT}" width="${(x1 - x0).toFixed(1)}" height="${th}" rx="${th / 2}" fill="rgba(255,255,255,0.08)"/>`;
    const vs = [];
    for (let i = 0; i < ms.length - 1; i++) {
      const A = ms[i], B = ms[i + 1], sg = o.stretch(A, B), xa = Xd(A.d), xb = Xd(B.d);
      if (!sg || xb - xa < 2) continue;
      g += `<rect x="${(xa + 3).toFixed(1)}" y="${yT}" width="${Math.max(2, xb - xa - 6).toFixed(1)}" height="${th}" rx="${th / 2}" fill="${sg.color}"/>`;
      const room = xb - xa - fs * 0.8, name = textW(sg.name, fs * 0.8, 1.08) <= room ? sg.name : sg.short && textW(sg.short, fs * 0.8, 1.08) <= room ? sg.short : '';
      if (name) g += `<text x="${((xa + xb) / 2).toFixed(1)}" y="${(yT + th * 0.5 + fs * 0.33).toFixed(1)}" text-anchor="middle" font-size="${fs * 0.8}" font-weight="800" fill="#0B111A">${esc(name)}</text>`;
      if (ok(sg.v)) vs.push({ x: (xa + xb) / 2, v: sg.v });
    }
    const vAt = spreadLabels(vs.map(q => ({ x: q.x, anchor: 'middle', w: textW(F(q.v), fs * 0.95, 1.08) + textW(' m/s', fs * 0.7) })), 0, w, fs * 0.6);
    vs.forEach((q, i) => { g += `<text x="${vAt[i].x.toFixed(1)}" y="${(yT + th + fs * 1.75).toFixed(1)}" text-anchor="${vAt[i].anchor}" font-size="${fs * 0.95}" font-weight="800" fill="#FFFFFF">${F(q.v)} <tspan font-size="${fs * 0.7}" font-weight="600" fill="${K.dim}">m/s</tspan></text>`; });
    const valText = e => tSec(e.t) + (e.dist ? ' · ' + F(e.d) + I.u : '');
    const at = spreadLabels(ms.map((e, i) => ({ x: Xd(e.d), anchor: i === 0 ? 'start' : i === ms.length - 1 ? 'end' : 'middle',
      w: Math.max(textW(upper(e.name), fs * 0.8, 1.04), textW(valText(e), fs * 1.05, 1.08)) })), 0, w, fs * 0.6);
    ms.forEach((e, i) => {
      const xx = Xd(e.d), tx = at[i].x, anchor = at[i].anchor;
      g += `<line x1="${xx.toFixed(1)}" x2="${xx.toFixed(1)}" y1="${yT - fs * 0.5}" y2="${yT + th + fs * 0.5}" stroke="${e.wall ? K.cyan : '#FFFFFF'}" stroke-width="${e.wall ? 5 : 3}"/>`;
      g += `<text x="${tx.toFixed(1)}" y="${(yT - fs * 1.75).toFixed(1)}" text-anchor="${anchor}" font-size="${fs * 0.8}" fill="${K.dim}" font-weight="700">${esc(upper(e.name))}</text>`;
      g += `<text x="${tx.toFixed(1)}" y="${(yT - fs * 0.6).toFixed(1)}" text-anchor="${anchor}" font-size="${fs * 1.05}" fill="#FFFFFF" font-weight="800">${tSec(e.t)}${e.dist ? ` <tspan fill="${K.cyan}">· ${F(e.d)}${I.u}</tspan>` : ''}</text>`;
    });
    return `<svg class="slc" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}" xmlns="http://www.w3.org/2000/svg">${g}</svg>`;
  }

  /** The strip of a start: the block (the push-off in backstroke), the entry, the breakout, the 15, with the flight, the under water and the swimming. */
  function tStartTrack(t, I, a, w, fs, head) {
    const v = a.v, M = MK(I.ev);
    const first = t.style === 'bk' ? _t('Ώθηση') : _t('Βατήρας'), entry = head ? _t('Είσοδος κεφαλιού') : _t('Είσοδος');
    const moments = [{ d: 0, t: v.blockTime, name: first }, { d: v.entryDist, t: v.entryTime, name: entry, dist: true, k: 'entry' },
      { d: v.breakoutDist, t: v.breakoutTime, name: _t('Έξοδος'), dist: true, k: 'out' }, { d: M, t: v.t15, name: dLab(I.ev, 15) + I.u, k: 'end' }];
    const kicks = ok(v.kicks) ? _l`Υποβρύχια φάση · ${F(v.kicks, 0)} δελφ.` : _t('Υποβρύχια φάση');
    return tTrack(I, { w, fs, from: 0, to: M, moments, stretch: (A, B) => {
      if (A.d === 0 && B.k === 'entry') return { name: _t('Πτήση'), color: TECH_ZONE.flight, v: v.sigEntryVel };
      if (A.d === 0 && B.k === 'out') return { name: _t('Πτήση + υποβρύχια'), short: _t('Πτ. + υποβρ.'), color: TECH_ZONE.mixed };
      if (A.d === 0) return { name: _l`Ως τα ${dLab(I.ev, 15)}${I.u}`, color: TECH_ZONE.flight };
      if (A.k === 'entry' && B.k === 'out') return { name: kicks, short: _t('Υποβρύχια'), color: TECH_ZONE.uw, v: v.uwVel };
      if (A.k === 'entry') return { name: _t('Υποβρύχια + κολύμβηση'), short: _t('Υποβρ. + κολ.'), color: TECH_ZONE.late };
      return { name: _t('Κολύμβηση'), color: TECH_ZONE.swim, v: v.bo15Vel };
    } });
  }

  /** The strip of a turn: −5, the wall, the breakout, +15, with the approach, the under water and the swimming. */
  function tTurnTrack(t, I, a, w, fs) {
    const v = a.v, M = MK(I.ev);
    const moments = [{ d: -5, t: ok(v.in5) ? -v.in5 : NaN, name: '−5' + I.u, k: 'in' }, { d: 0, t: 0, name: _t('Τοίχος'), wall: true, k: 'wall' },
      { d: v.breakoutDist, t: v.breakoutTime, name: _t('Έξοδος'), dist: true, k: 'out' }, { d: M, t: v.out15, name: '+' + dLab(I.ev, 15) + I.u, k: 'end' }];
    const kicks = ok(v.kicks) ? _l`Υποβρύχια φάση · ${F(v.kicks, 0)} δελφ.` : _t('Υποβρύχια φάση');
    return tTrack(I, { w, fs, from: -5, to: M, moments, stretch: (A, B) => {
      if (A.k === 'in') return B.k === 'wall' ? { name: _t('Προσέγγιση'), color: TECH_ZONE.approach, v: v.vApproach } : null;
      if (A.k === 'wall' && B.k === 'out') return { name: kicks, short: _t('Υποβρύχια'), color: TECH_ZONE.uw, v: v.uwVel };
      if (A.k === 'wall') return { name: _t('Υποβρύχια + κολύμβηση'), short: _t('Υποβρ. + κολ.'), color: TECH_ZONE.late };
      return { name: _t('Κολύμβηση'), color: TECH_ZONE.swim, v: v.bo15Vel };
    } });
  }

  /** A tile of an attempt: its name, its value with its unit and a line under it; nothing without the value. */
  const tTile = (lab, v, n, unit, sub) => ok(v) ? `<div class="tl"><div class="lab">${esc(lab)}</div><div class="val">${F(v, n)}${unit ? `<small> ${esc(unit)}</small>` : ''}</div>${sub ? `<div class="sub">${esc(sub)}</div>` : ''}</div>` : '';

  /** The speed by 5 of an attempt (as the PDF: 0 → 5, 5 → 10, 10 → 15; a turn from the wall). */
  function tPer5(I, a, kind) {
    const M15 = dLab(I.ev, 15);
    const items = kind === 'turn' ? [['v0_5', _l`Τοίχος → +5${I.u}`], ['v5_10', `+5 → +10${I.u}`], ['v10_15', `+10 → +${M15}${I.u}`]]
      : [['v0_5', `0 → 5${I.u}`], ['v5_10', `5 → 10${I.u}`], ['v10_15', `10 → ${M15}${I.u}`]];
    const have = items.filter(q => ok(a.v[q[0]]));
    if (!have.length) return '';
    return `<div class="sl-sub2">${esc(_l`Ταχύτητα ανά 5${I.u}`)}</div><div class="strip">${have.map(q => `<div class="st"><div class="st-l">${esc(q[1])}</div><div class="st-v">${F(a.v[q[0]])}<small> m/s</small></div></div>`).join('')}</div>`;
  }

  // ---- 16:9: the slides of the video
  function vTGlance(t, I, n, N) {
    const e = t.eval, head = t.means.start.entryHead;
    const tiles = t.tiles.map(tl => {
      const m = tMeta(I, tl.kind, tl.key, head);
      const sub = tl.count > 1 ? (tl.best !== null ? _l`μ.ό. ${tl.count} · καλύτερη ${F(tl.best, tl.n)}` : _l`μ.ό. ${tl.count} προσπαθειών`) : m[2];
      return `<div class="tl"><div class="lab">${esc(m[0])}</div><div class="val">${F(tl.v, tl.n)}${m[1] ? `<small> ${esc(m[1])}</small>` : ''}</div><div class="sub">${esc(sub)}</div>${tVs(tl)}</div>`;
    });
    const two = !!(e && e.scored && e.byKind.start.scored && e.byKind.turn.scored);
    let ev = '';
    if (e && e.scored) {
      const pct = Math.round(100 * e.good / e.scored);
      const pv = e.prev ? `<div class="sl-vs"><span>${esc(e.prev.label)} ${e.prev.good}/${e.prev.scored} ${tChip(e.prev.d, e.prev.st, 0)}</span></div>` : '';
      const split = two ? `<div class="evt-b"><span><em>${esc(_t('Εκκίνηση'))}</em><b>${e.byKind.start.good}<small>/${e.byKind.start.scored}</small></b></span>` +
        `<span><em>${esc(_t('Στροφή'))}</em><b>${e.byKind.turn.good}<small>/${e.byKind.turn.scored}</small></b></span></div>` : '';
      ev = `<div class="tl evt${two ? ' two' : ''}"><div class="evt-a"><div class="lab">${esc(_t('Αξιολόγηση τεχνικής'))}</div><div class="val">${e.good}<small>/${e.scored}</small></div>` +
        `<div class="sub">${esc(_l`σωστά · ${pct}%`)}</div>${pv}</div>${split}</div>`;
    }
    const cells = tiles.length + (ev ? (two ? 2 : 1) : 0), cols = cells <= 4 ? Math.max(1, cells) : Math.ceil(cells / 2);
    const key = [];
    if (t.prev) key.push(`<span><b class="kk">${esc(t.prev.label)}</b>${esc(t.female ? _t('η προηγούμενη ανάλυση της ίδιας αθλήτριας') : _t('η προηγούμενη ανάλυση του ίδιου αθλητή'))}${t.prev.date && t.prev.date !== t.prev.label ? ` (${esc(t.prev.date)})` : ''}</span>`);
    if (t.elite) key.push(`<span><b class="kk">elite</b>${esc(t.elite.label)}</span>`);
    if (key.length) key.push(`<span>${tChip(-0.1, 'g', 2)} ${esc(_t('καλύτερα'))}</span>`, `<span>${tChip(0.1, 'r', 2)} ${esc(_t('χειρότερα'))}</span>`);
    const many = t.starts.length > 1 || t.turns.length > 1;
    const sub = esc(tCount(t) + ' · ' + (many ? _t('οι μέσοι όροι, με την καλύτερη προσπάθεια') : _t('οι τιμές της προσπάθειας')) + (t.prev || t.elite ? _t(' και τις συγκρίσεις') : ''));
    const body = `<div class="gl3${cells > 4 ? '' : ' one'}" style="grid-template-columns: repeat(${cols}, minmax(0, 1fr))">${tiles.join('')}${ev}</div>${key.length ? `<div class="sl-lg tk">${key.join('')}</div>` : ''}`;
    return tFrame('v', I, _t('Με μια ματιά'), sub, body, n, N, 'tgl', TECH_SECONDS.glance);
  }

  function vTStart(t, I, n, N) {
    const a = t.starts[t.best.start], m = t.means.start, many = t.starts.length > 1, head = m.entryHead;
    const sub = (key, alone) => many && ok(m.v[key]) ? _l`μ.ό. ${t.starts.length}: ${F(m.v[key], m.d[key])}` : alone;
    const tiles = [tTile(_t('Αποδέσμευση'), a.v.blockTime, 2, 's', sub('blockTime', _t('από το σήμα'))),
      tTile(head ? _t('Είσοδος κεφαλιού') : _t('Είσοδος'), a.v.entryDist, a.d.entryDist, I.uu, sub('entryDist', ok(a.v.entryTime) ? _l`στα ${F(a.v.entryTime)} s` : '')),
      tTile(_t('Δελφινισμοί'), a.v.kicks, 0, '', sub('kicks', _t('υποβρύχιοι'))),
      tTile(_t('Έξοδος'), a.v.breakoutDist, a.d.breakoutDist, I.uu, sub('breakoutDist', ok(a.v.breakoutTime) ? _l`στα ${F(a.v.breakoutTime)} s` : '')),
      tTile(dLab(I.ev, 15) + I.u, a.v.t15, 2, 's', sub('t15', _t('από το σήμα')))].filter(q => q);
    const body = `<div class="trk">${tStartTrack(t, I, a, 1728, 28, head)}</div><div class="tlr" style="grid-template-columns: repeat(${Math.max(1, tiles.length)}, minmax(0, 1fr))">${tiles.join('')}</div>${tPer5(I, a, 'start')}`;
    const title = many ? _l`Η καλύτερη από ${t.starts.length} (${a.n}η): οι χρόνοι από το σήμα, οι αποστάσεις από τον τοίχο` : _t('Οι χρόνοι από το σήμα, οι αποστάσεις από τον τοίχο');
    return tFrame('v', I, _t('Εκκίνηση'), esc(title), body, n, N, 'stp tst', TECH_SECONDS.start);
  }

  function vTTurn(t, I, n, N) {
    const a = t.turns[t.best.turn], m = t.means.turn, many = t.turns.length > 1, M15 = dLab(I.ev, 15);
    const sub = (key, alone) => many && ok(m.v[key]) ? _l`μ.ό. ${t.turns.length}: ${F(m.v[key], m.d[key])}` : alone;
    const tiles = [tTile(`−5${I.u} → ` + _t('τοίχος'), a.v.in5, 2, 's', sub('in5', _t('η προσέγγιση'))),
      tTile(_t('Χρόνος στροφής'), a.v.turnTime, 2, 's', sub('turnTime', _t('τελ. χεριά → αποκόλληση'))),
      tTile(_t('Δελφινισμοί'), a.v.kicks, 0, '', sub('kicks', _t('υποβρύχιοι'))),
      tTile(_t('Έξοδος'), a.v.breakoutDist, a.d.breakoutDist, I.uu, sub('breakoutDist', ok(a.v.breakoutTime) ? _l`στα ${F(a.v.breakoutTime)} s` : '')),
      tTile(_l`Τοίχος → +${M15}${I.u}`, a.v.out15, 2, 's', sub('out15', _t('από την επαφή'))),
      tTile(`−5 → +${M15}${I.u}`, a.v.inOut15, 2, 's', sub('inOut15', _t('όλη η στροφή')))].filter(q => q);
    const body = `<div class="trk">${tTurnTrack(t, I, a, 1728, 28)}</div><div class="tlr${tiles.length > 5 ? ' n6' : ''}" style="grid-template-columns: repeat(${Math.max(1, tiles.length)}, minmax(0, 1fr))">${tiles.join('')}</div>${tPer5(I, a, 'turn')}`;
    const title = many ? _l`Η καλύτερη από ${t.turns.length} (${a.n}η): οι χρόνοι από την επαφή στον τοίχο` : _t('Οι χρόνοι από την επαφή στον τοίχο');
    return tFrame('v', I, _t('Στροφή'), esc(title), body, n, N, 'stp tst', TECH_SECONDS.turn);
  }

  /** The columns of the table of the attempts of a kind (only those that some attempt has): its name, its key, the main one. */
  function tCols(t, I, kind, narrow) {
    const list = kind === 'turn' ? t.turns : t.starts, M15 = dLab(I.ev, 15);
    const cols = kind === 'turn'
      ? [[_l`−5 → τοίχ.`, 'in5'], [_t('Στροφή'), 'turnTime'], narrow ? null : [_t('Δελφ.'), 'kicks'], [_l`Τοίχ. → +${M15}`, 'out15'], [`−5 → +${M15}`, 'inOut15', true]]
      : [[_t('Αποδ.'), 'blockTime'], [_t('Είσοδος'), 'entryDist'], narrow ? null : [_t('Δελφ.'), 'kicks'], [_t('Έξοδος'), 'breakoutDist'], [M15 + I.u, 't15', true]];
    return cols.filter(c => c && list.some(a => ok(a.v[c[1]])));
  }

  /**
   * The table of the attempts of a kind: a row each (the best marked), the mean of the PDF under them. At most 'max' rows; narrow: without
   * the kicks (the posts, the two tables of the video side by side); big: the rows of a few attempts bigger.
   */
  function tAttempts(t, I, kind, narrow, max, big) {
    const list = kind === 'turn' ? t.turns : t.starts, m = t.means[kind], cols = tCols(t, I, kind, narrow), best = t.best[kind];
    if (!list.length || !cols.length) return '';
    const shown = list.slice(0, max);
    const cell = (a, c) => ok(a.v[c[1]]) ? F(a.v[c[1]], a.d[c[1]]) : '–';
    const rows = shown.map((a, i) => `<tr class="${i === best && list.length > 1 ? 'best' : ''}"><td class="l">${esc(_l`${a.n}η`)}${i === best && list.length > 1 ? ` <span class="bst">${esc(_t('καλύτερη'))}</span>` : ''}</td>` +
      cols.map(c => `<td class="${c[2] ? 'b' : 'c'}">${cell(a, c)}</td>`).join('') + '</tr>').join('');
    const mean = list.length > 1 ? `<tr class="mean"><td class="l">${esc(_t('μ.ό.'))}</td>${cols.map(c => `<td>${ok(m.v[c[1]]) ? F(m.v[c[1]], m.d[c[1]]) : ''}</td>`).join('')}</tr>` : '';
    const more = list.length > shown.length ? `<div class="tmore">${esc(_l`+${list.length - shown.length} ακόμη στο PDF`)}</div>` : '';
    return `<table class="spl tch${shown.length > 7 ? ' sm' : big && shown.length <= 4 ? ' tbig' : ''}"><thead><tr><th></th>${cols.map(c => `<th>${esc(c[0])}</th>`).join('')}</tr></thead><tbody>${rows}${mean}</tbody></table>${more}`;
  }

  function vTAttempts(t, I, n, N) {
    const parts = [], two = t.starts.length > 0 && t.turns.length > 0;
    if (t.starts.length) parts.push(`<div class="tat"><div class="sl-sub2">${esc(_t('Εκκινήσεις'))} <em>${esc(_l`χρόνοι από το σήμα (s) · αποστάσεις από τον τοίχο (${I.uu})`)}</em></div>${tAttempts(t, I, 'start', two, 10, true)}</div>`);
    if (t.turns.length) parts.push(`<div class="tat"><div class="sl-sub2">${esc(_t('Στροφές'))} <em>${esc(_t('χρόνοι από την επαφή στον τοίχο (s)'))}</em></div>${tAttempts(t, I, 'turn', two, 10, true)}</div>`);
    return tFrame('v', I, _t('Οι προσπάθειες'), esc(tCount(t) + ' · ' + _t('η καλύτερη σημειωμένη, ο μέσος όρος από κάτω')), `<div class="tats${parts.length > 1 ? ' two' : ''}">${parts.join('')}</div>`, n, N, 'tatt', TECH_SECONDS.attempts);
  }

  /**
   * The cards of the snapshots (at most 6 on a slide of the video, 4 on a post): the whole frame of the video (Kinovea puts it in, never
   * cut: the angles drawn on it may be at its edges) in a box of 16:9 as big as the slide lets it be, the moment, the attempt, the angle
   * measured on it (else the comment).
   */
  function tSnapCards(t, post) {
    const n = Math.min(post ? 4 : 6, t.snaps.length), cap = 125, gap = 22;
    const W = post ? 936 : 1728, H = post ? 940 : 664;
    // The columns and the rows of each number of snapshots; the width of a frame: the column or the height that is left, the smaller.
    const grid = post ? [[1, 1], [1, 1], [1, 2], [2, 2], [2, 2]][n] : [[1, 1], [1, 1], [2, 1], [3, 1], [2, 2], [3, 2], [3, 2]][n];
    const cols = grid[0], rows = grid[1];
    // Four on a slide of the video: two by two, the words beside the frame (the frames bigger than four in a row).
    const side = !post && n === 4;
    let w = Math.floor(Math.min((W - gap * (cols - 1)) / cols, ((H - gap * (rows - 1)) / rows - cap) * 16 / 9)), card = w;
    if (side) {
      card = Math.floor((W - gap) / 2);
      w = Math.min(Math.floor(((H - gap) / 2) * 16 / 9), card - 250);
    }
    const h = Math.round(w * 9 / 16);
    return `<div class="snps${side ? ' side' : ''}" style="grid-template-columns: repeat(${cols}, ${card}px)">${t.snaps.slice(0, n).map(sn => {
      const name = sn.event || sn.stage || _t('Στιγμιότυπο');
      const meta = [sn.phase, sn.stage && sn.stage !== sn.event ? sn.stage : ''].filter(q => q).join(' · ');
      const ang = sn.angle ? `<span class="ang"><i>${esc(sn.angle.name)}</i><em>${F(sn.angle.deg, 0)}°</em></span>` : sn.comment ? `<span class="cm">${esc(sn.comment)}</span>` : '';
      return `<div class="snp"><div class="snp-img" style="height: ${h}px${side ? `; width: ${w}px` : ''}"><img src="{{SNAP:${sn.id}}}" alt=""></div><div class="snp-t"><b>${esc(name)}</b>${meta ? `<span>${esc(meta)}</span>` : ''}${ang}</div></div>`;
    }).join('')}</div>`;
  }

  function vTSnaps(t, I, n, N) {
    const k = Math.min(6, t.snaps.length);
    const sub = t.snaps.length > k ? _l`${k} από τα ${t.snaps.length} στιγμιότυπα της ανάλυσης, με τις γωνίες τους` : _t('Οι στιγμές της τεχνικής από την ανάλυση, με τις γωνίες τους');
    return tFrame('v', I, _t('Στιγμιότυπα'), esc(sub), tSnapCards(t, false), n, N, 'tsnp', TECH_SECONDS.snaps);
  }

  function vTEval(t, I, n, N) {
    const e = t.eval;
    const parts0 = (e.scored ? 1 : 0) + (e.well.length ? 1 : 0) + (e.fix.length ? 1 : 0);
    // The width of the text of a point in its column, and the height of the list (its title out): as many points as fit, the others in
    // the PDF (a line «+N ακόμη»).
    const colW = (e.scored ? 1728 - 380 - 40 * (parts0 - 1) : 1728 - 40 * (parts0 - 2)) / Math.max(1, parts0 - (e.scored ? 1 : 0)) - 52, budget = 600;
    const tag = k => k === 'turn' ? _t('Στροφή') : _t('Εκκίνηση');
    const ph = k => `<span class="ph ${k === 'turn' ? 'ptu' : 'pst'}">${esc(tag(k))}</span>`;
    const tall = (a, bad) => 28 + 34 * Math.min(2, Math.ceil((textW(upper(tag(a.kind)), 18, 1.2) + 14 + textW(a.text, 27, 1.02) + (bad && a.n > 1 ? 60 : 0)) / colW)) + (bad && a.cue ? 30 : 0) + 14;
    const li = (a, bad) => `<li><span class="tx">${ph(a.kind)}${esc(a.text)}${bad && a.n > 1 ? ` <em class="xn">${a.bad}/${a.n}</em>` : ''}</span>${bad && a.cue ? `<small>${esc(a.cue)}</small>` : ''}</li>`;
    const list = (arr, bad) => {
      let used = 0, k = 0;
      while (k < arr.length && used + tall(arr[k], bad) <= budget - (k + 1 < arr.length ? 44 : 0)) used += tall(arr[k++], bad);
      k = Math.max(1, k);
      return arr.slice(0, k).map(a => li(a, bad)).join('') + (arr.length > k ? `<li class="more">${esc(_l`+${arr.length - k} ακόμη στο PDF`)}</li>` : '');
    };
    let score = '';
    if (e.scored) {
      const pct = Math.round(100 * e.good / e.scored), r = 108, len = 2 * Math.PI * r;
      const ring = `<svg viewBox="0 0 260 260" width="260" height="260"><circle cx="130" cy="130" r="${r}" fill="none" stroke="rgba(255,255,255,0.10)" stroke-width="26"/>` +
        `<circle cx="130" cy="130" r="${r}" fill="none" stroke="${K.cyan}" stroke-width="26" stroke-linecap="round" stroke-dasharray="${(len * pct / 100).toFixed(1)} 999" transform="rotate(-90 130 130)"/>` +
        `<text x="130" y="142" text-anchor="middle" font-size="64" font-weight="800" fill="#fff">${pct}%</text><text x="130" y="184" text-anchor="middle" font-size="24" fill="${K.dim}">${esc(_t('σωστά'))}</text></svg>`;
      score = `<div class="ev-sc">${ring}<div class="ev-n">${e.good}<small> / ${e.scored}</small></div>${e.prev ? `<div class="ev-p">${esc(e.prev.label)}: ${e.prev.good}/${e.prev.scored} ${tChip(e.prev.d, e.prev.st, 0)}</div>` : ''}</div>`;
    }
    const cols = (e.well.length ? `<div class="ev-col ok"><h3>${esc(_t('✓ Σωστά'))}</h3><ul>${list(e.well, false)}</ul></div>` : '') +
      (e.fix.length ? `<div class="ev-col fx"><h3>${esc(_t('↗ Να βελτιωθούν'))}</h3><ul>${list(e.fix, true)}</ul></div>` : '');
    return tFrame('v', I, _t('Αξιολόγηση τεχνικής'), esc(_t('Τα κριτήρια της εκκίνησης και της στροφής, όπως τα βαθμολόγησε ο αναλυτής')),
      `<div class="ev2 p${parts0}${score ? '' : ' nosc'}">${score}${cols}</div>`, n, N, 'tev', TECH_SECONDS.eval);
  }

  // ---- 4:5: the posts (the analysis's own numbers only)
  function sTCover(t, I, n, N) {
    const hasS = t.starts.length > 0, hasT = t.turns.length > 0;
    const pill = hasS && hasT ? _t('ΕΚΚΙΝΗΣΕΙΣ & ΣΤΡΟΦΕΣ') : hasS ? _t('ΕΚΚΙΝΗΣΕΙΣ') : hasT ? _t('ΣΤΡΟΦΕΣ') : _t('ΑΞΙΟΛΟΓΗΣΗ ΤΕΧΝΙΚΗΣ');
    const big = kind => {
      const list = kind === 'turn' ? t.turns : t.starts, a = list[t.best[kind]], key = t.bestKey[kind];
      if (!a || !key || !ok(a.v[key])) return '';
      const lab = (kind === 'turn' ? _t('Στροφή') : _t('Εκκίνηση')) + ' · ' + tBestName(I, kind, key);
      return `<div class="cv-time"><div class="lab">${esc(lab)}</div><div class="big">${F(a.v[key], a.d[key])}</div><div class="cv-sub">${esc(list.length > 1 ? _l`η καλύτερη από ${list.length}` : _t('μία προσπάθεια'))}</div></div>`;
    };
    const times = [big('start'), big('turn')].filter(q => q);
    return `<section class="sl s cover tcv">
      <div class="sl-strip"></div>
      <div class="cv-top"><img class="cv-logo" src="{{LOGO}}" alt=""><div class="cv-kick">${inEnglish() ? '<span>TECHNIQUE ANALYSIS</span>' : 'ΤΕΧΝΙΚΗ ΑΝΑΛΥΣΗ<br><span>TECHNIQUE ANALYSIS</span>'}</div></div>
      <div class="cv-frame"><div class="cv-img"></div><span class="pill">${esc(pill)}</span></div>
      <div class="cv-ev">${esc(t.styleName)}${t.gender ? ` <span>${esc(t.gender)}</span>` : ''}</div>
      <div class="cv-name">${esc(t.athlete)}</div>
      ${t.club ? `<div class="cv-club">${esc(t.club)}</div>` : ''}
      ${times.length ? `<div class="cv-duo${times.length > 1 ? '' : ' one'}">${times.join('')}</div>` : ''}
      <div class="cv-where">${esc([t.where, t.date].filter(q => q).join(' · '))}</div>
      <div class="sl-ft"><span>${esc(I.foot)}</span><span class="sl-n">${n} / ${N}</span></div>
    </section>`;
  }

  function sTStart(t, I, n, N) {
    const a = t.starts[t.best.start], head = t.means.start.entryHead, many = t.starts.length > 1;
    const tiles = [tTile(_t('Αποδέσμευση'), a.v.blockTime, 2, 's', _t('από το σήμα ως τα πόδια')),
      tTile(head ? _t('Είσοδος κεφαλιού') : _t('Είσοδος'), a.v.entryDist, a.d.entryDist, I.uu, ok(a.v.entryTime) ? _l`στα ${F(a.v.entryTime)} s` : ''),
      tTile(_t('Δελφινισμοί'), a.v.kicks, 0, '', _t('υποβρύχιοι')),
      tTile(_t('Έξοδος'), a.v.breakoutDist, a.d.breakoutDist, I.uu, ok(a.v.breakoutTime) ? _l`στα ${F(a.v.breakoutTime)} s` : ''),
      tTile(dLab(I.ev, 15) + I.u, a.v.t15, 2, 's', _t('από το σήμα')),
      tTile(_l`Έξοδος → ${dLab(I.ev, 15)}${I.u}`, a.v.bo15Vel, 2, 'm/s', _t('ταχύτητα'))].filter(q => q);
    const sub = many ? _l`Η καλύτερη από ${t.starts.length} (${a.n}η) · από το σήμα ως τα ${dLab(I.ev, 15)}${I.u}` : _l`Από το σήμα ως τα ${dLab(I.ev, 15)}${I.u}`;
    return tFrame('s', I, _t('Εκκίνηση'), esc(sub), `<div class="trk">${tStartTrack(t, I, a, 936, 24, head)}</div><div class="tl6">${tiles.join('')}</div>`, n, N, 'sst');
  }

  function sTTurn(t, I, n, N) {
    const a = t.turns[t.best.turn], many = t.turns.length > 1, M15 = dLab(I.ev, 15);
    const tiles = [tTile(`−5${I.u} → ` + _t('τοίχος'), a.v.in5, 2, 's', _t('η προσέγγιση')),
      tTile(_t('Χρόνος στροφής'), a.v.turnTime, 2, 's', _t('τελ. χεριά → αποκόλληση')),
      tTile(_t('Δελφινισμοί'), a.v.kicks, 0, '', _t('υποβρύχιοι')),
      tTile(_t('Έξοδος'), a.v.breakoutDist, a.d.breakoutDist, I.uu, ok(a.v.breakoutTime) ? _l`στα ${F(a.v.breakoutTime)} s` : ''),
      tTile(_l`Τοίχος → +${M15}${I.u}`, a.v.out15, 2, 's', _t('από την επαφή')),
      tTile(`−5 → +${M15}${I.u}`, a.v.inOut15, 2, 's', _t('όλη η στροφή'))].filter(q => q);
    const sub = many ? _l`Η καλύτερη από ${t.turns.length} (${a.n}η) · από τα 5${I.u} πριν ως τα ${M15}${I.u} μετά τον τοίχο` : _l`Από τα 5${I.u} πριν ως τα ${M15}${I.u} μετά τον τοίχο`;
    return tFrame('s', I, _t('Στροφή'), esc(sub), `<div class="trk">${tTurnTrack(t, I, a, 936, 24)}</div><div class="tl6">${tiles.join('')}</div>`, n, N, 'sst');
  }

  function sTAttempts(t, I, n, N) {
    const body = (t.starts.length > 1 ? `<div class="sl-sub2">${esc(_t('Εκκινήσεις'))} <em>${esc(_l`χρόνοι από το σήμα (s) · αποστάσεις από τον τοίχο (${I.uu})`)}</em></div>${tAttempts(t, I, 'start', true, t.turns.length > 1 ? 5 : 10)}` : '') +
      (t.turns.length > 1 ? `<div class="sl-sub2">${esc(_t('Στροφές'))} <em>${esc(_t('χρόνοι από την επαφή στον τοίχο (s)'))}</em></div>${tAttempts(t, I, 'turn', true, t.starts.length > 1 ? 5 : 10)}` : '');
    return tFrame('s', I, _t('Οι προσπάθειες'), esc(tCount(t) + _t(' της ανάλυσης')), body, n, N, 'satt');
  }

  function sTSnaps(t, I, n, N) {
    const k = Math.min(4, t.snaps.length);
    const sub = t.snaps.length > k ? _l`${k} από τα ${t.snaps.length} στιγμιότυπα της ανάλυσης, με τις γωνίες τους` : _t('Οι στιγμές της τεχνικής από την ανάλυση, με τις γωνίες τους');
    return tFrame('s', I, _t('Στιγμιότυπα'), esc(sub), tSnapCards(t, true), n, N, 'ssnp');
  }

  /**
   * (2.39.0) The slides of a technique analysis: { html, video, social, kinds }, one HTML page with a section per slide (as slides():
   * class "v" for the video, "s" for the posts; Kinovea makes each a picture with its Edge). t: swimTechSlideData_ of the Apps Script.
   * A slide only with what it shows: no start without a start, no attempts with one attempt of each kind, no snapshots or evaluation
   * without them.
   */
  function techSlides(t, opts) {
    opts = opts || {};
    const I = techInfo(t);
    const has = { start: t.starts.length > 0 && t.best.start >= 0, turn: t.turns.length > 0 && t.best.turn >= 0 };
    const many = t.starts.length > 1 || t.turns.length > 1;
    const V = [];
    if (t.tiles.length || (t.eval && t.eval.scored)) V.push(['glance', vTGlance]);
    if (has.start) V.push(['start', vTStart]);
    if (has.turn) V.push(['turn', vTTurn]);
    if (many) V.push(['attempts', vTAttempts]);
    if (t.snaps.length) V.push(['snaps', vTSnaps]);
    if (t.eval && (t.eval.scored || t.eval.fix.length)) V.push(['eval', vTEval]);
    const video = V.map((v, i) => v[1](t, I, i + 1, V.length));
    const S0 = [];
    if (has.start || has.turn || t.snaps.length) S0.push(sTCover);
    if (has.start) S0.push(sTStart);
    if (has.turn) S0.push(sTTurn);
    if (many) S0.push(sTAttempts);
    if (t.snaps.length) S0.push(sTSnaps);
    const social = S0.map((f, i) => f(t, I, i + 1, S0.length));
    const title = [I.title, I.who, t.where, t.date].filter(q => q).join(' · ');
    const html = `<!doctype html><html lang="${inEnglish() ? 'en' : 'el'}"><head><meta charset="utf-8"><title>${esc(title)}</title><style>${SLIDE_CSS}${TECH_CSS}</style></head><body>${video.join('\n')}\n${social.join('\n')}</body></html>`;
    return { html, video: video.length, social: social.length, kinds: V.map(v => v[0]), posts: S0.length };
  }

  // ---------------------------------------------------------------------------------------------------------------------------
  // (2.40.0) The technique analysis of swimming (Kinovea 2.54.0): a training video of swims of 25 m (race.swimTest «dive»: with a start,
  // «push»: from the water, t = 0 when the feet leave the wall). Each swim on two pages (the mockup of 6.12.2026, the analyst: «εντυπωσιακό
  // pdf αναφοράς … καταννοητό απλό και με όλες τις πληροφορίες»), with the numbers of Kinovea as they came (its video shows the same ones:
  // the 25 m measured as the first 25 m of a race in the pool of the video, 25 m or 50 m, the start or the push-off as the technique
  // analysis), and its comparison
  // (another swim of the same swimmer or of another one, chosen in Kinovea) dashed on the speed and in the tables.

  /** The rounding of the values shown (as F), for the Δ: the difference of what is shown. */
  const swD = (a, b, n) => ok(a) && ok(b) ? Number(F(a, n === undefined ? 2 : n)) - Number(F(b, n === undefined ? 2 : n)) : NaN;
  const swN = x => !ok(x) ? '–' : Math.abs(x - Math.round(x)) < 1e-6 ? String(Math.round(x)) : F(x, 1);

  /** A swim of the payload (race.tech.phases[i] with swimTest, its 25 m in swim): its numbers in one object; null without its 25 m. */
  function swimOf(p, i) {
    const s = p.swim && typeof p.swim === 'object' ? p.swim : null;
    if (!s) return null;
    const rows = (Array.isArray(s.rows) ? s.rows : []).map(r => ({ d: num(r.d), from: num(r.from), t: num(r.t), seg: num(r.seg), v: num(r.v), n: num(r.n),
      sr: num(r.sr), sl: num(r.sl), clean: r.clean === true })).filter(r => ok(r.d)).sort((a, b) => a.d - b.d);
    const at = d => { const r = rows.find(x => x.d === d); return r && ok(r.t) ? r.t : NaN; };
    const clean = rows.find(r => r.clean && ok(r.t) && ok(r.seg)) || null;
    const v = {};
    Object.keys(p.values || {}).forEach(k => { const x = num(p.values[k]); if (ok(x)) v[k] = x; });
    // The clean swimming as Kinovea has it on its video (its rate and length weighted by the time of its segments, its speed its metres over
    // its seconds: in a pool of 25 m the ones of the 15–20, in a pool of 50 m of the 15–25).
    const pick = (x, y) => ok(num(x)) ? num(x) : y;
    return { id: String(p.id || ''), n: num(p.attempt) > 0 ? num(p.attempt) : i + 1, push: s.push === true, pool: num(s.pool) === 50 ? 50 : 25, rows, at, t25: at(25), t15: at(15),
      strokes: num(s.strokes), vel: num(s.vel), dak: num(s.dak), dakStrokes: num(s.dakStrokes), dakTime: num(s.dakTime), strokeMarks: num(s.strokeMarks),
      // (2.41.0) The strokes of the 25 m as the rows of the table add up (the race: in a pool of 50 m to the stroke after the 25, in
      // backstroke without the pull of the breakout); the marks only when Kinovea did not send them.
      nStrokes: pick(s.strokes, num(s.strokeMarks)),
      sr: pick(s.sr, clean ? clean.sr : NaN), sl: pick(s.sl, clean ? clean.sl : NaN), vClean: pick(s.vClean, clean ? clean.v : NaN), v, cmp: swimCmpOf(p.swimCompare) };
  }

  /** The comparison of a swim (its numbers as Kinovea kept them, SwimTestSnapshot): null without its times. */
  function swimCmpOf(c) {
    if (!c || typeof c !== 'object') return null;
    const T0 = c.Times || {}, N0 = c.Strokes || {}, V0 = c.Speeds || {};
    const at = d => num(T0[d] !== undefined ? T0[d] : T0[String(d)]);
    if (!ok(at(25)) && !ok(at(15))) return null;
    const rows = [5, 10, 15, 20, 25].map((d, i, a) => ({ d, from: i ? a[i - 1] : 0, t: at(d), v: num(V0[d] !== undefined ? V0[d] : V0[String(d)]),
      n: num(N0[d] !== undefined ? N0[d] : N0[String(d)]) }));
    const v = {};
    Object.keys(c.Values || {}).forEach(k => { const x = num(c.Values[k]); if (ok(x)) v[k] = x; });
    return { label: String(c.label || _t('Σύγκριση')), same: c.same === true, push: c.Variant === 'push', n: num(c.Attempt), rows, at, t25: at(25), t15: at(15),
      dak: num(c.Dak), dakStrokes: num(c.DakStrokes), dakTime: num(c.DakTime), sr: num(c.Sr), sl: num(c.Sl), vClean: num(c.VClean), strokes: num(c.StrokesAll), v };
  }

  /**
   * The names of a swim test: the event, the swimmer, the date, the zones of its ΔΑΚ (of the 50 m of its style and category in its pool),
   * its pool (Kinovea 2.54.0: in a pool of 50 m the 25 m is the head there and the clean swimming 15–25, as a race in a pool of 50 m has them).
   */
  function swimTestInfo(race, zones) {
    const style = STYLE_NAME[race.style] || STYLE_NAME.fs;
    const z = zones && ok(zones.elite) && ok(zones.high) && ok(zones.avg) && zones.elite <= zones.high && zones.high <= zones.avg ? zones : null;
    const pool = Number(race.pool) === 50 && race.poolUnit !== 'yd' ? 50 : 25, cat = race.gender ? ' ' + dataT(String(race.gender)) : '';
    return { title: _l`25μ. ${style}`, style, cat: race.gender ? dataT(String(race.gender)) : '', who: String(race.athlete || ''), date: String(race.date || ''),
      push: race.swimTest === 'push', zones: z, u: _t(' μ.'), where: [race.location, race.competition].filter(q => q).join(' · '), pool, p50: pool === 50,
      poolName: pool === 50 ? _t('Πισίνα 50μ.') : _t('Πισίνα 25μ.'),
      zonesLabel: pool === 50 ? _l`50μ. ${style}${cat} (πισίνα 50μ.)` : _l`50μ. ${style}${cat} (πισίνα 25μ.)` };
  }

  /** The swims of the analysis with their 25 m (in the order of the video, at most 6) and the names of the report. */
  function swimTestData(race, zones) {
    const phases = (race.tech && Array.isArray(race.tech.phases) ? race.tech.phases : []).filter(p => p && p.swimTest === true);
    const swims = phases.map((p, i) => swimOf(p, i)).filter(m => m && m.rows.some(r => ok(r.t))).slice(0, 6);
    const snaps = race.tech && Array.isArray(race.tech.snapshots) ? race.tech.snapshots : [];
    return { I: swimTestInfo(race, zones), swims, snaps };
  }

  /** The zone of a ΔΑΚ (0 ELITE … 3 ΧΑΜΗΛΟ, -1 without zones) and its colours (the dial on the dark, the ink on the white). */
  const DAK_INK_SW = ['#6E35C9', '#0E8A52', '#8F6200', '#C62D24'];
  const swZone = (I, v) => zoneOf(I.zones, v);

  // ---- The strip of the swim: its stretches (the flight, under the water, the swimming, the finish: in a pool of 25 m the 20–25, none in a
  // pool of 50 m), its marks, its times and their Δ.
  function swStrip(I, m, W, H, big) {
    const c = m.cmp, L = 18, R = 18, X = d => L + (W - L - R) * d / 25, y0 = big ? 92 : 62, h = big ? 54 : 34, fs = big ? 1.75 : 1;
    const Tx = (x, y, s, o) => `<text x="${(+x).toFixed(1)}" y="${(+y).toFixed(1)}" font-size="${((o.fs || 10) * fs).toFixed(1)}" fill="${o.c || '#5B6B7B'}" text-anchor="${o.a || 'middle'}" font-weight="${o.w || 500}"${o.halo ? ` stroke="${o.halo}" stroke-width="${(4 * fs).toFixed(1)}" stroke-linejoin="round" paint-order="stroke"` : ''}>${esc(s)}</text>`;
    const col = { fl: '#D9DEE5', uw: '#BFE6E0', sw: '#CFE0F7', fin: '#DCE8F8' };
    const entry = num(m.v.entryDist), out = num(m.v.breakoutDist), kicks = num(m.v.kicks);
    const uw0 = m.push ? 0 : (ok(entry) ? entry : NaN);
    let g = `<rect x="${X(0)}" y="${y0}" width="${X(25) - X(0)}" height="${h}" rx="7" fill="${col.sw}"/>`;
    if (!m.push && ok(entry)) g += `<rect x="${X(0)}" y="${y0}" width="${X(entry) - X(0) + 8}" height="${h}" rx="7" fill="${col.fl}"/>`;
    if (ok(uw0) && ok(out) && out > uw0) g += `<rect x="${X(uw0)}" y="${y0}" width="${X(out) - X(uw0)}" height="${h}"${m.push ? ' rx="7"' : ''} fill="${col.uw}"/>`;
    if (!I.p50) g += `<rect x="${X(20)}" y="${y0}" width="${X(25) - X(20) - 8}" height="${h}" fill="${col.fin}"/><rect x="${X(25) - 16}" y="${y0}" width="16" height="${h}" rx="7" fill="${col.fin}"/>`;
    [5, 10, 15, 20, 25].forEach(d => { g += `<line x1="${X(d)}" x2="${X(d)}" y1="${y0 - 4}" y2="${y0 + h + 4}" stroke="#14243A" stroke-opacity="${d === 25 ? 1 : 0.55}" stroke-width="${d === 25 ? 2.5 : 1.3}"${d === 25 ? '' : ' stroke-dasharray="3 2"'}/>`; });
    if (m.push) g += `<line x1="${X(0)}" x2="${X(0)}" y1="${y0 - 4}" y2="${y0 + h + 4}" stroke="#14243A" stroke-width="2.5"/>`;
    if (c && ok(num(c.v.breakoutDist))) {
      const cb = num(c.v.breakoutDist);
      g += `<line x1="${X(cb)}" x2="${X(cb)}" y1="${y0}" y2="${y0 + h}" stroke="#8A97A6" stroke-width="1.5" stroke-dasharray="2 2"/>` + Tx(X(cb), y0 - 26 * fs, _l`${c.label}: ${F(cb, 1)}`, { fs: 8.5, c: '#8A97A6', w: 700 });
    }
    if (!m.push && ok(entry)) g += Tx((X(0) + X(entry)) / 2, y0 + h * 0.62, _t('πτήση'), { fs: 10, c: '#3D4B5C', w: 700, halo: col.fl });
    if (ok(uw0) && ok(out) && out > uw0) g += Tx((X(uw0) + X(out)) / 2, y0 + h * 0.62, (m.push ? _t('απώθηση και υποβρύχια') : _t('υποβρύχια')) + (ok(kicks) ? _l` · ${kicks} δελφινισμοί` : ''), { fs: 10, c: '#0E6B62', w: 700, halo: col.uw });
    const swimFrom = ok(out) ? out : 15, swimTo = I.p50 ? 25 : 20;
    g += Tx((X(swimFrom) + X(swimTo)) / 2, y0 + h * 0.62, _t('κολύμβηση') + (ok(m.nStrokes) && m.nStrokes > 0 ? _l` · ${swN(m.nStrokes)} χεριές` : ''), { fs: 10, c: '#1C55B8', w: 700, halo: col.sw });
    if (!I.p50) g += Tx((X(20) + X(25)) / 2, y0 + h * 0.62, _t('τερματισμός'), { fs: 10, c: '#1C55B8', w: 700, halo: col.fin });
    if (!m.push && ok(entry)) g += `<path d="M${X(entry)},${y0 - 2} l-5,-8 h10 Z" fill="#0E6B62"/>` + Tx(X(entry), y0 - 14 * fs, _l`είσοδος ${F(entry, 1)}${I.u}`, { fs: 9.5, c: '#0E6B62', w: 800 });
    if (m.push) g += Tx(X(0), y0 - 14 * fs, _t('αποκόλληση από τον τοίχο · t = 0'), { fs: 9.5, c: '#0E6B62', w: 800, a: 'start' });
    if (ok(out)) g += `<path d="M${X(out)},${y0 - 2} l-5,-8 h10 Z" fill="#E65100"/>` + Tx(X(out), y0 - 14 * fs, _l`έξοδος ${F(out, 1)}${I.u}`, { fs: 9.5, c: '#E65100', w: 800 });
    [5, 10, 15, 20, 25].forEach(d => {
      g += Tx(X(d), y0 + h + 17 * fs, d + I.u, { fs: 9.5, c: '#5B6B7B', w: 700 });
      g += Tx(X(d), y0 + h + 34 * fs, ok(m.at(d)) ? F(m.at(d)) : '–', { fs: 12.5, c: '#14243A', w: 800 });
      const dd = c ? swD(m.at(d), c.at(d)) : NaN;
      if (ok(dd)) g += Tx(X(d), y0 + h + 49 * fs, S(dd), { fs: 10, c: dd < 0 ? '#1C55B8' : dd > 0 ? '#A24A07' : '#5B6B7B', w: 800 });
    });
    g += Tx(X(0), y0 + h + 34 * fs, _t('χρόνος'), { fs: 9.5, c: '#5B6B7B', a: 'start', w: 700 });
    if (c) g += Tx(X(0), y0 + h + 49 * fs, _t('vs σύγκριση'), { fs: 9, c: '#8A97A6', a: 'start' });
    return `<svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}" xmlns="http://www.w3.org/2000/svg" font-family="Inter, sans-serif">${g}</svg>`;
  }

  // ---- The speed of every 5 m: the swim (its value above), its comparison dashed (its value under), the part under the water shaded.
  function swSpeed(I, m, W, H, big) {
    const c = m.cmp, fs = big ? 1.7 : 1, L = 40 * fs, R = 16, TOP = 16 * fs, BOT = 30 * fs;
    const speeds = m.rows.map(r => r.v).concat(c ? c.rows.map(r => r.v) : []).filter(ok);
    if (!speeds.length) return '';
    const lo = Math.max(0, Math.floor((Math.min.apply(null, speeds) - 0.25) / 0.3) * 0.3), hi = Math.ceil((Math.max.apply(null, speeds) + 0.25) / 0.3) * 0.3;
    const X = d => L + (W - L - R) * d / 25, Y = v => TOP + (H - TOP - BOT) * (1 - (v - lo) / (hi - lo));
    const Tx = (x, y, s, o) => `<text x="${(+x).toFixed(1)}" y="${(+y).toFixed(1)}" font-size="${((o.fs || 10) * fs).toFixed(1)}" fill="${o.c || '#5B6B7B'}" text-anchor="${o.a || 'middle'}" font-weight="${o.w || 500}"${o.halo ? ` stroke="${o.halo}" stroke-width="${(4 * fs).toFixed(1)}" stroke-linejoin="round" paint-order="stroke"` : ''}>${esc(s)}</text>`;
    let g = '';
    const step = (hi - lo) / 3;
    for (let k = 0; k <= 3; k++) { const v = lo + step * k; g += `<line x1="${L}" x2="${W - R}" y1="${Y(v)}" y2="${Y(v)}" stroke="#E3E8EE"/>` + Tx(L - 6, Y(v) + 3.5 * fs, F(v, 1), { a: 'end' }); }
    for (let d = 0; d <= 25; d += 5) g += `<line x1="${X(d)}" x2="${X(d)}" y1="${TOP}" y2="${H - BOT}" stroke="#F0F3F7"/>` + Tx(X(d), H - BOT + 15 * fs, d + I.u, {});
    const entry = num(m.v.entryDist), out = num(m.v.breakoutDist), uw0 = m.push ? 0 : entry;
    if (ok(uw0) && ok(out) && out > uw0) g += `<rect x="${X(uw0)}" y="${TOP}" width="${X(out) - X(uw0)}" height="${H - TOP - BOT}" fill="#EEF8F6"/>`;
    const bar = (r, colr, dash, above) => !ok(r.v) ? '' : `<line x1="${X(r.from) + 2}" x2="${X(r.d) - 2}" y1="${Y(r.v)}" y2="${Y(r.v)}" stroke="${colr}" stroke-width="${(dash ? 2.2 : 3.2) * fs}"${dash ? ' stroke-dasharray="6 4"' : ''} stroke-linecap="round"/>` +
      (above ? Tx((X(r.from) + X(r.d)) / 2, Y(r.v) - 8 * fs, F(r.v), { fs: 11, c: colr, w: 800, halo: '#fff' }) : Tx((X(r.from) + X(r.d)) / 2, Y(r.v) + 15 * fs, F(r.v), { fs: 9.5, c: colr, w: 700, halo: '#fff' }));
    m.rows.forEach(r => {
      const o = c ? c.rows.find(q => q.d === r.d) : null;
      const up = !o || !ok(o.v) || Number(F(r.v)) >= Number(F(o.v));
      if (o) g += bar(o, '#8A97A6', true, !up);
      g += bar(r, '#1C55B8', false, up);
    });
    return `<svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}" xmlns="http://www.w3.org/2000/svg" font-family="Inter, sans-serif">${g}</svg>`;
  }

  /** The box of the ΔΑΚ of page 1 as the one of the race report (its dial, the zone, the comparison under it). */
  function swPod(I, m, id) {
    const c = m.cmp;
    const d = dakDial({ S: 190, cx: 141, cy: 77, value: ok(m.dak) ? m.dak : null, zones: I.zones, pb: c && ok(c.dak) ? c.dak : null, ref: null, values: [m.dak], tick: 8, id: id + 'd' });
    const body = 'M0,0 H282 V2 A12,12 0 0 0 270,14 V144 A16,16 0 0 1 254,160 H28 A16,16 0 0 1 12,144 V14 A12,12 0 0 0 0,2 Z';
    const pipe = 'M0,2 A12,12 0 0 1 12,14 V144 A16,16 0 0 0 28,160 H254 A16,16 0 0 0 270,144 V14 A12,12 0 0 1 282,2';
    const zc = d.color;
    const grad = `<linearGradient id="${id}p" x1="-256" y1="0" x2="538" y2="0" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="#00C8FF"/><stop offset="0.27" stop-color="#2E6BD6"/>` +
      `<stop offset="0.4" stop-color="${zc}"/><stop offset="0.6" stop-color="${zc}"/><stop offset="0.73" stop-color="#2E6BD6"/><stop offset="1" stop-color="#E65100"/></linearGradient>` +
      `<radialGradient id="${id}h" cx="141" cy="77" r="128" gradientUnits="userSpaceOnUse"><stop offset="0" stop-color="${zc}" stop-opacity="${I.zones ? 0.26 : 0.14}"/><stop offset="1" stop-color="${zc}" stop-opacity="0"/></radialGradient>` +
      `<clipPath id="${id}c"><path d="${body}"/></clipPath>`;
    const svg = `<svg class="pod-g" width="282" height="164" viewBox="0 0 282 164" xmlns="http://www.w3.org/2000/svg"><defs>${grad}</defs>` +
      `<path d="${body}" fill="${C.ink}"/><g clip-path="url(#${id}c)"><rect x="0" y="0" width="282" height="164" fill="url(#${id}h)"/></g>` +
      `<path d="${pipe}" fill="none" stroke="url(#${id}p)" stroke-width="8" stroke-opacity="0.16" stroke-linejoin="round"/>` +
      `<path d="${pipe}" fill="none" stroke="url(#${id}p)" stroke-width="4" stroke-linejoin="round"/>${d.svg}</svg>`;
    const zone = d.zone >= 0 ? `<div class="pod-z" style="color: ${zc}; background: ${zc}29">${DAK_ZONE[d.zone]}</div>` : _t('<div class="pod-z none">ΧΩΡΙΣ ΖΩΝΕΣ</div>');
    const legs = c && ok(c.dak) ? `<span class="pod-k"><i style="background: #FFFFFF"></i>${esc(c.label)} ${F(c.dak)} ${chip(swD(m.dak, c.dak), 'lower')}</span>` : esc(_t('15 → 25 μ.: χεριές + δευτερόλεπτα'));
    return { color: zc, zone: d.zone, html: `<div class="pod">${svg}<div class="pod-r"><div class="pod-t">ΔΑΚ</div><div class="pod-v">${ok(m.dak) ? F(m.dak) : '–'}</div>${zone}</div><div class="pod-c">${esc(_t('15 → 25 μ.'))}</div><div class="pod-l">${legs}</div></div>` };
  }

  /** The three messages of a swim, written from its numbers (as those of the race: a description, never what to do). */
  function swMessages(I, m) {
    const c = m.cmp, out = [];
    const ob = num(m.v.breakoutDist), kicks = num(m.v.kicks);
    if (c && ok(m.t25) && ok(c.t25)) {
      const gains = m.rows.map(r => { const o = c.rows.find(q => q.d === r.d); const d0 = r.from === 0 ? 0 : m.at(r.from), e0 = r.from === 0 ? 0 : c.at(r.from);
        return { r, d: ok(r.t) && ok(d0) && o && ok(o.t) && ok(e0) ? swD(r.t - d0, o.t - e0) : NaN }; }).filter(x => ok(x.d));
      const best = gains.slice().sort((a, b) => a.d - b.d)[0], lost = gains.filter(x => x.d > 0);
      let s0 = _l`<b>${F(m.t25)}</b> στα 25 μ., <b>${S(swD(m.t25, c.t25))}</b> από ${esc(c.label)}.`;
      if (best && best.d < 0) {
        s0 += ' ' + _l`Το μεγαλύτερο κέρδος στα ${best.r.from}–${best.r.d} μ. (${S(best.d)})`;
        const cb = num(c.v.breakoutDist);
        s0 += best.r.from === 5 && ok(ob) && ok(cb) && ob > cb ? ': ' + _l`έξοδος στα ${F(ob, 1)} μ. αντί ${F(cb, 1)}` + (ok(kicks) && ok(num(c.v.kicks)) ? _l`, με ${kicks} δελφινισμούς αντί ${num(c.v.kicks)}` : '') + '.' : '.';
      }
      if (lost.length === 1) s0 += ' ' + _l`Χάνει μόνο στα ${lost[0].r.from}–${lost[0].r.d} μ. (${S(lost[0].d)}).`;
      out.push(s0);
    } else if (ok(m.t25)) {
      out.push(_l`<b>${F(m.t25)}</b> στα 25 μ.` + (ok(m.t15) ? _l`, στα 15 μ. σε ${F(m.t15)}` : '') + (ok(ob) ? _l`, έξοδος στα ${F(ob, 1)} μ.` : '') +
        (ok(kicks) ? _l` με ${kicks} δελφινισμούς` : '') + '.');
    } else {
      out.push(I.p50 ? _t('Λείπουν τα 25 μ. (W ή T): ο χρόνος των 25 μ., ο ΔΑΚ και η τελευταία πεντάδα δεν μετρήθηκαν.')
        : _t('Λείπει το άγγιγμα στα 25 μ. (W): ο χρόνος των 25 μ., ο ΔΑΚ και η τελευταία πεντάδα δεν μετρήθηκαν.'));
    }
    if (ok(m.dak)) {
      const z = swZone(I, m.dak), zn = z >= 0 ? ` (${DAK_ZONE[z]})` : '';
      let s1 = _l`ΔΑΚ <b>${F(m.dak)}</b>${zn}: ${swN(m.dakStrokes)} χεριές και ${F(m.dakTime)} s από τα 15 ως τα 25 μ.`;
      if (c && ok(c.dak)) {
        const cz = swZone(I, c.dak);
        s1 = _l`ΔΑΚ <b>${F(m.dak)}</b>${zn} έναντι ${F(c.dak)}${cz >= 0 ? ` (${DAK_ZONE[cz]})` : ''}: ${swN(m.dakStrokes)} χεριές και ${F(m.dakTime)} s από τα 15 ως τα 25 μ., αντί ${swN(c.dakStrokes)} και ${F(c.dakTime)}.`;
      } else s1 += '.';
      out.push(s1);
    }
    if (ok(m.vClean) && ok(m.sr) && ok(m.sl)) {
      let s2 = I.p50 ? _l`Καθαρή κολύμβηση (15–25 μ.): <b>${F(m.vClean)} m/s</b> με συχνότητα ${F(m.sr, 1)} και μήκος κύκλου ${F(m.sl)} μ.`
        : _l`Καθαρή κολύμβηση (15–20 μ.): <b>${F(m.vClean)} m/s</b> με συχνότητα ${F(m.sr, 1)} και μήκος κύκλου ${F(m.sl)} μ.`;
      if (c && ok(c.vClean) && ok(c.sr) && ok(c.sl)) {
        const faster = swD(m.vClean, c.vClean) > 0, slower = swD(m.vClean, c.vClean) < 0;
        // The strokes of the clean swimming (the 15–20; in a pool of 50 m the 15–25), of the swim and of its comparison.
        const cleanN = rows => { const ns = (I.p50 ? [20, 25] : [20]).map(d => (rows.find(r => r.d === d) || {}).n); return ns.every(ok) ? ns.reduce((a, b) => a + b, 0) : NaN; };
        const mn = cleanN(m.rows), cn = cleanN(c.rows);
        const fewer = ok(mn) && ok(cn) && mn < cn, more = ok(mn) && ok(cn) && mn > cn, longer = swD(m.sl, c.sl) > 0, shorter = swD(m.sl, c.sl) < 0;
        const how = fewer && longer ? _t(' με λιγότερες και μακρύτερες χεριές') : more && shorter ? _t(' με περισσότερες και κοντύτερες χεριές') : '';
        s2 += ' ' + _l`(${esc(c.label)}: ${F(c.vClean)} m/s, ${F(c.sr, 1)}, ${F(c.sl)} μ.)` + (faster ? _t(': πιο γρήγορα') + how + '.' : slower ? _t(': πιο αργά') + how + '.' : _t(': ίδια ταχύτητα') + how + '.');
      } else s2 += '.';
      out.push(s2);
    }
    return out.slice(0, 3);
  }

  /** Page 1 of a swim: the band with its time, the cards and the dial of its ΔΑΚ, its strip, its speed, its three messages. */
  function swPage1(x, m, n, N) {
    const I = x.I, c = m.cmp, pod = swPod(I, m, 'sw' + n);
    const metaParts = [_l`Κολύμβηση ${m.n}`, I.date, I.poolName, c ? _l`σύγκριση: ${c.label}` : ''].filter(q => q);
    const avgV = ok(m.t25) && m.t25 > 0 ? 25 / Number(F(m.t25)) : NaN;
    const hero = `<div class="hero"><div class="hero-lab">${esc(I.push ? _t('Χρόνος 25 μ. · από την αποκόλληση') : _t('Χρόνος 25 μ.'))}</div><div class="hero-time">${ok(m.t25) ? F(m.t25) : '–'}</div>` +
      `<div class="hero-sub">${ok(avgV) ? `<span>${esc(_l`${F(avgV)} m/s μέση ταχύτητα`)}</span>` : ''}${c ? chip(swD(m.t25, c.t25), 'lower') : ''}</div></div>`;
    const ob = num(m.v.breakoutDist), kicks = num(m.v.kicks);
    const card15 = `<div class="hc"><div class="hc-lab">${esc(_t('Χρόνος 15 μ.'))}</div><div class="hc-val">${ok(m.t15) ? F(m.t15) : '–'}<span class="hc-u"> s</span>${c ? chip(swD(m.t15, c.t15), 'lower') : ''}</div>` +
      `<div class="hc-sub">${ok(ob) ? _l`έξοδος <b>${F(ob, 1)} μ.</b>` : ''}${ok(ob) && ok(kicks) ? ' · ' : ''}${ok(kicks) ? _l`${kicks} δελφινισμοί` : ''}</div>` +
      `<div class="hc-x">${c ? esc(c.label) + ': ' + (ok(c.t15) ? F(c.t15) + ' s' : '–') + (ok(num(c.v.breakoutDist)) ? _l` · έξοδος ${F(num(c.v.breakoutDist), 1)} μ.` : '') : esc(I.push ? _t('από την αποκόλληση από τον τοίχο') : _t('από το σήμα εκκίνησης'))}</div></div>`;
    const cardSwim = `<div class="hc aim"><div class="hc-lab">${esc(I.p50 ? _t('Καθαρή κολύμβηση · 15–25 μ.') : _t('Καθαρή κολύμβηση · 15–20 μ.'))}</div><div class="hc-val">${ok(m.vClean) ? F(m.vClean) : '–'}<span class="hc-u"> m/s</span>${c ? chip(swD(m.vClean, c.vClean), 'higher') : ''}</div>` +
      `<div class="hc-sub">${_l`συχνότητα <b>${ok(m.sr) ? F(m.sr, 1) : '–'}</b> κύκλ./λ.`}<br>${_l`μήκος κύκλου <b>${ok(m.sl) ? F(m.sl) : '–'} μ.</b>`}</div>` +
      `<div class="hc-x">${c ? esc(c.label) + ': ' + (ok(c.vClean) ? F(c.vClean) : '–') + ' m/s · ' + (ok(c.sr) ? F(c.sr, 1) : '–') + ' · ' + (ok(c.sl) ? F(c.sl) : '–') + _t(' μ.') : esc(_t('όπως στην ανάλυση αγώνα'))}</div></div>`;
    const msgs = swMessages(I, m);
    const legend = `<div class="leg"><span><i class="a"></i>${esc(_l`Κολύμβηση ${m.n}`)}</span>${c ? `<span><i class="b"></i>${esc(c.label)}</span>` : ''}<span><i class="u"></i>${esc(_t('υποβρύχια φάση'))}</span></div>`;
    return `<div class="page p1 swt"><div class="band withpod" style="--zc: ${pod.color}">
      <div class="band-top"><span class="kicker">${inEnglish() ? 'SWIM TECHNIQUE' : 'ΤΕΧΝΙΚΗ ΑΝΑΛΥΣΗ ΚΟΛΥΜΒΗΣΗΣ · SWIM TECHNIQUE'}</span><span class="proto">${esc(I.push ? _t('25 μ. · ΑΠΟ ΜΕΣΑ') : _t('25 μ. · ΜΕ ΕΚΚΙΝΗΣΗ'))}</span></div>
      <div class="band-main"><div class="who"><div class="event">${esc(I.title)}${I.cat ? ` <span class="cat">${esc(I.cat)}</span>` : ''}</div><div class="name">${esc(I.who)}</div>
      <div class="meta">${esc(metaParts.join(' · '))}</div></div>${hero}</div></div>
      <div class="heros withpod">${card15}${pod.html}${cardSwim}</div>
      ${section(_t('Η προσπάθεια με μια ματιά'), esc(I.push ? _t('Από την αποκόλληση από τον τοίχο (t = 0): πόσο έμεινε κάτω από το νερό, πού βγήκε, οι χεριές και ο χρόνος σε κάθε 5 μ.') : _t('Πού μπήκε, πόσο έμεινε κάτω από το νερό, πού βγήκε, οι χεριές και ο χρόνος σε κάθε 5 μ.')) + (c ? ' ' + esc(_l`Κάτω από κάθε χρόνο, η διαφορά από ${c.label} (μπλε = πιο γρήγορα).`) : ''))}
      <div class="box">${swStrip(I, m, 700, 160, false)}</div>
      ${section(_t('Η ταχύτητα σε κάθε 5 μ.'), esc(_t('Η μέση ταχύτητα κάθε τμήματος από τα σημάδια, όπως στην ανάλυση αγώνα.')) + (c ? ' ' + esc(_t('Διακεκομμένη: η προσπάθεια της σύγκρισης.')) : ''))}
      <div class="box">${legend}${swSpeed(I, m, 700, 210, false)}</div>
      ${section(_t('Τα 3 βασικά μηνύματα'))}
      <div class="msgs">${msgs.map((t, i) => `<div class="msg"><span class="num">${i + 1}</span><div>${t}</div></div>`).join('')}</div>
      ${foot(n, N)}</div>`;
  }

  /** The tiles of the start (or the push-off) of a swim: its value, the Δ from the comparison, what it is. */
  function swTiles(I, m) {
    const c = m.cmp, v = m.v, cv = c ? c.v : {};
    const tile = (lab, key, n, unit, better, sub) => {
      const x = num(v[key]);
      if (!ok(x)) return '';
      const d = c ? swD(x, num(cv[key]), n) : NaN;
      return `<div class="t2"><div class="l">${esc(lab)}</div><div class="v">${n === 0 ? String(Math.round(x)) : F(x, n)}<small>${esc(unit)}</small>${ok(d) ? chip(d, better, n) : ''}</div><div class="b">${esc(sub || '')}</div></div>`;
    };
    const list = I.push
      ? [tile(_t('Αντίδραση'), 'pushReaction', 2, ' s', 'lower', _t('σήμα → αποκόλληση')), tile(_t('Υποβρύχια φάση'), 'underwater', 2, ' s', null, ok(num(v.uwVel)) ? _l`αποκόλληση → έξοδος · ${F(num(v.uwVel))} m/s` : _t('αποκόλληση → έξοδος')),
        tile(_t('Δελφινισμοί'), 'kicks', 0, '', null, ok(num(v.kickRate)) ? _l`${F(num(v.kickRate), 1)} /s · ${ok(num(v.kickDist)) ? F(num(v.kickDist)) : '–'} μ. ο καθένας` : ''),
        tile(_t('Απόσταση εξόδου'), 'breakoutDist', 1, _t(' μ.'), 'higher', ok(num(v.breakoutTime)) ? _l`έξοδος στα ${F(num(v.breakoutTime))} s` : ''),
        tile(_t('Τοίχος → 5 μ.'), 'out5', 2, ' s', 'lower', _t('από την αποκόλληση')), tile(_t('Τοίχος → 10 μ.'), 'out10', 2, ' s', 'lower', _t('από την αποκόλληση')),
        tile(_t('Έξοδος → 15 μ.'), 'bo15Vel', 2, ' m/s', 'higher', ok(num(v.firstStroke)) ? _l`πρώτη χεριά στα ${F(num(v.firstStroke))} s` : ''),
        tile(_t('Τοίχος → 15 μ.'), 'out15', 2, ' s', 'lower', _t('από την αποκόλληση'))]
      : [tile(_t('Αντίδραση'), 'reaction', 2, ' s', 'lower', _t('σήμα → πρώτη κίνηση')), tile(_t('Αποδέσμευση'), 'blockTime', 2, ' s', 'lower', _t('μπροστινό πόδι φεύγει')),
        tile(_t('Πτήση'), 'flight', 2, ' s', null, _t('αποδέσμευση → είσοδος')), tile(_t('Απόσταση εισόδου'), 'entryDist', 1, _t(' μ.'), 'higher', ok(num(v.entryTime)) ? _l`κεφάλι στο νερό στα ${F(num(v.entryTime))} s` : ''),
        tile(_t('Υποβρύχια φάση'), 'underwater', 2, ' s', null, ok(num(v.uwVel)) ? _l`είσοδος → έξοδος · ${F(num(v.uwVel))} m/s` : _t('είσοδος → έξοδος')),
        tile(_t('Δελφινισμοί'), 'kicks', 0, '', null, ok(num(v.kickRate)) ? _l`${F(num(v.kickRate), 1)} /s · ${ok(num(v.kickDist)) ? F(num(v.kickDist)) : '–'} μ. ο καθένας` : ''),
        tile(_t('Απόσταση εξόδου'), 'breakoutDist', 1, _t(' μ.'), 'higher', ok(num(v.breakoutTime)) ? _l`έξοδος στα ${F(num(v.breakoutTime))} s` : ''),
        tile(_t('Έξοδος → 15 μ.'), 'bo15Vel', 2, ' m/s', 'higher', ok(num(v.firstStroke)) ? _l`πρώτη χεριά στα ${F(num(v.firstStroke))} s` : '')];
    return list.filter(q => q);
  }

  /** The scale of the zones of the ΔΑΚ laid flat (as the dial: SwimDakZones.Scale), the swim on it, its comparison under it. */
  function swDakBar(I, m, W, H) {
    const Z = I.zones;
    if (!Z) return '';
    const span = Math.max(0.6, Z.avg - Z.elite);
    const lo = ok(Z.min) && Z.min < Z.elite ? Z.min : Math.max(0, Math.floor((Z.elite - 0.6 * span) * 2 + 1e-9) / 2);
    const hi = ok(Z.max) && Z.max > Z.avg ? Z.max : Math.ceil((Z.avg + 0.6 * span) * 2 - 1e-9) / 2;
    const X = v => 8 + (W - 16) * (Math.max(lo, Math.min(hi, v)) - lo) / (hi - lo), y = 24, h = 12, cuts = [lo, Z.elite, Z.high, Z.avg, hi];
    const Tx = (x, y0, s, o) => `<text x="${(+x).toFixed(1)}" y="${(+y0).toFixed(1)}" font-size="${o.fs || 10}" fill="${o.c || '#5B6B7B'}" text-anchor="${o.a || 'middle'}" font-weight="${o.w || 500}"${o.ls ? ` letter-spacing="${o.ls}"` : ''}>${esc(s)}</text>`;
    const edge = x0 => x0 < 26 ? 'start' : x0 > W - 26 ? 'end' : 'middle';
    let g = '';
    for (let k = 0; k < 4; k++) g += `<rect x="${X(cuts[k])}" y="${y}" width="${Math.max(0, X(cuts[k + 1]) - X(cuts[k]))}" height="${h}" fill="${DAK_COLOR[k]}"/>` + Tx((X(cuts[k]) + X(cuts[k + 1])) / 2, y + h + 14, DAK_ZONE[k], { fs: 8.5, c: DAK_INK_SW[k], w: 800, ls: '0.06em' });
    [Z.elite, Z.high, Z.avg].forEach(v => { g += Tx(X(v), y + h + 26, F(v), { fs: 8, c: '#8A97A6' }); });
    if (ok(m.dak)) g += `<path d="M${X(m.dak)},${y - 2} l-6,-9 h12 Z" fill="${C.ink}"/>` + Tx(edge(X(m.dak)) === 'start' ? X(m.dak) - 6 : edge(X(m.dak)) === 'end' ? X(m.dak) + 6 : X(m.dak), y - 14, F(m.dak), { fs: 10, c: C.ink, w: 800, a: edge(X(m.dak)) });
    if (m.cmp && ok(m.cmp.dak)) g += `<path d="M${X(m.cmp.dak)},${y + h + 1} l-5,8 h10 Z" fill="#8A97A6"/>`;
    return `<svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}" xmlns="http://www.w3.org/2000/svg" font-family="Inter, sans-serif">${g}</svg>`;
  }

  /** Page 2 of a swim: the start (or the push-off), the swimming every 5 m, the ΔΑΚ, the comparison, the snapshots, how it is measured. */
  function swPage2(x, m, n, N) {
    const I = x.I, c = m.cmp;
    const tiles = swTiles(I, m);
    const rows = m.rows.map(r => {
      const o = c ? c.rows.find(q => q.d === r.d) : null;
      return `<tr><td class="l"><b>${r.from}–${r.d} μ.</b></td><td>${ok(r.seg) ? F(r.seg) : '–'}</td><td>${ok(r.t) ? F(r.t) : '–'}</td><td><b>${ok(r.v) ? F(r.v) : '–'}</b></td>` +
        (c ? `<td>${o && ok(o.v) && ok(r.v) ? chip(swD(r.v, o.v), 'higher') : ''}</td>` : '') +
        `<td${ok(r.n) && r.n > 0 ? '' : ' class="dim"'}>${ok(r.n) && r.n > 0 ? swN(r.n) : '–'}</td><td${r.clean && ok(r.sr) ? '' : ' class="dim"'}>${r.clean && ok(r.sr) ? F(r.sr, 1) : '–'}</td><td${r.clean && ok(r.sl) ? '' : ' class="dim"'}>${r.clean && ok(r.sl) ? F(r.sl) : '–'}</td></tr>`;
    }).join('');
    const avgV = ok(m.t25) ? 25 / Number(F(m.t25)) : NaN, cAvg = c && ok(c.t25) ? 25 / Number(F(c.t25)) : NaN;
    const total = `<tr class="sum"><td class="l">0–25 μ.</td><td>${ok(m.t25) ? F(m.t25) : '–'}</td><td>${ok(m.t25) ? F(m.t25) : '–'}</td><td>${ok(avgV) ? F(avgV) : '–'}</td>` +
      (c ? `<td>${ok(avgV) && ok(cAvg) ? chip(swD(avgV, cAvg), 'higher') : ''}</td>` : '') + `<td>${ok(m.nStrokes) && m.nStrokes > 0 ? swN(m.nStrokes) : '–'}</td><td class="dim">–</td><td class="dim">–</td></tr>`;
    const table = _l`<table class="tbl sm swt-t"><thead><tr><th>Τμήμα</th><th>Χρόνος<br>τμήματος</th><th>Ενδιάμεσος</th><th>Ταχύτητα<br>m/s</th>` +
      (c ? `<th>${_t('vs<br>σύγκριση')}</th>` : '') + _l`<th>Χεριές</th><th>Συχνότητα<br>κύκλ./λ.</th><th>Μήκος<br>κύκλου μ.</th></tr></thead><tbody>` + rows + total + '</tbody></table>';
    const z = swZone(I, m.dak);
    const dakText = ok(m.dak)
      ? `<b>${esc(_l`ΔΑΚ ${F(m.dak)}`)}${z >= 0 ? ' · ' + esc(_l`ζώνη ${DAK_ZONE[z]}`) : ''}</b><br>` +
        esc(I.p50 ? _l`ΔΑΚ = (χεριές + χρόνος από τα 15 ως τα 25 μ.) ÷ 1.0 = (${swN(m.dakStrokes)} + ${F(m.dakTime)}) ÷ 1.0, με τον τύπο της ανάλυσης αγώνα (ανά 10 μ.).`
          : _l`ΔΑΚ = (χεριές + χρόνος από τα 15 ως τα 25 μ.) ÷ 1.0 = (${swN(m.dakStrokes)} + ${F(m.dakTime)}) ÷ 1.0, όπως στην ανάλυση αγώνα σε πισίνα 25μ.`) +
        (I.zones ? ' ' + esc(_l`Ζώνες του ${I.zonesLabel}.`) : ' ' + esc(_t('Χωρίς ζώνες για αυτό το αγώνισμα ακόμη.'))) + (c && ok(c.dak) ? ' ' + esc(_l`Το γκρι ▲: ${c.label} (${F(c.dak)}).`) : '')
      : esc(I.p50 ? _t('Ο ΔΑΚ θέλει τις χεριές και τους χρόνους από τα 15 ως τα 25 μ. (T στα 15, 20 και 25).')
        : _t('Ο ΔΑΚ θέλει τις χεριές και τους χρόνους από τα 15 ως τα 25 μ. (T στα 15 και 20, W στο άγγιγμα).'));
    let cmpBox = '';
    if (c) {
      const line = (lab, a, b, n, better, unit) => ok(a) || ok(b) ? `<tr><td class="l">${esc(lab)}</td><td class="a">${ok(a) ? (n === 0 ? String(Math.round(a)) : F(a, n)) + (unit || '') : '–'}</td><td class="b">${ok(b) ? (n === 0 ? String(Math.round(b)) : F(b, n)) + (unit || '') : '–'}</td><td>${ok(a) && ok(b) ? chip(swD(a, b, n), better, n) : ''}</td></tr>` : '';
      const u = _t(' μ.');
      const lines = [line(_t('Χρόνος 25 μ.'), m.t25, c.t25, 2, 'lower'), line(_t('Χρόνος 15 μ.'), m.t15, c.t15, 2, 'lower'),
        I.push ? '' : line(_t('Αποδέσμευση'), num(m.v.blockTime), num(c.v.blockTime), 2, 'lower'), I.push ? '' : line(_t('Απόσταση εισόδου'), num(m.v.entryDist), num(c.v.entryDist), 1, 'higher', u),
        line(_t('Απόσταση εξόδου'), num(m.v.breakoutDist), num(c.v.breakoutDist), 1, 'higher', u), line(_t('Δελφινισμοί'), num(m.v.kicks), num(c.v.kicks), 0, null),
        line(I.p50 ? _t('Ταχύτητα 15–25 μ.') : _t('Ταχύτητα 15–20 μ.'), m.vClean, c.vClean, 2, 'higher', ' m/s'),
        line(I.p50 ? _t('Συχνότητα 15–25 μ.') : _t('Συχνότητα 15–20 μ.'), m.sr, c.sr, 1, null),
        line(_t('Μήκος κύκλου'), m.sl, c.sl, 2, 'higher', u), line('ΔΑΚ', m.dak, c.dak, 2, 'lower')].join('');
      cmpBox = section(_l`Σύγκριση με ${c.label}`, esc(c.same ? _t('Η ίδια αθλήτρια ή ο ίδιος αθλητής σε άλλη προσπάθεια.') : _t('Άλλος αθλητής ή αθλήτρια: διαλέγεις στο Kinovea με ποια προσπάθεια θα συγκριθεί.'))) +
        `<div class="box"><table class="tbl sm swt-c"><thead><tr><th></th><th>${esc(_l`Κολύμβηση ${m.n}`)}</th><th>${esc(c.label)}</th><th>${esc(_t('Διαφορά'))}</th></tr></thead><tbody>${lines}</tbody></table></div>`;
    }
    const snaps = x.snaps.filter(s => s && s.phase === m.id && s.id).slice(0, 4);
    const frames = snaps.length ? section(_t('Στιγμιότυπα')) + `<div class="frames">${snaps.map(s => `<div class="fr"><img src="{{SNAP:${esc(s.id)}}}" alt=""><div class="tag">${esc([s.event || s.stage || _t('Στιγμιότυπο'), ok(num(s.t)) ? F(num(s.t)) + ' s' : ''].filter(q => q).join(' · '))}</div></div>`).join('')}</div>` : '';
    const how = `<div class="how"><div>${_l`<b>Χρόνοι</b> από ${I.push ? _t('την αποκόλληση') : _t('το σήμα')}· <b>αποστάσεις</b> από τον τοίχο.`}</div><div>${_t('<b>Ταχύτητα τμήματος</b> = 5 μ. ÷ χρόνος του τμήματος.')}</div>` +
      `<div>${_t('<b>Χεριές</b> στα σημάδια όπως στην ανάλυση αγώνα (και μισές).')}</div><div>${_t('<b>Συχνότητα</b> από τους χρόνους των χεριών, στην καθαρή κολύμβηση.')}</div></div>`;
    const headTitle = { title: I.title, who: I.who, pool: _l`Κολύμβηση ${m.n}` };
    return `<div class="page swt">${head(headTitle, _t('Τα νούμερα της προσπάθειας'))}
      ${section(I.push ? _t('Η αποκόλληση και η υποβρύχια φάση') : _t('Η εκκίνηση και η υποβρύχια φάση'), esc(I.push ? _t('Όπως μετά από στροφή στην τεχνική ανάλυση: οι χρόνοι από την αποκόλληση.') : _t('Όπως στην τεχνική ανάλυση εκκινήσεων.')) + (c ? ' ' + esc(_l`Δίπλα σε κάθε τιμή, η διαφορά από ${c.label}.`) : ''))}
      ${tiles.length ? `<div class="tiles2">${tiles.join('')}</div>` : ''}
      ${section(_t('Η κολύμβηση ανά 5 μ.'), esc(I.p50 ? _t('Όπως στην ανάλυση αγώνα σε πισίνα 50μ.: χεριές στα σημάδια, συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–25 μ.).')
        : _t('Όπως στην ανάλυση αγώνα: χεριές στα σημάδια, συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–20 μ.).')))}
      <div class="box">${table}</div>
      <div class="box dakbox"><div class="f">${dakText}</div>${swDakBar(I, m, 320, 66)}</div>
      ${cmpBox}${frames}${how}
      ${foot(n, N)}</div>`;
  }

  /** The styles of the pages of a swim test (after those of the report; only under .swt). */
  const SWT_CSS = `
  .swt .hc .chip { vertical-align: 6px; margin-left: 6px; font-size: 11px; } .swt .hc.aim .hc-sub b { color: ${C.ink}; }
  .swt .leg { display: flex; gap: 16px; justify-content: flex-end; font-size: 9.6px; color: #5B6B7B; margin: 0 2px 2px; flex-wrap: wrap; }
  .swt .leg i { display: inline-block; vertical-align: middle; margin-right: 5px; } .swt .leg .a { width: 18px; height: 3px; background: #1C55B8; }
  .swt .leg .b { width: 18px; border-top: 2px dashed #8A97A6; } .swt .leg .u { width: 14px; height: 9px; background: #EEF8F6; border: 1px solid #BFE6E0; }
  .swt .tiles2 { display: grid; grid-template-columns: repeat(4, 1fr); gap: 7px; }
  .swt .t2 { background: #F4F7FB; border: 1px solid #E3E8EE; border-radius: 9px; padding: 6px 9px; min-width: 0; }
  .swt .t2 .l { font-size: 8.6px; font-weight: 800; letter-spacing: 0.06em; color: #5B6B7B; text-transform: uppercase; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .swt .t2 .v { font-size: 17px; font-weight: 800; color: #14243A; margin-top: 1px; white-space: nowrap; } .swt .t2 .v small { font-size: 10px; color: #5B6B7B; font-weight: 700; margin-left: 2px; }
  .swt .t2 .v .chip { margin-left: 6px; vertical-align: 2px; } .swt .t2 .b { font-size: 9.4px; color: #8A97A6; margin-top: 1px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .swt .swt-t td.dim { color: #8A97A6; } .swt .swt-t tr.sum td { border-top: 1.5px solid #D3DCE6; font-weight: 800; color: ${C.ink}; }
  .swt .swt-c td.a { font-weight: 800; color: ${C.ink}; } .swt .swt-c td.b { color: #5B6B7B; }
  .swt .dakbox { display: grid; grid-template-columns: 1.05fr 1fr; gap: 12px; align-items: center; } .swt .dakbox .f { font-size: 10.4px; color: #3D4B5C; line-height: 1.45; } .swt .dakbox .f b { color: #14243A; }
  .swt .frames { display: grid; grid-template-columns: repeat(4, 1fr); gap: 7px; } .swt .fr { background: #0F2A40; border-radius: 8px; height: 92px; position: relative; overflow: hidden; }
  .swt .fr img { width: 100%; height: 100%; object-fit: cover; display: block; }
  .swt .fr .tag { position: absolute; left: 6px; bottom: 6px; background: rgba(11,17,26,0.8); color: #fff; font-size: 9.5px; font-weight: 800; padding: 2px 6px; border-radius: 5px; }
  .swt .how { display: grid; grid-template-columns: 1fr 1fr; gap: 2px 16px; font-size: 9.4px; color: #5B6B7B; line-height: 1.4; background: #F7F9FB; border-radius: 9px; padding: 6px 11px; margin-top: 8px; }
  .swt .how b { color: #2B3F55; }`;

  /**
   * (2.40.0) The report of a swim test (race.swimTest): two pages for every swim of the video (at most six), { html, pages, title }; null
   * when no swim has its 25 m. zones: the zones of the ΔΑΚ of the 50 m of its style and category in a pool of 25 m (null: none).
   */
  function swimTestDocument(race, zones) {
    const x = swimTestData(race, zones);
    if (!x.swims.length) return null;
    footText = [_t('Kinovea Swim · Τεχνική ανάλυση κολύμβησης'), x.I.where].filter(q => q).join(' · ');
    const N = x.swims.length * 2, pages = [];
    x.swims.forEach((m, i) => { pages.push(swPage1(x, m, 2 * i + 1, N)); pages.push(swPage2(x, m, 2 * i + 2, N)); });
    const title = [x.I.title, x.I.who, x.I.date].filter(q => q).join(' · ');
    return { html: `<!doctype html><html lang="${inEnglish() ? 'en' : 'el'}"><head><meta charset="utf-8"><title>${esc(title)}</title><style>${CSS}${SWT_CSS}</style></head><body>${pages.join('\n')}</body></html>`,
      pages: N, title, x };
  }

  /**
   * (2.40.0) The slides of a swim test for its package (the best swim: the lowest time of 25 m): at a glance (its time, the ΔΑΚ, the clean
   * swimming, its speed with the comparison), its 25 m every 5 m; the posts: the cover and the glance. The numbers of its pages.
   */
  function swimTestSlides(race, zones) {
    const x = swimTestData(race, zones);
    if (!x.swims.length) return null;
    const I = x.I, withTime = x.swims.filter(m => ok(m.t25));
    const m = withTime.length ? withTime.slice().sort((a, b) => a.t25 - b.t25)[0] : x.swims[x.swims.length - 1];
    const c = m.cmp;
    const TI = { ev: { unit: 'm', pool: I.pool }, u: I.u, uu: _t('μ.'), who: I.who, title: _t('Τεχνική ανάλυση κολύμβησης'), kind: [I.style, I.cat].filter(q => q).join(' '),
      foot: [_t('Kinovea Swim · Τεχνική ανάλυση κολύμβησης'), I.where, I.date].filter(q => q).join(' · ') };
    const z = swZone(I, m.dak);
    const tile = (lab, val, unit, sub, d, better, n) => `<div class="tl"><div class="lab">${esc(lab)}</div><div class="val">${val}${unit ? `<small> ${esc(unit)}</small>` : ''}</div>${sub || ok(d) ? `<div class="sub">${esc(sub || '')}${ok(d) ? ' ' + chip(d, better, n === undefined ? 2 : n) : ''}</div>` : ''}</div>`;
    const tiles = [tile(_t('25 μ.'), ok(m.t25) ? F(m.t25) : '–', 's', c ? c.label : (I.push ? _t('από την αποκόλληση') : _t('από το σήμα')), c ? swD(m.t25, c.t25) : NaN, 'lower'),
      tile(_t('15 μ.'), ok(m.t15) ? F(m.t15) : '–', 's', ok(num(m.v.breakoutDist)) ? _l`έξοδος ${F(num(m.v.breakoutDist), 1)} μ.` : '', c ? swD(m.t15, c.t15) : NaN, 'lower'),
      tile('ΔΑΚ', ok(m.dak) ? F(m.dak) : '–', '', z >= 0 ? DAK_ZONE[z] : _t('15 → 25 μ.'), c ? swD(m.dak, c.dak) : NaN, 'lower'),
      tile(_t('Καθαρή κολύμβηση'), ok(m.vClean) ? F(m.vClean) : '–', 'm/s', ok(m.sr) && ok(m.sl) ? _l`${F(m.sr, 1)} κύκλ./λ. · ${F(m.sl)} μ.` : '', c ? swD(m.vClean, c.vClean) : NaN, 'higher')];
    const glanceBody = (w, h) => `<div class="tlr swt-tl" style="grid-template-columns: repeat(4, minmax(0, 1fr))">${tiles.join('')}</div><div class="swt-ch">${swSpeed(I, m, w, h, true)}</div>`;
    const rows = m.rows.map(r => `<tr><td class="l">${r.from}–${r.d} ${esc(_t('μ.'))}</td><td>${ok(r.t) ? F(r.t) : '–'}</td><td class="b">${ok(r.v) ? F(r.v) : '–'}</td><td>${ok(r.n) && r.n > 0 ? swN(r.n) : '–'}</td><td>${r.clean && ok(r.sr) ? F(r.sr, 1) : '–'}</td><td>${r.clean && ok(r.sl) ? F(r.sl) : '–'}</td></tr>`).join('');
    const table = _l`<table class="spl tch tbig"><thead><tr><th></th><th>Ενδιάμεσος</th><th>m/s</th><th>Χεριές</th><th>Συχνότητα</th><th>Μήκος κύκλου</th></tr></thead><tbody>` + rows + '</tbody></table>' +
      (ok(m.dak) ? `<div class="swt-dak">${esc(_l`ΔΑΚ ${F(m.dak)} = (${swN(m.dakStrokes)} χεριές + ${F(m.dakTime)} s) από τα 15 ως τα 25 μ.`)}</div>` : '');
    const titleV = _l`Κολύμβηση ${m.n}` + (c ? ' · ' + _l`σύγκριση: ${c.label}` : '');
    const video = [tFrame('v', TI, _t('Με μια ματιά'), esc(titleV), glanceBody(1728, 430), 1, 2, 'swt-v', 8),
      tFrame('v', TI, _t('Τα 25 μ. ανά 5 μ.'), esc(I.p50 ? _t('Όπως στην ανάλυση αγώνα σε πισίνα 50μ.: συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–25 μ.).')
        : _t('Όπως στην ανάλυση αγώνα: συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–20 μ.).')), table, 2, 2, 'swt-v', 6)];
    const cover = `<section class="sl s cover tcv">
      <div class="sl-strip"></div>
      <div class="cv-top"><img class="cv-logo" src="{{LOGO}}" alt=""><div class="cv-kick">${inEnglish() ? '<span>SWIM TECHNIQUE</span>' : 'ΤΕΧΝΙΚΗ ΑΝΑΛΥΣΗ ΚΟΛΥΜΒΗΣΗΣ<br><span>SWIM TECHNIQUE</span>'}</div></div>
      <div class="cv-frame"><div class="cv-img"></div><span class="pill">${esc(I.push ? _t('25 μ. · ΑΠΟ ΜΕΣΑ') : _t('25 μ. · ΜΕ ΕΚΚΙΝΗΣΗ'))}</span></div>
      <div class="cv-ev">${esc(I.style)}${I.cat ? ` <span>${esc(I.cat)}</span>` : ''}</div>
      <div class="cv-name">${esc(I.who)}</div>
      ${ok(m.t25) ? `<div class="cv-duo one"><div class="cv-time"><div class="lab">${esc(_t('25 μ.'))}</div><div class="big">${F(m.t25)}</div><div class="cv-sub">${esc(ok(m.dak) ? 'ΔΑΚ ' + F(m.dak) : '')}</div></div></div>` : ''}
      <div class="cv-where">${esc([I.where, I.date].filter(q => q).join(' · '))}</div>
      <div class="sl-ft"><span>${esc(TI.foot)}</span><span class="sl-n">1 / 2</span></div>
    </section>`;
    const social = [cover, tFrame('s', TI, _t('Με μια ματιά'), esc(titleV), glanceBody(900, 560), 2, 2, 'swt-s')];
    const title = [TI.title, I.who, I.date].filter(q => q).join(' · ');
    const css = `${SLIDE_CSS}${TECH_CSS}
    .swt-tl .tl .val { font-size: 64px; } .sl.s .swt-tl { grid-template-columns: repeat(2, minmax(0, 1fr)) !important; } .sl.s .swt-tl .tl .val { font-size: 52px; }
    .swt-ch { margin-top: 26px; background: #fff; border-radius: 18px; padding: 14px 18px; } .swt-ch svg { width: 100%; height: auto; display: block; }
    .swt-dak { margin-top: 24px; font-size: 30px; font-weight: 800; color: #fff; }`;
    const html = `<!doctype html><html lang="${inEnglish() ? 'en' : 'el'}"><head><meta charset="utf-8"><title>${esc(title)}</title><style>${css}</style></head><body>${video.join('\n')}${social.join('\n')}</body></html>`;
    return { html, video: video.length, social: social.length, kinds: ['glance', 'table'], posts: social.length };
  }

  /** (2.39.0) The styles of the slides of a technique analysis, after those of the race. */
  const TECH_CSS = `
  .sl-ev { max-width: 1500px; } .sl.s .sl-ev { max-width: 820px; }
  .gl3 { display: grid; gap: 22px; flex: 1 1 auto; grid-auto-rows: 1fr; }
  .gl3 .tl { display: flex; flex-direction: column; justify-content: center; } .gl3 .tl .val { font-size: 72px; } .gl3 .tl .sub { font-size: 21px; }
  .gl3.one .tl .val { font-size: 96px; } .gl3.one .tl .sub { font-size: 25px; } .gl3.one .sl-vs { font-size: 26px; }
  .gl3 .sl-vs { font-size: 22px; margin-top: 14px; flex-direction: column; gap: 6px; }
  .gl3 .evt { border-color: rgba(0,200,255,0.45); background: linear-gradient(160deg, rgba(0,200,255,0.18), rgba(0,200,255,0.04)); } .gl3 .evt .val { color: #5CC8FF; }
  .gl3 .evt.two { grid-column: span 2; flex-direction: row; align-items: center; justify-content: space-between; }
  .evt-b { display: flex; flex-direction: column; gap: 18px; padding-right: 30px; } .evt-b span { font-size: 30px; color: #A9BACB; font-weight: 700; display: flex; align-items: baseline; gap: 14px; justify-content: flex-end; }
  .evt-b em { font-style: normal; font-size: 22px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; } .evt-b b { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 56px; color: #fff; } .evt-b b small { font-size: 30px; color: #A9BACB; font-weight: 700; }
  .sl-lg.tk { margin-top: 22px; gap: 34px; flex-wrap: wrap; } .kk { font-weight: 800; color: #fff; background: rgba(255,255,255,0.12); padding: 2px 10px; border-radius: 6px; margin-right: 10px; }
  .tlr { display: grid; gap: 22px; }
  .tst .tlr .tl { padding: 26px 26px 22px; } .tst .tlr .tl .val { font-size: 66px; } .tst .sl-sub2 { margin: 30px 0 12px; }
  .tlr.n6 .tl { padding: 24px 22px 20px; } .tlr.n6 .tl .lab { font-size: 19px; letter-spacing: 0.04em; } .tlr.n6 .tl .val { font-size: 60px; }
  .tst .strip { margin-top: 4px; } .tst .st { border-bottom-color: #2BB3A0; padding: 20px 26px 18px; } .tst .st-v { font-size: 58px; } .tst .st-v small { font-family: 'Inter', sans-serif; font-size: 22px; color: #A9BACB; font-weight: 600; }
  .tats { display: grid; gap: 50px; flex: 1 1 auto; align-content: start; } .tats.two { grid-template-columns: 1fr 1fr; } .tat { min-width: 0; }
  .tat .sl-sub2 { margin: 0 0 14px; } .sl-sub2 em { font-style: normal; text-transform: none; letter-spacing: 0; font-weight: 600; color: #6F8299; font-size: 21px; margin-left: 12px; }
  .tch { margin-bottom: 8px; } .tch th { font-size: 20px; padding: 0 14px 12px; } .tch td { font-size: 33px; padding: 18px 14px; } .tch td.b { font-size: 44px; }
  .tats.two .tch td { font-size: 30px; padding: 16px 12px; } .tats.two .tch td.b { font-size: 40px; } .tats.two .tch th { padding: 0 12px 12px; }
  .tch.sm td { font-size: 26px; padding: 9px 12px; } .tch.sm td.b { font-size: 32px; }
  .tch.tbig td { font-size: 38px; padding: 24px 14px; } .tch.tbig td.b { font-size: 52px; } .tch.tbig tr.mean td { font-size: 28px; padding-top: 14px; }
  .tats.two .tch.tbig td { font-size: 36px; padding: 22px 12px; } .tats.two .tch.tbig td.b { font-size: 48px; } .tats.two .tch.tbig tr.mean td { font-size: 27px; }
  .tats.two .tch th, .satt .tch th { white-space: nowrap; }
  .tch tr.best td { background: rgba(0,200,255,0.10); } .tch tr.best td.l { color: #fff; }
  .tch .bst { font-size: 17px; font-weight: 800; letter-spacing: 0.06em; text-transform: uppercase; color: #0B111A; background: #00C8FF; padding: 3px 9px; border-radius: 6px; margin-left: 8px; vertical-align: 4px; }
  .tch tr.mean td { color: #8CA0B6; font-size: 24px; border-bottom: 0; padding-top: 10px; } .tch tr.mean td.l { font-weight: 800; }
  .tmore { font-size: 21px; color: #8CA0B6; margin-top: 4px; }
  .satt .sl-sub2 { margin: 14px 0 12px; }
  .snps { display: grid; gap: 22px; flex: 1 1 auto; justify-content: center; align-content: center; }
  .snp { display: flex; flex-direction: column; background: rgba(255,255,255,0.06); border: 1px solid rgba(255,255,255,0.10); border-radius: 22px; overflow: hidden; min-width: 0; }
  .snp-img { position: relative; flex: 0 0 auto; background: #07101C; }
  .snp-img img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: contain; }
  .snps.side .snp { flex-direction: row; } .snps.side .snp-t { justify-content: center; padding: 16px 22px; } .snps.side .snp-t b { white-space: normal; display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; }
  .snps.side .snp-t span { white-space: normal; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; } .snps.side .snp-t .ang { display: block; } .snps.side .snp-t .ang i { white-space: normal; display: block; }
  .snps.side .snp-t .ang em { display: block; margin-top: 2px; font-size: 34px; }
  .snp-t { padding: 14px 20px 16px; display: flex; flex-direction: column; gap: 4px; min-width: 0; } .snp-t b { font-size: 27px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .snp-t span { font-size: 22px; color: #A9BACB; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .snp-t .ang { color: #C9D6E3; display: flex; align-items: baseline; gap: 10px; } .snp-t .ang i { font-style: normal; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .snp-t em { font-style: normal; font-weight: 800; color: #FFD24D; font-size: 26px; flex: 0 0 auto; }
  .ev2 { display: grid; gap: 40px; flex: 1 1 auto; align-items: start; margin-top: 10px; }
  .ev2.p3 { grid-template-columns: 380px 1fr 1fr; } .ev2.p2 { grid-template-columns: 380px 1fr; } .ev2.p2.nosc { grid-template-columns: 1fr 1fr; } .ev2.p1 { grid-template-columns: 1fr; }
  .ev-sc { display: flex; flex-direction: column; align-items: center; background: rgba(255,255,255,0.06); border: 1px solid rgba(255,255,255,0.10); border-radius: 22px; padding: 34px 20px; }
  .ev-sc text { font-family: 'Inter', 'DejaVu Sans', sans-serif; }
  .ev-n { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 70px; font-weight: 800; margin-top: 16px; } .ev-n small { font-size: 34px; color: #A9BACB; }
  .ev-p { font-size: 24px; color: #C9D6E3; margin-top: 8px; }
  .ev-col { min-width: 0; } .ev-col h3 { margin: 0 0 18px; font-size: 34px; font-weight: 800; } .ev-col.ok h3 { color: #5FE3C9; } .ev-col.fx h3 { color: #FFB27A; }
  .ev-col ul { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 14px; }
  .ev-col li { font-size: 27px; line-height: 1.26; background: rgba(255,255,255,0.05); border-radius: 16px; padding: 14px 20px; border-left: 6px solid rgba(255,255,255,0.25); }
  .ev-col li .tx { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
  .ev-col li .ph { display: inline-block; margin: 0 12px 0 0; vertical-align: 3px; padding: 1px 8px; border-radius: 6px; background: rgba(255,255,255,0.07); }
  .ev-col li small { display: block; font-size: 21px; color: #A9BACB; margin-top: 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .ev-col li.more { background: none; border-left-color: transparent; color: #8CA0B6; font-size: 22px; padding: 4px 20px; }
  .ev-col.ok li { border-left-color: #5FE3C9; } .ev-col.fx li { border-left-color: #FF9A4D; } .ev-col li.more { border-left: 0; padding-left: 26px; }
  .ev-col .xn { font-style: normal; font-size: 20px; font-weight: 800; color: #FFB27A; background: rgba(255,154,77,0.16); padding: 1px 8px; border-radius: 6px; margin-left: 6px; }
  .ph { display: block; font-size: 18px; font-weight: 800; letter-spacing: 0.08em; text-transform: uppercase; margin-bottom: 4px; } .ph.pst { color: #7FB0FF; } .ph.ptu { color: #4FD8C5; }
  .cv-sub { font-size: 24px; color: #8CA0B6; font-weight: 600; margin-top: 2px; } .cv-duo { display: grid; grid-template-columns: 1fr 1fr; gap: 30px; margin-top: auto; }
  .cv-duo .cv-time { margin-top: 0; } .cv-duo .big { font-size: 138px; } .cv-duo.one { grid-template-columns: 1fr; } .cv-duo.one .big { font-size: 176px; }
  .tcv .cv-where { margin-top: 12px; }
  `;

  const SLIDE_CSS = `
  * { box-sizing: border-box; }
  html, body { margin: 0; padding: 0; background: #05090F; }
  body { font-family: 'Inter', 'DejaVu Sans', sans-serif; font-variant-numeric: tabular-nums; font-feature-settings: 'tnum' 1, 'cv11' 1; -webkit-print-color-adjust: exact; }
  img[src^="{{"] { visibility: hidden; }
  .sl { position: relative; overflow: hidden; color: #fff; display: flex; flex-direction: column;
    background: radial-gradient(1300px 820px at 92% -12%, rgba(16, 82, 148, 0.85), rgba(16, 82, 148, 0) 72%), radial-gradient(900px 600px at -10% 110%, rgba(0, 200, 255, 0.10), rgba(0, 200, 255, 0) 70%), linear-gradient(165deg, #0B1626 0%, #0D2342 52%, #0A1322 100%); }
  .sl::after { content: ''; position: absolute; inset: 0; pointer-events: none; background: repeating-linear-gradient(90deg, rgba(255,255,255,0.018) 0 2px, transparent 2px 160px); }
  .sl > * { position: relative; z-index: 1; }
  .sl.v { width: 1920px; height: 1080px; padding: 58px 96px 44px; }
  .sl.s { width: 1080px; height: 1350px; padding: 60px 72px 46px; }
  .sl-strip { position: absolute !important; left: 0; right: 0; top: 0; height: 10px; background: linear-gradient(90deg, #00C8FF, #2E6BD6 60%, #E65100); }
  .sl-top { display: flex; justify-content: space-between; align-items: center; min-height: 72px; }
  .sl-ev { font-size: 27px; color: #C9D6E3; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; padding-right: 30px; }
  .sl-ev b { color: #fff; font-weight: 800; } .sl-ev .sl-cat { color: #8CA0B6; } .sl-ev i { font-style: normal; color: #5E7088; margin: 0 14px; }
  .sl-logo { height: 76px; width: auto; flex: 0 0 auto; }
  .sl.s .sl-logo { height: 64px; } .sl.s .sl-ev { font-size: 25px; }
  .sl-hd { margin: 22px 0 26px; }
  .sl-hd h1 { margin: 0; font-family: 'Inter Display', 'Inter', sans-serif; font-weight: 800; font-size: 66px; letter-spacing: -0.015em; line-height: 1.05; display: flex; align-items: center; gap: 22px; }
  .sl.s .sl-hd h1 { font-size: 64px; }
  .tmark { position: relative; display: inline-block; width: 46px; height: 12px; background: #00C8FF; border-radius: 3px; flex: 0 0 auto; }
  .tmark::after { content: ''; position: absolute; right: -4px; top: -16px; width: 12px; height: 44px; background: #00C8FF; border-radius: 3px; }
  .sl-hd p { margin: 12px 0 0; font-size: 27px; color: #A9BACB; line-height: 1.35; max-width: 1500px; }
  .sl.s .sl-hd p { font-size: 26px; }
  .sl-bd { flex: 1 1 auto; min-height: 0; display: flex; flex-direction: column; }
  .sl-ft { display: flex; justify-content: space-between; font-size: 21px; color: #6F8299; border-top: 1px solid rgba(255,255,255,0.10); padding-top: 14px; margin-top: 18px; }
  .sl-n { font-weight: 800; color: #C9D6E3; letter-spacing: 0.06em; }
  .sl-ft > .sl-n { flex: 0 0 auto; white-space: nowrap; padding-left: 30px; align-self: flex-end; }
  .sl-ft.k2 { margin-top: 12px; padding-top: 8px; margin-bottom: -21px; }
  .sl-ft > .sl-k { flex: 0 1 auto; display: grid; grid-template-columns: max-content minmax(0, auto); column-gap: 18px; min-width: 0;
    font-size: 26px; line-height: 1.12; color: #E6EDF5; font-weight: 600; }
  .sl-k .ck { display: contents; } .sl-k .cl { display: flex; align-items: center; white-space: nowrap; } .sl-k .cl svg { margin-right: 14px; }
  .sl-k .cl b { color: #FFFFFF; font-weight: 800; } .sl-k .cv { display: flex; min-width: 0; white-space: nowrap; }
  .sl-k .c-w { flex: 0 1 auto; min-width: 0; overflow: hidden; text-overflow: ellipsis; } .sl-k .c-d { flex: 0 0 auto; }
  .sl-sub2 { font-size: 24px; letter-spacing: 0.1em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; margin: 26px 0 12px; }
  .sl .chip { display: inline-block; font-size: 22px; font-weight: 800; padding: 3px 12px; border-radius: 16px; line-height: 1.3; white-space: nowrap; vertical-align: 2px; }
  .sl .chip.g { background: #1C55B8; color: #fff; } .sl .chip.l { background: #E57B22; color: #0B111A; } .sl .chip.n { background: rgba(255,255,255,0.14); color: #C9D6E3; }
  .sl-vs { display: flex; flex-wrap: wrap; gap: 6px 22px; font-size: 23px; color: #C9D6E3; margin-top: 10px; } .sl-vs span { white-space: nowrap; }
  .sl-lg { display: flex; gap: 40px; justify-content: center; font-size: 23px; color: #C9D6E3; margin-top: 8px; } .sl-lg span { display: inline-flex; align-items: center; gap: 10px; }
  .slc { display: block; overflow: visible; } .slc text { font-family: 'Inter', 'DejaVu Sans', sans-serif; }
  .pill { font-size: 22px; letter-spacing: 0.1em; color: #0B111A; background: #00C8FF; padding: 6px 16px; border-radius: 6px; font-weight: 800; }
  /* tiles */
  .tl { background: rgba(255,255,255,0.06); border: 1px solid rgba(255,255,255,0.10); border-radius: 20px; padding: 22px 26px 20px; min-width: 0; }
  .tl .lab { font-size: 22px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .tl .val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 62px; font-weight: 800; line-height: 1.08; margin-top: 6px; white-space: nowrap; }
  .tl .val small { font-family: 'Inter', sans-serif; font-size: 26px; font-weight: 600; color: #A9BACB; }
  .tl .sub { font-size: 22px; color: #A9BACB; margin-top: 6px; }
  .tl3 { display: grid; grid-template-columns: repeat(3, 1fr); gap: 22px; } .tl4 { display: grid; grid-template-columns: repeat(4, 1fr); gap: 22px; }
  .tl5 { display: grid; grid-template-columns: repeat(5, 1fr); gap: 22px; } .tl6 { display: grid; grid-template-columns: repeat(2, 1fr); gap: 20px; }
  .tl4.fill { flex: 1 1 auto; } .tl4.fill .tl { display: flex; flex-direction: column; justify-content: center; padding: 30px 30px; }
  .tl4.fill .tl .val { font-size: 84px; margin: 14px 0 6px; } .tl4.fill .who { font-size: 28px; font-weight: 700; margin-top: 10px; }
  .tl4.fill .more { display: grid; gap: 14px; margin-top: 34px; padding-top: 24px; border-top: 1px solid rgba(255,255,255,0.12); }
  .tl4.fill .more span { display: flex; justify-content: space-between; font-size: 30px; font-weight: 800; } .tl4.fill .more em { font-style: normal; font-size: 22px; color: #8CA0B6; font-weight: 700; text-transform: uppercase; letter-spacing: 0.06em; }
  /* overview */
  .ov .sl-top { position: absolute; right: 96px; top: 50px; }
  .ov .sl-top .sl-ev { display: none; }
  .ov-top { display: flex; align-items: center; gap: 22px; min-height: 72px; }
  .kick { font-size: 24px; letter-spacing: 0.18em; color: #8CA0B6; font-weight: 700; }
  .ov-main { display: flex; justify-content: space-between; align-items: flex-end; gap: 40px; margin: 34px 0 34px; }
  .ov-who { min-width: 0; flex: 1 1 auto; }
  .ov-ev { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 80px; font-weight: 800; letter-spacing: -0.015em; line-height: 1.02; white-space: nowrap; } .ov-ev span { font-size: 40px; color: #8CA0B6; font-weight: 600; }
  .ov-name { font-size: 50px; font-weight: 700; margin-top: 18px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .ov-meta { font-size: 25px; color: #A9BACB; margin-top: 12px; line-height: 1.35; max-height: 68px; overflow: hidden; }
  .ov-time { text-align: right; flex: 0 0 auto; } .ov-time .lab { font-size: 24px; letter-spacing: 0.14em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .ov-time .big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 196px; font-weight: 800; letter-spacing: -0.03em; line-height: 0.95; margin: 6px 0 14px; }
  .ov-subs { display: flex; gap: 26px; justify-content: flex-end; font-size: 26px; color: #C9D6E3; } .ov-subs span { white-space: nowrap; }
  .hc2s { display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 24px; }
  .hc2 { border-radius: 22px; padding: 22px 28px 20px; background: rgba(255,255,255,0.06); border: 1px solid rgba(255,255,255,0.12); border-top: 6px solid #4C8DFF; min-width: 0; }
  .hc2.dak { border-top-color: #00C8FF; background: linear-gradient(160deg, rgba(0,200,255,0.18), rgba(0,200,255,0.04)); } .hc2.aim { border-top-color: #5FE3C9; background: linear-gradient(160deg, rgba(95,227,201,0.14), rgba(95,227,201,0.03)); }
  .hc2 .lab { font-size: 22px; letter-spacing: 0.1em; text-transform: uppercase; color: #A9BACB; font-weight: 800; }
  .hc2 .val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 76px; font-weight: 800; line-height: 1.05; margin: 6px 0 6px; white-space: nowrap; }
  .hc2.dak .val { color: #5CC8FF; } .hc2 .val small { font-size: 32px; color: #A9BACB; font-weight: 700; }
  .hc2 .val.word { font-size: 52px; margin: 16px 0 14px; } .hc2 .val.word b { color: #5CC8FF; font-size: 0.82em; }
  .hc2 .sub { font-size: 23px; color: #C9D6E3; display: flex; flex-wrap: wrap; gap: 4px 20px; } .hc2 .sub span { white-space: nowrap; }
  .strip { display: flex; gap: 14px; margin-top: 26px; }
  .st { flex: 1 1 0; min-width: 0; border-radius: 16px; padding: 14px 18px 12px; background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.10); border-bottom: 5px solid rgba(255,255,255,0.25); }
  .st.g { border-bottom-color: #4C8DFF; } .st.l { border-bottom-color: #FF9A4D; }
  .st-l { font-size: 21px; color: #8CA0B6; font-weight: 700; } .st-v { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 44px; font-weight: 800; margin: 2px 0; } .st-d { font-size: 21px; color: #C9D6E3; }
  .st.g .st-d { color: #5CC8FF; } .st.l .st-d { color: #FF9A4D; }
  /* phases */
  .pb2 { display: grid; gap: 26px; margin-top: 6px; }
  .pb2-r { display: grid; grid-template-columns: 330px 1fr 330px; gap: 34px; align-items: center; }
  .pb2-r .t { font-size: 40px; font-weight: 800; }
  .pb2-r .bar { position: relative; height: 34px; background: rgba(255,255,255,0.08); border-radius: 17px; }
  .pb2-r .bar i { display: block; height: 100%; border-radius: 17px; background: linear-gradient(90deg, #E07A2E, #F5A35C); } .pb2-r .bar i.up { background: linear-gradient(90deg, #2BB3A0, #5FE3C9); }
  .pb2-r .bar b { position: absolute; top: -10px; bottom: -10px; width: 4px; background: #fff; border-radius: 2px; }
  .pb2-r .v { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 50px; font-weight: 800; text-align: right; white-space: nowrap; } .pb2-r .v small { display: block; font-family: 'Inter', sans-serif; font-size: 23px; color: #A9BACB; font-weight: 700; }
  .mapw .rmap { width: 100%; height: auto; }
  /* conclusion */
  .cc2-top { display: flex; align-items: center; gap: 46px; }
  .cc2-top .big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 150px; font-weight: 800; color: #5CC8FF; line-height: 1; white-space: nowrap; } .cc2-top .big small { font-size: 50px; color: #DCE6F0; }
  .cc2-top .txt { font-size: 30px; color: #C9D6E3; line-height: 1.5; } .cc2-top .txt b { color: #fff; }
  .share2 { display: flex; height: 70px; border-radius: 14px; overflow: hidden; }
  .share2 i { display: flex; align-items: center; justify-content: center; font-style: normal; font-size: 26px; font-weight: 800; color: #fff; white-space: nowrap; overflow: hidden; border-right: 4px solid #0D2342; }
  .share2 i:last-child { border-right: 0; }
  .parts { display: grid; grid-template-columns: repeat(auto-fit, minmax(0, 1fr)); gap: 20px; margin-top: 28px; }
  .part { background: rgba(255,255,255,0.06); border: 1px solid rgba(255,255,255,0.10); border-radius: 18px; padding: 18px 22px; min-width: 0; }
  .part .lab { font-size: 24px; font-weight: 800; display: flex; align-items: center; gap: 12px; } .part .lab i { width: 18px; height: 18px; border-radius: 5px; }
  .part .val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 56px; font-weight: 800; margin: 4px 0; } .part .val.l { color: #FFFFFF; } .part .val.g { color: #5CC8FF; } .part .val small { font-size: 26px; color: #A9BACB; }
  .part .sub { font-size: 21px; color: #A9BACB; }
  .closing { margin-top: 26px; font-size: 34px; font-weight: 800; color: #fff; border-left: 8px solid #00C8FF; padding: 6px 0 6px 24px; }
  /* ΔΑΚ */
  .dk { display: flex; gap: 60px; align-items: stretch; }
  .dk-l { flex: 0 0 470px; display: flex; flex-direction: column; } .dk-l .lab, .sdk .lab { font-size: 24px; letter-spacing: 0.12em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .dk-big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 170px; font-weight: 800; color: #5CC8FF; line-height: 1; margin: 8px 0 6px; }
  .dk-bw { display: grid; gap: 14px; margin-top: 34px; } .dk-bw div { display: flex; align-items: baseline; gap: 16px; font-size: 24px; color: #A9BACB; } .dk-bw b { font-size: 40px; color: #fff; } .dk-bw em { font-style: normal; }
  .dk-bw span { width: 150px; text-transform: uppercase; letter-spacing: 0.06em; font-weight: 800; font-size: 21px; }
  .dk-key { display: flex; gap: 30px; font-size: 22px; color: #C9D6E3; margin-top: auto; flex-wrap: wrap; } .dk-key span { display: inline-flex; align-items: center; gap: 10px; } .dk-key i { width: 22px; height: 22px; border-radius: 6px; }
  .sl.s .dk-key { justify-content: center; margin-top: 18px; }
  /* composition */
  .cp-r { display: grid; grid-template-columns: 330px 1fr 190px; gap: 30px; align-items: center; margin-bottom: 20px; }
  .cp-n { font-size: 30px; font-weight: 700; color: #C9D6E3; } .cp-r.main .cp-n { color: #fff; font-weight: 800; }
  .cp-b { display: flex; height: 100px; border-radius: 16px; overflow: hidden; } .cp-r:not(.main) .cp-b { height: 62px; }
  .cp-b i { display: flex; flex-direction: column; justify-content: center; padding: 0 14px; font-style: normal; color: #fff; white-space: nowrap; overflow: hidden; border-right: 4px solid #0D2342; }
  .cp-b i:last-child { border-right: 0; } .cp-b i span { font-size: 22px; font-weight: 700; } .cp-b i b { font-size: 32px; font-weight: 800; }
  .cp-r:not(.main) .cp-b i span { display: none; } .cp-r:not(.main) .cp-b i b { font-size: 26px; }
  .cp-t { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 50px; font-weight: 800; text-align: right; }
  .cp-lg { display: flex; gap: 34px; font-size: 24px; color: #C9D6E3; margin: 4px 0 6px 360px; } .cp-lg span { display: inline-flex; align-items: center; gap: 10px; } .cp-lg i { width: 22px; height: 22px; border-radius: 6px; }
  .cp-d { display: flex; gap: 36px; align-items: center; margin-top: 46px; font-size: 28px; color: #C9D6E3; flex-wrap: wrap; } .cp-d div { display: flex; gap: 12px; align-items: center; } .cp-d em { font-style: normal; color: #8CA0B6; font-size: 23px; }
  /* pace */
  .pc { display: flex; gap: 50px; } .pc-l { flex: 0 0 1120px; } .pc-r { flex: 1 1 auto; display: grid; gap: 18px; align-content: start; }
  .pc-r .tl { padding: 14px 22px 14px; } .pc-r .tl .val { font-size: 46px; } .pc-r .tl .sl-vs { font-size: 21px; margin-top: 4px; } .pc-r .tl .sub { font-size: 21px; }
  /* strokes */
  .sks { display: grid; grid-template-columns: repeat(3, 1fr); gap: 30px; }
  .sk { background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.10); border-radius: 20px; padding: 20px 22px 6px; }
  .sk .lab { font-size: 22px; letter-spacing: 0.1em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .sk .val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 66px; font-weight: 800; line-height: 1.1; } .sk .val small { font-family: 'Inter', sans-serif; font-size: 26px; color: #A9BACB; font-weight: 600; }
  .sk .sl-vs { font-size: 21px; margin: 4px 0 6px; min-height: 34px; } .sk .slc { width: 100%; height: auto; }
  /* start */
  .trk { margin: 0 0 16px; }
  .stp .tl .val { font-size: 50px; } .stp .tl5 .tl, .stp .tl4 .tl { padding: 14px 22px 12px; } .stp .sl-sub2 { margin: 18px 0 10px; } .stp .sl-hd { margin: 16px 0 14px; }
  .stp .tl .sl-vs { font-size: 20px; gap: 2px 14px; }
  /* turns */
  .trs { display: grid; align-content: start; }
  .tr { display: grid; grid-template-columns: 170px 1fr 450px 430px; gap: 34px; align-items: center; padding: 22px 0; border-bottom: 1px solid rgba(255,255,255,0.10); }
  .tr.h { padding: 0 0 12px; font-size: 21px; color: #8CA0B6; text-transform: uppercase; letter-spacing: 0.08em; font-weight: 800; }
  .tr-hb { display: flex; gap: 34px; } .tr-hb span { display: inline-flex; align-items: center; gap: 10px; } .tr-hb i { width: 24px; height: 16px; border-radius: 4px; }
  .tr-hb i.in { background: #5A8EDC; } .tr-hb i.out { background: #24B3A1; }
  .tr-w { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 54px; font-weight: 800; } .tr-w small { font-size: 24px; color: #A9BACB; margin-left: 4px; }
  .tr-b { display: flex; height: 64px; border-radius: 12px; overflow: hidden; background: rgba(255,255,255,0.05); }
  .tr-b i { display: flex; align-items: center; justify-content: center; font-style: normal; font-weight: 800; font-size: 28px; }
  .tr-b i.in { background: #5A8EDC; color: #0B111A; } .tr-b i.out { background: #24B3A1; color: #0B111A; border-left: 4px solid #0D2342; }
  .tr-t > div { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 62px; font-weight: 800; line-height: 1; white-space: nowrap; } .tr-t small { font-size: 26px; color: #A9BACB; }
  .tr-t .sl-vs { font-size: 21px; margin-top: 8px; gap: 2px 18px; }
  .tr-x { display: grid; grid-template-columns: repeat(3, 1fr); gap: 20px; font-size: 40px; font-weight: 800; text-align: right; } .tr-x small { font-size: 22px; color: #A9BACB; font-weight: 600; }
  .tr.h .tr-x { font-size: 21px; font-weight: 800; }
  .trs.c4 .tr { padding: 12px 0; } .trs.c4 .tr-t > div { font-size: 52px; } .trs.c4 .tr-b { height: 54px; } .trs.c4 .tr-t .sl-vs { margin-top: 4px; }
  .tr-m { margin-top: 24px; font-size: 30px; display: flex; align-items: center; gap: 34px; color: #C9D6E3; } .tr-m b { color: #fff; } .tr-m .sl-vs { margin: 0; } .tr-m em { font-style: normal; font-size: 22px; color: #8CA0B6; }
  /* splits */
  .spl { width: 100%; border-collapse: collapse; }
  .spl th { font-size: 22px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; text-align: right; padding: 0 18px 14px; border-bottom: 2px solid rgba(255,255,255,0.2); }
  .spl th:first-child { text-align: left; }
  .spl td { font-size: 34px; text-align: right; padding: 16px 18px; border-bottom: 1px solid rgba(255,255,255,0.08); color: #C9D6E3; white-space: nowrap; }
  .spl td.l { text-align: left; color: #8CA0B6; font-weight: 700; } .spl td.c { color: #fff; font-weight: 700; } .spl td.b { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 46px; font-weight: 800; color: #fff; }
  .spl.sm td { font-size: 26px; padding: 9px 14px; } .spl.sm td.b { font-size: 32px; }
  .spl.xl td { font-size: 40px; padding: 28px 18px; } .spl.xl td.b { font-size: 62px; } .spl.xl th { font-size: 23px; }
  /* the posts */
  .cover { padding: 56px 64px 46px; }
  .cv-top { display: flex; justify-content: space-between; align-items: center; } .cv-logo { height: 118px; width: auto; }
  .cv-kick { text-align: right; font-size: 24px; letter-spacing: 0.2em; font-weight: 800; color: #fff; line-height: 1.4; } .cv-kick span { color: #00C8FF; }
  .cv-frame { position: relative; height: 500px; margin: 36px 0 30px; border-radius: 30px; overflow: hidden; border: 1px solid rgba(255,255,255,0.14); }
  .cv-img { position: absolute; inset: 0; background: url({{FRAME}}) center / cover no-repeat, repeating-linear-gradient(0deg, #0F3B6E 0 92px, #0C335F 92px 100px); }
  .cv-frame::after { content: ''; position: absolute; inset: 0; background: linear-gradient(180deg, rgba(10,19,34,0) 55%, rgba(10,19,34,0.85) 100%); }
  .cv-frame .pill { position: absolute; left: 26px; bottom: 24px; z-index: 2; }
  .cv-ev { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 60px; font-weight: 800; letter-spacing: -0.01em; } .cv-ev span { font-size: 36px; color: #8CA0B6; font-weight: 600; }
  .cv-name { font-size: 66px; font-weight: 800; margin-top: 8px; line-height: 1.05; }
  .cv-club { font-size: 32px; color: #A9BACB; margin-top: 6px; }
  .cv-time { margin-top: auto; } .cv-time .lab { font-size: 24px; letter-spacing: 0.16em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .cv-time .big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 176px; font-weight: 800; letter-spacing: -0.03em; line-height: 0.95; }
  .cv-where { font-size: 27px; color: #C9D6E3; margin-top: 10px; }
  .ss { flex: 1 1 auto; display: grid; grid-auto-rows: 1fr; gap: 18px; }
  .ss-r { display: grid; grid-template-columns: 170px 1fr 210px; gap: 26px; align-items: center; background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.10); border-radius: 22px; padding: 14px 28px; }
  .ss-d { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 58px; font-weight: 800; } .ss-d small { font-size: 24px; color: #A9BACB; margin-left: 3px; }
  .ss-v { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 66px; font-weight: 800; line-height: 1; display: flex; align-items: baseline; gap: 20px; white-space: nowrap; }
  .ss-v em { font-family: 'Inter', sans-serif; font-style: normal; font-size: 24px; color: #A9BACB; font-weight: 600; }
  .ss-bar { display: flex; align-items: center; gap: 18px; margin-top: 16px; }
  .ss-bar .tr0 { flex: 1 1 auto; height: 14px; background: rgba(255,255,255,0.08); border-radius: 7px; overflow: hidden; } .ss-bar .tr0 i { display: block; height: 100%; border-radius: 7px; background: linear-gradient(90deg, #2E6BD6, #00C8FF); }
  .ss-bar .vv { font-size: 26px; font-weight: 800; white-space: nowrap; } .ss-bar .vv small { font-size: 20px; color: #A9BACB; font-weight: 600; }
  .ss-c { text-align: right; font-family: 'Inter Display', 'Inter', sans-serif; font-size: 40px; font-weight: 800; white-space: nowrap; } .ss-c small { display: block; font-family: 'Inter', sans-serif; font-size: 18px; color: #8CA0B6; letter-spacing: 0.1em; text-transform: uppercase; font-weight: 800; margin-bottom: 4px; }
  .ss.big .ss-d { font-size: 70px; } .ss.big .ss-v { font-size: 92px; } .ss.big .ss-c { font-size: 44px; }
  .ss.sm { gap: 12px; } .ss.sm .ss-r { padding: 8px 26px; } .ss.sm .ss-d { font-size: 44px; } .ss.sm .ss-v { font-size: 50px; } .ss.sm .ss-bar { margin-top: 6px; } .ss.sm .ss-c { font-size: 32px; }
  .chw { flex: 1 1 auto; display: flex; align-items: center; justify-content: center; min-height: 0; }
  .spd .tl3, .ssk .tl3 { gap: 16px; } .sl.s .tl { padding: 18px 20px 16px; } .sl.s .tl .val { font-size: 50px; } .sl.s .tl .lab { font-size: 20px; } .sl.s .tl .sub { font-size: 20px; }
  .sst .trk { margin: 6px 0 26px; } .tl6 { flex: 1 1 auto; grid-auto-rows: 1fr; } .tl6 .tl { display: flex; flex-direction: column; justify-content: center; } .sl.s .tl6 .tl .val { font-size: 74px; }
  .stn { flex: 1 1 auto; display: grid; grid-auto-rows: 1fr; gap: 20px; }
  .stn-r { display: grid; grid-template-columns: 250px 1fr; grid-template-rows: auto auto; align-content: center; gap: 12px 26px; background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.10); border-radius: 22px; padding: 20px 30px; }
  .stn-h { grid-row: 1 / 3; display: flex; flex-direction: column; justify-content: center; } .stn-h span { font-size: 34px; font-weight: 800; } .stn-h em { font-style: normal; font-size: 28px; color: #8CA0B6; margin-top: 4px; }
  .stn-v { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 72px; font-weight: 800; line-height: 1; display: flex; align-items: baseline; gap: 18px; } .stn-v small { font-size: 30px; color: #A9BACB; } .stn-v em { font-family: 'Inter', sans-serif; font-style: normal; font-size: 22px; color: #8CA0B6; font-weight: 700; }
  .stn.big .stn-v { font-size: 96px; }
  .stn-x { display: flex; gap: 30px; font-size: 22px; color: #A9BACB; } .stn-x b { font-size: 36px; color: #fff; } .stn-x small { font-size: 22px; color: #A9BACB; }
  .stn-m { font-size: 30px; color: #C9D6E3; margin-top: 18px; } .stn-m b { color: #fff; }
  .sstw { flex: 1 1 auto; display: flex; margin-top: 26px; } .sst2 { width: 100%; height: 100%; border-collapse: collapse; }
  .sst2 th { font-size: 21px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; text-align: right; padding: 0 14px 12px; border-bottom: 2px solid rgba(255,255,255,0.2); height: 40px; } .sst2 th:first-child { text-align: left; }
  .sst2 td { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 52px; font-weight: 800; text-align: right; padding: 8px 14px; border-bottom: 1px solid rgba(255,255,255,0.08); } .sst2 td.l { font-family: 'Inter', sans-serif; text-align: left; font-size: 30px; color: #8CA0B6; font-weight: 700; }
  .sdk { display: flex; justify-content: space-between; align-items: flex-end; margin-bottom: 6px; } .sdk .dk-big { font-size: 140px; } .sdk .dk-key { flex-direction: column; gap: 10px; margin: 0 0 20px; }
  /* (2.33.0) a relay: the legs as their own races, the exchanges with their frames */
  .sdl { display: block; overflow: visible; } .sdl .dk-n { fill: #8FF3FF; fill-opacity: 0.8; font-family: Bahnschrift, 'Inter', sans-serif; font-weight: 600; }
  .sdl .sdv { font-family: Bahnschrift, 'Inter Display', 'Inter', sans-serif; }
  .ldot { display: inline-block; flex: 0 0 auto; width: 20px; height: 20px; border-radius: 50%; margin-right: 12px; box-shadow: 0 0 0 5px rgba(255,255,255,0.07); vertical-align: -1px; }
  .szc { display: inline-block; font-size: 19px; font-weight: 800; letter-spacing: 0.14em; padding: 2px 12px 2px calc(12px + 0.14em); border-radius: 14px; margin-left: 12px; vertical-align: 5px; font-family: 'Inter', sans-serif; }
  .xz { display: inline-block; font-size: 24px; font-weight: 800; padding: 5px 16px; border-radius: 18px; white-space: nowrap; }
  .xz.z0 { background: rgba(255,84,92,0.22); color: #FF9CA1; } .xz.z1 { background: rgba(77,148,255,0.22); color: #9CC3FF; } .xz.z2 { background: rgba(61,235,160,0.2); color: #7DF5C2; }
  .xz.z3 { background: rgba(255,190,92,0.22); color: #FFD49A; } .xz.z4 { background: rgba(255,128,64,0.22); color: #FFAE85; }
  .xv.z0 { color: #FF9CA1; } .xv.z1 { color: #9CC3FF; } .xv.z2 { color: #7DF5C2; } .xv.z3 { color: #FFD49A; } .xv.z4 { color: #FFAE85; }
  .rlv .ov-main.rlm { margin: 22px 0 30px; } .rlv .ov-time .big { font-size: 168px; }
  .rlo .tl { padding: 24px 26px; } .rlo .tl .lab { display: flex; align-items: center; white-space: nowrap; } .rlo .tl .who { font-size: 30px; margin-top: 8px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .rlo .tl .val { font-size: 80px; margin: 10px 0 4px; } .rlo .tl .sub { font-size: 21px; } .rlo .more { margin-top: 22px; padding-top: 18px; gap: 12px; }
  .rlo .more span { align-items: center; } .rlo .more b { font-weight: 800; display: inline-flex; align-items: center; white-space: nowrap; } .rlo .more .szc { font-size: 16px; padding: 2px 9px 2px calc(9px + 0.14em); margin-left: 10px; vertical-align: 0; }
  .lgs .sl-hd, .slgp .sl-hd, .xsl .sl-hd, .sxsp .sl-hd { margin: 14px 0 18px; } .lgs .sl-hd p, .xsl .sl-hd p { font-size: 25px; }
  .lg { display: flex; flex-direction: column; flex: 1 1 auto; min-height: 0; }
  .lg-top { display: grid; grid-template-columns: 310px 1fr 340px; gap: 24px; align-items: center; margin-bottom: 4px; }
  .lg-t .big.long { font-size: 80px; }
  .lg-t { display: flex; flex-direction: column; justify-content: center; } .lg-t .lab { font-size: 22px; letter-spacing: 0.1em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; display: flex; align-items: center; white-space: nowrap; }
  .lg-t .big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 96px; font-weight: 800; letter-spacing: -0.02em; line-height: 1; margin: 10px 0 8px; white-space: nowrap; }
  .lg-t .sub { font-size: 22px; color: #A9BACB; }
  .lg .tl4 { gap: 14px; } .lg .tl4 .tl { padding: 14px 16px 12px; } .lg .tl .lab { font-size: 19px; } .lg .tl .val { font-size: 50px; } .lg .tl .sub { font-size: 19px; margin-top: 4px; }
  .lg .tl .sub .xz { font-size: 18px; padding: 3px 10px; white-space: normal; }
  .lg .trk { margin: 0 0 2px; } .lg .strip { margin-top: 0; } .strip .st.t { border-bottom-color: #24B3A1; } .strip .st.w { border-bottom-color: #F08A3E; }
  .lg-r { display: flex; flex-direction: column; align-items: center; justify-content: center; }
  .lg-dc { font-size: 21px; color: #A9BACB; margin-top: 2px; text-align: center; }
  .lg-sw { display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; width: 100%; margin-top: 26px; }
  .lg-sw span { background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.10); border-radius: 16px; padding: 12px 16px; font-family: 'Inter Display', 'Inter', sans-serif; font-size: 40px; font-weight: 800; display: flex; flex-direction: column; white-space: nowrap; }
  .lg-sw span small { font-family: 'Inter', sans-serif; font-size: 20px; color: #A9BACB; font-weight: 600; }
  .lg-sw em { font-family: 'Inter', sans-serif; font-style: normal; font-size: 17px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .xs-n { display: inline-flex; align-items: center; color: #FFFFFF; font-weight: 700; } .xs-n .arr { color: #00C8FF; margin: 0 14px; } .xs-n .ldot { margin-right: 10px; width: 18px; height: 18px; }
  .xs-top { display: grid; grid-template-columns: 400px 1fr; gap: 40px; align-items: center; margin-bottom: 22px; }
  .xs-t .big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 124px; font-weight: 800; line-height: 0.95; margin-bottom: 12px; white-space: nowrap; } .xs-t .big small { font-size: 44px; color: #A9BACB; }
  .xs-x { font-size: 22px; color: #C9D6E3; margin-top: 6px; line-height: 1.4; }
  .xph2 { display: grid; grid-template-columns: 1fr 1fr; gap: 28px; }
  .xph .im { aspect-ratio: 16 / 9; width: 100%; border-radius: 16px; overflow: hidden; border: 1px solid rgba(255,255,255,0.16); background: #08111D; display: flex; align-items: center; justify-content: center; color: #8CA0B6; font-size: 24px; }
  .xph .im img { width: 100%; height: 100%; object-fit: contain; display: block; }
  .xph .cap { font-size: 25px; font-weight: 800; margin-top: 12px; display: flex; align-items: center; gap: 12px; white-space: nowrap; } .xph .cap i { flex: 0 0 auto; width: 18px; height: 18px; border-radius: 4px; }
  .xph .cap em { font-style: normal; font-weight: 600; color: #A9BACB; font-size: 21px; overflow: hidden; text-overflow: ellipsis; }
  .srt { flex: 1 1 auto; display: grid; grid-auto-rows: 1fr; gap: 18px; }
  .srt-r { display: grid; grid-template-columns: 1fr auto; grid-template-rows: auto auto; gap: 6px 20px; align-content: center; background: rgba(255,255,255,0.05); border: 1px solid rgba(255,255,255,0.10); border-radius: 22px; padding: 18px 28px; }
  .srt-h { display: flex; flex-direction: column; gap: 6px; min-width: 0; } .srt-h span { display: flex; align-items: center; font-size: 22px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .srt-h b { font-size: 36px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .srt-v { grid-row: 1 / 3; grid-column: 2; align-self: center; font-family: 'Inter Display', 'Inter', sans-serif; font-size: 84px; font-weight: 800; letter-spacing: -0.02em; }
  .srt-x { display: flex; gap: 34px; font-size: 30px; font-weight: 800; align-items: center; } .srt-x span { display: flex; align-items: center; gap: 10px; white-space: nowrap; }
  .srt-x em { font-style: normal; font-size: 18px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; } .srt-x .szc { margin-left: 4px; vertical-align: 0; }
  .slg-top { display: grid; grid-template-columns: 1fr auto; gap: 20px; align-items: center; margin-bottom: 14px; } .slg-top .lg-t .big { font-size: 104px; }
  .slg-d { display: flex; flex-direction: column; align-items: center; } .slgp .tl6 { gap: 14px; flex: 0 0 auto; grid-auto-rows: auto; }
  .slgp .tl6 .tl { padding: 14px 20px 12px; } .sl.s.slgp .tl6 .tl .val { font-size: 54px; } .slgp .tl .sub .xz { font-size: 18px; padding: 3px 10px; white-space: normal; }
  .slgp .strip { margin-top: 16px; } .slgp .lg-sw { margin-top: 16px; } .slgp .lg-sw span { font-size: 36px; }
  /* (2.37.0) the race at a glance */
  .gl .sl-hd { margin: 12px 0 18px; } .gl .sl-hd h1 { font-size: 58px; } .gl .sl-hd p { font-size: 24px; margin-top: 8px; }
  .gl-k { display: grid; grid-template-columns: repeat(6, 1fr); grid-auto-rows: 156px; gap: 16px; } .gl-k.s3 { grid-template-columns: repeat(3, 1fr); grid-auto-rows: 150px; gap: 14px; }
  .gk { background: rgba(255,255,255,0.06); border: 1px solid rgba(255,255,255,0.10); border-top: 5px solid #4C8DFF; border-radius: 16px; padding: 12px 18px; min-width: 0; overflow: hidden; }
  .gk.gt { border-top-color: #FFFFFF; background: linear-gradient(160deg, rgba(255,255,255,0.12), rgba(255,255,255,0.04)); }
  .gk.gdak { border-top-color: #00C8FF; background: linear-gradient(160deg, rgba(0,200,255,0.18), rgba(0,200,255,0.04)); }
  .gk.gp, .gk.gsw { border-top-color: #5FE3C9; } .gk.gst { border-top-color: #4F86E8; } .gk.gtn { border-top-color: #24B3A1; } .gk.gfn { border-top-color: #A07CDB; } .gk.gsk { border-top-color: #F08A3E; }
  .gk .lab { font-size: 18px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .gk .val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 50px; font-weight: 800; line-height: 1.08; margin-top: 4px; white-space: nowrap; }
  .gk.gdak .val { color: #5CC8FF; } .gk .val small { font-family: 'Inter', sans-serif; font-size: 22px; color: #A9BACB; font-weight: 600; }
  .gk .val.w { font-size: 32px; line-height: 1.02; white-space: normal; height: 66px; display: flex; align-items: center; margin-top: 2px; }
  .gk .sub { font-size: 18px; line-height: 1.15; color: #A9BACB; margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; } .gk .val + .sub { margin-top: 4px; }
  .gl-m { flex: 1 1 auto; min-height: 0; display: grid; grid-template-columns: 1fr 520px; gap: 30px; margin-top: 20px; }
  .gl-tw { min-width: 0; display: flex; } .gl-tw .glt { align-self: stretch; }
  .glt { width: 100%; border-collapse: collapse; }
  .glt th { font-size: 16px; letter-spacing: 0.05em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; text-align: right; vertical-align: bottom; line-height: 1.2; padding: 0 8px 10px; border-bottom: 2px solid rgba(255,255,255,0.2); }
  .glt th:first-child, .glt td:first-child { text-align: left; padding-left: 4px; }
  .glt td { font-size: 28px; text-align: right; padding: 10px 8px; border-bottom: 1px solid rgba(255,255,255,0.08); color: #DCE6F0; white-space: nowrap; font-weight: 600; }
  .glt td.l { color: #8CA0B6; font-weight: 700; font-size: 24px; } .glt td.l em { display: block; font-style: normal; font-size: 16px; color: #6F8299; font-weight: 800; text-transform: uppercase; letter-spacing: 0.06em; }
  .glt td.b { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 34px; font-weight: 800; color: #fff; } .glt td.c { color: #C9D6E3; }
  .glt td.gdk { font-weight: 800; color: #fff; } .glt td.gdk.gb { color: #5CC8FF; } .glt td.gdk.gw { color: #FF9A4D; }
  .glt tfoot td { border-bottom: 0; border-top: 2px solid rgba(255,255,255,0.25); color: #fff; font-weight: 800; padding-top: 12px; } .glt tfoot td.l { color: #fff; }
  .glt .gpc { width: 230px; text-align: left; }
  .pbr { display: flex; align-items: center; gap: 10px; }
  .pbr .trk2 { position: relative; flex: 1 1 auto; height: 14px; background: rgba(255,255,255,0.08); border-radius: 7px; }
  .pbr .trk2 b { position: absolute; left: 50%; top: -7px; bottom: -7px; width: 2px; margin-left: -1px; background: rgba(255,255,255,0.55); }
  .pbr .trk2 i { position: absolute; top: 0; bottom: 0; border-radius: 7px; background: #8CA0B6; } .pbr .trk2 i.g { background: #4C8DFF; } .pbr .trk2 i.l { background: #FF9A4D; } .pbr .trk2 i.x { opacity: 0.5; }
  .pbr.sp .trk2 i { background: linear-gradient(90deg, #2E6BD6, #00C8FF); } .pbr.sp em { font-size: 25px; color: #fff; }
  .pbr em { font-style: normal; font-size: 22px; font-weight: 800; min-width: 70px; text-align: right; color: #C9D6E3; } .pbr em.g { color: #5CC8FF; } .pbr em.l { color: #FF9A4D; }
  .glt .mo { font-size: 19px; color: #A9BACB; font-weight: 700; }
  .glt.xl td { padding: 18px 9px; } .glt.xl td.b { font-size: 40px; }
  .glt.sm td { font-size: 24px; padding: 6px 9px; } .glt.sm td.b { font-size: 28px; } .glt.sm td.l { font-size: 21px; } .glt.sm td.l em { display: inline; margin-left: 8px; }
  .gl-c { background: rgba(255,255,255,0.04); border: 1px solid rgba(255,255,255,0.10); border-radius: 20px; padding: 16px 18px 12px; display: flex; flex-direction: column; min-height: 0; }
  .gl-c .lab { font-size: 18px; letter-spacing: 0.08em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; } .gl-c .lab small { text-transform: none; letter-spacing: 0; color: #6F8299; margin-left: 6px; }
  .gl-c .sub { font-size: 18px; color: #A9BACB; margin-top: 4px; }
  .gl-c .chw { flex: 1 1 auto; min-height: 0; } .gl-c .chw .slc { width: 100%; height: 100%; }
  .gls .gk { padding: 10px 16px; } .gls .gk .val { font-size: 46px; } .gls .gk .val.w { font-size: 30px; height: 62px; }
  .gls .gl-tw { margin-top: 20px; }
  .gls .glt td { font-size: 25px; padding: 9px 6px; } .gls .glt td.b { font-size: 30px; } .gls .glt th { font-size: 15px; padding: 0 6px 9px; } .gls .glt .gpc { width: 190px; }
  .gls .glt.xl td { padding: 14px 6px; } .gls .glt.xl td.b { font-size: 34px; } .gls .glt.sm td { padding: 3px 6px; }
  .gls .pbr em { font-size: 20px; min-width: 62px; }
  .gl-c.s { margin-top: 18px; flex: 1 1 auto; padding: 12px 16px 6px; }
  .sxs-top { display: grid; grid-template-columns: 1fr 560px; gap: 20px; align-items: center; margin-bottom: 18px; } .sxsp .xs-t .big { font-size: 104px; }
  .xph1 { display: grid; gap: 14px; justify-items: center; } .xph1 .xph { width: 620px; } .sxsp .xph .cap { margin-top: 8px; } .sxsp .xph .cap { font-size: 23px; } .sxsp .xph .cap em { font-size: 19px; }
  `;

  const CSS = `
  @page { size: A4; margin: 0; }
  * { box-sizing: border-box; }
  html, body { margin: 0; padding: 0; background: #fff; }
  body { font-family: 'Inter', 'DejaVu Sans', sans-serif; color: ${C.text}; font-size: 11.2px; line-height: 1.38; -webkit-print-color-adjust: exact; print-color-adjust: exact;
    font-variant-numeric: tabular-nums; font-feature-settings: 'tnum' 1, 'cv11' 1; }
  .page { width: 794px; height: 1123px; position: relative; overflow: hidden; page-break-after: always; break-after: page; padding: 0 34px; background: #fff; }
  .band { margin: 0 -34px; background: ${C.ink}; color: #fff; padding: 18px 34px 20px; position: relative; }
  .band::after { content: ''; position: absolute; left: 0; right: 0; bottom: 0; height: 4px; background: linear-gradient(90deg, #00C8FF, #2E6BD6 60%, #E65100); }
  .band-top { display: flex; justify-content: space-between; align-items: center; margin-bottom: 10px; }
  .kicker { font-size: 10px; letter-spacing: 0.14em; color: #8CA0B6; font-weight: 600; }
  .proto { font-size: 9.5px; letter-spacing: 0.08em; color: #0B111A; background: #00C8FF; padding: 3px 9px; border-radius: 3px; font-weight: 800; }
  .band-main { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; }
  .event { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 33px; font-weight: 800; letter-spacing: -0.015em; line-height: 1.05; white-space: nowrap; }
  .event .cat { font-size: 16px; font-weight: 500; color: #8CA0B6; margin-left: 6px; }
  .name { font-size: 18px; font-weight: 700; margin-top: 8px; }
  .meta { font-size: 10.6px; color: #9DB0C4; margin-top: 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .band-main .who { min-width: 0; flex: 1 1 auto; overflow: hidden; }
  .name { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .hero { text-align: right; min-width: 250px; }
  .hero-lab { font-size: 10px; letter-spacing: 0.12em; color: #8CA0B6; text-transform: uppercase; font-weight: 700; }
  .hero-time { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 60px; font-weight: 800; letter-spacing: -0.02em; line-height: 1.0; margin: 3px 0 6px; }
  .hero-sub { display: flex; gap: 12px; justify-content: flex-end; font-size: 10.6px; color: #C9D6E3; } .hero-sub span { white-space: nowrap; }
  .band .chip.g { background: #1C55B8; color: #fff; } .band .chip.l { background: #E57B22; color: #0B111A; }
  .heros { display: grid; grid-template-columns: 1.15fr 1fr 1fr; gap: 10px; margin: 14px 0 2px; }
  /* (2.31.0) The box of the ΔΑΚ, hanging from the band: the band's line takes the colour of the zone in the middle. */
  .heros.withpod { grid-template-columns: 1fr 258px 1fr; }
  .band.withpod::after { background: linear-gradient(90deg, #00C8FF, #2E6BD6 27%, var(--zc) 40%, var(--zc) 60%, #2E6BD6 73%, #E65100); }
  .pod { position: relative; margin-top: -18px; height: 160px; color: #EAFCFF; }
  .pod-g { position: absolute; left: -12px; top: 0; overflow: visible; }
  .pod-g .dk-n { fill: #8FF3FF; fill-opacity: 0.8; font-family: Bahnschrift, 'Inter', sans-serif; font-weight: 600; }
  .pod-r { position: absolute; left: 49px; top: 46px; width: 160px; display: flex; flex-direction: column; align-items: center; gap: 1px; }
  .pod-t { font-size: 8.5px; font-weight: 800; letter-spacing: 0.34em; padding-left: 0.34em; color: #7CC8D6; }
  .pod-v { font-family: Bahnschrift, 'Inter Display', 'Inter', sans-serif; font-weight: 600; font-size: 26px; line-height: 1.05; color: #fff;
    text-shadow: 0 1px 0 #C8F3FF, 0 2px 0 #93DDEF, 0 3px 0 #5FBBD2, 0 4px 0 #3893AA, 0 6px 8px rgba(0,0,0,0.6); }
  .pod-z { margin-top: 3px; padding: 1px 8px 1px calc(8px + 0.3em); border-radius: 9px; font-size: 9px; font-weight: 800; letter-spacing: 0.3em; }
  .pod-z.none { color: #8CA0B6; background: rgba(255,255,255,0.07); letter-spacing: 0.16em; padding-left: calc(8px + 0.16em); }
  .heros.withpods { display: block; }
  .pods { position: relative; margin-top: -18px; height: ${PODS_H + 4}px; color: #EAFCFF; }
  .pods-g { position: absolute; left: -12px; top: 0; overflow: visible; }
  .pods-g .dk-n { fill: #8FF3FF; fill-opacity: 0.8; font-family: Bahnschrift, 'Inter', sans-serif; font-weight: 600; }
  .pds-c { position: absolute; top: 0; width: ${PODS_W}px; height: ${PODS_H}px; }
  .pds-r { position: absolute; left: 0; right: 0; top: 40px; display: flex; flex-direction: column; align-items: center; gap: 0; }
  .pds-r .pod-t { font-size: 7px; } .pds-v.pod-v { font-size: 21px; } .pds-r .pod-z { margin-top: 2px; font-size: 7.5px; padding: 1px 6px 1px calc(6px + 0.3em); }
  .pds-r .pod-z.none { padding-left: calc(6px + 0.16em); }
  .pds-t { position: absolute; left: 0; right: 0; top: 104px; text-align: center; font-size: 8px; font-weight: 800; letter-spacing: 0.12em; color: #A9BACB; white-space: nowrap; }
  .pds-t .rl-dot { width: 7px; height: 7px; margin: 0 5px 0 0; vertical-align: 0; }
  .pds-n { position: absolute; left: 10px; right: 10px; top: 118px; text-align: center; font-size: 10.5px; font-weight: 700; color: #EAFCFF; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .dzc { display: inline-block; font-size: 8.5px; font-weight: 800; letter-spacing: 0.16em; padding: 0 6px 0 calc(6px + 0.16em); border-radius: 8px; }
  .dzc.none { letter-spacing: 0.02em; padding: 0 6px; color: ${C.dim}; background: #EEF2F6; font-weight: 700; }
  .pod-c { position: absolute; left: 0; right: 0; top: 122px; text-align: center; font-size: 8.5px; font-weight: 700; letter-spacing: 0.14em; color: #A9BACB; white-space: nowrap; }
  .pod-l { position: absolute; left: 0; right: 0; top: 136px; display: flex; justify-content: center; align-items: center; gap: 10px; font-size: 9.5px; color: #C9D6E3; white-space: nowrap; }
  .pod-k { display: flex; align-items: center; gap: 4px; } .pod-k i { width: 3px; height: 10px; border-radius: 1px; }
  .pod .chip { font-size: 9px; padding: 0 5px; } .pod .chip.g { background: #1C55B8; color: #fff; } .pod .chip.l { background: #E57B22; color: #0B111A; }
  .pod .chip.n { background: rgba(255,255,255,0.14); color: #C9D6E3; }
  .hc { border-radius: 12px; padding: 9px 14px 8px; background: #F4F7FB; border: 1px solid #E3E9F0; }
  .hc.dak { background: linear-gradient(135deg, #FFF3E0, #FFE1C2); border-color: #F7C99A; }
  .hc.aim { background: linear-gradient(135deg, #E9F6F4, #D5EEEA); border-color: #A9DCD3; }
  .hc-lab { font-size: 10px; letter-spacing: 0.08em; text-transform: uppercase; font-weight: 800; color: #5B6B7B; }
  .hc.dak .hc-lab { color: #B34700; } .hc.aim .hc-lab { color: #0E6B62; }
  .hc-val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 38px; font-weight: 800; color: ${C.ink}; line-height: 1.05; margin: 3px 0 3px; }
  .hc.dak .hc-val { color: #B34700; font-size: 44px; }
  .page.p1 .sec { margin: 10px 0 6px; }
  .hc-u { font-size: 18px; font-weight: 600; color: #5B6B7B; }
  .hc-sub { font-size: 11px; color: ${C.text}; } .hc-x { font-size: 10px; color: #5B6B7B; margin-top: 3px; }
  .ph { display: flex; justify-content: space-between; align-items: center; padding: 16px 0 9px; border-bottom: 2.5px solid ${C.ink}; margin-bottom: 2px; }
  .ph-l { font-size: 11px; color: ${C.dim}; } .ph-ev { font-weight: 800; color: ${C.ink}; } .ph-sep { margin: 0 6px; color: #B8C3CF; }
  .ph-r { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 15px; font-weight: 800; color: ${C.ink}; }
  .pf { position: absolute; left: 34px; right: 34px; bottom: 13px; display: flex; justify-content: space-between; font-size: 9px; color: #8A97A6; border-top: 1px solid #E3E8EE; padding-top: 6px; }
  .pf > span:first-child { min-width: 0; } .pf > span:last-child { flex: 0 0 auto; white-space: nowrap; padding-left: 14px; align-self: center; }
  .pf-k { display: flex; gap: 18px; color: ${C.text}; font-weight: 600; }
  .ck { display: flex; align-items: center; min-width: 0; flex: 0 1 auto; white-space: nowrap; }
  .ck .cl { flex: 0 0 auto; display: inline-flex; align-items: center; margin-right: 5px; } .ck .cl b { color: ${C.ink}; font-weight: 800; }
  .ck .cv { display: flex; min-width: 0; } .ck .c-w { flex: 0 1 auto; min-width: 0; overflow: hidden; text-overflow: ellipsis; } .ck .c-d { flex: 0 0 auto; }
  .ck b.ln { display: inline-block; width: 16px; height: 0; border-top: 2.5px solid; margin-right: 5px; } .ck b.ln.dash { border-top-style: dashed; } .ck b.ln.dot { border-top-style: dotted; }
  .k1 { display: flex; flex-wrap: wrap; align-items: center; gap: 3px 16px; font-size: 11.2px; color: ${C.text}; font-weight: 600; }
  .k1 .kk { margin-right: 0; } .k1 .k { margin-left: 0; }
  .k1 .ck { display: block; white-space: normal; } .k1 .ck .cl, .k1 .ck .cv { display: inline; } .k1 .ck .c-w { overflow: visible; white-space: normal; } .k1 .kx { color: ${C.dim}; font-weight: 400; font-size: 10.6px; }
  .sec { margin: 13px 0 7px; }
  .sec-t { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 17px; font-weight: 800; color: ${C.navy}; display: flex; align-items: center; gap: 9px; }
  .sec-t::before { content: ''; width: 5px; height: 17px; background: #00C8FF; border-radius: 3px; }
  .sec-s { font-size: 10.6px; color: ${C.dim}; margin-top: 2px; max-width: 720px; }
  .box { background: #fff; border: 1px solid #E3E8EE; border-radius: 10px; padding: 10px 12px; margin-bottom: 8px; }
  .box.tight { padding: 6px 12px; }
  .tiles { display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px; margin-bottom: 6px; }
  .tile { background: #F5F7FA; border: 1px solid #E6EBF1; border-radius: 10px; padding: 9px 11px 8px; min-width: 0; }
  .t-lab { font-size: 10px; letter-spacing: 0.05em; text-transform: uppercase; color: ${C.dim}; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .t-val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 27px; font-weight: 800; color: ${C.ink}; margin: 3px 0 4px; white-space: nowrap; }
  .t-u { font-family: 'Inter', sans-serif; font-size: 11px; font-weight: 500; color: ${C.dim}; margin-left: 2px; }
  .t-word { font-size: 17px; font-weight: 800; white-space: normal; display: inline-block; line-height: 1.12; }
  .t-d { display: flex; justify-content: space-between; font-size: 10px; color: ${C.dim}; gap: 4px; }
  .t-x { font-size: 10px; color: ${C.dim}; margin-top: 3px; }
  .chip { display: inline-block; font-size: 10px; font-weight: 800; padding: 1px 6px; border-radius: 9px; line-height: 1.35; white-space: nowrap; }
  .chip.g { background: #E1EAFB; color: #1C55B8; } .chip.l { background: #FCE6D3; color: #A24A07; } .chip.n { background: #EDF0F4; color: #5B6B7B; }
  .sc { width: 100%; border-collapse: collapse; }
  .sc th { font-size: 9.8px; font-weight: 700; color: #2B3F55; text-align: right; padding: 3px 6px 6px; border-bottom: 1.5px solid #D3DCE6; }
  .sc th:first-child { text-align: left; } .sc th.bh { text-align: center; font-weight: 600; color: ${C.dim}; }
  .kk { margin-right: 6px; font-weight: 600; color: ${C.text}; }
  .k { display: inline-block; width: 9px; height: 9px; border-radius: 50%; margin: 0 3px 0 6px; vertical-align: -1px; }
  .k.a { background: ${C.race}; } .k.p { background: ${C.pb}; border-radius: 2px; width: 4px; } .k.r { background: ${C.ref}; border-radius: 2px; width: 4px; }
  .sc .k { display: inline-block; width: 9px; height: 9px; border-radius: 50%; margin: 0 3px 0 8px; vertical-align: -1px; }
  .sc .k.a { background: ${C.race}; } .sc .k.p { background: ${C.pb}; border-radius: 2px; width: 4px; } .sc .k.r { background: ${C.ref}; border-radius: 2px; width: 4px; }
  .sc td { padding: 2.5px 6px; border-bottom: 1px solid #EEF2F6; text-align: right; font-size: 11.5px; }
  .sc td.l { text-align: left; font-weight: 600; font-size: 11.8px; } .sc td.b { width: 286px; text-align: center; }
  .sc td.v b { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 19px; font-weight: 800; color: ${C.ink}; } .sc td .u { font-size: 10px; color: ${C.dim}; margin-left: 2px; }
  .sc tr.main td { background: #FFF6EC; } .sc tr.main td.v b { color: #B34700; font-size: 22px; } .sc .sub { font-size: 9.8px; font-weight: 500; color: ${C.dim}; }
  .msgs { display: grid; gap: 7px; }
  .msg { display: flex; gap: 11px; align-items: flex-start; background: #F4F7FB; border-radius: 10px; padding: 6px 12px; font-size: 12.2px; line-height: 1.38; }
  .msg .num { flex: 0 0 26px; height: 26px; border-radius: 50%; background: ${C.ink}; color: #fff; font-weight: 800; font-size: 13px; display: flex; align-items: center; justify-content: center; }
  .aim-card { display: flex; gap: 18px; align-items: center; background: linear-gradient(135deg, #0B111A, #14243A); color: #fff; border-radius: 12px; padding: 13px 18px; margin-bottom: 10px; }
  .ac-lab { font-size: 10px; letter-spacing: 0.1em; text-transform: uppercase; color: #8CA0B6; font-weight: 800; }
  .ac-val { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 44px; font-weight: 800; color: #5FE3C9; line-height: 1.05; }
  .ac-txt { font-size: 12.2px; color: #DCE6F0; line-height: 1.45; } .ac-txt b { color: #fff; }
  .hc-val.hc-word { font-size: 25px; margin: 5px 0 3px; color: #0E6B62; } .hc-val.hc-word.l { font-size: 19px; } .hc-val.hc-word.xl { font-size: 15.5px; }
  .rmap { display: block; width: 100%; height: auto; } .hc .rmap { margin: 5px 0 0; }
  .aim-card.map { display: block; padding: 11px 16px 10px; }
  .ac-head { display: flex; gap: 16px; align-items: baseline; justify-content: space-between; margin-bottom: 2px; } .ac-head .ac-txt { font-size: 10.5px; color: #A9BACB; text-align: right; max-width: 64%; line-height: 1.35; }
  .hc-pct { font-size: 0.84em; color: ${C.loss}; white-space: nowrap; } .hc.aim .hc-sub b { color: ${C.loss}; font-weight: 800; }
  .ac-bars { display: grid; gap: 5px; margin: 6px 0 4px; }
  .acb { display: grid; grid-template-columns: 112px 1fr 128px; gap: 10px; align-items: center; } .acb-t { font-weight: 800; font-size: 12px; color: #fff; }
  .acb-bar { position: relative; height: 11px; background: rgba(255,255,255,0.08); border-radius: 6px; } .acb-bar i { display: block; height: 100%; background: linear-gradient(90deg, #E07A2E, #F5A35C); border-radius: 6px; }
  .acb-bar i.up { background: linear-gradient(90deg, #2BB3A0, #5FE3C9); } .acb-bar b { position: absolute; top: -3px; bottom: -3px; width: 2px; background: #fff; }
  .acb-v { font-size: 12.5px; color: #fff; font-weight: 800; text-align: right; white-space: nowrap; } .acb-v small { font-size: 10.5px; color: #A9BACB; font-weight: 700; }
  .ac-sub { margin: 6px 0 0; } .nw { white-space: nowrap; }
  .rl-dot { display: inline-block; width: 9px; height: 9px; border-radius: 50%; margin: 0 4px 0 1px; vertical-align: 0; }
  .xc-t { font-family: 'Inter Display', 'Inter', sans-serif; font-weight: 800; font-size: 14px; color: ${C.ink}; } .xc-t small { font-weight: 600; font-size: 10.5px; color: ${C.dim}; }
  .xc-n { font-size: 10.4px; font-weight: 600; color: ${C.text}; margin: 2px 0 1px; }
  .xc-v { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 36px; font-weight: 800; color: ${C.ink}; line-height: 1.05; } .xc-v small { font-size: 15px; color: ${C.dim}; font-weight: 600; }
  .xc-x { font-size: 9.8px; color: ${C.dim}; margin-top: 3px; line-height: 1.35; }
  .xc-cap { font-size: 10px; font-weight: 700; color: ${C.text}; margin-top: 3px; } .xc-cap i { display: inline-block; width: 8px; height: 8px; border-radius: 2px; margin-right: 4px; vertical-align: 0; }
  .xc-cap span { font-weight: 500; color: ${C.dim}; }
  .xc3 { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; margin-bottom: 8px; }
  .xs { border: 1px solid #E3E8EE; border-radius: 10px; padding: 8px 10px; min-width: 0; }
  .sec-t .sec-u { font-size: 12px; font-weight: 600; color: ${C.dim}; }
  .xp { display: grid; grid-template-columns: 210px 1fr; gap: 16px; align-items: center; border: 1px solid #E3E8EE; border-radius: 10px; padding: 8px 14px; margin-bottom: 9px; }
  .xp-r { min-width: 0; }
  .xp-sc { position: relative; height: 24px; } .xp-sc b { position: absolute; top: 1px; width: 3px; height: 22px; margin-left: -1.5px; border-radius: 2px; background: ${C.ink}; }
  .xp-bands { position: absolute; left: 0; right: 0; top: 8px; height: 8px; border-radius: 4px; overflow: hidden; display: flex; } .xp-bands span { display: block; height: 100%; }
  .xp-ticks { position: relative; height: 12px; font-size: 9px; color: #8A97A6; margin: -2px 0 2px; } .xp-ticks span { position: absolute; top: 0; white-space: nowrap; }
  .xp-ph { margin-bottom: 8px; }
  .xp-ph .im { width: 100%; aspect-ratio: 16 / 9; border-radius: 7px; background: #DDE4EC; border: 1px solid #D3DCE6; overflow: hidden; }
  .xp-ph .im img { width: 100%; height: 100%; object-fit: cover; display: block; }
  .xp-ph .im.none { display: flex; align-items: center; justify-content: center; font-size: 11px; color: ${C.faint}; }
  .zone { display: inline-block; font-size: 10px; font-weight: 800; padding: 1px 7px; border-radius: 9px; margin-top: 3px; }
  .zone.z0 { background: #FDE0E2; color: #B3261E; } .zone.z1 { background: #E1EAFB; color: #1C55B8; } .zone.z2 { background: #DDF5EA; color: #0E7A4F; }
  .zone.z3 { background: #FFF1DA; color: #8A5300; } .zone.z4 { background: #FCE6D3; color: #A24A07; }
  .rs-key { font-size: 10px; color: ${C.dim}; margin: 0 0 6px; } .rs-key i { display: inline-block; width: 9px; height: 9px; border-radius: 2px; margin: 0 4px 0 0; vertical-align: -1px; }
  .rs { border: 1px solid #E3E8EE; border-radius: 10px; padding: 7px 11px 7px; margin-bottom: 7px; }
  .rs-h { display: flex; justify-content: space-between; align-items: baseline; gap: 10px; }
  .rs-n { font-family: 'Inter Display', 'Inter', sans-serif; font-weight: 800; font-size: 13.5px; color: ${C.ink}; white-space: nowrap; }
  .rs-pb { font-size: 10px; color: ${C.dim}; text-align: right; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; min-width: 0; } .rs-pb b { font-size: 14px; color: ${C.ink}; }
  .rs-b { display: grid; grid-template-columns: 1fr 282px; gap: 12px; align-items: start; margin-top: 3px; }
  .rs-row { display: grid; grid-template-columns: 52px 1fr; align-items: center; gap: 6px; margin: 9px 0 4px; } .rs-row .lab { font-size: 10.4px; font-weight: 700; color: ${C.dim}; }
  .rs-bar { position: relative; height: 18px; display: flex; align-items: center; }
  .rs-bar .r { height: 18px; min-width: 3px; background: #00C8FF; border-radius: 3px 0 0 3px; display: flex; align-items: center; justify-content: center; font-size: 10px; font-weight: 800; color: #0B111A; }
  .rs-bar .d { height: 18px; background: ${C.navy}; border-radius: 0 3px 3px 0; display: flex; align-items: center; justify-content: center; font-size: 10.5px; font-weight: 800; color: #fff; }
  .rs-bar .t { margin-left: 6px; font-size: 12px; font-weight: 800; color: ${C.ink}; white-space: nowrap; }
  .rs-lab { position: absolute; top: -12px; font-size: 9px; font-weight: 700; color: ${C.dim}; white-space: nowrap; }
  .rs-txt { font-size: 10.4px; color: ${C.text}; margin-top: 4px; line-height: 1.4; } .rs-txt .loss { color: ${C.loss}; }
  .rs-tbl { width: 100%; border-collapse: collapse; } .rs-tbl th { font-size: 9px; color: ${C.dim}; font-weight: 700; text-align: right; padding: 1px 5px 3px; border-bottom: 1px solid #D3DCE6; background: #EEF2F7; }
  .rs-tbl th:first-child { text-align: left; } .rs-tbl td { font-size: 10.6px; text-align: right; padding: 2px 5px; border-bottom: 1px solid #EEF2F6; } .rs-tbl td.l { text-align: left; font-weight: 600; }
  .rs-sum { border: 1px solid #E3E8EE; border-radius: 10px; padding: 7px 12px; font-size: 11px; }
  .db { display: inline-block; position: relative; width: 32px; height: 8px; vertical-align: middle; margin-right: 4px; background: linear-gradient(#C9D2DC, #C9D2DC) center / 1px 100% no-repeat; }
  .db i { position: absolute; top: 1px; height: 6px; border-radius: 3px; } .db i.f { right: 50%; background: ${C.gainMark}; } .db i.s { left: 50%; background: ${C.lossMark}; }
  .rc { border: 1px solid #E3E8EE; border-left: 5px solid #2E6BD6; border-radius: 10px; padding: 7px 13px 8px; margin-bottom: 7px; background: #fff; }
  .rc:nth-of-type(1) { border-left-color: #E65100; }
  .rc-h { display: flex; align-items: center; gap: 10px; margin-bottom: 4px; }
  .rc-n { width: 26px; height: 26px; border-radius: 50%; background: ${C.navy}; color: #fff; font-weight: 800; display: flex; align-items: center; justify-content: center; font-size: 13px; }
  .rc-t { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 16px; font-weight: 800; color: ${C.ink}; flex: 1; }
  .rc-g { font-size: 13px; font-weight: 800; color: #0E6B62; background: #DDF3EF; padding: 3px 10px; border-radius: 12px; white-space: nowrap; } .rc-g.n { color: #5B6B7B; background: #EDF0F4; }
  .rc-g.l { color: ${C.loss}; background: #FBEADF; }
  .rc-b { display: grid; grid-template-columns: 1.05fr 1fr; gap: 16px; }
  .rc-l { font-size: 9.8px; letter-spacing: 0.07em; text-transform: uppercase; color: ${C.dim}; font-weight: 800; margin: 2px 0 3px; }
  .rc ul { margin: 0; padding-left: 15px; } .rc li { font-size: 11px; margin: 1.5px 0; line-height: 1.34; }
  .rc-a { font-size: 11.2px; line-height: 1.38; margin-bottom: 2px; }
  .tbl { width: 100%; border-collapse: collapse; font-size: 11px; }
  .tbl th { background: #E8EEF5; color: #2B3F55; font-weight: 700; font-size: 9.8px; padding: 4px 5px; text-align: right; line-height: 1.2; }
  .tbl th:first-child { text-align: left; border-top-left-radius: 6px; } .tbl th:last-child { border-top-right-radius: 6px; }
  .tbl td { padding: 3.6px 5px; text-align: right; border-bottom: 1px solid #EEF2F6; white-space: nowrap; }
  .tbl td.l { text-align: left; } .tbl td.dk { background: #FFF6EC; color: #B34700; } .tbl td.aimv { background: #EAF7F4; color: #0E6B62; }
  .tbl tr.phase td { background: #FDF4EA; }
  .tbl tr.tot td { background: #F1F5F9; font-weight: 600; border-top: 1px solid #D3DCE6; } .tbl tr.tot td b { font-weight: 800; }
  .tbl.sm { font-size: 10.4px; } .tbl.sm td { padding: 2.8px 4px; } .tbl.sm th { padding: 3px 4px; font-size: 9.4px; }
  .tbl.xs { font-size: 9.6px; } .tbl.xs td { padding: 1.9px 3.5px; } .tbl.xs th { padding: 3px 3.5px; font-size: 8.8px; }
  .tbl .chip { font-size: 9.2px; padding: 0 4px; }
  .tbl th.g1 { background: #DDE6F6; color: #123B8A; text-align: center; } .tbl th.g2 { background: #E7EFFB; color: #2B5BA8; text-align: center; }
  .tbl td.sm { font-size: 9.6px; }
  .dim { color: #8A97A6; }
  .warn { color: #B34700; font-size: 9.6px; line-height: 1.3; margin: 4px 2px 0; }
  .lgrow { display: flex; gap: 16px; margin: 6px 0 0 96px; font-size: 10.5px; color: ${C.text}; }
  .lgrow.c { margin: -2px 0 6px 0; justify-content: center; }
  .lgi { display: inline-flex; align-items: center; gap: 5px; } .lgi i { width: 12px; height: 10px; border-radius: 2px; display: inline-block; }
  .lgi b.ln { width: 22px; height: 0; border-top: 2.5px solid; display: inline-block; } .lgi b.ln.dash { border-top-style: dashed; } .lgi b.ln.dot { border-top-style: dotted; }
  .two { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
  .cols { display: grid; grid-template-columns: repeat(auto-fit, minmax(0, 1fr)); gap: 8px; } .cols .box { padding: 6px 6px; }
  .ins { background: #F1F5FD; border-left: 4px solid #1C55B8; border-radius: 8px; padding: 8px 13px; margin: 2px 0 8px; }
  .ins.dakx { background: #FFF6EC; border-left-color: #E65100; }
  .ins-t { font-family: 'Inter Display', 'Inter', sans-serif; font-weight: 800; font-size: 12.5px; color: ${C.ink}; margin-bottom: 3px; }
  .ins ul { margin: 0; padding-left: 15px; } .ins li { margin: 2px 0; font-size: 11px; }
  .gloss { display: grid; grid-template-columns: 1fr 1fr; gap: 5px 18px; font-size: 10.4px; color: ${C.text}; line-height: 1.42; }
  svg.chart { display: block; overflow: visible; }
  svg text { font-family: 'Inter', 'DejaVu Sans', sans-serif; }
  .ax { font-size: 10px; fill: ${C.dim}; } .lg { font-size: 10.3px; fill: ${C.text}; } .pl { font-size: 9.6px; fill: ${C.text}; font-weight: 700; }
  .el { font-size: 10.4px; } .an { font-size: 9.6px; fill: ${C.dim}; } .tl { font-size: 11px; fill: ${C.text}; } .pv { font-size: 10.4px; font-weight: 800; }
  .nt { font-size: 10px; fill: ${C.dim}; } .sb { font-size: 10.2px; fill: #fff; font-weight: 800; } .sv { font-size: 9.8px; fill: #fff; }
  .tv { font-size: 12.5px; font-weight: 800; fill: ${C.ink}; } .zn { font-size: 11px; fill: ${C.navy}; font-weight: 700; } .et { font-size: 11.5px; font-weight: 800; fill: ${C.ink}; }
  .es { font-size: 10px; fill: ${C.dim}; } .sv2 { font-size: 11px; font-weight: 800; fill: ${C.text}; }
  .bx { font-size: 8px; fill: #9AA6B4; }
  .hs { font-size: 9.6px; fill: ${C.dim}; font-weight: 600; } .hv { font-size: 15px; font-weight: 800; fill: ${C.ink}; } .hd { font-size: 10px; fill: #8A3A00; font-weight: 700; }
  .hs.s { font-size: 8.6px; } .hv.s { font-size: 12.5px; } .hd.s { font-size: 8.8px; }
  .cmpn { font-size: 9.8px; color: ${C.dim}; margin: 5px 4px 0; line-height: 1.35; }
  /* (2.25.0) The conclusion. */
  .cc { display: flex; gap: 20px; align-items: center; background: linear-gradient(135deg, #0B111A, #14243A); color: #fff; border-radius: 12px; padding: 14px 20px; margin: 2px 0 10px; }
  .cc-big { font-family: 'Inter Display', 'Inter', sans-serif; font-size: 40px; font-weight: 800; color: #FFB08A; line-height: 1; white-space: nowrap; }
  .cc-big small { font-size: 16px; color: #DCE6F0; font-weight: 700; }
  .cc-txt { font-size: 12.6px; color: #DCE6F0; line-height: 1.5; } .cc-txt b { color: #fff; }
  .share { display: flex; height: 22px; border-radius: 6px; overflow: hidden; margin: 9px 0 3px; background: #EEF2F6; }
  .share i { display: flex; align-items: center; justify-content: center; font-style: normal; font-size: 10.4px; font-weight: 800; color: #fff; white-space: nowrap; overflow: hidden; border-right: 2px solid #fff; }
  .share i:last-child { border-right: 0; }
  .share-n { font-size: 9.8px; color: ${C.dim}; }
  .sub-i { font-size: 9.6px; color: ${C.faint}; font-weight: 500; margin-left: 4px; }
  .dot { display: inline-block; width: 9px; height: 9px; border-radius: 2px; margin-right: 6px; vertical-align: -0.5px; }
  .cn p { font-size: 12px; line-height: 1.5; margin: 0 0 7px; color: ${C.text}; } .cn p b { color: ${C.ink}; }
  .cmpn.concl { font-size: 12.2px; color: ${C.ink}; font-weight: 700; margin: 9px 2px 0; }
  .nt0 { font-size: 10.6px; color: ${C.dim}; padding: 8px 4px; }
  `;

  // ---------------------------------------------------------------------------------------------------------------------------
  // (2.34.0) The English of the texts (the key: the Greek as written, a template with {0}, {1}… in the place of its values)
  // ---------------------------------------------------------------------------------------------------------------------------
  const SWIM_V2_EN = /*EN*/{
    "πιο γρήγορα": "faster",
    "πιο αργά": "slower",
    "Πτήση": "Flight",
    "Υποβρύχια φάση": "Underwater phase",
    "Κολύμβηση": "Swimming",
    "<text x=\"{0}\" y=\"104\" class=\"ax\" text-anchor=\"middle\">{1} μ.</text>": "<text x=\"{0}\" y=\"104\" class=\"ax\" text-anchor=\"middle\">{1} m</text>",
    "Βατήρας": "Block",
    "Ώθηση": "Push-off",
    "Είσοδος κεφαλιού": "Head entry",
    "Είσοδος": "Entry",
    " μ.": " m",
    "Έξοδος": "Breakout",
    "15 μ.": "15 m",
    "σήμα → είσοδος": "signal → entry",
    "είσοδος → έξοδος": "entry → breakout",
    "έξοδος → 15 μ. ⚠": "breakout → 15 m ⚠",
    "έξοδος → 15 μ.": "breakout → 15 m",
    "<text x=\"{0}\" y=\"50\" class=\"ax\" text-anchor=\"middle\">{1} δελφινισμοί</text>": "<text x=\"{0}\" y=\"50\" class=\"ax\" text-anchor=\"middle\">{1} dolphin kicks</text>",
    "Προσέγγιση": "Approach",
    "Στροφή · υποβρύχια φάση": "Turn · underwater phase",
    "τοίχος": "wall",
    "−5 μ.": "−5 m",
    "Τοίχος": "Wall",
    " s από −5": " s from −5",
    " δελφ.": " kicks",
    "+15 μ.": "+15 m",
    " s από τοίχο": " s from the wall",
    "στροφή {0} s · υποβρύχια {1} s{2}": "turn {0} s · underwater {1} s{2}",
    "<text x=\"{0}\" y=\"{1}\" class=\"hd{2}\" text-anchor=\"middle\">ΔΑΚ {3}</text>": "<text x=\"{0}\" y=\"{1}\" class=\"hd{2}\" text-anchor=\"middle\">SPI {3}</text>",
    "ένας δελφινισμός": "one dolphin kick",
    " δελφινισμοί": " dolphin kicks",
    "ΔΑΚ": "SPI",
    "αναφορά": "reference",
    "ρεκόρ ομάδας": "team record",
    "ΑΡ": "PB",
    "την αναφορά": "the reference",
    "το ": "the ",
    "της αναφοράς": "the reference",
    "του ": "the ",
    "στην αναφορά": "to the reference",
    "στο ": "to the ",
    "Η αναφορά": "The reference",
    "Το ": "The ",
    "μήκος κύκλου {0} μ. ({1} {2}, {3})": "distance per cycle {0} m ({1} {2}, {3})",
    "συχνότητα {0} ({1} {2}, {3})": "stroke rate {0} ({1} {2}, {3})",
    "Και τα δύο είναι χαμηλότερα: {0}, {1}": "Both are lower: {0}, {1}",
    ", με το μεγαλύτερο μέρος στο μήκος κύκλου.": ", most of it in the distance per cycle.",
    ", με το μεγαλύτερο μέρος στη συχνότητα.": ", most of it in the stroke rate.",
    "μικρότερο μήκος κύκλου": "shorter distance per cycle",
    "χαμηλότερη συχνότητα": "lower stroke rate",
    "μικρότερο μήκος κύκλου και χαμηλότερη συχνότητα": "shorter distance per cycle and lower stroke rate",
    "Το {0} είναι μικρότερο, και η {1} δεν το καλύπτει.": "The {0} is shorter, and the {1} does not make up for it.",
    "Η {0} είναι χαμηλότερη, και το {1} δεν την καλύπτει.": "The {0} is lower, and the {1} does not make up for it.",
    "Η ταχύτητα δεν είναι χαμηλότερη: {0}, {1}.": "The speed is not lower: {0}, {1}.",
    "ίδια ή μεγαλύτερη ταχύτητα": "the same or a higher speed",
    "−5/+15 κατά μ.ο. <b>{0} s</b> ({1} {2}": "−5/+15 on average <b>{0} s</b> ({1} {2}",
    "{0} s σε κάθε στροφή κατά μ.ο.": "{0} s per turn on average",
    "στροφή {0}": "turn {0}",
    "η μεγαλύτερη διαφορά στα {0}{1} ({2}): <b>{3} s</b> από {4}": "the biggest difference at {0}{1} ({2}): <b>{3} s</b> against {4}",
    "εκεί: στροφή {0} s · έξοδος στα {1}{2}": "there: turn {0} s · breakout at {1}{2}",
    "σύγκρ.": "comp.",
    "Η μεγαλύτερη διαφορά είναι στα {0}{1} ({2}): ": "The biggest difference is at {0}{1} ({2}): ",
    "εκεί η στροφή από την επαφή ως την ώθηση κρατά {0} s περισσότερο.": "there the turn, from the touch to the push-off, takes {0} s longer.",
    "εκεί ο χρόνος χάνεται κυρίως μετά την ώθηση, στην υποβρύχια φάση και ως τα +15.": "there the time is lost mostly after the push-off, in the underwater phase and up to +15.",
    "Αλλαγές στυλ": "Stroke changes",
    "Στροφές και αλλαγές στυλ": "Turns and stroke changes",
    "Στροφές ({0})": "Turns ({0})",
    "πιο αργή περιστροφή στα {0}{1}": "slower rotation at {0}{1}",
    "μετά την ώθηση, κυρίως στα {0}{1}": "after the push-off, mostly at {0}{1}",
    "έξοδος στα <b>{0}{1}</b>{2}": "breakout at <b>{0}{1}</b>{2}",
    " με {0} δελφινισμούς": " with {0} dolphin kicks",
    "−5 → τοίχος {0} s · τοίχος → +15 {1} s": "−5 → wall {0} s · wall → +15 {1} s",
    "οι στροφές του τέλους είναι <b>{0} s</b> πιο αργές από τις πρώτες": "the last turns are <b>{0} s</b> slower than the first ones",
    " Η διαφορά είναι κυρίως μετά τον τοίχο (τοίχος → +15 {0} s, −5 → τοίχος {1} s κατά μ.ο.): η ώθηση, η υποβρύχια φάση και η κολύμβηση ως τα +15.": " The difference is mostly after the wall (wall → +15 {0} s, −5 → wall {1} s on average): the push-off, the underwater phase and the swimming up to +15.",
    " Η διαφορά είναι κυρίως πριν από τον τοίχο (−5 → τοίχος {0} s, τοίχος → +15 {1} s κατά μ.ο.): η προσέγγιση και η επαφή.": " The difference is mostly before the wall (−5 → wall {0} s, wall → +15 {1} s on average): the approach and the touch.",
    " Η έξοδος γίνεται {0}{1} {2} από {3}": " The breakout comes {0}{1} {2} than for {3}",
    "νωρίτερα": "earlier",
    "αργότερα": "later",
    ", με {0} δελφινισμούς ({1}).": ", with {0} dolphin kicks ({1}).",
    " Οι στροφές του τέλους είναι {0} s πιο αργές από τις πρώτες.": " The last turns are {0} s slower than the first ones.",
    "Η σύγκριση έχει μόνο τον χρόνο −5/+15: {0} ταχύτητα.": "The comparison has only the −5/+15 time: {0} speed.",
    "μετά τον τοίχο": "after the wall",
    ", με πιο κοντινή έξοδο": ", with an earlier breakout",
    "στην προσέγγιση του τοίχου": "in the approach to the wall",
    "Στροφή": "Turn",
    "15{0} σε <b>{1} s</b> ({2} {3}": "15{0} in <b>{1} s</b> ({2} {3}",
    "ώθηση από τον τοίχο": "push-off from the wall",
    "βατήρας": "block",
    " · είσοδος στα {0}{1}": " · entry at {0}{1}",
    ", {0} δελφινισμοί": ", {0} dolphin kicks",
    "στην ώθηση από τον τοίχο": "in the push-off from the wall",
    "στον βατήρα": "on the block",
    "η ώθηση": "the push-off",
    "ο βατήρας": "the block",
    "η είσοδος": "the entry",
    "η έξοδος": "the breakout",
    "Η μεγαλύτερη διαφορά είναι στην υποβρύχια φάση: βγαίνει από το νερό {0}{1} νωρίτερα ({2} έναντι {3}{4})": "The biggest difference is in the underwater phase: the breakout comes {0}{1} earlier ({2} against {3}{4})",
    "έξοδος {0}{1} νωρίτερα": "breakout {0}{1} earlier",
    "Η διαφορά ξεκινά {0}: {1} s έναντι {2} s.": "The difference starts {0}: {1} s against {2} s.",
    "πιο αργή ώθηση από τον τοίχο": "slower push-off from the wall",
    "περισσότερος χρόνος στον βατήρα": "more time on the block",
    "Μπαίνει στο νερό {0}{1} πιο κοντά ({2} έναντι {3}{4}).": "The entry into the water is {0}{1} shorter ({2} against {3}{4}).",
    "πιο κοντινή είσοδος στο νερό": "shorter entry into the water",
    " και ": " and ",
    "{0} είναι κοντά {1}: η διαφορά μαζεύεται στη διαδρομή ως τα 15{2}": "{0} — close {1}: the difference builds up on the way to 15{2}",
    " (έξοδος → 15: {0} έναντι {1} m/s)": " (breakout → 15: {0} against {1} m/s)",
    "στη διαδρομή ως τα 15": "on the way to 15",
    "{0} έχει μόνο τον χρόνο στα 15{1}: δεν φαίνεται σε ποιο κομμάτι της εκκίνησης είναι η διαφορά ({2} ταχύτητα ως τα 15{3})": "{0} has only the time at 15{1}: it does not show in which part of the start the difference is ({2} speed up to 15{3})",
    "ως τα 15": "up to 15",
    "Εκκίνηση": "Start",
    "ΔΑΚ κατά μ.ο. <b>{0}</b>": "Mean SPI <b>{0}</b>",
    "ταχύτητα κολύμβησης <b>{0} m/s</b>": "swimming speed <b>{0} m/s</b>",
    "μήκος κύκλου {0} μ. · συχνότητα {1} · tempo {2} s/κύκλο": "distance per cycle {0} m · stroke rate {1} · tempo {2} s/cycle",
    "κολύμβηση (χωρίς εκκίνηση, στροφές, τερματισμό) <b>{0} s</b> από {1}": "swimming (without the start, the turns and the finish) <b>{0} s</b> vs {1}",
    "Η ταχύτητα της κολύμβησης είναι {0} από {1}.": "The swimming speed is {0} relative to {1}.",
    "Η καθαρή κολύμβηση είναι {0} s πιο αργή.": "The clean swimming is {0} s slower.",
    " Ο ΔΑΚ είναι {0} ({1} {2}): {3}.": " The SPI is {0} ({1} {2}): {3}.",
    "περισσότερες χεριές και δευτερόλεπτα για την ίδια απόσταση": "more strokes and seconds for the same distance",
    "ίδια περίπου αποδοτικότητα": "about the same efficiency",
    "Κολύμβηση και ΔΑΚ": "Swimming and SPI",
    "πιο αργή κολύμβηση": "slower swimming",
    "ΔΑΚ 1ου μισού <b>{0}</b> → 2ου μισού <b>{1}</b> ({2})": "SPI 1st half <b>{0}</b> → 2nd half <b>{1}</b> ({2})",
    "από τις χεριές {0} και από τον χρόνο {1} ανά 10 μ.": "from the strokes {0} and from the time {1} per 10 m",
    "ο υψηλότερος ΔΑΚ στο 50άρι {0}–{1}{2} ({3})": "the highest SPI in the 50 {0}–{1}{2} ({3})",
    "Η ίδια απόσταση κοστίζει περισσότερο στο 2ο μισό": "The same distance costs more in the 2nd half",
    ", κυρίως σε χεριές ({0} ανά 10 μ.): ο κύκλος μικραίνει.": ", mostly in strokes ({0} per 10 m): the cycle gets shorter.",
    ", κυρίως σε χρόνο ({0} s ανά 10 μ.): η ταχύτητα πέφτει περισσότερο από όσο αλλάζουν οι χεριές.": ", mostly in time ({0} s per 10 m): the speed drops more than the strokes change.",
    " Στην αναφορά ο ΔΑΚ αλλάζει {0}.": " In the reference the SPI changes {0}.",
    "ΔΑΚ στο 2ο μισό": "SPI in the 2nd half",
    "ΔΑΚ {0} στο 2ο μισό": "SPI {0} in the 2nd half",
    " (χεριές)": " (strokes)",
    " (χρόνος)": " (time)",
    "1ο 50άρι <b>{0}</b>, μ.ο. των υπολοίπων {1}": "1st 50 <b>{0}</b>, mean of the others {1}",
    "2ο μισό {0} s από το 1ο": "2nd half {0} s vs the 1st",
    "Το 1ο 50άρι είναι {0} s πιο γρήγορο από τον μέσο όρο των υπολοίπων, ενώ {1} {2} s: ο αθλητής ξεκινά αναλογικά πιο γρήγορα.": "The 1st 50 is {0} s faster than the mean of the others ({2} s compared {1}): the athlete starts relatively faster.",
    " Το 2ο μισό είναι {0} s από το 1ο ({1} {2}).": " The 2nd half is {0} s vs the 1st ({1} {2}).",
    "αναλογικά πιο γρήγορο 1ο 50άρι": "relatively faster 1st 50",
    "Το 2ο μισό είναι {0} s από το 1ο, {1} {2}: στο 2ο μισό ο αθλητής χάνει {3} s περισσότερα.": "The 2nd half is {0} s vs the 1st (compared {1}: {2}): in the 2nd half the athlete loses {3} s more.",
    "{0} s περισσότερα στο 2ο μισό": "{0} s more in the 2nd half",
    "Τα δύο τελευταία 50άρια είναι {0} s πιο αργά από {1} κατά μ.ο., τα μεσαία {2} s: η διαφορά μεγαλώνει στο τέλος.": "The last two 50s are {0} s slower than {1} on average, the middle ones {2} s: the difference grows at the end.",
    "η διαφορά μεγαλώνει στο τελευταίο 100άρι": "the difference grows in the last 100",
    "Το 2ο μισό είναι {0} s πιο αργό από το 1ο ({1} του χρόνου).": "The 2nd half is {0} s slower than the 1st ({1} of the time).",
    "πιο αργό 2ο μισό": "slower 2nd half",
    "Ρυθμός αγώνα": "Race pace",
    "τελευταία 5{0} σε <b>{1} s</b> ({2} {3}": "last 5{0} in <b>{1} s</b> ({2} {3}",
    "τελευταία χεριά → επαφή {0} s": "last stroke → touch {0} s",
    "Από την τελευταία χεριά ως την επαφή περνούν {0} s ({1} {2}): η διαφορά είναι κυρίως εκεί, στο κομμάτι χωρίς χεριά ως τον τοίχο.": "From the last stroke to the touch {0} s pass ({1} {2}): the difference is mostly there, in the part without a stroke to the wall.",
    "Από την τελευταία χεριά ως την επαφή {0} s, όσο περίπου {1} ({2}): η διαφορά είναι στην ταχύτητα των τελευταίων μέτρων.": "From the last stroke to the touch {0} s, about as much as {1} ({2}): the difference is in the speed of the last metres.",
    "{0} δεν έχει τον χρόνο της τελευταίας χεριάς: φαίνεται μόνο η ταχύτητα των τελευταίων 5{1}, {2}": "{0} does not have the time of the last stroke: only the speed of the last 5{1} shows, {2}",
    "Τερματισμός": "Finish",
    "τελευταία χεριά → επαφή": "last stroke → touch",
    "πιο αργά τελευταία μέτρα": "slower last metres",
    "τελευταία 5": "last 5",
    "Η συχνότητα πέφτει {0} από την αρχή ως το τέλος.": "The stroke rate drops {0} from the beginning to the end.",
    " Το μήκος κύκλου {0} ({1} → {2} μ.)": " The distance per cycle {0} ({1} → {2} m)",
    "μένει ίδιο ή μεγαλώνει": "stays the same or gets longer",
    "μικραίνει κι αυτό": "gets shorter too",
    " και η ταχύτητα πηγαίνει από {0} σε {1} m/s": " and the speed goes from {0} to {1} m/s",
    ": η πτώση της ταχύτητας έρχεται από τη συχνότητα.": ": the drop of the speed comes from the stroke rate.",
    " Στην αναφορά: {0} → {1}.": " In the reference: {0} → {1}.",
    "Συχνότητα στο τέλος": "Stroke rate at the end",
    "συχνότητα στην αρχή <b>{0}</b> → στο τέλος <b>{1}</b> κύκλοι/λεπτό ({2})": "stroke rate at the beginning <b>{0}</b> → at the end <b>{1}</b> cycles/min ({2})",
    "tempo {0} → {1} s/κύκλο": "tempo {0} → {1} s/cycle",
    "συχνότητα {0} στο τέλος": "stroke rate {0} at the end",
    "επαφή → πόδια φεύγουν <b>{0} s</b>": "touch → feet off <b>{0} s</b>",
    "15{0} από την επαφή σε {1} s": "15{0} from the touch in {1} s",
    "Αλλαγή {0} → {1}": "Exchange {0} → {1}",
    "Από την επαφή του {0}ου ως το ξεκίνημα του {1}ου περνούν {2} s. Στις γρήγορες αλλαγές είναι 0.10–0.20 s: εδώ περίπου {3} s παραπάνω.": "From the touch of swimmer {0} to the start of swimmer {1}, {2} s pass. In fast exchanges it is 0.10–0.20 s: here about {3} s more.",
    "αλλαγή {0} s": "exchange {0} s",
    "Στροφές": "Turns",
    "τον καλύτερο χρόνο της ομάδας": "the team's best time",
    "το ατομικό ρεκόρ": "the personal best",
    "{0} s από την αναφορά ({1})": "{0} s vs the reference ({1})",
    "<b>{0}: {1}</b>, {2} s από {3}{4}.": "<b>{0}: {1}</b>, {2} s vs {3}{4}.",
    "Νέος καλύτερος χρόνος ομάδας": "New best team time",
    "Νέο ατομικό ρεκόρ": "New personal best",
    "<b>{0}</b>: {1} s από {2} ({3}){4}.": "<b>{0}</b>: {1} s vs {2} ({3}){4}.",
    "<b>{0}</b>, μέση ταχύτητα {1} m/s.": "<b>{0}</b>, average speed {1} m/s.",
    "καλύτερος από": "better than",
    "χειρότερος από": "worse than",
    "ίδιος με": "the same as",
    "τον καλύτερο αγώνα της ομάδας": "the team's best race",
    "το ΑΡ": "the PB",
    "καλύτερος και από την αναφορά ({0})": "better than the reference too ({0})",
    "{0} από την αναφορά ({1})": "{0} vs the reference ({1})",
    "ίδιος με την αναφορά ({0})": "the same as the reference ({0})",
    "<b>ΔΑΚ {0}</b>": "<b>SPI {0}</b>",
    " Ανεβαίνει {0} στο 2ο μισό.": " It rises {0} in the 2nd half.",
    " Σταθερός σε όλο τον αγώνα.": " Steady through the whole race.",
    "Ο ΔΑΚ θέλει τις χεριές του αγώνα (στα 15 → τοίχος κάθε μήκους): δεν μετρήθηκαν όλες.": "The SPI needs the strokes of the race (from 15 to the wall of each length): not all of them were measured.",
    "<b>Η πιο αδύνατη φάση: {0}, {1}</b> {2}": "<b>The weakest phase: {0}, {1}</b> {2}",
    "από την αναφορά": "vs the reference",
    "από το ": "vs the ",
    "· χάνει {0}&nbsp;s.": "; it loses {0}&nbsp;s.",
    "· {0} χάνει τα περισσότερα ({1}&nbsp;s).": "; the most time is lost {0} ({1}&nbsp;s).",
    "Σε όλες τις φάσεις ο αγώνας είναι κοντά στις συγκρίσεις του.": "In every phase the race is close to its comparisons.",
    "Χωρίς ΑΡ και αναφορά τα ευρήματα βγαίνουν μόνο από τον ίδιο τον αγώνα (ΔΑΚ, ρυθμός, συχνότητα).": "Without a PB and a reference the findings come only from the race itself (SPI, pace, stroke rate).",
    "μ.": "m",
    "Μικτή": "Medley",
    "Μικτή Ατομική": "Individual Medley",
    "Ομάδα": "Team",
    "Αθλητής": "Athlete",
    "Ομαδικό": "Relay",
    "Ρεκόρ ομάδας": "Team record",
    "Ατομικό ρεκόρ": "Personal best",
    "Ρεκ. ομάδας": "Team rec.",
    "Αναφορά": "Reference",
    "<span>Αναφ. {0} {1}</span>": "<span>Ref. {0} {1}</span>",
    "<span>μέση ταχύτητα {0} m/s</span>": "<span>average speed {0} m/s</span>",
    "<div class=\"band{0}\"{1}>\n      <div class=\"band-top\"><span class=\"kicker\">ΑΝΑΛΥΣΗ ΑΓΩΝΑ · RACE ANALYSIS</span>{2}</div>\n      <div class=\"band-main\">\n        <div class=\"who\">\n          <div class=\"event\">{3}{4}</div>\n          <div class=\"name\">{5}</div>\n          <div class=\"meta\">{6}</div>\n        </div>\n        <div class=\"hero\">\n          <div class=\"hero-lab\">Τελικός χρόνος</div>\n          <div class=\"hero-time\">{7}</div>\n          <div class=\"hero-sub\">{8}</div>\n        </div>\n      </div>\n    </div>": "<div class=\"band{0}\"{1}>\n      <div class=\"band-top\"><span class=\"kicker\">RACE ANALYSIS</span>{2}</div>\n      <div class=\"band-main\">\n        <div class=\"who\">\n          <div class=\"event\">{3}{4}</div>\n          <div class=\"name\">{5}</div>\n          <div class=\"meta\">{6}</div>\n        </div>\n        <div class=\"hero\">\n          <div class=\"hero-lab\">Final time</div>\n          <div class=\"hero-time\">{7}</div>\n          <div class=\"hero-sub\">{8}</div>\n        </div>\n      </div>\n    </div>",
    "Kinovea Swim · Ανάλυση αγώνα": "Kinovea Swim · Race analysis",
    "<div class=\"pf\"><span>{0}</span><span>Σελίδα {1} από {2}</span></div>": "<div class=\"pf\"><span>{0}</span><span>Page {1} of {2}</span></div>",
    "<div class=\"warn\">⚠ {0}: πιο αργά από την κολύμβηση μετά (χάνει ταχύτητα στην έξοδο ή η απόσταση εξόδου μετρήθηκε πιο μακριά).</div>": "<div class=\"warn\">⚠ {0}: slower than the swimming after it (it loses speed at the breakout, or the breakout distance was measured too far).</div>",
    "<div class=\"t-d\"><span>{0} {1}</span><span>Αναφ. {2}</span></div>": "<div class=\"t-d\"><span>{0} {1}</span><span>Ref. {2}</span></div>",
    "Αυτός ο αγώνας": "This race",
    "Σκέλος ": "Leg ",
    "ΔΑΚ (μ.ο. 50άρι)": "SPI (mean per 50)",
    "Εκκίνηση 15": "Start 15",
    "Στροφή −5/+15 (μ.ο.)": "Turn −5/+15 (mean)",
    "Αλλαγές (μ.ο.)": "Exchanges (mean)",
    "Ταχύτητα κολύμβησης": "Swimming speed",
    "Μήκος κύκλου": "Distance per cycle",
    "Συχνότητα · tempo": "Stroke rate · tempo",
    " κύκλ./λ.": " cyc./min",
    "Τερματισμός 5": "Finish 5",
    "<div class=\"nt0\">Δεν υπάρχουν ακόμη δείκτες: λείπουν οι χρόνοι των σημείων ελέγχου.</div>": "<div class=\"nt0\">There are no indicators yet: the times of the checkpoints are missing.</div>",
    "<table class=\"sc\"><thead><tr><th>Δείκτης</th><th>Αγώνας</th><th class=\"bh\">← χειρότερα · καλύτερα →</th><th>{0}</th><th>Αναφ.</th></tr></thead><tbody>\n      {1}\n    </tbody></table>": "<table class=\"sc\"><thead><tr><th>Indicator</th><th>Race</th><th class=\"bh\">← worse · better →</th><th>{0}</th><th>Ref.</th></tr></thead><tbody>\n      {1}\n    </tbody></table>",
    "<div class=\"pod-z none\">ΧΩΡΙΣ ΖΩΝΕΣ</div>": "<div class=\"pod-z none\">NO ZONES</div>",
    "ΜΕΣΟΣ ΟΡΟΣ · {0} × 50": "MEAN · {0} × 50",
    "ΟΛΟ ΤΟ 50": "THE WHOLE 50",
    "Αναφ.": "Ref.",
    "<div class=\"pod\">{0}<div class=\"pod-r\"><div class=\"pod-t\">ΔΑΚ</div><div class=\"pod-v\">{1}</div>{2}</div>": "<div class=\"pod\">{0}<div class=\"pod-r\"><div class=\"pod-t\">SPI</div><div class=\"pod-v\">{1}</div>{2}</div>",
    "χωρίς ΑΡ και αναφορά για σύγκριση": "no PB and no reference to compare with",
    "<div class=\"pds-c\" style=\"left: {0}px\"><div class=\"pds-r\"><div class=\"pod-t\">ΔΑΚ</div><div class=\"pod-v pds-v\">{1}</div>{2}</div>\n        <div class=\"pds-t\">{3}ΣΚΕΛΟΣ {4}{5}{6}</div>\n        <div class=\"pds-n\">{7}</div></div>": "<div class=\"pds-c\" style=\"left: {0}px\"><div class=\"pds-r\"><div class=\"pod-t\">SPI</div><div class=\"pod-v pds-v\">{1}</div>{2}</div>\n        <div class=\"pds-t\">{3}LEG {4}{5}{6}</div>\n        <div class=\"pds-n\">{7}</div></div>",
    "<div class=\"hc dak\"><div class=\"hc-lab\">ΔΑΚ · ο βασικός δείκτης</div><div class=\"hc-val\">{0}</div>\n        <div class=\"hc-sub\">{1}</div>\n        <div class=\"hc-x\">χεριές + δευτερόλεπτα ανά 10 μ. · όσο μικρότερος τόσο καλύτερα</div></div>": "<div class=\"hc dak\"><div class=\"hc-lab\">SPI · the main index</div><div class=\"hc-val\">{0}</div>\n        <div class=\"hc-sub\">{1}</div>\n        <div class=\"hc-x\">strokes + seconds per 10 m · the lower the better</div></div>",
    "<div class=\"hc dak\"><div class=\"hc-lab\">ΔΑΚ · ο βασικός δείκτης</div><div class=\"hc-val\">–</div>\n        <div class=\"hc-sub\">θέλει τις χεριές από τα 15 ως τον τοίχο κάθε μήκους</div><div class=\"hc-x\">χεριές + δευτερόλεπτα ανά 10 μ.</div></div>": "<div class=\"hc dak\"><div class=\"hc-lab\">SPI · the main index</div><div class=\"hc-val\">–</div>\n        <div class=\"hc-sub\">it needs the strokes from 15 m to the wall of each length</div><div class=\"hc-x\">strokes + seconds per 10 m</div></div>",
    "Νέο ρεκόρ ομάδας": "New team record",
    "Από το ": "vs the ",
    "από την αναφορά {0} s ({1})": "vs the reference {0} s ({1})",
    "<div class=\"hc\"><div class=\"hc-lab\">Από την αναφορά</div><div class=\"hc-val\">{0}<span class=\"hc-u\"> s</span></div>\n        <div class=\"hc-sub\">{1} → {2}</div><div class=\"hc-x\">{3}</div></div>": "<div class=\"hc\"><div class=\"hc-lab\">vs the reference</div><div class=\"hc-val\">{0}<span class=\"hc-u\"> s</span></div>\n        <div class=\"hc-sub\">{1} → {2}</div><div class=\"hc-x\">{3}</div></div>",
    "<div class=\"hc\"><div class=\"hc-lab\">Μέση ταχύτητα</div><div class=\"hc-val\">{0}<span class=\"hc-u\"> m/s</span></div>\n        <div class=\"hc-sub\">{1} στα {2}{3}</div><div class=\"hc-x\">χωρίς ΑΡ και αναφορά στην ανάλυση</div></div>": "<div class=\"hc\"><div class=\"hc-lab\">Average speed</div><div class=\"hc-val\">{0}<span class=\"hc-u\"> m/s</span></div>\n        <div class=\"hc-sub\">{1} over {2}{3}</div><div class=\"hc-x\">no PB and no reference in the analysis</div></div>",
    "<div class=\"hc aim\"><div class=\"hc-lab\">Η πιο αδύνατη φάση</div><div class=\"hc-val hc-word{0}\">{1} <span class=\"hc-pct\">{2}</span></div>\n        <div class=\"hc-sub\">{3}</div>\n        <div class=\"hc-x\">ταχύτητα {4} · σελίδα 2</div></div>": "<div class=\"hc aim\"><div class=\"hc-lab\">The weakest phase</div><div class=\"hc-val hc-word{0}\">{1} <span class=\"hc-pct\">{2}</span></div>\n        <div class=\"hc-sub\">{3}</div>\n        <div class=\"hc-x\">speed {4} · page 2</div></div>",
    "απέναντι στην αναφορά": "against the reference",
    "απέναντι στη σύγκριση": "against the comparison",
    "<div class=\"hc aim\"><div class=\"hc-lab\">Κολύμβηση</div><div class=\"hc-val\">{0}<span class=\"hc-u\"> m/s</span></div>\n        <div class=\"hc-sub\">συχνότητα {1} · μήκος κύκλου {2} μ.</div><div class=\"hc-x\">καθαρή κολύμβηση (χωρίς εκκίνηση, στροφές, τερματισμό)</div></div>": "<div class=\"hc aim\"><div class=\"hc-lab\">Swimming</div><div class=\"hc-val\">{0}<span class=\"hc-u\"> m/s</span></div>\n        <div class=\"hc-sub\">stroke rate {1} · distance per cycle {2} m</div><div class=\"hc-x\">clean swimming (without the start, the turns and the finish)</div></div>",
    "<b>Αναφορά</b>: {0}": "<b>Reference</b>: {0}",
    "ο αγώνας σύγκρισης": "the race compared with",
    "Χωρίς ρεκόρ ομάδας και αναφορά στην ανάλυση: οι δείκτες χωρίς σύγκριση.": "No team record and no reference in the analysis: the indicators without a comparison.",
    "Χωρίς ΑΡ και αναφορά στην ανάλυση: οι δείκτες χωρίς σύγκριση.": "No PB and no reference in the analysis: the indicators without a comparison.",
    "Ο αγώνας ανά τμήμα": "The race by segment",
    "Ο αγώνας ανά 50άρι": "The race by 50",
    "Ο χρόνος και η ταχύτητα κάθε τμήματος.": "The time and the speed of each segment.",
    "Ο χρόνος και ο ΔΑΚ κάθε 50άρι (ο ΔΑΚ συγκρίνεται μόνο μέσα στο ίδιο στυλ).": "The time and the SPI of each 50 (the SPI is compared only within the same stroke).",
    "Ο χρόνος και ο ΔΑΚ κάθε 50άρι· μπλε: ΔΑΚ καλύτερος από τον μέσο όρο του αγώνα, πορτοκαλί: χειρότερος.": "The time and the SPI of each 50 · blue: SPI better than the race mean, orange: worse.",
    "<span class=\"kk\"><span class=\"k a\"></span>αγώνας{0}{1}</span>": "<span class=\"kk\"><span class=\"k a\"></span>race{0}{1}</span>",
    " <span class=\"k r\"></span>αναφορά": " <span class=\"k r\"></span>reference",
    "το ρεκόρ της ομάδας": "the team record",
    "το ατομικό ρεκόρ (ΑΡ)": "the personal best (PB)",
    "Οι δείκτες του αγώνα": "The indicators of the race",
    " Κάθε δείκτης δίπλα ": " Each indicator beside ",
    "· μπλε: καλύτερα, πορτοκαλί: χειρότερα.": " · blue: better, orange: worse.",
    " Οι δείκτες του αγώνα.": " The indicators of the race.",
    "Τα 3 βασικά μηνύματα": "The 3 key messages",
    "τη σύγκριση": "the comparison",
    "<div class=\"aim-card map\"><div class=\"ac-head\"><div class=\"ac-lab\">Υστέρηση ανά φάση</div>\n      <div class=\"ac-txt\">Η ταχύτητα κάθε φάσης απέναντι στ{0}· η γραμμή: ίδια ταχύτητα.</div></div>\n      <div class=\"ac-bars\">{1}</div>\n      {2}</div>": "<div class=\"aim-card map\"><div class=\"ac-head\"><div class=\"ac-lab\">Gap by phase</div>\n      <div class=\"ac-txt\">The speed of each phase against {0} · the line: the same speed.</div></div>\n      <div class=\"ac-bars\">{1}</div>\n      {2}</div>",
    "<div class=\"ac-lab ac-sub\">Πού χάνεται ο χρόνος</div>{0}": "<div class=\"ac-lab ac-sub\">Where the time is lost</div>{0}",
    "<span class=\"rc-g l\">{0} · χάνει {1} s</span>": "<span class=\"rc-g l\">{0} · loses {1} s</span>",
    "<span class=\"rc-g l\">χάνει {0} s{1}</span>": "<span class=\"rc-g l\">loses {0} s{1}</span>",
    " στο 2ο μισό": " in the 2nd half",
    "συχνότητα": "stroke rate",
    "ρυθμός": "pace",
    "<div class=\"rc\">\n      <div class=\"rc-h\"><span class=\"rc-n\">{0}</span><span class=\"rc-t\">{1}</span>{2}</div>\n      <div class=\"rc-b\"><div class=\"rc-col\"><div class=\"rc-l\">Τι δείχνουν τα νούμερα</div><ul>{3}</ul></div>\n        <div class=\"rc-col\"><div class=\"rc-l\">Τι σημαίνει</div><div class=\"rc-a\">{4}</div></div></div>\n    </div>": "<div class=\"rc\">\n      <div class=\"rc-h\"><span class=\"rc-n\">{0}</span><span class=\"rc-t\">{1}</span>{2}</div>\n      <div class=\"rc-b\"><div class=\"rc-col\"><div class=\"rc-l\">What the numbers show</div><ul>{3}</ul></div>\n        <div class=\"rc-col\"><div class=\"rc-l\">What it means</div><div class=\"rc-a\">{4}</div></div></div>\n    </div>",
    "Με σειρά υστέρησης: πόσο % πιο αργή είναι κάθε φάση από {0} στην ίδια απόσταση, πόσος χρόνος χάνεται εκεί και τι σημαίνει.": "In order of the gap: how many % slower each phase is than {0} over the same distance, how much time is lost there and what it means.",
    "Από τα νούμερα του ίδιου του αγώνα.": "From the numbers of the race itself.",
    "Τι δείχνει η σύγκριση ανά φάση": "What the comparison by phase shows",
    "Σύγκριση ανά φάση": "Comparison by phase",
    "από την αναφορά <b>{0} s</b> ({1})": "vs the reference <b>{0} s</b> ({1})",
    "από {0} <b>{1} s</b> ({2})": "vs {0} <b>{1} s</b> ({2})",
    "<b>{0}</b>, μέση ταχύτητα {1} m/s. Χωρίς ΑΡ και αναφορά: ό,τι δείχνει ο ίδιος ο αγώνας.": "<b>{0}</b>, average speed {1} m/s. No PB and no reference: what the race itself shows.",
    "χωρίς εκκίνηση, στροφές, τερματισμό": "without the start, the turns and the finish",
    "−5 ως +15 κάθε τοίχου": "−5 to +15 of each wall",
    "Αλλαγές": "Exchanges",
    "−5 ως +15 κάθε αλλαγής": "−5 to +15 of each exchange",
    "τελευταία 5{0}": "last 5{0}",
    "<div class=\"share-n\">Το μερίδιο κάθε φάσης στον χρόνο που χάνεται{0}.</div>": "<div class=\"share-n\">The share of each phase in the time lost{0}.</div>",
    " (όπου υπάρχει σύγκριση)": " (where there is a comparison)",
    "Πού βρίσκεται η διαφορά": "Where the difference is",
    "Κάθε φάση απέναντι {0}: όλες μαζί είναι όλος ο αγώνας, άρα και όλη η διαφορά.": "Each phase compared {0}: all of them together are the whole race, and so the whole difference.",
    "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Φάση</th><th>Αγώνας</th><th>{0}</th><th>Διαφορά</th><th>Ταχύτητα</th></tr></thead><tbody>\n        {1}\n        <tr class=\"tot\"><td class=\"l\"><b>Αγώνας</b></td><td><b>{2}</b></td><td>{3}</td><td>{4}</td><td></td></tr>\n        </tbody></table>{5}</div>": "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Phase</th><th>Race</th><th>{0}</th><th>Difference</th><th>Speed</th></tr></thead><tbody>\n        {1}\n        <tr class=\"tot\"><td class=\"l\"><b>Race</b></td><td><b>{2}</b></td><td>{3}</td><td>{4}</td><td></td></tr>\n        </tbody></table>{5}</div>",
    "<b>Τα σκέλη:</b> {0}": "<b>The legs:</b> {0}",
    "{0}ο {1}": "leg {0} {1}",
    ". Τη μεγαλύτερη διαφορά από {0} την έχει το {1}ο σκέλος.": ". The biggest difference from {0} is in leg {1}.",
    "<b>Τα δύο μισά:</b> {0} και {1} ({2} s στο 2ο).": "<b>The two halves:</b> {0} and {1} ({2} s in the 2nd).",
    " Από {0}: {1} s στο 1ο μισό, {2} s στο 2ο": " Against {0}: {1} s in the 1st half, {2} s in the 2nd",
    ": η διαφορά μεγαλώνει στο 2ο μισό.": ": the difference grows in the 2nd half.",
    ": η διαφορά είναι κυρίως στο 1ο μισό.": ": the difference is mostly in the 1st half.",
    ": η διαφορά μοιράζεται στα δύο μισά.": ": the difference is shared by the two halves.",
    "αναφ.": "ref.",
    "<b>Η κολύμβηση:</b> {0} m/s ({1} {2}, {3}).": "<b>The swimming:</b> {0} m/s ({1} {2}, {3}).",
    " ΔΑΚ {0} ({1}).": " SPI {0} ({1}).",
    "<b>Η κολύμβηση:</b> {0} m/s, συχνότητα {1}, μήκος κύκλου {2} μ.": "<b>The swimming:</b> {0} m/s, stroke rate {1}, distance per cycle {2} m",
    ", ΔΑΚ {0}.": ", SPI {0}.",
    "Πώς πήγε ο αγώνας": "How the race went",
    "<b>{0}: {1} s</b> ({2} ταχύτητα)": "<b>{0}: {1} s</b> ({2} speed)",
    "Όλες οι φάσεις είναι ίδιες ή καλύτερες από": "All the phases are the same as or better than",
    "Ίδια ή καλύτερα από": "The same as or better than",
    "Από τη διαφορά των {0} s, τα {1} s ({2}%) είναι {3}.": "Of the difference of {0} s, {1} s ({2}%) is {3}.",
    "στις αλλαγές": "in the exchanges",
    "Συνοπτικά": "In short",
    "Με τη σειρά του χρόνου που χάνεται: τι δείχνουν τα νούμερα, για να αποφασίσει ο προπονητής τι θα αλλάξει.": "In order of the time lost: what the numbers show, so that the coach decides what to change.",
    "Συμπέρασμα": "Conclusion",
    "Τι έδειξε ο αγώνας": "What the race showed",
    "Όλη η κούρσα με μια ματιά: από τα νούμερα των προηγούμενων σελίδων.": "The whole race at a glance: from the numbers of the previous pages.",
    "<li>Χωρίς ζώνες: οι ζώνες ενός αγωνίσματος βγαίνουν από 10 αναλύσεις μας και πάνω.</li>": "<li>No zones: the zones of an event come from 10 or more of our analyses.</li>",
    "<li>Ζώνη <b>{0}</b> (μ.ο. {1}){2}: ELITE ως {3} · ΥΨΗΛΟ ως {4} · ": "<li>Zone <b>{0}</b> (mean {1}){2}: ELITE up to {3} · HIGH up to {4} · ",
    " από {0} αναλύσεις μας στο αγώνισμα": " from {0} of our analyses in the event",
    "ΜΕΤΡΙΟ ως {0}.</li>": "MEDIUM up to {0}.</li>",
    "<li>Χωρίς ζώνες: οι ζώνες ενός σκέλους βγαίνουν από 10 αναλύσεις μας και πάνω στο ατομικό αγώνισμα του σκέλους (π.χ. {0}).</li>": "<li>No zones: the zones of a leg come from 10 or more of our analyses in the individual event of the leg (e.g. {0}).</li>",
    "ELITE ως {0} · ΥΨΗΛΟ ως {1} · ΜΕΤΡΙΟ ως {2}": "ELITE up to {0} · HIGH up to {1} · MEDIUM up to {2}",
    "<li>Οι ζώνες των σκελών από τις αναλύσεις μας στο ατομικό {0}{1}: {2}.</li>": "<li>The zones of the legs from our analyses in the individual {0}{1}: {2}.</li>",
    "<li>Οι ζώνες κάθε σκέλους από τις αναλύσεις μας στο ατομικό αγώνισμά του (ELITE / ΥΨΗΛΟ / ΜΕΤΡΙΟ ως): ": "<li>The zones of each leg from our analyses in its individual event (ELITE / HIGH / MEDIUM up to): ",
    "<span class=\"dzc none\">χωρίς ζώνες</span>": "<span class=\"dzc none\">no zones</span>",
    "Στο 1ο 50άρι": "In the 1st 50",
    "Στο 50άρι {0}–{1}{2}": "In the 50 {0}–{1}{2}",
    "<li>{0}: (<b>{1}</b> χεριές + <b>{2}</b> s) ÷ {3} = <b>{4}</b>.</li>": "<li>{0}: (<b>{1}</b> strokes + <b>{2}</b> s) ÷ {3} = <b>{4}</b>.</li>",
    "<div class=\"ins dakx\"><div class=\"ins-t\">Πώς βγαίνει ο ΔΑΚ</div><ul>\n      <li>ΔΑΚ = (χεριές + δευτερόλεπτα από τα 15{0} ως τον τοίχο) ÷ μέτρα του παραθύρου ÷ 10{1}.</li>\n      {2}\n      <li>Όσο μικρότερος, τόσο λιγότερες χεριές και λιγότερος χρόνος για την ίδια απόσταση: πιο αποδοτικό κολύμπι.</li>{3}</ul></div>": "<div class=\"ins dakx\"><div class=\"ins-t\">How the SPI is worked out</div><ul>\n      <li>SPI = (strokes + seconds from 15{0} to the wall) ÷ metres of the window ÷ 10{1}.</li>\n      {2}\n      <li>The lower it is, the fewer strokes and the less time for the same distance: more efficient swimming.</li>{3}</ul></div>",
    ", σε κάθε μήκος του 50άρι": ", in each length of the 50",
    "Ο βασικός δείκτης του αγώνα": "The main index of the race",
    ", δίπλα ": ", next ",
    "Χεριές στο παράθυρο": "Strokes in the window",
    "Χρόνος στο παράθυρο": "Time in the window",
    "Χεριές ανά 10 μ.": "Strokes per 10 m",
    "Δευτερόλεπτα ανά 10 μ.": "Seconds per 10 m",
    "Από τι αποτελείται": "What it is made of",
    "Το μέρος των χεριών και το μέρος του χρόνου": "The part of the strokes and the part of the time",
    "ΔΑΚ: ο βασικός δείκτης": "SPI: the main index",
    "Ο ΔΑΚ κάθε 50άρι": "The SPI of each 50",
    " δίπλα ": " next ",
    "· σε κάθε στυλ συγκρίνεται με το ίδιο στυλ.": " · each stroke is compared with the same stroke.",
    " Κάθε σκέλος με τη ζώνη του, από το ατομικό αγώνισμα του σκέλους.": " Each leg with its zone, from the individual event of the leg.",
    "ΔΑΚ · Σκέλος {0}": "SPI · Leg {0}",
    "ΔΑΚ · ": "SPI · ",
    "ΔΑΚ μ.ο.": "Mean SPI",
    "Καλύτερο 50άρι": "Best 50",
    "Χειρότερο 50άρι": "Worst 50",
    "2ο μισό − 1ο": "2nd half − 1st",
    "λείπει ΔΑΚ κάποιου 50άρι": "the SPI of a 50 is missing",
    "ανεβαίνει στο 2ο μισό": "rises in the 2nd half",
    "σταθερός": "steady",
    "50άρι (": "50s (",
    "Από τι αποτελείται ο ΔΑΚ": "What the SPI is made of",
    "Σε κάθε 50άρι: χεριές ανά 10 μ. και δευτερόλεπτα ανά 10 μ.· έτσι φαίνεται αν ανεβαίνει από τις χεριές ή από τον χρόνο.": "In each 50: strokes per 10 m and seconds per 10 m · this shows whether it rises from the strokes or from the time.",
    "<li>Η μεγαλύτερη διαφορά από την αναφορά στο <b>{0}</b>: {1} έναντι {2} ({3}).</li>": "<li>The biggest difference from the reference in <b>{0}</b>: {1} against {2} ({3}).</li>",
    "<li>{0}: κάθε στυλ έχει τη δική του κλίμακα ΔΑΚ (π.χ. το πρόσθιο έχει λιγότερες χεριές).</li>": "<li>{0}: each stroke has its own SPI scale (e.g. breaststroke has fewer strokes).</li>",
    "<li>1ο μισό <b>{0}</b> → 2ο μισό <b>{1}</b> ({2})": "<li>1st half <b>{0}</b> → 2nd half <b>{1}</b> ({2})",
    ": από τις χεριές {0}, από τον χρόνο {1} ανά 10 μ.": ": from the strokes {0}, from the time {1} per 10 m",
    "<li>Το καλύτερο 50άρι στα {0}–{1}{2} ({3}), το χειρότερο στα {4}–{5}{6} ({7}).</li>": "<li>The best 50 at {0}–{1}{2} ({3}), the worst at {4}–{5}{6} ({7}).</li>",
    "<li>Χωρίς ΔΑΚ τα 50άρια όπου λείπουν χεριές ή χρόνοι ({0}).</li>": "<li>No SPI for the 50s where strokes or times are missing ({0}).</li>",
    "<li>ΔΑΚ = (χεριές + δευτερόλεπτα από τα 15{0} ως τον τοίχο) ÷ μέτρα/10· {1} ({2} + {3}) ÷ {4} = {5}.</li>": "<li>SPI = (strokes + seconds from 15{0} to the wall) ÷ metres/10 · {1} ({2} + {3}) ÷ {4} = {5}.</li>",
    "<div class=\"ins\"><div class=\"ins-t\">Τι λέει ο ΔΑΚ</div><ul>{0}</ul></div>": "<div class=\"ins\"><div class=\"ins-t\">What the SPI says</div><ul>{0}</ul></div>",
    "<table class=\"tbl{0}\"><thead><tr><th>{1}</th>{2}<th>ΔΑΚ</th><th>Δ {3}</th><th>Δ Αναφ.</th><th>Χεριές<br>παραθύρου</th><th>Χρόνος<br>παραθύρου</th><th>Ταχύτητα<br>m/s</th><th>Συχνότητα</th><th>Μήκος<br>κύκλου</th></tr></thead><tbody>\n      {4}\n      <tr class=\"tot\"><td class=\"l\">Μ.ο.</td>{5}<td class=\"dk\"><b>{6}</b></td><td>{7}</td><td>{8}</td><td></td><td></td><td>{9}</td><td>{10}</td><td>{11}</td></tr>\n    </tbody></table>": "<table class=\"tbl{0}\"><thead><tr><th>{1}</th>{2}<th>SPI</th><th>Δ {3}</th><th>Δ Ref.</th><th>Strokes<br>in window</th><th>Time<br>in window</th><th>Speed<br>m/s</th><th>Stroke rate</th><th>Distance<br>per cycle</th></tr></thead><tbody>\n      {4}\n      <tr class=\"tot\"><td class=\"l\">Mean</td>{5}<td class=\"dk\"><b>{6}</b></td><td>{7}</td><td>{8}</td><td></td><td></td><td>{9}</td><td>{10}</td><td>{11}</td></tr>\n    </tbody></table>",
    "100άρι": "100",
    "50άρι": "50",
    "<th>Στυλ</th>": "<th>Stroke</th>",
    "Εκκίνηση 0–15": "Start 0–15",
    "Σκέλος {0}": "Leg {0}",
    "Κολύμβηση · {0}": "Swimming · {0}",
    "Κολύμβηση {0}–{1}{2}": "Swimming {0}–{1}{2}",
    "Κολύμβηση στα {0}–{1}{2}": "Swimming at {0}–{1}{2}",
    "Στροφή {0}{1}": "Turn {0}{1}",
    "Διαφορά κάθε φάσης από το ": "Difference of each phase vs the ",
    " (μπάρες)": " (bars)",
    " και από την αναφορά (δεξιά).": " and vs the reference (right).",
    "Διαφορά κάθε φάσης από την αναφορά.": "Difference of each phase vs the reference.",
    "Πού κερδήθηκε και πού χάθηκε χρόνος": "Where time was gained and where it was lost",
    "<table class=\"tbl{0}\"><thead><tr><th>Φάση</th><th>Αγώνας</th><th>{1}</th><th>Αναφορά</th><th>Δ {2}</th><th>Δ Αναφ.</th><th>Καλύτερη</th></tr></thead><tbody>\n      {3}\n      <tr class=\"tot\"><td class=\"l\">Σύνολο</td><td><b>{4}</b></td><td>{5}</td><td>{6}</td><td>{7}</td><td>{8}</td><td><b>{9}</b></td></tr>\n    </tbody></table>": "<table class=\"tbl{0}\"><thead><tr><th>Phase</th><th>Race</th><th>{1}</th><th>Reference</th><th>Δ {2}</th><th>Δ Ref.</th><th>Best</th></tr></thead><tbody>\n      {3}\n      <tr class=\"tot\"><td class=\"l\">Total</td><td><b>{4}</b></td><td>{5}</td><td>{6}</td><td>{7}</td><td>{8}</td><td><b>{9}</b></td></tr>\n    </tbody></table>",
    "Σύνθεση του χρόνου": "Make-up of the time",
    "Πού πήγε ο χρόνος: εκκίνηση (0–15), καθαρή κολύμβηση, στροφές (−5/+15)": "Where the time went: start (0–15), clean swimming, turns (−5/+15)",
    ", αλλαγές": ", exchanges",
    " και τερματισμός (τελευταία 5).": " and finish (last 5).",
    "<div class=\"ins\"><div class=\"ins-t\">Ο χρόνος με τις καλύτερες φάσεις</div><ul><li>{0}</li></ul></div>": "<div class=\"ins\"><div class=\"ins-t\">The time with the best phases</div><ul><li>{0}</li></ul></div>",
    "Με την καλύτερη κάθε φάσης από αυτόν τον αγώνα και το {0}: <b>{1}</b> ({2} s), ο χρόνος που {3} ήδη δείξει ότι μπορεί.": "With the best of each phase from this race and the {0}: <b>{1}</b> ({2} s), the time {3} already shown to be possible.",
    "η ομάδα έχει": "the team has",
    "ο αθλητής έχει": "the athlete has",
    "Σε κάθε φάση αυτός ο αγώνας ήταν καλύτερος από το {0}": "In every phase this race was better than the {0}",
    "· το επόμενο βήμα είναι οι φάσεις με τη μεγαλύτερη διαφορά από την αναφορά.": " · the next step is the phases with the biggest difference from the reference.",
    "Σύνθεση και φάσεις": "Make-up and phases",
    "Καμπύλη ταχύτητας": "Speed curve",
    "Μέση ταχύτητα κάθε τμήματος· τα τμήματα εκκίνησης, στροφής και τερματισμού περιέχουν πτήση, υποβρύχια φάση ή γλίστρημα.": "Average speed of each segment · the segments of the start, the turns and the finish contain flight, underwater phase or glide.",
    "τμήμα (": "segment (",
    "Πτώση ταχύτητας": "Speed drop",
    "από το πιο γρήγορο τμήμα στο τελευταίο": "from the fastest segment to the last one",
    "1ο 50άρι": "1st 50",
    "2ο 50άρι": "2nd 50",
    "Διαφορά 2ου − 1ου": "Difference 2nd − 1st",
    "Μέγιστη ταχύτητα": "Top speed",
    "Τελευταίο τμήμα": "Last segment",
    "Τελευταία 5": "Last 5",
    "Εκκίνηση (0–15), καθαρή κολύμβηση, στροφές (−5/+15) και τερματισμός (τελευταία 5).": "Start (0–15), clean swimming, turns (−5/+15) and finish (last 5).",
    "Ρυθμός, ταχύτητα, σύνθεση": "Pace, speed, make-up",
    "Ταχύτητα και σύνθεση": "Speed and make-up",
    "Ρυθμός ανά 50άρι": "Pace per 50",
    "Ο χρόνος κάθε 50άρι": "The time of each 50",
    "Ο χρόνος κάθε 50άρι· η διακεκομμένη γραμμή είναι ο μέσος όρος από το 2ο 50άρι.": "The time of each 50 · the dashed line is the mean from the 2nd 50 on.",
    "μ.ο.": "mean",
    "Διαφορά από ": "Difference from ",
    " ανά 50άρι": " per 50",
    "Απόκλιση από τον μέσο όρο": "Deviation from the mean",
    "Κάτω από το μηδέν πιο γρήγορα (μπλε), πάνω πιο αργά (πορτοκαλί).": "Below zero faster (blue), above slower (orange).",
    "Αρνητικός": "Negative",
    "Σταθερός, δυνατό τέλος": "Even, strong finish",
    "Σταθερός": "Even",
    "Θετικός": "Positive",
    "2ο μισό {0} s": "2nd half {0} s",
    "λείπει χρόνος 50άρι": "a 50 time is missing",
    "Διακύμανση 50άρι": "Variation of the 50s",
    "τυπική απόκλιση {0} s": "standard deviation {0} s",
    "Πιο γρήγορο / αργό": "Fastest / slowest",
    "στα {0} και {1}{2}": "at {0} and {1}{2}",
    "Τελευταίο 100άρι": "Last 100",
    "<table class=\"tbl{0}\"><thead><tr><th>{1}</th><th>Αγώνας</th><th>Κατανομή</th><th>Διαφορά</th></tr></thead><tbody>\n        {2}</tbody></table>": "<table class=\"tbl{0}\"><thead><tr><th>{1}</th><th>Race</th><th>Split as</th><th>Difference</th></tr></thead><tbody>\n        {2}</tbody></table>",
    "Ο ίδιος χρόνος με την κατανομή ": "The same time with the distribution of ",
    "Ο σημερινός χρόνος ({0}) μοιρασμένος στα 50άρια όπως τον μοιράζει ": "Today's time ({0}) split over the 50s the way ",
    "η αναφορά": "the reference",
    ": μπλε όπου ": " splits it: blue where ",
    "η αναφορά πηγαίνει": "the reference goes",
    " πηγαίνει": " goes",
    " αναλογικά πιο γρήγορα, πορτοκαλί όπου πιο συγκρατημένα.": " relatively faster, orange where more steadily.",
    "Χρόνοι ανά σκέλος": "Times per leg",
    "Χρόνοι ανά στυλ": "Times per stroke",
    "Χρόνοι ανά 100": "Times per 100",
    "Σκέλος": "Leg",
    "Στυλ": "Stroke",
    "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>{0}</th><th>Χρόνος</th><th>Σωρευτικός</th><th>{1}</th><th>Δ {2}</th><th>Αναφ.</th><th>Δ Αναφ.</th></tr></thead><tbody>\n          {3}\n          </tbody></table></div>": "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>{0}</th><th>Time</th><th>Cumulative</th><th>{1}</th><th>Δ {2}</th><th>Ref.</th><th>Δ Ref.</th></tr></thead><tbody>\n          {3}\n          </tbody></table></div>",
    "<table class=\"tbl sm\"><thead><tr><th>{0}</th><th>Χρόνος</th><th>Σωρευτικός</th><th>Δ {1}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n          {2}</tbody></table>": "<table class=\"tbl sm\"><thead><tr><th>{0}</th><th>Time</th><th>Cumulative</th><th>Δ {1}</th><th>Δ Ref.</th></tr></thead><tbody>\n          {2}</tbody></table>",
    "Ταχύτητα (m/s)": "Speed (m/s)",
    "Συχνότητα (κύκλοι/λεπτό)": "Stroke rate (cycles/min)",
    "Μήκος κύκλου (μ.)": "Distance per cycle (m)",
    "1ο 25άρι (15–25)": "1st 25 (15–25)",
    "2ο 25άρι (25–45)": "2nd 25 (25–45)",
    "Χεριές ανά 25άρι": "Strokes per 25",
    "Σε κάθε 50άρι: 1ο 25άρι = 15→25, 2ο 25άρι = 25→45 (καθαρή κολύμβηση). Ταχύτητα = συχνότητα × μήκος κύκλου.": "In each 50: 1st 25 = 15→25, 2nd 25 = 25→45 (clean swimming). Speed = stroke rate × distance per cycle.",
    "Ανά 50άρι: 1ο και 2ο 25άρι": "Per 50: 1st and 2nd 25",
    "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th rowspan=\"2\">50άρι</th><th rowspan=\"2\">Χρόνος</th><th colspan=\"4\" class=\"g1\">1ο 25άρι · 15→25</th><th colspan=\"4\" class=\"g2\">2ο 25άρι · 25→45</th><th rowspan=\"2\">ΔΑΚ</th></tr>\n        <tr><th class=\"g1\">m/s</th><th class=\"g1\">κύκλ./λ.</th><th class=\"g1\">tempo</th><th class=\"g1\">μήκος</th><th class=\"g2\">m/s</th><th class=\"g2\">κύκλ./λ.</th><th class=\"g2\">tempo</th><th class=\"g2\">μήκος</th></tr></thead><tbody>\n        {0}\n        </tbody></table></div>": "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th rowspan=\"2\">50</th><th rowspan=\"2\">Time</th><th colspan=\"4\" class=\"g1\">1st 25 · 15→25</th><th colspan=\"4\" class=\"g2\">2nd 25 · 25→45</th><th rowspan=\"2\">SPI</th></tr>\n        <tr><th class=\"g1\">m/s</th><th class=\"g1\">cyc./min</th><th class=\"g1\">tempo</th><th class=\"g1\">dist.</th><th class=\"g2\">m/s</th><th class=\"g2\">cyc./min</th><th class=\"g2\">tempo</th><th class=\"g2\">dist.</th></tr></thead><tbody>\n        {0}\n        </tbody></table></div>",
    "Ταχύτητα, συχνότητα και μήκος κύκλου": "Speed, stroke rate and distance per cycle",
    "Στην καθαρή κολύμβηση (15 μετά τον τοίχο ως 5 πριν τον επόμενο)": "In the clean swimming (15 after the wall to 5 before the next one)",
    ", σε κάθε μήκος": ", in each length",
    ": ταχύτητα = συχνότητα × μήκος κύκλου.": ": speed = stroke rate × distance per cycle.",
    " Η συχνότητα από όλους τους κύκλους του μήκους.": " The stroke rate from all the cycles of the length.",
    "Οι χεριές ανά τμήμα": "The strokes per segment",
    "<div class=\"box\"><table class=\"tbl{0}\"><thead><tr><th>Τμήμα</th>{1}<th>Χρόνος</th><th>Ταχύτητα<br>m/s</th><th>Χεριές</th><th>Συχνότητα</th><th>Tempo<br>s/κύκλο</th><th>Μήκος<br>κύκλου</th><th>SI<br>m²/s</th><th>Δ ταχ.<br>{2}</th></tr></thead><tbody>\n        {3}\n        </tbody></table></div>": "<div class=\"box\"><table class=\"tbl{0}\"><thead><tr><th>Segment</th>{1}<th>Time</th><th>Speed<br>m/s</th><th>Strokes</th><th>Stroke rate</th><th>Tempo<br>s/cycle</th><th>Distance<br>per cycle</th><th>SI<br>m²/s</th><th>Δ speed<br>{2}</th></tr></thead><tbody>\n        {3}\n        </tbody></table></div>",
    "Χεριές ανά 50άρι": "Strokes per 50",
    "Στην καθαρή κολύμβηση κάθε 50άρι. Ταχύτητα = συχνότητα × μήκος κύκλου.": "In the clean swimming of each 50. Speed = stroke rate × distance per cycle.",
    "Μέσοι όροι ανά σκέλος": "Means per leg",
    "Μέσοι όροι ανά {0}{1}": "Means per {0}{1}",
    "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Μέρος</th><th>Ταχύτητα m/s</th><th>Συχνότητα</th><th>Tempo s/κύκλο</th><th>Μήκος κύκλου</th><th>SI</th><th>ΔΑΚ</th></tr></thead><tbody>\n        {0}\n        </tbody></table></div>": "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Part</th><th>Speed m/s</th><th>Stroke rate</th><th>Tempo s/cycle</th><th>Distance per cycle</th><th>SI</th><th>SPI</th></tr></thead><tbody>\n        {0}\n        </tbody></table></div>",
    " · Σκέλος ": " · Leg ",
    "Χεριές: συχνότητα, tempo, μήκος κύκλου": "Strokes: stroke rate, tempo, distance per cycle",
    "Αντίδραση (πρώτη κίνηση)": "Reaction (first movement)",
    "Ώθηση από τον τοίχο": "Push-off from the wall",
    "Χρόνος στον βατήρα": "Time on the block",
    "Πτήση ως την είσοδο": "Flight to the entry",
    "Απόσταση εισόδου (κεφάλι)": "Entry distance (head)",
    "Απόσταση εισόδου (χέρια)": "Entry distance (hands)",
    "Ταχύτητα εισόδου (κεφάλι)": "Entry speed (head)",
    "Ταχύτητα εισόδου (χέρια)": "Entry speed (hands)",
    "Δελφινισμός στο υποβρύχιο": "Underwater dolphin kick",
    "Υποβρύχιοι δελφινισμοί": "Underwater dolphin kicks",
    "Χρόνος ως την έξοδο": "Time to the breakout",
    "Απόσταση εξόδου (κεφάλι)": "Breakout distance (head)",
    "Ταχύτητα είσοδος → έξοδος": "Speed entry → breakout",
    "Ταχύτητα έξοδος → 15 ⚠": "Speed breakout → 15 ⚠",
    "Ταχύτητα έξοδος → 15": "Speed breakout → 15",
    "Χρόνος 15": "Time at 15",
    "<table class=\"tbl sm\"><thead><tr><th>Εκκίνηση</th><th>Αγώνας</th><th>{0}</th><th>Αναφορά</th><th>Δ {1}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n      {2}\n    </tbody></table>": "<table class=\"tbl sm\"><thead><tr><th>Start</th><th>Race</th><th>{0}</th><th>Reference</th><th>Δ {1}</th><th>Δ Ref.</th></tr></thead><tbody>\n      {2}\n    </tbody></table>",
    "Τελ. χεριά → επαφή": "Last stroke → touch",
    "Ταχύτητα τελ. 5": "Speed last 5",
    "Τελευταία {0}": "Last {0}",
    "Εκκίνηση (1ο σκέλος)": "Start (1st leg)",
    "Από το σήμα ως τα 15: χρόνοι από το σήμα, αποστάσεις από τον τοίχο της εκκίνησης.": "From the signal to 15: times from the signal, distances from the start wall.",
    " μ.<": " m<",
    "Έξοδος → 15": "Breakout → 15",
    "Στροφή στα {0}{1}": "Turn at {0}{1}",
    "Από 5 πριν ως 15 μετά τον τοίχο.": "From 5 before to 15 after the wall.",
    "Έξοδος → +15": "Breakout → +15",
    "{0} δελφ.": "{0} kicks",
    "τελευταία χεριά → πόδια φεύγουν": "last stroke → feet off",
    "επαφή → πόδια φεύγουν": "touch → feet off",
    "Απόσταση εξόδου": "Breakout distance",
    "Τοίχος → +15": "Wall → +15",
    "Υποβρύχια": "Underwater",
    "Ως τα 15": "To 15",
    "Η εκκίνηση σε φάσεις": "The start in phases",
    "Ο χρόνος ως τα 15 στις φάσεις της εκκίνησης": "The time to 15 in the phases of the start",
    "Τερματισμός (4ο σκέλος)": "Finish (4th leg)",
    "Τα τελευταία μέτρα ως την επαφή.": "The last metres to the touch.",
    "Εκκίνηση, στροφή, τερματισμός": "Start, turn, finish",
    "Εκκίνηση και τερματισμός": "Start and finish",
    "Από 5 πριν ως 15 μετά τον τοίχο, με τα γεγονότα στη σειρά που γίνονται. Στροφή: τελευταία χεριά → πόδια φεύγουν (τούμπα) ή επαφή → πόδια φεύγουν (ανοιχτή).": "From 5 before to 15 after the wall, with the events in the order they happen. Turn: last stroke → feet off (flip turn) or touch → feet off (open turn).",
    "Τούμπα": "Flip",
    "Ανοιχτή": "Open",
    "<div class=\"box\"><table class=\"tbl{0}\"><thead><tr><th>Τοίχος</th>{1}<th>−5 →<br>τοίχος</th><th>Στροφή</th><th>Υποβρύχια</th><th>Δελφ.</th><th>Έξοδος</th><th>Τοίχος<br>→ +15</th><th>−5/+15</th><th>Δ {2}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n        {3}\n        <tr class=\"tot\"><td class=\"l\">Μ.ο.</td>{4}<td>{5}</td><td>{6}</td><td>{7}</td><td>{8}</td><td>{9}</td><td>{10}</td><td><b>{11}</b></td><td>{12}</td><td>{13}</td></tr>\n        </tbody></table></div>": "<div class=\"box\"><table class=\"tbl{0}\"><thead><tr><th>Wall</th>{1}<th>−5 →<br>wall</th><th>Turn</th><th>Underwater</th><th>Kicks</th><th>Breakout</th><th>Wall<br>→ +15</th><th>−5/+15</th><th>Δ {2}</th><th>Δ Ref.</th></tr></thead><tbody>\n        {3}\n        <tr class=\"tot\"><td class=\"l\">Mean</td>{4}<td>{5}</td><td>{6}</td><td>{7}</td><td>{8}</td><td>{9}</td><td>{10}</td><td><b>{11}</b></td><td>{12}</td><td>{13}</td></tr>\n        </tbody></table></div>",
    "<th>Είδος</th>": "<th>Type</th>",
    "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Μέρος</th><th>Στροφές</th><th>−5 → τοίχος</th><th>Στροφή</th><th>Δελφ.</th><th>Έξοδος</th><th>Τοίχος → +15</th><th>−5/+15</th><th>Δ {0}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n        {1}\n        <tr class=\"tot\"><td class=\"l\">Όλες</td><td>{2}</td><td>{3}</td><td>{4}</td><td>{5}</td><td>{6}</td><td>{7}</td><td><b>{8}</b></td><td>{9}</td><td>{10}</td></tr>\n        </tbody></table></div>": "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Part</th><th>Turns</th><th>−5 → wall</th><th>Turn</th><th>Kicks</th><th>Breakout</th><th>Wall → +15</th><th>−5/+15</th><th>Δ {0}</th><th>Δ Ref.</th></tr></thead><tbody>\n        {1}\n        <tr class=\"tot\"><td class=\"l\">All</td><td>{2}</td><td>{3}</td><td>{4}</td><td>{5}</td><td>{6}</td><td>{7}</td><td><b>{8}</b></td><td>{9}</td><td>{10}</td></tr>\n        </tbody></table></div>",
    "Έξοδος → +15 στη στροφή ": "Breakout → +15 at the turn ",
    "Έξοδος → +15 στις στροφές ": "Breakout → +15 at the turns ",
    "τοίχος (": "wall (",
    "Απόσταση εξόδου (": "Breakout distance (",
    "Οι στροφές μέσα στον αγώνα": "The turns through the race",
    "Πώς αλλάζουν από στροφή σε στροφή: ο χρόνος −5/+15": "How they change from turn to turn: the −5/+15 time",
    " και η απόσταση εξόδου.": " and the breakout distance.",
    "Η μέση στροφή του αγώνα": "The mean turn of the race",
    "Οι μέσοι όροι των {0} στροφών: −5/+15 σε {1} s{2}.": "The means of the {0} turns: −5/+15 in {1} s{2}.",
    "Ανά στυλ": "By stroke",
    "Ο χρόνος κάθε {0}{1} της μικτής": "The time of each {0}{1} of the medley",
    " και η διαφορά του από {0}.": " and its difference compared {0}.",
    "ΔΑΚ {0}": "SPI {0}",
    " (αναφ. {0})": " (ref. {0})",
    "Πώς μοιράζεται ο χρόνος στα στυλ": "How the time is shared among the strokes",
    " ανά στυλ": " by stroke",
    "Κολύμβηση ανά στυλ": "Swimming by stroke",
    "Στην καθαρή κολύμβηση κάθε στυλ.": "In the clean swimming of each stroke.",
    "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Στυλ</th><th>Χρόνος</th><th>Ταχύτητα m/s</th><th>Δ ταχ. {0}</th><th>Δ ταχ. Αναφ.</th><th>Συχνότητα</th><th>Tempo</th><th>Μήκος κύκλου</th><th>ΔΑΚ</th></tr></thead><tbody>\n      {1}\n    </tbody></table></div>": "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Stroke</th><th>Time</th><th>Speed m/s</th><th>Δ speed {0}</th><th>Δ speed Ref.</th><th>Stroke rate</th><th>Tempo</th><th>Distance per cycle</th><th>SPI</th></tr></thead><tbody>\n      {1}\n    </tbody></table></div>",
    "Μικτή: ανά στυλ": "Medley: by stroke",
    "Τα σκέλη": "The legs",
    "Ο χρόνος κάθε σκέλους (από την επαφή του προηγούμενου), ο ΔΑΚ και η κολύμβησή του": "The time of each leg (from the touch of the one before), its SPI and its swimming",
    "στο ρεκόρ της ομάδας": "to the team record",
    "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th>Σκέλος</th><th>Στυλ</th><th>Χρόνος</th><th>Σωρευτικός</th>{0}<th>ΔΑΚ</th><th>Συχνότητα</th><th>Μήκος<br>κύκλου</th></tr></thead><tbody>\n      {1}\n      <tr class=\"tot\"><td class=\"l\">Ομάδα</td><td></td><td><b>{2}</b></td><td></td>{3}<td class=\"dk\"><b>{4}</b></td><td>{5}</td><td>{6}</td></tr>\n    </tbody></table></div>": "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th>Leg</th><th>Stroke</th><th>Time</th><th>Cumulative</th>{0}<th>SPI</th><th>Stroke rate</th><th>Distance<br>per cycle</th></tr></thead><tbody>\n      {1}\n      <tr class=\"tot\"><td class=\"l\">Team</td><td></td><td><b>{2}</b></td><td></td>{3}<td class=\"dk\"><b>{4}</b></td><td>{5}</td><td>{6}</td></tr>\n    </tbody></table></div>",
    "<th>{0}</th><th>Δ {1}</th>": "<th>{0}</th><th>Δ {1}</th>",
    "Κάθε σκέλος σε σχέση με ": "Each leg compared with ",
    "Οι αλλαγές": "The exchanges",
    "Επαφή του κολυμβητή που φτάνει → τα πόδια του επόμενου φεύγουν από τον βατήρα (επιτρέπεται ως −0.03 s). Ζώνη-στόχος 0.10–0.20 s.": "Touch of the incoming swimmer → the feet of the next one leave the block (allowed down to −0.03 s). Target zone 0.10–0.20 s.",
    "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Αλλαγή</th><th>Επαφή → πόδια<br>φεύγουν</th><th>{0}</th><th>Αναφορά</th><th>15 από<br>την επαφή</th><th>Έξοδος</th><th>Δελφ.</th><th>Πάνω από 0.20 s</th></tr></thead><tbody>\n      {1}\n      <tr class=\"tot\"><td class=\"l\">Σύνολο πάνω από 0.20</td><td colspan=\"7\" class=\"l\"><b>{2} s</b>{3}</td></tr>\n    </tbody></table></div>": "<div class=\"box\"><table class=\"tbl\"><thead><tr><th>Exchange</th><th>Touch → feet<br>off</th><th>{0}</th><th>Reference</th><th>15 from<br>the touch</th><th>Breakout</th><th>Kicks</th><th>Over 0.20 s</th></tr></thead><tbody>\n      {1}\n      <tr class=\"tot\"><td class=\"l\">Total over 0.20</td><td colspan=\"7\" class=\"l\"><b>{2} s</b>{3}</td></tr>\n    </tbody></table></div>",
    "<span class=\"chip g\">στη ζώνη</span>": "<span class=\"chip g\">in the zone</span>",
    " · 1ο σκέλος: αντίδραση {0} s": " · 1st leg: reaction {0} s",
    "Σκέλη και αλλαγές": "Legs and exchanges",
    "άκυρη: πριν από το −0.03": "invalid: before −0.03",
    "{0} s κάτω από τη ζώνη · ρίσκο": "{0} s below the zone · risky",
    "στη ζώνη 0.10–0.20": "in the zone 0.10–0.20",
    "{0} s πάνω από τη ζώνη{1}": "{0} s above the zone{1}",
    " · αργή": " · slow",
    "επίσημη ": "official ",
    "είσοδος {0} s{1}{2}": "entry {0} s{1}{2}",
    " (πτήση {0})": " (flight {0})",
    "είσοδος {0}{1}": "entry {0}{1}",
    "έξοδος {0}": "breakout {0}",
    "15{0} από την επαφή {1} s": "15{0} from the touch {1} s",
    "Οι κολυμβητές": "The swimmers",
    "Η σειρά της ομάδας και ο χρόνος κάθε σκέλους (από την επαφή του προηγούμενου).": "The order of the team and the time of each leg (from the touch of the one before).",
    "<th>ΔΑΚ</th><th>Συχνότητα</th><th>Μήκος<br>κύκλου</th>": "<th>SPI</th><th>Stroke rate</th><th>Distance<br>per cycle</th>",
    "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th>Σκέλος</th><th style=\"text-align:left\">Κολυμβητής</th>{0}<th>Χρόνος</th><th>Σωρευτικός</th>{1}<th>Αλλαγή<br>(βίντεο)</th><th>Αλλαγή<br>(επίσημη)</th></tr></thead><tbody>\n      {2}\n      <tr class=\"tot\"><td class=\"l\">Ομάδα</td><td></td>{3}<td><b>{4}</b></td><td></td>{5}<td colspan=\"2\" class=\"l\">πάνω από 0.20: <b>{6} s</b></td></tr>\n    </tbody></table></div>": "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th>Leg</th><th style=\"text-align:left\">Swimmer</th>{0}<th>Time</th><th>Cumulative</th>{1}<th>Exchange<br>(video)</th><th>Exchange<br>(official)</th></tr></thead><tbody>\n      {2}\n      <tr class=\"tot\"><td class=\"l\">Team</td><td></td>{3}<td><b>{4}</b></td><td></td>{5}<td colspan=\"2\" class=\"l\">over 0.20: <b>{6} s</b></td></tr>\n    </tbody></table></div>",
    "<th style=\"text-align:left\">Στυλ</th>": "<th style=\"text-align:left\">Stroke</th>",
    "αντ. ": "react. ",
    " Τα καρέ του βίντεο κάθε αλλαγής στη σελίδα της, μετά από αυτή.": " The video frames of each exchange on its own page, after this one.",
    "<div class=\"xs\"><div class=\"xc-t\">Αλλαγή {0} → {1} <small>· {2}{3}</small></div>\n        {4}\n        <div class=\"xc-v\">{5}<small> s</small></div>\n        {6}\n        {7}{8}</div>": "<div class=\"xs\"><div class=\"xc-t\">Exchange {0} → {1} <small>· {2}{3}</small></div>\n        {4}\n        <div class=\"xc-v\">{5}<small> s</small></div>\n        {6}\n        {7}{8}</div>",
    "Οι αλλαγές της σκυτάλης": "The exchanges of the relay",
    "<div class=\"sec\"><div class=\"sec-t\">Αλλαγή {0} → {1} <span class=\"sec-u\">· {2}{3}</span></div><div class=\"sec-s\">Επαφή → πόδια φεύγουν (επιτρέπεται ως −0.03 s) · ζώνη-στόχος 0.10–0.20 s · τα δύο καρέ του βίντεο σε όλο το πλάτος.</div></div>": "<div class=\"sec\"><div class=\"sec-t\">Exchange {0} → {1} <span class=\"sec-u\">· {2}{3}</span></div><div class=\"sec-s\">Touch → feet off (allowed down to −0.03 s) · target zone 0.10–0.20 s · the two video frames across the whole width.</div></div>",
    "<div class=\"im none\">χωρίς στιγμιότυπο</div>": "<div class=\"im none\">no snapshot</div>",
    "Επαφή · {0}": "Touch · {0}",
    "(πέρασμα {0}{1} · το σήμα του σκέλους {2})": "(split {0}{1} · the signal of the leg {2})",
    "Πόδια φεύγουν · {0}": "Feet off · {0}",
    "πριν από την επαφή": "before the touch",
    "μετά την επαφή": "after the touch",
    "Η εκκίνηση στη σκυτάλη και στο ατομικό ρεκόρ": "The start in the relay and in the personal best",
    "Κάθε κολυμβητής με το ατομικό του ρεκόρ στο ίδιο αγώνισμα ({0}{1}), ": "Each swimmer with their personal best in the same event ({0}{1}), ",
    ", το στυλ του σκέλους του": ", the stroke of their leg",
    "από τις αναλύσεις του και όχι μεταγενέστερο. Στα σκέλη 2–4 η εκκίνηση μετρά από την επαφή του προηγούμενου, στο ατομικό από το σήμα. Η βουτιά: από τα πόδια που φεύγουν από τον βατήρα ως τα 15{0}": "from their analyses and not later than the race. In legs 2–4 the start counts from the touch of the swimmer before, in the individual race from the signal. The dive: from the feet leaving the block to 15{0}",
    "<div class=\"rs-key\"><i style=\"background:#00C8FF\"></i>αντίδραση (σήμα → πόδια) ή αλλαγή (επαφή → πόδια) <i style=\"background:{0};margin-left:12px\"></i>βουτιά: πόδια φεύγουν → 15{1} <span style=\"margin-left:12px\">δεξιά: ως τα 15{2} (s)</span></div>": "<div class=\"rs-key\"><i style=\"background:#00C8FF\"></i>reaction (signal → feet) or exchange (touch → feet) <i style=\"background:{0};margin-left:12px\"></i>dive: feet off → 15{1} <span style=\"margin-left:12px\">right: to 15{2} (s)</span></div>",
    "<span class=\"rs-lab\" style=\"left:0\">αλλαγή {0}</span>": "<span class=\"rs-lab\" style=\"left:0\">exchange {0}</span>",
    "ατομικό ρεκόρ: {0} <b>{1}</b>{2}": "personal best: {0} <b>{1}</b>{2}",
    "Χωρίς ατομικό ρεκόρ στο {0} στις αναλύσεις του: μόνο η σκυτάλη.": "No personal best in the {0} in their analyses: only the relay.",
    "Ο κολυμβητής δεν είναι από το KOE App: μόνο η σκυτάλη.": "The swimmer is not from the KOE App: only the relay.",
    "<span class=\"chip n\">ίδια</span>": "<span class=\"chip n\">the same</span>",
    "<span class=\"chip l\">{0} s πιο αργή</span>": "<span class=\"chip l\">{0} s slower</span>",
    "<span class=\"chip g\">{0} s πιο γρήγορη</span>": "<span class=\"chip g\">{0} s faster</span>",
    "{0} Κανονική εκκίνηση (σήμα): ως τα 15{1} {2} το ατομικό του· αντίδραση {3}, βουτιά {4} s.": "{0} A normal start (signal): to 15{1} {2} their individual race · reaction {3}, dive {4} s.",
    "όσο": "the same as",
    "πιο αργή από": "slower than",
    "πιο γρήγορη από": "faster than",
    "<span class=\"chip g\">κερδίζει {0} s</span>": "<span class=\"chip g\">gains {0} s</span>",
    "<span class=\"chip l\">χάνει {0} s</span>": "<span class=\"chip l\">loses {0} s</span>",
    ", αλλά <b class=\"loss\">στη βουτιά χάνει {0} s</b> από το ατομικό του.": ", but <b class=\"loss\">loses {0} s in the dive</b> against their individual race.",
    ", {0} από τη βουτιά.": ", {0} from the dive.",
    "{0} ως τα 15{1}: {2} από την αλλαγή αντί για αντίδραση{3}": "{0} to 15{1}: {2} from the exchange instead of a reaction{3}",
    "Δελφινισμοί": "Dolphin kicks",
    "Πόδια → έξοδος (m/s)": "Feet → breakout (m/s)",
    "Έξοδος → 15{0} (m/s)": "Breakout → 15{0} (m/s)",
    "Σκέλος / ατομικό": "Leg / individual",
    "<div class=\"rs\"><div class=\"rs-h\"><div class=\"rs-n\">{0} · {1}</div><div class=\"rs-pb\">{2}</div></div>\n        <div class=\"rs-b\"><div><div class=\"rs-row\"><span class=\"lab\">Σκυτάλη</span>{3}</div><div class=\"rs-row\"><span class=\"lab\">Ατομικό</span>{4}</div>\n          <div class=\"rs-txt\">{5}</div></div>\n        <table class=\"rs-tbl\"><thead><tr><th></th><th>Σκυτάλη</th><th>Ατομικό</th><th>Διαφ.</th></tr></thead><tbody>\n          {6}\n        </tbody></table></div></div>": "<div class=\"rs\"><div class=\"rs-h\"><div class=\"rs-n\">{0} · {1}</div><div class=\"rs-pb\">{2}</div></div>\n        <div class=\"rs-b\"><div><div class=\"rs-row\"><span class=\"lab\">Relay</span>{3}</div><div class=\"rs-row\"><span class=\"lab\">Individual</span>{4}</div>\n          <div class=\"rs-txt\">{5}</div></div>\n        <table class=\"rs-tbl\"><thead><tr><th></th><th>Relay</th><th>Individual</th><th>Diff.</th></tr></thead><tbody>\n          {6}\n        </tbody></table></div></div>",
    "{0} από {1}": "{0} from {1}",
    "χάνουν {0} {1}": "lose {0} in {1}",
    "στις ": "in the ",
    "<div class=\"rs-sum\"><b>Σκέλη {0}:</b> ως τα 15{1} {2} μαζί <b>{3} s</b> ": "<div class=\"rs-sum\"><b>Legs {0}:</b> to 15{1} they {2} together <b>{3} s</b> ",
    "με ατομικό ρεκόρ": "with a personal best",
    "κερδίζουν": "gain",
    "χάνουν": "lose",
    "{0} τα ατομικά τους· {1}{2}{3}.</div>": "{0} their individual races · {1}{2}{3}.</div>",
    "από": "over",
    "σε σχέση με": "compared with",
    "τις αλλαγές": "the exchanges",
    ", ενώ ": ", while they ",
    "τις βουτιές": "the dives",
    "Η εκκίνηση στη σκυτάλη": "The start in the relay",
    "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th>Πέρασμα</th><th>Χρόνος</th><th>Τμήμα</th><th>m/s</th><th>Χεριές</th><th>Συχνότητα</th><th>Μήκος κύκλου</th><th>Δ {0}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n        {1}\n        </tbody></table></div>": "<div class=\"box\"><table class=\"tbl sm\"><thead><tr><th>Split</th><th>Time</th><th>Segment</th><th>m/s</th><th>Strokes</th><th>Stroke rate</th><th>Distance per cycle</th><th>Δ {0}</th><th>Δ Ref.</th></tr></thead><tbody>\n        {1}\n        </tbody></table></div>",
    "<div class=\"box\"><table class=\"tbl xs\"><thead><tr><th>Πέρασμα</th><th>Χρόνος</th><th>Τμήμα</th>{0}<th>Δ {1}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n        {2}</tbody></table></div>": "<div class=\"box\"><table class=\"tbl xs\"><thead><tr><th>Split</th><th>Time</th><th>Segment</th>{0}<th>Δ {1}</th><th>Δ Ref.</th></tr></thead><tbody>\n        {2}</tbody></table></div>",
    "<div class=\"box\"><table class=\"tbl xs\"><thead><tr><th>Μήκος</th><th>Σωρευτικός</th><th>Μήκος (s)</th><th>m/s 15–20</th><th>Συχν.</th><th>Δ {0}</th><th>Δ Αναφ.</th></tr></thead><tbody>\n      {1}</tbody></table></div>": "<div class=\"box\"><table class=\"tbl xs\"><thead><tr><th>Length</th><th>Cumulative</th><th>Length (s)</th><th>m/s 15–20</th><th>Rate</th><th>Δ {0}</th><th>Δ Ref.</th></tr></thead><tbody>\n      {1}</tbody></table></div>",
    "Διαφορά χρόνου σε κάθε πέρασμα": "Time difference at each split",
    "Πόσο μπροστά (κάτω από το μηδέν) ή πίσω (πάνω) ήταν ": "How far ahead (below zero) or behind (above) ",
    "η ομάδα": "the team",
    "ο αθλητής": "the athlete",
    " σε κάθε σημείο του αγώνα.": " was at each point of the race.",
    "απόσταση (": "distance (",
    "ο βασικός δείκτης: (χεριές + δευτερόλεπτα από τα 15{0} ως τον τοίχο) ανά 10 μ., σε κάθε 50άρι· όσο μικρότερος, τόσο πιο αποδοτικό το κολύμπι.": "the main index: (strokes + seconds from 15{0} to the wall) per 10 m, in each 50 · the lower it is, the more efficient the swimming.",
    "Καθαρή κολύμβηση": "Clean swimming",
    "τα τμήματα χωρίς εκκίνηση, στροφές και τερματισμό: από 15 μετά τον τοίχο ως 5 πριν τον επόμενο.": "the segments without the start, the turns and the finish: from 15 after the wall to 5 before the next one.",
    "Συχνότητα": "Stroke rate",
    "κύκλοι χεριών ανά λεπτό (κύκλος = δύο χεριές στο ελεύθερο και στο ύπτιο, μία στην πεταλούδα και στο πρόσθιο).": "arm cycles per minute (a cycle = two strokes in freestyle and backstroke, one in butterfly and breaststroke).",
    "δευτερόλεπτα ανά κύκλο χεριών (60 ÷ συχνότητα), όπως το δίνει ένα tempo trainer.": "seconds per arm cycle (60 ÷ stroke rate), as a tempo trainer gives it.",
    "μέτρα ανά κύκλο χεριών· ταχύτητα = συχνότητα × μήκος κύκλου.": "metres per arm cycle · speed = stroke rate × distance per cycle.",
    "δείκτης κολύμβησης = ταχύτητα × μήκος κύκλου· μεγαλύτερος = πιο αποδοτική κολύμβηση.": "swimming index = speed × distance per cycle · higher = more efficient swimming.",
    "Στροφή −5/+15": "Turn −5/+15",
    "ο χρόνος από 5 πριν ως 15 μετά τον τοίχο.": "the time from 5 before to 15 after the wall.",
    "το σημάδι των 15 μ. στην πισίνα των γιαρδών (16.4 yd = 15 μ.): εκεί μετρούνται η εκκίνηση και οι στροφές, όπως στα μέτρα.": "the 15 m mark in the pool in yards (16.4 yd = 15 m): the start and the turns are measured there, as in metres.",
    "Αλλαγή": "Exchange",
    "επαφή του κολυμβητή που φτάνει → πόδια του επόμενου φεύγουν (ως −0.03 s επιτρέπεται).": "touch of the incoming swimmer → the feet of the next one leave the block (down to −0.03 s is allowed).",
    "πώς μοιράζεται ο χρόνος στα 50άρια: σταθερός, θετικός (πιο αργό 2ο μισό), αρνητικός (πιο γρήγορο 2ο μισό).": "how the time is shared among the 50s: even, positive (slower 2nd half), negative (faster 2nd half).",
    "ο καλύτερος χρόνος της ομάδας, από αγώνα με ανάλυση.": "the team's best time, from a race with an analysis.",
    "ατομικό ρεκόρ: ο καλύτερος χρόνος του αθλητή, από αγώνα με ανάλυση.": "personal best: the athlete's best time, from a race with an analysis.",
    "ο αγώνας σύγκρισης που διαλέγει ο αναλυτής (π.χ. ένας τελικός).": "the race to compare with, chosen by the analyst (e.g. a final).",
    "Επεξήγηση όρων": "Glossary",
    "Ανά μήκος": "By length",
    "Όλα τα περάσματα": "All the splits",
    "Ο σωρευτικός χρόνος σε κάθε τοίχο, ο χρόνος του μήκους και η ταχύτητα της καθαρής κολύμβησης (15–20).": "The cumulative time at each wall, the time of the length and the speed of the clean swimming (15–20).",
    "Ο χρόνος σε κάθε πέρασμα. Με απαλό πορτοκαλί τα τμήματα εκκίνησης, στροφής και τερματισμού.": "The time at each split. In light orange the segments of the start, the turns and the finish.",
    "Περάσματα, σύγκριση, όροι": "Splits, comparison, terms",
    "Περάσματα και φάσεις": "Splits and phases",
    "Σύγκριση και όροι": "Comparison and terms",
    "Περάσματα": "Splits",
    "Πισίνα 50μ.": "50m pool",
    "Πισίνα 25 γιάρδες": "25 yd pool",
    "Πισίνα 25μ.": "25m pool",
    "Πισίνα 25yd": "25yd pool",
    "Διαδρομή ": "Lane ",
    "<div class=\"ov-top\"><span class=\"kick\">ΑΝΑΛΥΣΗ ΑΓΩΝΑ · RACE ANALYSIS</span>{0}</div>\n      <div class=\"ov-main\"><div class=\"ov-who\"><div class=\"ov-ev\">{1}{2}</div><div class=\"ov-name\">{3}</div>\n        <div class=\"ov-meta\">{4}</div></div>\n        <div class=\"ov-time\"><div class=\"lab\">Τελικός χρόνος</div><div class=\"big\">{5}</div><div class=\"ov-subs\">{6}</div></div></div>": "<div class=\"ov-top\"><span class=\"kick\">RACE ANALYSIS</span>{0}</div>\n      <div class=\"ov-main\"><div class=\"ov-who\"><div class=\"ov-ev\">{1}{2}</div><div class=\"ov-name\">{3}</div>\n        <div class=\"ov-meta\">{4}</div></div>\n        <div class=\"ov-time\"><div class=\"lab\">Final time</div><div class=\"big\">{5}</div><div class=\"ov-subs\">{6}</div></div></div>",
    "<div class=\"hc2 dak\"><div class=\"lab\">ΔΑΚ · ο βασικός δείκτης</div><div class=\"val\">{0}</div><div class=\"sub\">{1}</div></div>": "<div class=\"hc2 dak\"><div class=\"lab\">SPI · the main index</div><div class=\"val\">{0}</div><div class=\"sub\">{1}</div></div>",
    "χεριές + δευτερόλεπτα ανά 10 μ.": "strokes + seconds per 10 m",
    "<div class=\"hc2\"><div class=\"lab\">Από την αναφορά</div><div class=\"val\">{0}<small> s</small></div><div class=\"sub\">{1} → {2}</div></div>": "<div class=\"hc2\"><div class=\"lab\">vs the reference</div><div class=\"val\">{0}<small> s</small></div><div class=\"sub\">{1} → {2}</div></div>",
    "<div class=\"hc2\"><div class=\"lab\">Μέση ταχύτητα</div><div class=\"val\">{0}<small> m/s</small></div><div class=\"sub\">{1} στα {2}{3}</div></div>": "<div class=\"hc2\"><div class=\"lab\">Average speed</div><div class=\"val\">{0}<small> m/s</small></div><div class=\"sub\">{1} over {2}{3}</div></div>",
    "<div class=\"hc2 aim\"><div class=\"lab\">Η πιο αδύνατη φάση</div><div class=\"val word\">{0} <b>{1}</b></div><div class=\"sub\">{2}</div></div>": "<div class=\"hc2 aim\"><div class=\"lab\">The weakest phase</div><div class=\"val word\">{0} <b>{1}</b></div><div class=\"sub\">{2}</div></div>",
    "<div class=\"hc2 aim\"><div class=\"lab\">Κολύμβηση</div><div class=\"val\">{0}<small> m/s</small></div><div class=\"sub\"><span>συχνότητα {1}</span><span>μήκος κύκλου {2} μ.</span></div></div>": "<div class=\"hc2 aim\"><div class=\"lab\">Swimming</div><div class=\"val\">{0}<small> m/s</small></div><div class=\"sub\"><span>stroke rate {1}</span><span>distance per cycle {2} m</span></div></div>",
    "Ο αγώνας ανά τμήμα · ο χρόνος και η ταχύτητα": "The race by segment · the time and the speed",
    "Ο αγώνας ανά {0} · χρόνος και ΔΑΚ{1}": "The race by {0} · time and SPI{1}",
    "τμήμα": "segment",
    " · μπλε καλύτερος, πορτοκαλί χειρότερος από τον μ.ο.": " · blue better, orange worse than the mean",
    "<div class=\"st{0}\"><div class=\"st-l\">{1}–{2}</div><div class=\"st-v\">{3}</div><div class=\"st-d\">ΔΑΚ {4}</div></div>": "<div class=\"st{0}\"><div class=\"st-l\">{1}–{2}</div><div class=\"st-v\">{3}</div><div class=\"st-d\">SPI {4}</div></div>",
    "<small>χάνει {0} s</small>": "<small>loses {0} s</small>",
    "<div class=\"sl-sub2\">Πού χάνεται ο χρόνος</div><div class=\"mapw\">{0}</div>": "<div class=\"sl-sub2\">Where the time is lost</div><div class=\"mapw\">{0}</div>",
    "Η ταχύτητα κάθε φάσης απέναντι στ{0} στην ίδια απόσταση · η λευκή γραμμή: ίδια ταχύτητα": "The speed of each phase against {0} over the same distance · the white line: the same speed",
    "Τα δύο μισά": "The two halves",
    "συχνότητα {0} · μήκος κύκλου {1} μ.": "stroke rate {0} · distance per cycle {1} m",
    "μ.ο. 50άρι": "mean per 50",
    "Χωρίς ΑΡ και αναφορά: ό,τι δείχνει ο ίδιος ο αγώνας": "No PB and no reference: what the race itself shows",
    "στην εκκίνηση": "in the start",
    "στην κολύμβηση": "in the swimming",
    "στις στροφές": "in the turns",
    "στον τερματισμό": "in the finish",
    "<div class=\"sl-sub2\">Το μερίδιο κάθε φάσης στον χρόνο που χάνεται</div>{0}": "<div class=\"sl-sub2\">The share of each phase in the time lost</div>{0}",
    "Πού βρίσκεται η διαφορά από {0}: εκκίνηση, κολύμβηση, στροφές, τερματισμός μαζί είναι όλος ο αγώνας": "Where the difference from {0} is: start, swimming, turns and finish together are the whole race",
    "<div class=\"dk-l\"><div class=\"lab\">μ.ο. 50άρι</div><div class=\"dk-big\">{0}</div>{1}\n      {2}\n      <div class=\"dk-key\"><span><i style=\"background:#2F6FD8\"></i>χεριές ανά 10 μ.</span><span><i style=\"background:#F08A3E\"></i>δευτερόλεπτα ανά 10 μ.</span></div></div>": "<div class=\"dk-l\"><div class=\"lab\">mean per 50</div><div class=\"dk-big\">{0}</div>{1}\n      {2}\n      <div class=\"dk-key\"><span><i style=\"background:#2F6FD8\"></i>strokes per 10 m</span><span><i style=\"background:#F08A3E\"></i>seconds per 10 m</span></div></div>",
    "<div class=\"dk-bw\"><div><span>καλύτερο</span><b>{0}</b><em>{1}–{2}{3}</em></div><div><span>χειρότερο</span><b>{4}</b><em>{5}–{6}{7}</em></div></div>": "<div class=\"dk-bw\"><div><span>best</span><b>{0}</b><em>{1}–{2}{3}</em></div><div><span>worst</span><b>{4}</b><em>{5}–{6}{7}</em></div></div>",
    "ΔΑΚ · ο βασικός δείκτης": "SPI · the main index",
    "Χεριές + δευτερόλεπτα ανά 10 μ. κάθε 50άρι, από τα 15 μ. ως τον τοίχο · όσο μικρότερος, τόσο καλύτερα": "Strokes + seconds per 10 m in each 50, from 15 m to the wall · the lower, the better",
    "<div class=\"sl-sub2\">Πού κερδήθηκε και πού χάθηκε χρόνος · από {0} (μπλε κέρδος, πορτοκαλί απώλεια)</div>": "<div class=\"sl-sub2\">Where time was gained and where it was lost · vs {0} (blue gain, orange loss)</div>",
    "Εκκίνηση 0–15{0}, καθαρή κολύμβηση, στροφές −5/+15{1}, τερματισμός (τελευταία 5{2})": "Start 0–15{0}, clean swimming, turns −5/+15{1}, finish (last 5{2})",
    "Ταχύτητα ανά τμήμα": "Speed by segment",
    "Η μέση ταχύτητα κάθε τμήματος (m/s), από την εκκίνηση ως τον τερματισμό": "The average speed of each segment (m/s), from the start to the finish",
    " · η διακεκομμένη: ο μέσος όρος από το 2ο 50άρι": " · dashed: the mean from the 2nd 50 on",
    "κύκλ./λ.": "cyc./min",
    "Χεριές": "Strokes",
    "Η καθαρή κολύμβηση: 15 μ. μετά τον τοίχο ως 5 μ. πριν τον επόμενο · ταχύτητα = συχνότητα × μήκος κύκλου": "The clean swimming: 15 m after the wall to 5 m before the next one · speed = stroke rate × distance per cycle",
    "<div class=\"tl\"><div class=\"lab\">Δελφινισμοί</div><div class=\"val\">{0}</div>{1}</div>": "<div class=\"tl\"><div class=\"lab\">Dolphin kicks</div><div class=\"val\">{0}</div>{1}</div>",
    "Τελευταία {0}{1}": "Last {0}{1}",
    "<div class=\"trk\">{0}</div><div class=\"tl5\">{1}</div><div class=\"sl-sub2\">Τερματισμός</div><div class=\"tl4\">{2}</div>": "<div class=\"trk\">{0}</div><div class=\"tl5\">{1}</div><div class=\"sl-sub2\">Finish</div><div class=\"tl4\">{2}</div>",
    "Από το σήμα ως τα 15{0}: οι χρόνοι από το σήμα, οι αποστάσεις από τον τοίχο": "From the signal to 15{0}: the times from the signal, the distances from the wall",
    "<div class=\"tr-m\"><span>Μέσος όρος <b>{0} s</b></span>{1}</div>": "<div class=\"tr-m\"><span>Mean <b>{0} s</b></span>{1}</div>",
    "Από 5{0} πριν ως 15{1} μετά τον τοίχο: η άφιξη, η στροφή και η έξοδος": "From 5{0} before to 15{1} after the wall: the approach, the turn and the breakout",
    "Μέσος όρος": "Mean",
    "Η καλύτερη": "The best",
    "στα {0}{1}": "at {0}{1}",
    "Η πιο αργή": "The slowest",
    "Έξοδος · δελφινισμοί": "Breakout · dolphin kicks",
    "μέσοι όροι": "means",
    "<div class=\"tr h\"><div>τοίχος</div><div class=\"tr-hb\"><span><i class=\"in\"></i>−5 → τοίχος</span><span><i class=\"out\"></i>τοίχος → +15</span></div><div>−5 / +15</div><div class=\"tr-x\"><span>έξοδος</span><span>δελφ.</span><span>υποβρύχια</span></div></div>": "<div class=\"tr h\"><div>wall</div><div class=\"tr-hb\"><span><i class=\"in\"></i>−5 → wall</span><span><i class=\"out\"></i>wall → +15</span></div><div>−5 / +15</div><div class=\"tr-x\"><span>breakout</span><span>kicks</span><span>underwater</span></div></div>",
    "<table class=\"spl{0}\"><thead><tr><th>{1}άρι</th><th>Χρόνος</th><th>Ενδιάμεσος</th>{2}<th>m/s</th><th>Χεριές</th><th>ΔΑΚ</th>{3}{4}</tr></thead><tbody>\n      {5}\n      </tbody></table>": "<table class=\"spl{0}\"><thead><tr><th>{1}</th><th>Time</th><th>Split</th>{2}<th>m/s</th><th>Strokes</th><th>SPI</th>{3}{4}</tr></thead><tbody>\n      {5}\n      </tbody></table>",
    "<th>Δ {0}</th>": "<th>Δ {0}</th>",
    "<th>Δ Αναφ.</th>": "<th>Δ Ref.</th>",
    "Ο χρόνος, ο ενδιάμεσος και η ταχύτητα ανά {0}{1}": "The time, the split and the speed per {0}{1}",
    "<div class=\"tl\"><div class=\"lab\">Σκέλος {0} · {1}</div>{2}\n      <div class=\"val\">{3}</div>{4}\n      <div class=\"more\"><span><em>{5}</em>{6}</span><span><em>ΔΑΚ</em>{7}</span><span><em>κολύμβηση</em>{8} m/s</span></div></div>": "<div class=\"tl\"><div class=\"lab\">Leg {0} · {1}</div>{2}\n      <div class=\"val\">{3}</div>{4}\n      <div class=\"more\"><span><em>{5}</em>{6}</span><span><em>SPI</em>{7}</span><span><em>swimming</em>{8} m/s</span></div></div>",
    "αλλαγή": "exchange",
    "Ο χρόνος κάθε σκέλους, η αλλαγή, ο ΔΑΚ και η ταχύτητα της κολύμβησης": "The time of each leg, the exchange, the SPI and the swimming speed",
    "<div class=\"tl\"><div class=\"lab\">{0} · {1}–{2}{3}</div><div class=\"val\">{4}</div>{5}\n        <div class=\"more\"><span><em>ΔΑΚ</em>{6}</span><span><em>συχνότητα</em>{7}</span><span><em>μήκος κύκλου</em>{8} μ.</span></div></div>": "<div class=\"tl\"><div class=\"lab\">{0} · {1}–{2}{3}</div><div class=\"val\">{4}</div>{5}\n        <div class=\"more\"><span><em>SPI</em>{6}</span><span><em>stroke rate</em>{7}</span><span><em>distance per cycle</em>{8} m</span></div></div>",
    "Ο χρόνος, ο ΔΑΚ, η συχνότητα και το μήκος κύκλου κάθε στυλ της μικτής": "The time, the SPI, the stroke rate and the distance per cycle of each stroke of the medley",
    "άκυρη": "invalid",
    "{0} κάτω · ρίσκο": "{0} below · risky",
    "στη ζώνη": "in the zone",
    "+{0} πάνω": "+{0} above",
    "ΧΩΡΙΣ ΖΩΝΕΣ": "NO ZONES",
    "<text x=\"{0}\" y=\"{1}\" text-anchor=\"middle\" font-size=\"{2}\" font-weight=\"800\" letter-spacing=\"{3}\" fill=\"#7CC8D6\">ΔΑΚ</text>": "<text x=\"{0}\" y=\"{1}\" text-anchor=\"middle\" font-size=\"{2}\" font-weight=\"800\" letter-spacing=\"{3}\" fill=\"#7CC8D6\">SPI</text>",
    "<div class=\"ov-top\"><span class=\"kick\">ΑΝΑΛΥΣΗ ΑΓΩΝΑ · RACE ANALYSIS</span>{0}</div>\n      <div class=\"ov-main rlm\"><div class=\"ov-who\"><div class=\"ov-ev\">{1}{2}</div><div class=\"ov-name\">{3}</div>\n        <div class=\"ov-meta\">{4}</div></div>\n        <div class=\"ov-time\"><div class=\"lab\">Τελικός χρόνος</div><div class=\"big\">{5}</div><div class=\"ov-subs\">{6}</div></div></div>": "<div class=\"ov-top\"><span class=\"kick\">RACE ANALYSIS</span>{0}</div>\n      <div class=\"ov-main rlm\"><div class=\"ov-who\"><div class=\"ov-ev\">{1}{2}</div><div class=\"ov-name\">{3}</div>\n        <div class=\"ov-meta\">{4}</div></div>\n        <div class=\"ov-time\"><div class=\"lab\">Final time</div><div class=\"big\">{5}</div><div class=\"ov-subs\">{6}</div></div></div>",
    "<div class=\"tl\"><div class=\"lab\">{0}Σκέλος {1} · {2}</div><div class=\"who\">{3}</div>\n        <div class=\"val\">{4}</div><div class=\"sub\">{5} · σωρευτικός {6}</div>\n        <div class=\"more\"><span><em>{7}</em>{8}</span>\n          <span><em>ΔΑΚ</em><b>{9}{10}</b></span></div></div>": "<div class=\"tl\"><div class=\"lab\">{0}Leg {1} · {2}</div><div class=\"who\">{3}</div>\n        <div class=\"val\">{4}</div><div class=\"sub\">{5} · cumulative {6}</div>\n        <div class=\"more\"><span><em>{7}</em>{8}</span>\n          <span><em>SPI</em><b>{9}{10}</b></span></div></div>",
    "από το σήμα": "from the signal",
    "από την επαφή": "from the touch",
    "από το σήμα ως τα πόδια": "from the signal to the feet",
    "{0} δελφινισμοί": "{0} dolphin kicks",
    "Άφιξη": "Arrival",
    "τελευταία 5{0} ως την {1}": "last 5{0} to the {1}",
    "επαφή": "touch",
    "<div class=\"st\"><div class=\"st-l\">{0}–{1}{2}</div><div class=\"st-v\">{3}</div><div class=\"st-d\">ΔΑΚ {4}</div></div>": "<div class=\"st\"><div class=\"st-l\">{0}–{1}{2}</div><div class=\"st-v\">{3}</div><div class=\"st-d\">SPI {4}</div></div>",
    "<div class=\"st t\"><div class=\"st-l\">Στροφή {0}{1}</div><div class=\"st-v\">{2}</div><div class=\"st-d\">−5 / +15 s</div></div>": "<div class=\"st t\"><div class=\"st-l\">Turn {0}{1}</div><div class=\"st-v\">{2}</div><div class=\"st-d\">−5 / +15 s</div></div>",
    "<div class=\"st t\"><div class=\"st-l\">Στροφές ({0})</div><div class=\"st-v\">{1}</div><div class=\"st-d\">−5 / +15 s · μ.ο.</div></div>": "<div class=\"st t\"><div class=\"st-l\">Turns ({0})</div><div class=\"st-v\">{1}</div><div class=\"st-d\">−5 / +15 s · mean</div></div>",
    "<div class=\"lg-sw\"><span><em>συχνότητα</em>{0}</span><span><em>μήκος κύκλου</em>{1}<small> μ.</small></span><span><em>κολύμβηση</em>{2}<small> m/s</small></span></div>": "<div class=\"lg-sw\"><span><em>stroke rate</em>{0}</span><span><em>distance per cycle</em>{1}<small> m</small></span><span><em>swimming</em>{2}<small> m/s</small></span></div>",
    "<div class=\"st w\"><div class=\"st-l\">Συχνότητα</div><div class=\"st-v\">{0}</div><div class=\"st-d\">κύκλοι / λεπτό</div></div>": "<div class=\"st w\"><div class=\"st-l\">Stroke rate</div><div class=\"st-v\">{0}</div><div class=\"st-d\">cycles / min</div></div>",
    "<div class=\"st w\"><div class=\"st-l\">Μήκος κύκλου</div><div class=\"st-v\">{0}</div><div class=\"st-d\">μέτρα</div></div>": "<div class=\"st w\"><div class=\"st-l\">Distance per cycle</div><div class=\"st-v\">{0}</div><div class=\"st-d\">metres</div></div>",
    "<div class=\"st w\"><div class=\"st-l\">Κολύμβηση</div><div class=\"st-v\">{0}</div><div class=\"st-d\">m/s</div></div>": "<div class=\"st w\"><div class=\"st-l\">Swimming</div><div class=\"st-v\">{0}</div><div class=\"st-d\">m/s</div></div>",
    "Σκέλος {0}{1}": "Leg {0}{1}",
    "από το σήμα εκκίνησης": "from the start signal",
    "από την επαφή {0} (το σήμα του σκέλους)": "from the touch {0} (the signal of the leg)",
    "του προηγούμενου": "of the swimmer before",
    "<div class=\"lg-t\"><div class=\"lab\">{0}Χρόνος σκέλους</div><div class=\"big{1}\">{2}</div><div class=\"sub\">σωρευτικός {3}<br>{4} m/s</div></div>": "<div class=\"lg-t\"><div class=\"lab\">{0}Leg time</div><div class=\"big{1}\">{2}</div><div class=\"sub\">cumulative {3}<br>{4} m/s</div></div>",
    "ζώνες {0}{1}": "zones {0}{1}",
    " · {0} αναλύσεις μας": " · {0} of our analyses",
    "χωρίς ζώνες ακόμη για το ": "no zones yet for the ",
    "<span>χωρίς στιγμιότυπο</span>": "<span>no snapshot</span>",
    "πέρασμα {0}{1} · το σήμα του σκέλους {2}": "split {0}{1} · the signal of the leg {2}",
    "Αλλαγή {0} → {1} · {2}{3}": "Exchange {0} → {1} · {2}{3}",
    "<span class=\"xs-n\">{0}</span> · επαφή → πόδια φεύγουν (επιτρέπεται ως −0.03 s) · ζώνη-στόχος 0.10–0.20 s": "<span class=\"xs-n\">{0}</span> · touch → feet off (allowed down to −0.03 s) · target zone 0.10–0.20 s",
    "<div class=\"srt-r\"><div class=\"srt-h\"><span>{0}Σκέλος {1} · {2}</span><b>{3}</b></div>\n        <div class=\"srt-v\">{4}</div>\n        <div class=\"srt-x\"><span><em>{5}</em>{6}</span>\n          <span><em>ΔΑΚ</em><b>{7}</b>{8}</span></div></div>": "<div class=\"srt-r\"><div class=\"srt-h\"><span>{0}Leg {1} · {2}</span><b>{3}</b></div>\n        <div class=\"srt-v\">{4}</div>\n        <div class=\"srt-x\"><span><em>{5}</em>{6}</span>\n          <span><em>SPI</em><b>{7}</b>{8}</span></div></div>",
    "Ο χρόνος κάθε σκέλους από την επαφή του προηγούμενου, η αλλαγή και ο ΔΑΚ με τη ζώνη του": "The time of each leg from the touch of the one before, the exchange and the SPI with its zone",
    "<section class=\"sl s cover\">\n      <div class=\"sl-strip\"></div>\n      <div class=\"cv-top\"><img class=\"cv-logo\" src=\"{{LOGO}}\" alt=\"\"><div class=\"cv-kick\">ΑΝΑΛΥΣΗ ΑΓΩΝΑ<br><span>RACE ANALYSIS</span></div></div>\n      <div class=\"cv-frame\"><div class=\"cv-img\"></div>{0}</div>\n      <div class=\"cv-ev\">{1}{2}</div>\n      <div class=\"cv-name\">{3}</div>\n      {4}\n      <div class=\"cv-time\"><div class=\"lab\">Τελικός χρόνος</div><div class=\"big\">{5}</div></div>\n      <div class=\"cv-where\">{6}</div>\n      <div class=\"sl-ft\"><span>{7}</span><span class=\"sl-n\">{8} / {9}</span></div>\n    </section>": "<section class=\"sl s cover\">\n      <div class=\"sl-strip\"></div>\n      <div class=\"cv-top\"><img class=\"cv-logo\" src=\"{{LOGO}}\" alt=\"\"><div class=\"cv-kick\">RACE ANALYSIS<br><span>KINOVEA SWIM</span></div></div>\n      <div class=\"cv-frame\"><div class=\"cv-img\"></div>{0}</div>\n      <div class=\"cv-ev\">{1}{2}</div>\n      <div class=\"cv-name\">{3}</div>\n      {4}\n      <div class=\"cv-time\"><div class=\"lab\">Final time</div><div class=\"big\">{5}</div></div>\n      <div class=\"cv-where\">{6}</div>\n      <div class=\"sl-ft\"><span>{7}</span><span class=\"sl-n\">{8} / {9}</span></div>\n    </section>",
    "<div class=\"ss-r\"><div class=\"ss-d\">{0}<small>{1}</small></div>\n      <div class=\"ss-m\"><div class=\"ss-v\">{2}{3}</div>\n        <div class=\"ss-bar\"><span class=\"tr0\"><i style=\"width:{4}%\"></i></span><span class=\"vv\">{5} <small>m/s</small></span></div></div>\n      <div class=\"ss-c\"><small>σύνολο</small>{6}</div></div>": "<div class=\"ss-r\"><div class=\"ss-d\">{0}<small>{1}</small></div>\n      <div class=\"ss-m\"><div class=\"ss-v\">{2}{3}</div>\n        <div class=\"ss-bar\"><span class=\"tr0\"><i style=\"width:{4}%\"></i></span><span class=\"vv\">{5} <small>m/s</small></span></div></div>\n      <div class=\"ss-c\"><small>total</small>{6}</div></div>",
    "Ο ενδιάμεσος κάθε {0}{1}{2}, η ταχύτητά του και ο χρόνος ως εκεί": "The split of each {0}{1}{2}, its speed and the time up to there",
    " (τα δύο 25άρια)": " (the two 25s)",
    "μέση": "mean",
    "Μέση ταχύτητα": "Average speed",
    "{0}{1} σε {2}": "{0}{1} in {2}",
    "0–{0}{1} σε {2} s": "0–{0}{1} in {2} s",
    "Ταχύτητα": "Speed",
    "Η ταχύτητα κάθε τμήματος (m/s) από το σήμα ως τον τερματισμό· οι κορυφές: η εκκίνηση και η ώθηση από κάθε τοίχο": "The speed of each segment (m/s) from the signal to the finish · the peaks: the start and the push-off from each wall",
    "στα {0} s": "at {0} s",
    "υποβρύχια": "underwater",
    "ταχύτητα": "speed",
    "Από το σήμα ως τα 15{0}": "From the signal to 15{0}",
    "{0} στροφές": "{0} turns",
    "Ο χρόνος από 5{0} πριν ως 15{1} μετά από κάθε τοίχο": "The time from 5{0} before to 15{1} after each wall",
    "<div class=\"stn{0}\">{1}</div>\n      <div class=\"stn-m\">Μέσος όρος <b>{2} s</b></div>": "<div class=\"stn{0}\">{1}</div>\n      <div class=\"stn-m\">Mean <b>{2} s</b></div>",
    "<div class=\"stn-r\"><div class=\"stn-h\"><span>Στροφή {0}</span><em>{1}{2}</em></div>\n      <div class=\"stn-v\">{3}<small> s</small><em>−5 → +15{4}</em></div>\n      <div class=\"stn-x\"><span><b>{5}</b><small>{6}</small> έξοδος</span><span><b>{7}</b> δελφινισμοί</span><span><b>{8}</b><small> s</small> υποβρύχια</span></div></div>": "<div class=\"stn-r\"><div class=\"stn-h\"><span>Turn {0}</span><em>{1}{2}</em></div>\n      <div class=\"stn-v\">{3}<small> s</small><em>−5 → +15{4}</em></div>\n      <div class=\"stn-x\"><span><b>{5}</b><small>{6}</small> breakout</span><span><b>{7}</b> dolphin kicks</span><span><b>{8}</b><small> s</small> underwater</span></div></div>",
    "Από 5{0} πριν ως 15{1} μετά τον τοίχο": "From 5{0} before to 15{1} after the wall",
    "{0}<small> κύκλ./λ.</small>": "{0}<small> cyc./min</small>",
    "{0}<small> μ.</small>": "{0}<small> m</small>",
    "<div class=\"tl\"><div class=\"lab\">{0}</div><div class=\"val\">{1}</div><div class=\"sub\">μ.ο. καθαρής κολύμβησης</div></div>": "<div class=\"tl\"><div class=\"lab\">{0}</div><div class=\"val\">{1}</div><div class=\"sub\">mean of the clean swimming</div></div>",
    "Συχνότητα (κύκλοι το λεπτό) και μήκος κύκλου (μέτρα ανά κύκλο χεριών): ταχύτητα = συχνότητα × μήκος κύκλου": "Stroke rate (cycles per minute) and distance per cycle (metres per arm cycle): speed = stroke rate × distance per cycle",
    "<div class=\"sdk\"><div><div class=\"lab\">ΔΑΚ · μ.ο. 50άρι</div><div class=\"dk-big\">{0}</div></div><div class=\"dk-key\"><span><i style=\"background:#2F6FD8\"></i>χεριές ανά 10 μ.</span><span><i style=\"background:#F08A3E\"></i>δευτερόλεπτα ανά 10 μ.</span></div></div>\n      <div class=\"chw\">{1}</div>": "<div class=\"sdk\"><div><div class=\"lab\">SPI · mean per 50</div><div class=\"dk-big\">{0}</div></div><div class=\"dk-key\"><span><i style=\"background:#2F6FD8\"></i>strokes per 10 m</span><span><i style=\"background:#F08A3E\"></i>seconds per 10 m</span></div></div>\n      <div class=\"chw\">{1}</div>",
    "Ο δείκτης της ΚΟΕ: χεριές + δευτερόλεπτα ανά 10 μ. κάθε 50άρι · όσο μικρότερος, τόσο πιο αποδοτική η κολύμβηση": "The KOE index: strokes + seconds per 10 m in each 50 · the lower, the more efficient the swimming",
    "Ελεύθερο": "Freestyle",
    "Ύπτιο": "Backstroke",
    "Πρόσθιο": "Breaststroke",
    "Πεταλούδα": "Butterfly",
    "στην πεταλούδα": "in the butterfly",
    "στο ύπτιο": "in the backstroke",
    "στο πρόσθιο": "in the breaststroke",
    "στο ελεύθερο": "in the freestyle",
    "ELITE": "ELITE",
    "ΥΨΗΛΟ": "HIGH",
    "ΜΕΤΡΙΟ": "MEDIUM",
    "ΧΑΜΗΛΟ": "LOW",
    "Πτήση + υποβρύχια": "Flight + underwater",
    "Υποβρύχια + κολύμβηση": "Underwater + swimming",
    "Πτ. + υποβρ.": "Fl. + underw.",
    "Υποβρ. + κολ.": "Underw. + swim.",
    "Ως": "To",
    "{0} · {1} δελφ.": "{0} · {1} kicks",
    "του {0}": "of {0}",
    "· ": "; ",
    // (2.37.0) the slide at a glance
    "Ο αγώνας με μια ματιά": "The race at a glance",
    "Όλη η κούρσα σε μία διαφάνεια: περάσματα, ρυθμός, ταχύτητα, χεριές και ΔΑΚ {0} · εκκίνηση, στροφές, τερματισμός": "The whole race on one slide: splits, pace, speed, strokes and SPI {0} · start, turns, finish",
    "Όλη η κούρσα σε μία εικόνα · {0}": "The whole race in one picture · {0}",
    "ανά τμήμα": "by segment",
    "ανά 25άρι": "by 25",
    "ανά 50άρι": "by 50",
    "Τελικός χρόνος": "Final time",
    "μέση ταχύτητα {0} m/s": "mean speed {0} m/s",
    "ΔΑΚ · μ.ο. 50άρι": "SPI · mean per 50",
    "καλύτερο {0}": "best {0}",
    "χειρότερο {0}": "worst {0}",
    "χεριές + δευτ. ανά 10 μ.": "strokes + s per 10 m",
    "συχνότητα {0} κύκλ./λ.": "stroke rate {0} cyc./min",
    "μήκος κύκλου {0} μ.": "distance per cycle {0} m",
    "από το 1ο 50άρι": "from the 1st 50",
    "Εκκίνηση · 15": "Start · 15",
    "έξοδος {0}{1}": "breakout {0}{1}",
    "Στροφές · −5/+15": "Turns · −5/+15",
    "1 στροφή": "1 turn",
    "μ.ο. {0} στροφών": "mean of {0} turns",
    "Τερματισμός · 5": "Finish · 5",
    "χεριά → επαφή {0} s": "stroke → touch {0} s",
    "σε όλο τον αγώνα": "in the whole race",
    "Τμήμα": "Segment",
    "25άρι": "25",
    "Χρόνος": "Time",
    "Ενδιάμεσος": "Split",
    "Σύνολο": "Total",
    "Ρυθμός": "Pace",
    "Ρυθμός · Δ από μ.ο. 50άρι": "Pace · Δ from the mean 50",
    "Συχν.": "Rate",
    "Κύκλος": "Cycle",
    "Αγώνας": "Race",
    "μ.ο. {0}": "mean {0}",
    "μ.ο. 50άρι {0}": "mean 50 {0}",
    "Ταχύτητα ανά 50άρι": "Speed by 50",
    "Οι κορυφές: η εκκίνηση και η ώθηση από κάθε τοίχο": "The peaks: the start and the push-off from each wall",
    "Η μέση ταχύτητα κάθε 50άρι, με την εκκίνηση και τις στροφές του": "The mean speed of each 50, with its start and turns",
    "αγώνας": "race",
    "μπλε: καλύτερα, πορτοκαλί: χειρότερα.": "blue: better, orange: worse.",
    // (2.39.0) the slides of a technique analysis
    "Τεχνική ανάλυση": "Technique analysis",
    "Kinovea Swim · Τεχνική ανάλυση": "Kinovea Swim · Technique analysis",
    "Αποδέσμευση": "Release",
    "υποβρύχιοι": "underwater",
    "Χρόνος στροφής": "Turn time",
    "τελ. χεριά → αποκόλληση": "last stroke → push-off",
    "όλη η στροφή": "the whole turn",
    "αποδέσμευση": "release",
    "χρόνος στροφής": "turn time",
    "1 εκκίνηση": "1 start",
    "Αξιολόγηση τεχνικής": "Technique evaluation",
    "η προηγούμενη ανάλυση της ίδιας αθλήτριας": "the previous analysis of the same athlete",
    "η προηγούμενη ανάλυση του ίδιου αθλητή": "the previous analysis of the same athlete",
    "καλύτερα": "better",
    "χειρότερα": "worse",
    "οι μέσοι όροι, με την καλύτερη προσπάθεια": "the means, with the best attempt",
    "οι τιμές της προσπάθειας": "the values of the attempt",
    " και τις συγκρίσεις": " and the comparisons",
    "Με μια ματιά": "At a glance",
    "Οι χρόνοι από το σήμα, οι αποστάσεις από τον τοίχο": "The times from the signal, the distances from the wall",
    "η προσέγγιση": "the approach",
    "Οι χρόνοι από την επαφή στον τοίχο": "The times from the wall contact",
    "Δελφ.": "Kicks",
    "Αποδ.": "Release",
    "καλύτερη": "best",
    "μ.ό.": "mean",
    "Εκκινήσεις": "Starts",
    "χρόνοι από την επαφή στον τοίχο (s)": "times from the wall contact (s)",
    "Οι προσπάθειες": "The attempts",
    "η καλύτερη σημειωμένη, ο μέσος όρος από κάτω": "the best marked, the mean below",
    "Στιγμιότυπο": "Snapshot",
    "Οι στιγμές της τεχνικής από την ανάλυση, με τις γωνίες τους": "The moments of the technique from the analysis, with their angles",
    "Στιγμιότυπα": "Snapshots",
    "σωστά": "done well",
    "✓ Σωστά": "✓ Done well",
    "↗ Να βελτιωθούν": "↗ To improve",
    "Τα κριτήρια της εκκίνησης και της στροφής, όπως τα βαθμολόγησε ο αναλυτής": "The criteria of the start and the turn, as the analyst scored them",
    "ΕΚΚΙΝΗΣΕΙΣ & ΣΤΡΟΦΕΣ": "STARTS & TURNS",
    "ΕΚΚΙΝΗΣΕΙΣ": "STARTS",
    "ΣΤΡΟΦΕΣ": "TURNS",
    "ΑΞΙΟΛΟΓΗΣΗ ΤΕΧΝΙΚΗΣ": "TECHNIQUE EVALUATION",
    "μία προσπάθεια": "one attempt",
    " της ανάλυσης": " of the analysis",
    "Στα {0}{1}": "At {0}{1}",
    "{0} από τον τοίχο": "{0} from the wall",
    "Τοίχος → +{0}{1}": "Wall → +{0}{1}",
    "τοίχος → +{0}{1}": "wall → +{0}{1}",
    "τοίχος → +10{0}": "wall → +10{0}",
    "{0} εκκινήσεις": "{0} starts",
    "Υποβρύχια φάση · {0} δελφ.": "Underwater phase · {0} kicks",
    "Ως τα {0}{1}": "To {0}{1}",
    "Τοίχος → +5{0}": "Wall → +5{0}",
    "Ταχύτητα ανά 5{0}": "Speed by 5{0}",
    "μ.ό. {0} · καλύτερη {1}": "mean of {0} · best {1}",
    "μ.ό. {0} προσπαθειών": "mean of {0} attempts",
    "σωστά · {0}%": "done well · {0}%",
    "μ.ό. {0}: {1}": "mean of {0}: {1}",
    "Η καλύτερη από {0} ({1}η): οι χρόνοι από το σήμα, οι αποστάσεις από τον τοίχο": "The best of {0} (no. {1}): the times from the signal, the distances from the wall",
    "Η καλύτερη από {0} ({1}η): οι χρόνοι από την επαφή στον τοίχο": "The best of {0} (no. {1}): the times from the wall contact",
    "−5 → τοίχ.": "−5 → wall",
    "Τοίχ. → +{0}": "Wall → +{0}",
    "{0}η": "{0}",
    "+{0} ακόμη στο PDF": "+{0} more in the PDF",
    "χρόνοι από το σήμα (s) · αποστάσεις από τον τοίχο ({0})": "times from the signal (s) · distances from the wall ({0})",
    "{0} από τα {1} στιγμιότυπα της ανάλυσης, με τις γωνίες τους": "{0} of the {1} snapshots of the analysis, with their angles",
    "η καλύτερη από {0}": "the best of {0}",
    "Έξοδος → {0}{1}": "Breakout → {0}{1}",
    "Η καλύτερη από {0} ({1}η) · από το σήμα ως τα {2}{3}": "The best of {0} (no. {1}) · from the signal to {2}{3}",
    "Από το σήμα ως τα {0}{1}": "From the signal to {0}{1}",
    "Η καλύτερη από {0} ({1}η) · από τα 5{2} πριν ως τα {3}{4} μετά τον τοίχο": "The best of {0} (no. {1}) · from 5{2} before to {3}{4} after the wall",
    "Από τα 5{0} πριν ως τα {1}{2} μετά τον τοίχο": "From 5{0} before to {1}{2} after the wall",
    // (2.40.0) The technique analysis of swimming (the swims of 25 m).
    "vs<br>σύγκριση": "vs<br>comparison",
    "vs σύγκριση": "vs comparison",
    "25μ. {0}": "25m {0}",
    "50μ. {0}{1} (πισίνα 25μ.)": "50m {0}{1} (25m pool)",
    "50μ. {0}{1} (πισίνα 50μ.)": "50m {0}{1} (50m pool)",
    "Λείπουν τα 25 μ. (W ή T): ο χρόνος των 25 μ., ο ΔΑΚ και η τελευταία πεντάδα δεν μετρήθηκαν.": "The 25 m (W or T) is missing: the 25 m time, the ΔΑΚ and the last 5 m were not measured.",
    "Καθαρή κολύμβηση (15–25 μ.): <b>{0} m/s</b> με συχνότητα {1} και μήκος κύκλου {2} μ.": "Clean swimming (15–25 m): <b>{0} m/s</b> with a rate of {1} and a cycle length of {2} m",
    "Καθαρή κολύμβηση · 15–25 μ.": "Clean swimming · 15–25 m",
    "ΔΑΚ = (χεριές + χρόνος από τα 15 ως τα 25 μ.) ÷ 1.0 = ({0} + {1}) ÷ 1.0, με τον τύπο της ανάλυσης αγώνα (ανά 10 μ.).": "ΔΑΚ = (strokes + time from 15 to 25 m) ÷ 1.0 = ({0} + {1}) ÷ 1.0, with the formula of the race analysis (per 10 m).",
    "Ο ΔΑΚ θέλει τις χεριές και τους χρόνους από τα 15 ως τα 25 μ. (T στα 15, 20 και 25).": "The ΔΑΚ needs the strokes and the times from 15 to 25 m (T at 15, 20 and 25).",
    "Ταχύτητα 15–25 μ.": "Speed 15–25 m",
    "Συχνότητα 15–25 μ.": "Rate 15–25 m",
    "Όπως στην ανάλυση αγώνα σε πισίνα 50μ.: χεριές στα σημάδια, συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–25 μ.).": "As in the race analysis in a 50m pool: strokes at the marks, rate and cycle length in the clean swimming (15–25 m).",
    "Όπως στην ανάλυση αγώνα σε πισίνα 50μ.: συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–25 μ.).": "As in the race analysis in a 50m pool: rate and cycle length in the clean swimming (15–25 m).",
    "Kinovea Swim · Τεχνική ανάλυση κολύμβησης": "Kinovea Swim · Swim technique analysis",
    "15 → 25 μ.": "15 → 25 m",
    "Κολύμβηση {0}": "Swim {0}",
    "σύγκριση: {0}": "compared with: {0}",
    "Χρόνος 25 μ.": "25 m time",
    "{0} m/s μέση ταχύτητα": "{0} m/s mean speed",
    "Χρόνος 15 μ.": "15 m time",
    "έξοδος <b>{0} μ.</b>": "breakout <b>{0} m</b>",
    " · έξοδος {0} μ.": " · breakout {0} m",
    "Καθαρή κολύμβηση · 15–20 μ.": "Clean swimming · 15–20 m",
    "συχνότητα <b>{0}</b> κύκλ./λ.": "rate <b>{0}</b> cycles/min",
    "μήκος κύκλου <b>{0} μ.</b>": "cycle length <b>{0} m</b>",
    "<b>{0}</b> στα 25 μ., <b>{1}</b> από {2}.": "<b>{0}</b> at 25 m, <b>{1}</b> from {2}.",
    "Το μεγαλύτερο κέρδος στα {0}–{1} μ. ({2})": "The biggest gain at {0}–{1} m ({2})",
    "έξοδος στα {0} μ. αντί {1}": "breakout at {0} m instead of {1}",
    ", με {0} δελφινισμούς αντί {1}": ", with {0} kicks instead of {1}",
    "ΔΑΚ <b>{0}</b>{1}: {2} χεριές και {3} s από τα 15 ως τα 25 μ.": "ΔΑΚ <b>{0}</b>{1}: {2} strokes and {3} s from 15 to 25 m",
    "ΔΑΚ <b>{0}</b>{1} έναντι {2}{3}: {4} χεριές και {5} s από τα 15 ως τα 25 μ., αντί {6} και {7}.": "ΔΑΚ <b>{0}</b>{1} against {2}{3}: {4} strokes and {5} s from 15 to 25 m, instead of {6} and {7}.",
    "Καθαρή κολύμβηση (15–20 μ.): <b>{0} m/s</b> με συχνότητα {1} και μήκος κύκλου {2} μ.": "Clean swimming (15–20 m): <b>{0} m/s</b> with a rate of {1} and a cycle length of {2} m",
    " με λιγότερες και μακρύτερες χεριές": " with fewer and longer strokes",
    " με περισσότερες και κοντύτερες χεριές": " with more and shorter strokes",
    "({0}: {1} m/s, {2}, {3} μ.)": "({0}: {1} m/s, {2}, {3} m)",
    ": πιο γρήγορα": ": faster",
    ": πιο αργά": ": slower",
    ": ίδια ταχύτητα": ": the same speed",
    "υποβρύχια φάση": "underwater phase",
    "25 μ. · ΜΕ ΕΚΚΙΝΗΣΗ": "25 m · WITH A START",
    "25 μ. · ΑΠΟ ΜΕΣΑ": "25 m · FROM THE WATER",
    "Η προσπάθεια με μια ματιά": "The swim at a glance",
    "Πού μπήκε, πόσο έμεινε κάτω από το νερό, πού βγήκε, οι χεριές και ο χρόνος σε κάθε 5 μ.": "Where the swimmer entered, how long under the water, where the breakout was, the strokes and the time at every 5 m.",
    "Από την αποκόλληση από τον τοίχο (t = 0): πόσο έμεινε κάτω από το νερό, πού βγήκε, οι χεριές και ο χρόνος σε κάθε 5 μ.": "From the push-off from the wall (t = 0): how long under the water, where the breakout was, the strokes and the time at every 5 m.",
    "Κάτω από κάθε χρόνο, η διαφορά από {0} (μπλε = πιο γρήγορα).": "Under every time, the difference from {0} (blue = faster).",
    "πτήση": "flight",
    " · {0} δελφινισμοί": " · {0} kicks",
    "κολύμβηση": "swimming",
    " · {0} χεριές": " · {0} strokes",
    "τερματισμός": "finish",
    "χρόνος": "time",
    "Η ταχύτητα σε κάθε 5 μ.": "The speed of every 5 m",
    "Η μέση ταχύτητα κάθε τμήματος από τα σημάδια, όπως στην ανάλυση αγώνα.": "The mean speed of every segment from the marks, as in the race analysis.",
    "Διακεκομμένη: η προσπάθεια της σύγκρισης.": "Dashed: the swim of the comparison.",
    "Αντίδραση": "Reaction",
    "σήμα → πρώτη κίνηση": "signal → first movement",
    "μπροστινό πόδι φεύγει": "front foot leaves",
    "αποδέσμευση → είσοδος": "release → entry",
    "Απόσταση εισόδου": "Entry distance",
    "κεφάλι στο νερό στα {0} s": "head in the water at {0} s",
    "είσοδος → έξοδος · {0} m/s": "entry → breakout · {0} m/s",
    "{0} /s · {1} μ. ο καθένας": "{0} /s · {1} m each",
    "έξοδος στα {0} s": "breakout at {0} s",
    "Έξοδος → 15 μ.": "Breakout → 15 m",
    "πρώτη χεριά στα {0} s": "first stroke at {0} s",
    "<table class=\"tbl sm swt-t\"><thead><tr><th>Τμήμα</th><th>Χρόνος<br>τμήματος</th><th>Ενδιάμεσος</th><th>Ταχύτητα<br>m/s</th>": "<table class=\"tbl sm swt-t\"><thead><tr><th>Segment</th><th>Segment<br>time</th><th>Split</th><th>Speed<br>m/s</th>",
    "<th>Χεριές</th><th>Συχνότητα<br>κύκλ./λ.</th><th>Μήκος<br>κύκλου μ.</th></tr></thead><tbody>": "<th>Strokes</th><th>Rate<br>cycles/min</th><th>Cycle<br>length m</th></tr></thead><tbody>",
    "ζώνη {0}": "zone {0}",
    "ΔΑΚ = (χεριές + χρόνος από τα 15 ως τα 25 μ.) ÷ 1.0 = ({0} + {1}) ÷ 1.0, όπως στην ανάλυση αγώνα σε πισίνα 25μ.": "ΔΑΚ = (strokes + time from 15 to 25 m) ÷ 1.0 = ({0} + {1}) ÷ 1.0, as in the race analysis in a 25m pool.",
    "Ζώνες του {0}.": "Zones of the {0}.",
    "Το γκρι ▲: {0} ({1}).": "The grey ▲: {0} ({1}).",
    "Χωρίς ζώνες για αυτό το αγώνισμα ακόμη.": "No zones for this event yet.",
    "Ο ΔΑΚ θέλει τις χεριές και τους χρόνους από τα 15 ως τα 25 μ. (T στα 15 και 20, W στο άγγιγμα).": "The ΔΑΚ needs the strokes and the times from 15 to 25 m (T at 15 and 20, W at the touch).",
    "Ταχύτητα 15–20 μ.": "Speed 15–20 m",
    "Συχνότητα 15–20 μ.": "Rate 15–20 m",
    "Σύγκριση με {0}": "Comparison with {0}",
    "Η ίδια αθλήτρια ή ο ίδιος αθλητής σε άλλη προσπάθεια.": "The same swimmer in another swim.",
    "Άλλος αθλητής ή αθλήτρια: διαλέγεις στο Kinovea με ποια προσπάθεια θα συγκριθεί.": "Another swimmer: the swim it is compared with is chosen in Kinovea.",
    "Διαφορά": "Difference",
    "το σήμα": "the signal",
    "την αποκόλληση": "the push-off",
    "<b>Χρόνοι</b> από {0}· <b>αποστάσεις</b> από τον τοίχο.": "<b>Times</b> from {0}; <b>distances</b> from the wall.",
    "<b>Ταχύτητα τμήματος</b> = 5 μ. ÷ χρόνος του τμήματος.": "<b>Segment speed</b> = 5 m ÷ the time of the segment.",
    "<b>Χεριές</b> στα σημάδια όπως στην ανάλυση αγώνα (και μισές).": "<b>Strokes</b> at the marks as in the race analysis (halves too).",
    "<b>Συχνότητα</b> από τους χρόνους των χεριών, στην καθαρή κολύμβηση.": "<b>Rate</b> from the times of the strokes, in the clean swimming.",
    "Τα νούμερα της προσπάθειας": "The numbers of the swim",
    "Η εκκίνηση και η υποβρύχια φάση": "The start and the underwater phase",
    "Η αποκόλληση και η υποβρύχια φάση": "The push-off and the underwater phase",
    "Όπως στην τεχνική ανάλυση εκκινήσεων.": "As in the technique analysis of the starts.",
    "Όπως μετά από στροφή στην τεχνική ανάλυση: οι χρόνοι από την αποκόλληση.": "As after a turn in the technique analysis: the times from the push-off.",
    "Δίπλα σε κάθε τιμή, η διαφορά από {0}.": "Beside every value, the difference from {0}.",
    "Η κολύμβηση ανά 5 μ.": "The swimming every 5 m",
    "Όπως στην ανάλυση αγώνα: χεριές στα σημάδια, συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–20 μ.).": "As in the race analysis: strokes at the marks, rate and cycle length in the clean swimming (15–20 m).",
    "15 → 25 μ.: χεριές + δευτερόλεπτα": "15 → 25 m: strokes + seconds",
    "όπως στην ανάλυση αγώνα": "as in the race analysis",
    "<b>{0}</b> στα 25 μ.": "<b>{0}</b> at 25 m",
    ", στα 15 μ. σε {0}": ", 15 m in {0}",
    ", έξοδος στα {0} μ.": ", breakout at {0} m",
    "Λείπει το άγγιγμα στα 25 μ. (W): ο χρόνος των 25 μ., ο ΔΑΚ και η τελευταία πεντάδα δεν μετρήθηκαν.": "The touch at 25 m (W) is missing: the 25 m time, the ΔΑΚ and the last 5 m were not measured.",
    "Τεχνική ανάλυση κολύμβησης": "Swim technique analysis",
    "25 μ.": "25 m",
    "έξοδος {0} μ.": "breakout {0} m",
    "{0} κύκλ./λ. · {1} μ.": "{0} cycles/min · {1} m",
    "<table class=\"spl tch tbig\"><thead><tr><th></th><th>Ενδιάμεσος</th><th>m/s</th><th>Χεριές</th><th>Συχνότητα</th><th>Μήκος κύκλου</th></tr></thead><tbody>": "<table class=\"spl tch tbig\"><thead><tr><th></th><th>Split</th><th>m/s</th><th>Strokes</th><th>Rate</th><th>Cycle length</th></tr></thead><tbody>",
    "ΔΑΚ {0} = ({1} χεριές + {2} s) από τα 15 ως τα 25 μ.": "ΔΑΚ {0} = ({1} strokes + {2} s) from 15 to 25 m",
    "Τα 25 μ. ανά 5 μ.": "The 25 m every 5 m",
    "Όπως στην ανάλυση αγώνα: συχνότητα και μήκος κύκλου στην καθαρή κολύμβηση (15–20 μ.).": "As in the race analysis: rate and cycle length in the clean swimming (15–20 m).",
    "Χρόνος 25 μ. · από την αποκόλληση": "25 m time · from the push-off",
    "Χάνει μόνο στα {0}–{1} μ. ({2}).": "Slower only at {0}–{1} m ({2}).",
    "απώθηση και υποβρύχια": "push-off and underwater",
    "αποκόλληση από τον τοίχο · t = 0": "push-off from the wall · t = 0",
    "σήμα → αποκόλληση": "signal → push-off",
    "αποκόλληση → έξοδος · {0} m/s": "push-off → breakout · {0} m/s",
    "αποκόλληση → έξοδος": "push-off → breakout",
    "Τοίχος → 5 μ.": "Wall → 5 m",
    "Τοίχος → 10 μ.": "Wall → 10 m",
    "Τοίχος → 15 μ.": "Wall → 15 m",
    "από την αποκόλληση": "from the push-off",
    "από την αποκόλληση από τον τοίχο": "from the push-off from the wall",
    "Σύγκριση": "Comparison"
  }/*EN*/;

  return { document, slides, techSlides, swimTestDocument, swimTestSlides, fromScript, analyse, recommendations, blank, aligned, num, ok, fmt: { F, S, T },
    missing: () => Array.from(MISSING), english: () => SWIM_V2_EN, strips: { startStrip, turnStrip, spreadLabels, textW } };
})();
