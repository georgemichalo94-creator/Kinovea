// st_check.js (2.40.0, the technique analysis of swimming): the same numbers on the video and in the report. Each FICTIONAL video of
// swims of 25 m of st_ci.ps1, as the program computed it and sends it, goes to the script of the Google Sheet the whole way ('pdf' with
// the 2nd version): no error, nothing missing written, two pages for every swim, and the numbers of its panel on the video (the 25 m,
// the ΔΑΚ, the rate and the length of the clean swimming) and of its 25 m every 5 m are the ones of its pages, a pool of 50 m said so,
// its comparison shown. And the race of 25 m made from the same marks, analysed by the script itself (the analysis of the races of the
// PDF): the same times, speeds, strokes, rates and lengths as the swim of the program (measured as the race analysis).
//   node st_check.js <folder>
'use strict';
const fs = require('fs');
const path = require('path');
const assert = require('assert');
const { makeContext } = require('../mock_gas');

const dir = process.argv[2];
const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [990101, 'Αθλητής Δείγμα', 'Ανδρών']] });
G.swimShowConnectionInfo = () => {};
G.swimSetup();
const F = G.SwimV2.fmt.F;
const swN = x => Math.abs(x - Math.round(x)) < 1e-6 ? String(Math.round(x)) : F(x, 1);
const post = body => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({}, body, { token: 'tok', app: 'kinovea-swim' })) } }).text);
const BAD = /NaN|undefined|Infinity|\[object|null(?![a-zA-Zά-ώ])/;
const strip = html => html.replace(/<style>[\s\S]*?<\/style>/g, '');
const none = v => v === null || v === undefined;
const same = (a, b) => {
  if (none(a) || none(b)) return none(a) && none(b);
  if (typeof a === 'number' && typeof b === 'number') return Math.abs(a - b) <= 1e-6 * Math.max(1, Math.abs(a), Math.abs(b));
  return a === b;
};
// A time of the video in whole milliseconds (as SwimCalculator.Ms), the way the script gets the times.
const ms = t => (none(t) ? t : Math.floor(t * 1000 + 1e-6) / 1000);

const files = fs.readdirSync(dir).filter(f => /^st_\w+\.json$/.test(f)).sort();
const failures = [];
let checked = 0, values = 0;
const ok = (cond, what) => { values++; if (!cond) failures.push(what); };
assert.ok(files.length >= 4, 'the swims of st_ci.ps1: ' + files.length);
for (const f of files) {
  const c = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8').replace(/^﻿/, ''));
  const k = c.k, name = k.name;
  try {
    // ---- 1) The report of the swims, as Kinovea asks for it.
    const r = post(Object.assign({}, c.body, { action: 'pdf', v2: true, slides: true }));
    assert.ok(r.ok && r.v2 && r.v2.html, name + ': the pages of the swims: ' + JSON.stringify(r).slice(0, 300));
    const swims = (c.body.race.tech.phases || []).filter(p => p.swimTest === true && p.swim && (p.swim.rows || []).some(x => typeof x.t === 'number')).length;
    ok(r.v2.pages === 2 * swims, `${name}: two pages for every swim (${r.v2.pages} for ${swims})`);
    const html = r.v2.html, text = strip(html);
    ok(!BAD.test(text), `${name}: nothing missing written (${(text.match(BAD) || [''])[0]})`);
    ok(r.v2.slides && r.v2.slides.html && !BAD.test(strip(r.v2.slides.html)), `${name}: its slides ${r.v2.slidesError || ''}`);
    const pages = html.split('<div class="page').slice(1);
    const val = (g, l) => (k.panel.values.find(v => v.g === g && v.l === l) || {}).t;
    const time = val('25 Μ.', 'ΧΡΟΝΟΣ'), dak = val('25 Μ.', 'ΔΑΚ'), sr = val('25 Μ.', 'ΣΥΧΝΟΤΗΤΑ'), sl = val('25 Μ.', 'ΜΗΚΟΣ ΚΥΚΛΟΥ');
    // The pages of the swim of the panel: its time on the band.
    const at = pages.findIndex(p => p.indexOf(`<div class="hero-time">${time}</div>`) >= 0);
    ok(at >= 0 && at % 2 === 0, `${name}: the time of the panel (${time}) on the band of its swim`);
    if (at >= 0) {
      const p1 = strip(pages[at]), p2 = strip(pages[at + 1] || '');
      ok(p1.indexOf(`<div class="pod-v">${dak}</div>`) >= 0, `${name}: the ΔΑΚ of the panel (${dak}) in the dial of the page`);
      ok(p1.indexOf(`συχνότητα <b>${sr}</b>`) >= 0 && p1.indexOf(`μήκος κύκλου <b>${sl} μ.</b>`) >= 0, `${name}: the rate (${sr}) and the length (${sl}) of the panel on the page`);
      ok(p1.indexOf(`<div class="hc-val">${F(k.vClean)}<span class="hc-u"> m/s</span>`) >= 0, `${name}: the speed of the clean swimming (${F(k.vClean)})`);
      ok(p1.indexOf(k.pool === 50 ? 'Πισίνα 50μ.' : 'Πισίνα 25μ.') >= 0, `${name}: the pool of the swim (${k.pool})`);
      ok(k.pool !== 50 || (p1.indexOf('15–25 μ.') >= 0 && p1.indexOf('τερματισμός') < 0), `${name}: a pool of 50 m: the clean swimming 15–25, no finish at 25`);
      // Its 25 m every 5 m: the segment, the split, the speed, the strokes, the rate and the length where the swimming is clean.
      k.rows.forEach(x => {
        const row = `<td class="l"><b>${x.from}–${x.d} μ.</b></td><td>${F(x.seg)}</td><td>${F(x.t)}</td><td><b>${F(x.v)}</b></td>`;
        ok(p2.indexOf(row) >= 0, `${name}: the row ${x.from}–${x.d} (${F(x.seg)} / ${F(x.t)} / ${F(x.v)})`);
        if (!none(x.n) && x.n > 0) ok(p2.indexOf(`<td>${swN(x.n)}</td>`) >= 0, `${name}: the strokes of ${x.from}–${x.d} (${swN(x.n)})`);
        if (x.clean && !none(x.sr)) ok(p2.indexOf(`<td>${F(x.sr, 1)}</td><td>${F(x.sl)}</td>`) >= 0, `${name}: the rate and the length of ${x.from}–${x.d}`);
      });
      if (!none(k.dak)) ok(p2.indexOf(`(${swN(k.dakStrokes)} + ${F(k.dakTime)}) ÷ 1.0`) >= 0, `${name}: the formula of the ΔΑΚ with its parts`);
      const phase = c.body.race.tech.phases.find(p => p.swimTest && p.swim && Math.abs((p.swim.time || 0) - k.final) < 1e-6);
      if (phase && phase.swimCompare) ok(p1.indexOf('σύγκριση: ') >= 0 && p1.indexOf('class="chip') >= 0 && p2.indexOf('Σύγκριση με') >= 0, `${name}: its comparison on its pages`);
    }

    // ---- 2) The race of 25 m from the same marks, analysed by the script (the analysis of the races): the swim of the program.
    const rr = G.swimNormalizeRace_(c.eq.race);
    const an = G.swimAnalyze_(rr);
    const rows = {};
    (an.rows || []).forEach(x => { rows[x.d] = x; });
    ok((an.rows || []).length === k.rows.length, `${name}: the race of the script has the rows of the swim (${(an.rows || []).length})`);
    k.rows.forEach(x => {
      const y = rows[x.d] || {};
      [['t', ms(x.t), y.t], ['segTime', x.seg, y.segTime], ['vel', x.v, y.vel], ['strokes', x.n, y.strokes], ['sr', x.sr, y.sr], ['sl', x.sl, y.sl], ['isFree', x.clean, !!y.isFree]]
        .forEach(([field, a, b]) => ok(same(a, b), `${name}: ${x.d}.${field} Kinovea ${JSON.stringify(a)} / script ${JSON.stringify(b)}`));
    });
    checked++;
  } catch (e) {
    failures.push(`${name}: ` + String(e && e.message ? e.message : e).split('\n')[0].slice(0, 400));
  }
}
failures.slice(0, 20).forEach(x => console.log('FAIL ' + x));
if (failures.length) { console.log(`FAILED: ${failures.length} of ${values} checks`); process.exit(1); }
console.log(`st_check ok: ${checked} videos of swims, ${values} checks: the same numbers on the video, in the report and in the race analysis of the script`);
