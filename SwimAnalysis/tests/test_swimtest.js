// 2.40.0: the technique analysis of swimming (Kinovea 2.54.0: a training video of swims of 25 m, race.swimTest «dive» or «push»): 'pdf'
// with v2 gives its pages (two for every swim) in the place of the PDF of the sheet, with the numbers of Kinovea as they came (its video
// shows the same ones: the 25 m measured as a race of 25 m in a pool of 25 m), its comparison (a swim of the same swimmer another day, or
// another swimmer) with the Δ of the values shown, the zones of the ΔΑΚ that came with it, its slides for the package; a swim from the
// water without a start; the English with every text translated. FICTIONAL athletes and values only (the numbers of the mockup of
// 6.12.2026).
'use strict';
const assert = require('assert');
const { makeContext } = require('./mock_gas');

const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [990101, 'Αθλητής Δείγμα', 'Ανδρών'], [990102, 'Αθλήτρια Δείγμα', 'Γυναικών']] });
G.swimShowConnectionInfo = () => {};
G.swimSetup();
const V2 = G.SwimV2;
const F = V2.fmt.F, S = V2.fmt.S;
const call = body => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({ token: 'tok', app: 'kinovea-swim' }, body)) } }).text);
const BAD = /NaN|undefined|Infinity|\[object|null(?![a-zA-Zά-ώ])/;
const strip = html => html.replace(/<style>[\s\S]*?<\/style>/g, '');

/** The 25 m of a swim as SwimTest25.ToJson sends it: the race of 25 m from its times and the strokes of its segments. */
function swim25(times, strokes, push) {
  const marks = [5, 10, 15, 20, 25];
  const ms = x => Math.round(x * 1000) / 1000;
  const rows = marks.map((d, i) => {
    const from = i ? marks[i - 1] : 0, t0 = i ? times[i - 1] : 0, seg = ms(times[i]) - ms(t0);
    const r = { d, from, t: times[i], seg, v: 5 / seg, n: strokes[i], clean: d === 20 };
    if (r.clean) { r.sr = (strokes[i] / 2) * 60 / seg; r.sl = r.v * 60 / r.sr; r.dps = r.sl / 2; }
    return r;
  });
  const dakStrokes = strokes[3] + strokes[4], dakTime = ms(times[4]) - ms(times[2]);
  const clean = rows[3];
  return { push: !!push, rows, time: times[4], strokes: strokes.reduce((a, b) => a + b, 0), vel: 25 / times[4], dak: dakStrokes + dakTime, sr: clean.sr, sl: clean.sl,
    dakStrokes, dakTime, vClean: clean.v, strokeMarks: strokes.reduce((a, b) => a + b, 0) };
}

/** A comparison as Kinovea keeps it (SwimTestSnapshot). */
function snapshot(times, strokes, values, label, same, push, ppc) {
  const s = swim25(times, strokes, push);
  if (ppc === 1) s.rows.forEach(r => { if (r.clean) { r.sr = r.n * 60 / r.seg; r.sl = r.v * 60 / r.sr; s.sr = r.sr; s.sl = r.sl; } });
  const T = {}, N = {}, V = {};
  s.rows.forEach(r => { T[r.d] = r.t; N[r.d] = r.n; V[r.d] = r.v; });
  return { Key: 'old|1', Athlete: same ? 'Αθλητής Δείγμα' : 'Αθλήτρια Δείγμα Β', AthleteId: '', Gender: 'Ανδρών', Style: 'fs', Date: '15.11.2026',
    Variant: push ? 'push' : 'dive', Attempt: 1, Times: T, Strokes: N, Speeds: V, Dak: s.dak, DakStrokes: s.dakStrokes, DakTime: s.dakTime, Sr: s.sr, Sl: s.sl,
    VClean: s.vClean, StrokesAll: s.strokes, Values: values, label, same };
}

const startA = { reaction: 0.17, blockTime: 0.70, flight: 0.30, entryTime: 1.00, entryDist: 3.1, underwater: 2.5, kicks: 5, kickRate: 2.0, kickDist: 1.1,
  breakoutTime: 3.50, breakoutDist: 8.6, uwVel: 2.2, bo15Vel: 1.855, firstStroke: 3.58, t5: 1.62, t10: 4.05, t15: 6.95 };
const startB = { reaction: 0.19, blockTime: 0.74, flight: 0.31, entryTime: 1.05, entryDist: 3.0, underwater: 2.17, kicks: 4, kickRate: 1.84, kickDist: 1.1,
  breakoutTime: 3.22, breakoutDist: 7.4, uwVel: 2.03, bo15Vel: 1.949, firstStroke: 3.30, t5: 1.66, t10: 4.18, t15: 7.12 };
const timesA = [1.62, 4.05, 6.95, 9.75, 12.62], strokesA = [0, 2, 5, 5, 5];
const timesB = [1.66, 4.18, 7.12, 9.98, 12.92], strokesB = [0, 3.5, 6, 5.5, 5];
const zones = { n: 30, elite: 15.3, high: 16.2, avg: 17.6 };

function race(id, variant, phases) {
  return { id, kind: 'training', swimTest: variant, athlete: 'Αθλητής Δείγμα', athleteId: '990101', gender: 'Ανδρών', style: 'fs', distance: 25, pool: 25, poolUnit: 'm',
    competition: '', location: 'Πισίνα δείγμα', date: '06.12.2026', checkpoints: [], strokes: [], dakZones: zones,
    tech: { phases, angles: [], snapshots: [{ id: 'snapA1', t: 1.0, phase: 'swA', stage: 'Είσοδος στο νερό', event: 'Είσοδος' }] } };
}

// ---- 1) Two swims with a start: the first with a comparison (the same swimmer another day), the second without.
const cmp = snapshot(timesB, strokesB, startB, 'Κολύμβηση 1 (15.11)', true);
const phases = [
  { id: 'swA', kind: 'start', wall: 0, attempt: 1, label: 'Κολύμβηση 1', entryHead: true, values: startA, swimTest: true, swim: swim25(timesA, strokesA), swimCompare: cmp },
  { id: 'swB', kind: 'start', wall: 0, attempt: 2, label: 'Κολύμβηση 2', entryHead: true, values: startB, swimTest: true, swim: swim25(timesB, strokesB) }
];
let r = call({ action: 'pdf', v2: true, slides: true, race: race('swt1', 'dive', phases) });
assert.ok(r.ok, JSON.stringify(r).slice(0, 400));
assert.strictEqual(r.version, '2.41.0');
assert.ok(r.v2 && typeof r.v2.html === 'string', 'the pages of the swims: ' + JSON.stringify(r).slice(0, 300));
assert.ok(!r.pdf, 'no PDF of the sheet');
assert.strictEqual(r.v2.pages, 4, 'two pages for every swim');
const html = r.v2.html, text = strip(html);
assert.ok(!BAD.test(text), 'nothing missing written: ' + (text.match(BAD) || [''])[0]);
const pages = html.split('<div class="page').slice(1);
assert.strictEqual(pages.length, 4);
assert.ok(pages[0].indexOf('swt') >= 0 && pages[0].indexOf('25 μ. · ΜΕ ΕΚΚΙΝΗΣΗ') > 0, 'the band of a swim with a start');
// The numbers of Kinovea as they came, the Δ of the values shown.
const p1 = strip(pages[0]);
assert.ok(p1.indexOf('<div class="hero-time">12.62</div>') > 0, 'the time of 25 m');
assert.ok(p1.indexOf(S(Number(F(12.62)) - Number(F(12.92)))) > 0, 'its Δ from the comparison (−0.30)');
assert.ok(p1.indexOf('<div class="pod-v">15.67</div>') > 0, 'the ΔΑΚ of the swim: 10 strokes + 5.67 s');
assert.ok(/ΥΨΗΛΟ/.test(p1), 'its zone (the zones that came with it)');
assert.ok(p1.indexOf('53.6') > 0 && p1.indexOf('2.00') > 0, 'the rate and the length of the clean swimming');
assert.ok(p1.indexOf('Το μεγαλύτερο κέρδος στα 5–10 μ. (−0.09)') > 0, 'the biggest gain, from the segments');
assert.ok(p1.indexOf('έξοδος στα 8.6 μ. αντί 7.4') > 0, 'the breakout against the comparison');
assert.ok(p1.indexOf('ΔΑΚ <b>15.67</b> (ΥΨΗΛΟ) έναντι 16.30 (ΜΕΤΡΙΟ)') > 0, 'the message of the ΔΑΚ');
assert.ok(p1.indexOf('πιο γρήγορα με λιγότερες και μακρύτερες χεριές') > 0, 'the message of the clean swimming');
// Page 2: the tiles of the start, the table every 5 m (the speeds of the race), the ΔΑΚ, the comparison, the snapshot.
const p2 = strip(pages[1]);
['Αντίδραση', 'Αποδέσμευση', 'Πτήση', 'Απόσταση εισόδου', 'Υποβρύχια φάση', 'Δελφινισμοί', 'Απόσταση εξόδου', 'Έξοδος → 15 μ.'].forEach(t => assert.ok(p2.indexOf(t) > 0, 'the tile ' + t));
[[5, 1.62], [10, 2.43], [15, 2.90], [20, 2.80], [25, 2.87]].forEach(([d, seg]) => assert.ok(p2.indexOf(`<td>${F(seg)}</td>`) > 0 && p2.indexOf(`<b>${F(5 / seg)}</b>`) > 0, 'the segment to ' + d));
assert.ok(p2.indexOf('(10 + 5.67) ÷ 1.0') > 0, 'the formula of the ΔΑΚ with its parts');
assert.ok(p2.indexOf('Σύγκριση με Κολύμβηση 1 (15.11)') > 0, 'the comparison');
assert.ok(html.indexOf('{{SNAP:snapA1}}') > 0, 'the snapshot of the swim asked from Kinovea');
assert.ok(pages[1].indexOf('{{SNAP:') > 0 && pages[3].indexOf('{{SNAP:') < 0, 'only in the pages of its swim');
// The second swim: no comparison, no chip, no comparison table.
const p3 = strip(pages[2]);
assert.ok(p3.indexOf('<div class="hero-time">12.92</div>') > 0, 'the time of the second swim');
assert.ok(p3.indexOf('class="chip') < 0, 'no Δ without a comparison');
assert.ok(strip(pages[3]).indexOf('Σύγκριση με') < 0, 'no table of the comparison');
// The slides of the package: the best swim (the lowest time), two for the video, two posts.
assert.ok(r.v2.slides && r.v2.slides.html, 'the slides: ' + (r.v2.slidesError || ''));
assert.strictEqual(r.v2.slides.video, 2);
assert.strictEqual(r.v2.slides.social, 2);
assert.ok(r.v2.slides.html.indexOf('12.62') > 0 && !BAD.test(strip(r.v2.slides.html)), 'the slides of the best swim');
assert.strictEqual((r.v2.slides.html.match(/src="\{\{LOGO\}\}"/g) || []).length, 4, 'the logo on every slide');

// ---- 2) A swim from the water against another swimmer: no start, the push-off at t = 0.
const pushValues = { pushReaction: 0.62, underwater: 3.30, kicks: 6, kickRate: 1.82, kickDist: 1.17, breakoutTime: 3.30, breakoutDist: 8.2, uwVel: 2.12, bo15Vel: 1.68,
  firstStroke: 3.36, out5: 1.80, out10: 4.37, out15: 7.35 };
const other = snapshot([1.75, 4.45, 7.50, 10.55, 13.70], [0, 2.5, 3, 3, 2.5], { underwater: 2.7, kicks: 5, breakoutDist: 7.0, out15: 7.50 }, 'Αθλήτρια Δείγμα Β · Κολ. 3', false, true, 1);
const pushRace = race('swt2', 'push', [{ id: 'swP', kind: 'turn', wall: 0, attempt: 1, label: 'Κολύμβηση 1', values: pushValues, swimTest: true,
  swim: swim25([1.80, 4.37, 7.35, 10.37, 13.46], [0, 2, 2.5, 2.5, 2], true), swimCompare: other }]);
pushRace.style = 'fly';
pushRace.dakZones = { n: 20, elite: 10.2, high: 10.9, avg: 12.0 };
pushRace.tech.phases[0].swim.rows.forEach(x => { if (x.clean) { x.sr = x.n * 60 / x.seg; x.sl = x.v * 60 / x.sr; } });
r = call({ action: 'pdf', v2: true, race: pushRace });
assert.ok(r.ok && r.v2, JSON.stringify(r).slice(0, 300));
const q = strip(r.v2.html);
assert.strictEqual(r.v2.pages, 2);
assert.ok(q.indexOf('25 μ. · ΑΠΟ ΜΕΣΑ') > 0 && q.indexOf('από την αποκόλληση') > 0, 'from the water');
assert.ok(q.indexOf('25μ. Πεταλούδα') > 0, 'the style of the swim');
assert.ok(q.indexOf('Αποδέσμευση') < 0 && q.indexOf('Πτήση') < 0, 'no start in a swim from the water');
assert.ok(q.indexOf('Αθλήτρια Δείγμα Β · Κολ. 3') > 0 && q.indexOf('Άλλος αθλητής ή αθλήτρια') > 0, 'another swimmer as the comparison');
assert.ok(!BAD.test(q), 'nothing missing written');

// ---- 2b) A swim in a pool of 50 m: its 25 m is the head there (no touch, no finish), its clean swimming 15–25 as a race in a pool of 50 m
// has it (the rate and the length weighted by the time of the two segments, the speed its 10 m over their seconds), as Kinovea sends them.
function swim25p50(times, strokes) {
  const s = swim25(times, strokes);
  s.pool = 50;
  let rate = 0, time = 0;
  s.rows.forEach(x => {
    x.clean = x.d === 20 || x.d === 25;
    if (x.clean) { x.sr = (x.n / 2) * 60 / x.seg; x.sl = x.v * 60 / x.sr; x.dps = x.sl / 2; rate += x.sr * x.seg / 60; time += x.seg; }
    else { delete x.sr; delete x.sl; delete x.dps; }
  });
  s.sr = rate * 60 / time; s.sl = 10 / rate; s.vClean = 10 / time;
  return s;
}
const p50Race = race('swt5', 'dive', [{ id: 'sw50', kind: 'start', wall: 0, attempt: 1, label: 'Κολύμβηση 1', entryHead: true, values: startA, swimTest: true,
  swim: swim25p50([1.62, 4.05, 6.95, 9.75, 12.50], [0, 2, 5, 5, 5]) }]);
p50Race.pool = 50;
p50Race.tech.snapshots = [];
// (2.41.0) The marks to the 25 (16) and the strokes of the rows (17: to the stroke after the 25, as the race counts them).
p50Race.tech.phases[0].swim.strokeMarks = 16;
r = call({ action: 'pdf', v2: true, slides: true, race: p50Race });
assert.ok(r.ok && r.v2, JSON.stringify(r).slice(0, 300));
const w = strip(r.v2.html), w1 = strip(r.v2.html.split('<div class="page')[1]);
assert.ok(w1.indexOf('Πισίνα 50μ.') > 0, 'the pool of the swim');
assert.ok(w1.indexOf('Καθαρή κολύμβηση · 15–25 μ.') > 0 && w.indexOf('(15–20') < 0 && w.indexOf('· 15–20') < 0 && w.indexOf('Ταχύτητα 15–20') < 0, 'the clean swimming of a pool of 50 m');
assert.ok(w1.indexOf('>' + F(10 / (2.80 + 2.75)) + '<') > 0, 'its speed: its 10 m over its seconds (' + F(10 / 5.55) + ')');
const sw50 = p50Race.tech.phases[0].swim;
assert.ok(w1.indexOf(F(sw50.sr, 1)) > 0 && w1.indexOf(F(sw50.sl)) > 0, 'its rate and its length as they came');
assert.ok(w1.indexOf('τερματισμός') < 0, 'no finish at 25 m in a pool of 50 m');
assert.ok(w1.indexOf('· 17 χεριές') > 0 && w.indexOf('· 16 χεριές') < 0, 'the strokes of the strip as the rows add up (17), not the marks (16)');
const sum50 = (r.v2.html.match(/<tr class="sum">[\s\S]*?<\/tr>/) || [''])[0];
assert.ok(sum50.indexOf('<td>17</td>') > 0, 'the total of the table the sum of its rows: ' + sum50.slice(0, 300));
assert.ok(w.indexOf('με τον τύπο της ανάλυσης αγώνα (ανά 10 μ.)') > 0 && w.indexOf('σε πισίνα 25μ.') < 0, 'the ΔΑΚ with the formula of the race');
assert.ok(w.indexOf('Όπως στην ανάλυση αγώνα σε πισίνα 50μ.') > 0, 'the table every 5 m as in a pool of 50 m');
assert.ok(!BAD.test(w) && r.v2.slides && !BAD.test(strip(r.v2.slides.html)), 'nothing missing written, its slides');
assert.ok(r.v2.slides.html.indexOf('(15–25 μ.)') > 0, 'the slides of a pool of 50 m');

// ---- 3) Without the file of the 2nd version that knows the swims: the PDF of the sheet, as before (and why).
// ---- 4) The English: every text of the pages and the slides translated, no NaN.
G.SWIM_LANG_ = 'en';
const nr = G.swimNormalizeRace_(JSON.parse(JSON.stringify(race('swt3', 'dive', phases))));
const before = new Set(V2.missing());
const en = V2.swimTestDocument(nr, G.swimDakZonesNorm_(zones));
const enSlides = V2.swimTestSlides(nr, G.swimDakZonesNorm_(zones));
const enPush = V2.swimTestDocument(G.swimNormalizeRace_(JSON.parse(JSON.stringify(pushRace))), null);
const enP50 = V2.swimTestDocument(G.swimNormalizeRace_(JSON.parse(JSON.stringify(p50Race))), G.swimDakZonesNorm_(zones));
const enP50Slides = V2.swimTestSlides(G.swimNormalizeRace_(JSON.parse(JSON.stringify(p50Race))), null);
const missing = V2.missing().filter(k => !before.has(k) && /[Ͱ-Ͽ]/.test(k));
if (process.env.LIST_MISSING) { console.log(JSON.stringify(missing, null, 1)); process.exit(0); }
assert.deepStrictEqual(missing, [], "texts without English");
assert.ok(!BAD.test(strip(en.html)) && !BAD.test(strip(enSlides.html)) && !BAD.test(strip(enPush.html)), 'English: nothing missing written');
assert.ok(!BAD.test(strip(enP50.html)) && !BAD.test(strip(enP50Slides.html)) && strip(enP50.html).indexOf('50m pool') > 0, 'English: a pool of 50 m');
G.SWIM_LANG_ = 'el';
console.log('swim test: pages, comparison, from the water, slides, English: all passed');
