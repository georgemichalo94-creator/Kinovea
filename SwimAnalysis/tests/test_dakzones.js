// 2.30.0 (with Kinovea 2.44.0): the zones of the ΔΑΚ (ELITE / ΥΨΗΛΟ / ΜΕΤΡΙΟ / ΧΑΜΗΛΟ) of the gauge, from the mean ΔΑΚ of our analyses by
// gender, stroke, distance and pool: ELITE up to the best 10%, ΥΨΗΛΟ up to 25%, ΜΕΤΡΙΟ up to 75% (linear interpolation, as PERCENTILE of
// the sheet), two decimals, from 10 analyses on. The sheet «Ζώνες ΔΑΚ» (in the file of the reports) is updated by every save of an
// analysis and by the import of the library; the menu builds it again from the index; «Χειροκίνητα» keeps the limits typed. Kinovea gets
// them with the analyses of the event (dakZones) and sends them back with the race (race.dakZones). Not counted: training, DQ, relays,
// legs of relays, the races of the old Excel with strokes per 50, a race without gender. Fictional athletes and values only.
const { makeContext } = require('./mock_gas');
const assert = require('assert');

// ---------------------------------------------------------------------------------------------
// 1) The limits from the values, the zone of a value, the zones sent by Kinovea, the event of a race
// ---------------------------------------------------------------------------------------------
const U = makeContext({});
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesOf_([9, 9.1, 9.2, 9.3, 9.4, 9.5, 9.6, 9.7, 9.8]))), { n: 9 }, 'nine analyses: no zones');
const eleven = [13, 8, 12.5, 8.5, 12, 9, 11.5, 9.5, 11, 10, 10.5];
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesOf_(eleven))), { n: 11, elite: 8.5, high: 9.25, avg: 11.75, min: 6.5, max: 14 },
  'P10, P25, P75 with interpolation, the scale by halves');
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesOf_(eleven.concat([null, '', 'x', -1, 0])))),
  JSON.parse(JSON.stringify(U.swimDakZonesOf_(eleven))), 'what is not a value is left out');
// 2.31.0: a ΔΑΚ out of 5–40 is a mistake of the analysis (points with a wrong time, parts without strokes), not a slower or faster swimmer:
// not counted, and n is the rest. The limits themselves count.
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesOf_(eleven.concat([0.5, 4.99, 40.01, 63])))),
  JSON.parse(JSON.stringify(U.swimDakZonesOf_(eleven))), 'a ΔΑΚ out of 5–40 is left out');
assert.strictEqual(U.swimDakZonesOf_(eleven.concat([5, 40])).n, 13, '5 and 40 count');
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesOf_([0.5, 9, 9.1, 9.2, 9.3, 9.4, 9.5, 9.6, 9.7, 9.8]))), { n: 9 },
  'ten values, nine that count: no zones');
[[4.99, false], [5, true], [17.3, true], [40, true], [40.01, false], [null, false], ['12', false]].forEach(([v, ok]) =>
  assert.strictEqual(U.swimDakValid_(v), ok, 'valid ' + v));
// A narrow event: the scale is at least 2 wide.
const narrow = U.swimDakZonesOf_([9, 9.02, 9.05, 9.1, 9.12, 9.15, 9.2, 9.22, 9.25, 9.3]);
assert.ok(narrow.max - narrow.min >= 2 && narrow.min < narrow.elite && narrow.max > narrow.avg, JSON.stringify(narrow));

const Z = { elite: 8.7, high: 9.4, avg: 10.2 };
[[8.7, 0], [8.704, 0], [8.705, 1], [9.4, 1], [9.404999, 1], [9.405, 2], [10.2, 2], [10.21, 3], [14, 3], [7, 0]].forEach(([v, z]) =>
  assert.strictEqual(U.swimDakZoneOf_(Z, v), z, 'zone of ' + v));
assert.strictEqual(U.swimDakZoneOf_(Z, null), null, 'no value');
assert.strictEqual(U.swimDakZoneOf_({ elite: 9.5, high: 9, avg: 10 }, 9.2), null, 'limits in the wrong order: no zones');
assert.strictEqual(U.swimDakZonesNorm_({ elite: 9.5, high: 9, avg: 10 }), null);
assert.strictEqual(U.swimDakZonesNorm_(null), null);
assert.strictEqual(U.swimDakZonesNorm_({ n: 3 }), null, 'a count without limits');
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesNorm_({ n: '20', elite: '8.7', high: 9.4, avg: 10.2 }))),
  { n: 20, elite: 8.7, high: 9.4, avg: 10.2, manual: false, min: 7.5, max: 11.5 }, 'the zones of Kinovea, with the scale');
assert.deepStrictEqual(JSON.parse(JSON.stringify(U.swimDakZonesNorm_({ n: 20, elite: 8.7, high: 9.4, avg: 10.2, min: 8, max: 11, manual: true }))),
  { n: 20, elite: 8.7, high: 9.4, avg: 10.2, manual: true, min: 8, max: 11 }, 'a scale given is kept');

const ev = raw => U.swimDakEvent_(U.swimNormalizeRace_(Object.assign({ style: 'fs', distance: 100, pool: 50, gender: 'Ανδρών', checkpoints: [] }, raw)));
assert.strictEqual(ev({}).key, 'M|fs|100|50|m');
assert.strictEqual(ev({ style: 'bk', gender: 'Γυναικών', pool: 25, poolUnit: 'yd' }).key, 'F|bk|100|25|yd');
assert.strictEqual(ev({ style: 'medley', distance: 200 }).key, 'M|im|200|50|m');
[{ kind: 'training' }, { dq: true }, { relay: true }, { relayLeg: '2' }, { strokesPer50: true }, { gender: '' }].forEach(x =>
  assert.strictEqual(ev(x), null, 'not counted: ' + JSON.stringify(x)));

// ---------------------------------------------------------------------------------------------
// 2) The sheet from the saves of the analyses and the answer to Kinovea
// ---------------------------------------------------------------------------------------------
const athletes = [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ', 'ΕΤΟΣ ΓΕΝΝΗΣΗΣ', 'ΗΛΙΚΙΑ', 'ΚΑΤΗΓΟΡΙΑ', 'ΣΩΜΑΤΕΙΟ']];
for (let i = 1; i <= 20; i++) athletes.push([950000 + i, 'ΔΟΚΙΜΟΣ ' + i, i <= 16 ? 'Ανδρών' : 'Γυναικών', 2004, 22, '', 'Ο.Κ. ΔΟΚΙΜΩΝ']);
const G = makeContext({ athletes });
G.swimShowConnectionInfo = () => {};
G.swimSetup();
const call = body => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({ token: 'tok', app: 'kinovea-swim' }, body)) } }).text);
const reports = G._all[Object.keys(G._all).find(k => k !== 'DATA')];
const dakSheet = () => reports.getSheetByName('Ζώνες ΔΑΚ');

// 50 ελεύθερο σε πισίνα 50μ.: 15 m and the wall, strokes every `every` s from the breakout; the ΔΑΚ of the window 15 → 50.
function race50(id, n, gender, over) {
  const t15 = 6.4 + (n % 5) * 0.07, t50 = 24.2 + n * 0.23, every = 1.05 + (n % 4) * 0.04;
  const strokes = [];
  for (let s = 4.6; s < t50 - 0.2; s += every) strokes.push(+s.toFixed(2));
  return Object.assign({ id, athlete: 'ΔΟΚΙΜΟΣ ' + n, athleteId: String(950000 + n), gender, style: 'fs', distance: 50, pool: 50, round: 'Τελικός',
    date: '18.12.2026', competition: 'Δοκιμαστικοί αγώνες', checkpoints: [{ d: 15, t: +t15.toFixed(2) }, { d: 50, t: +t50.toFixed(2) }], strokes }, over || {});
}
const meanDak = raw => G.swimDak2_(G.swimAnalyze_(G.swimNormalizeRace_(raw)).summary.avgDak);
const save = raw => { const r = call({ action: 'update', race: raw }); assert.ok(r.ok, JSON.stringify(r)); return r; };
const ask = over => {
  const r = call({ action: 'analyses', query: Object.assign({ athleteId: '950001', style: 'fs', distance: 50, relay: false, pool: 50, poolUnit: 'm',
    raceId: 'none', others: true, gender: 'Ανδρών' }, over || {}) });
  assert.ok(r.ok, JSON.stringify(r));
  return r.dakZones;
};
const rowsOf = () => {
  const sh = dakSheet();
  return sh.getRange(2, 1, Math.max(1, sh.getLastRow() - 1), 13).getValues().filter(r => r[0] !== '').map(r => ({
    gender: r[0], style: r[1], distance: r[2], pool: r[3], n: r[4], elite: r[5], high: r[6], avg: r[7], min: r[8], max: r[9], manual: r[10],
    values: JSON.parse(r[12] || '{}') }));
};
const rowFor = gender => rowsOf().find(r => r.gender === gender && r.style === 'Ελεύθερο' && r.distance === 50 && r.pool === '50μ.');

// Before any analysis: no sheet, nothing to answer; a training does not make the sheet.
assert.strictEqual(ask(), null, 'no sheet yet');
save({ id: 'tr1', kind: 'training', athlete: 'ΔΟΚΙΜΟΣ 1', athleteId: '950001', gender: 'Ανδρών', style: 'fs', distance: 50, pool: 50, checkpoints: [{ d: 15, t: 6.5 }],
  tech: {} });
assert.strictEqual(dakSheet(), null, 'a training does not make the sheet');

const men = [];
for (let n = 1; n <= 9; n++) { const raw = race50('m' + n, n, 'Ανδρών'); men.push(raw); save(raw); }
const sh = dakSheet();
assert.ok(sh, 'the sheet after the first analysis');
assert.deepStrictEqual(sh.getRange(1, 1, 1, 13).getValues()[0], ['Φύλο', 'Στυλ', 'Απόσταση', 'Πισίνα', 'Αναλύσεις', 'ELITE ως', 'ΥΨΗΛΟ ως', 'ΜΕΤΡΙΟ ως',
  'Κλίμακα από', 'Κλίμακα ως', 'Χειροκίνητα', 'Ενημέρωση', 'Τιμές']);
assert.ok(sh._hiddenCols[13], 'the values hidden');
assert.strictEqual(sh._validations['2:11'] && sh._validations['2:11'].kind, 'checkbox', 'Χειροκίνητα: a checkbox');
let row = rowFor('Ανδρών');
assert.strictEqual(row.n, 9);
assert.strictEqual(row.elite, '', 'nine: no limits yet');
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask())), { n: 9 }, 'Kinovea: the count, no zones');

for (let n = 10; n <= 14; n++) { const raw = race50('m' + n, n, 'Ανδρών'); men.push(raw); save(raw); }
const expected = vals => JSON.parse(JSON.stringify(G.swimDakZonesOf_(vals)));
let values = men.map(meanDak);
assert.ok(new Set(values).size >= 8, 'fictional races of different ΔΑΚ: ' + values.join(' '));
row = rowFor('Ανδρών');
assert.strictEqual(row.n, 14);
const want = expected(values);
assert.deepStrictEqual([row.elite, row.high, row.avg, row.min, row.max], [want.elite, want.high, want.avg, want.min, want.max], 'the limits of the row');
assert.deepStrictEqual(row.values, men.reduce((o, r, i) => { o[r.id] = values[i]; return o; }, {}), 'the mean ΔΑΚ of each analysis');
assert.ok(want.elite <= want.high && want.high <= want.avg);
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask())), Object.assign({}, want, { manual: false }), 'Kinovea: the zones of the event');
// The zones of the event of the query only: another distance, another pool, a relay.
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask({ distance: 100 }))), { n: 0 });
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask({ pool: 25 }))), { n: 0 });
assert.strictEqual(ask({ relay: true }), null, 'a relay has no zones');
assert.strictEqual(ask({ gender: '' }), null, 'without gender: no zones');

// Women in their own row.
for (let n = 17; n <= 19; n++) save(race50('w' + n, n, 'Γυναικών'));
assert.strictEqual(rowFor('Γυναικών').n, 3);
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask({ gender: 'Γυναικών' }))), { n: 3 });
assert.strictEqual(rowFor('Ανδρών').n, 14, 'the men as they were');

// (2.33.0) A relay of four: the zones of each leg, from the individual event of the leg (its stroke, the distance of the leg, the pool,
// the gender of its swimmer, else of the team): the 4x50 freestyle of the men has the zones of the men's 50 freestyle in every leg.
const legsOf = over => {
  const r = call({ action: 'analyses', query: Object.assign({ athleteId: '', athlete: 'Ομάδα Δείγμα', style: 'fs', distance: 200, relay: true, pool: 50,
    poolUnit: 'm', raceId: 'none', others: true, gender: 'Ανδρών' }, over || {}) });
  assert.ok(r.ok, JSON.stringify(r));
  assert.strictEqual(r.dakZones, null, 'a relay: no zones of the race');
  return JSON.parse(JSON.stringify(r.legDakZones === undefined ? 'none' : r.legDakZones));
};
const men50 = Object.assign({}, want, { manual: false });
assert.deepStrictEqual(legsOf(), [men50, men50, men50, men50], 'a men\'s 4x50 freestyle: the zones of the men\'s 50 freestyle');
assert.deepStrictEqual(legsOf({ legGenders: ['', 'Γυναικών', 'Ανδρών', ''] }), [men50, { n: 3 }, men50, men50], 'the gender of the swimmer of a leg');
assert.deepStrictEqual(legsOf({ gender: 'Μικτή', legGenders: ['Ανδρών', '', '', 'Γυναικών'] }), [men50, null, null, { n: 3 }],
  'a mixed relay: a leg without the gender of its swimmer has none');
assert.deepStrictEqual(legsOf({ style: 'im' }), [{ n: 0 }, { n: 0 }, { n: 0 }, men50], 'a medley relay: backstroke, breaststroke, butterfly, freestyle');
assert.deepStrictEqual(legsOf({ distance: 400 }), [{ n: 0 }, { n: 0 }, { n: 0 }, { n: 0 }], 'a 4x100: the 100 of each leg');
assert.strictEqual(ask().n, 14, 'not a relay: as before');
assert.strictEqual(call({ action: 'analyses', query: { athleteId: '950001', style: 'fs', distance: 50, relay: false, pool: 50, poolUnit: 'm', raceId: 'none',
  others: true, gender: 'Ανδρών' } }).legDakZones, undefined, 'not a relay: no zones of legs');
// The zones of the legs as Kinovea sends them back with the race (normalized; only for a relay).
const sent = G.swimNormalizeRace_({ relay: true, style: 'fs', distance: 200, pool: 50, checkpoints: [],
  legDakZones: [{ n: 20, elite: '8.7', high: 9.4, avg: 10.2 }, null, { n: 3 }, { elite: 9.5, high: 9, avg: 10 }] });
assert.deepStrictEqual(JSON.parse(JSON.stringify(sent.legDakZones)), [{ n: 20, elite: 8.7, high: 9.4, avg: 10.2, manual: false, min: 7.5, max: 11.5 }, null, null, null],
  'the zones of the legs with the race');
assert.strictEqual(G.swimNormalizeRace_({ relay: false, style: 'fs', distance: 50, pool: 50, checkpoints: [], legDakZones: [men50] }).legDakZones, undefined,
  'not a relay: no zones of legs');

// A DQ is not counted; once the DQ goes, it is; the DQ again takes it away. A race that changes gender changes row.
save(race50('m15', 15, 'Ανδρών', { dq: true }));
assert.strictEqual(rowFor('Ανδρών').n, 14, 'DQ: not counted');
save(race50('m15', 15, 'Ανδρών'));
assert.strictEqual(rowFor('Ανδρών').n, 15, 'without DQ: counted');
save(race50('m15', 15, 'Ανδρών', { dq: true }));
assert.strictEqual(rowFor('Ανδρών').n, 14, 'DQ again: out');
assert.ok(!('m15' in rowFor('Ανδρών').values));
save(race50('m14', 14, 'Γυναικών'));
assert.strictEqual(rowFor('Ανδρών').n, 13, 'gender corrected: out of the men');
assert.strictEqual(rowFor('Γυναικών').n, 4, '… into the women');
save(race50('m14', 14, 'Ανδρών'));
assert.deepStrictEqual([rowFor('Ανδρών').n, rowFor('Γυναικών').n], [14, 3], 'and back');
// A relay, a race without strokes: no change.
save(race50('rl1', 16, 'Ανδρών', { relay: true, distance: 200, checkpoints: [{ d: 15, t: 6.5 }, { d: 50, t: 25 }, { d: 100, t: 53 }, { d: 150, t: 81 }, { d: 200, t: 109 }] }));
save(race50('ns1', 16, 'Ανδρών', { strokes: [] }));
assert.strictEqual(rowFor('Ανδρών').n, 14, 'relay and no strokes: not counted');
assert.strictEqual(rowsOf().length, 2, 'two rows: men and women of the 50 free');

// 2.31.0: a half analysis (35 m in 1.75″, its strokes before the 15 m) has ΔΑΚ 0.50: kept in the values of the row, not counted, written in
// the note of «Αναλύσεις» with its Race ID; corrected, it counts and leaves the note. (Then out again, with a DQ, for what follows.)
const menAt = () => rowsOf().findIndex(r => r.gender === 'Ανδρών') + 2;
const half = race50('bad1', 16, 'Ανδρών', { checkpoints: [{ d: 15, t: 6.4 }, { d: 50, t: 8.15 }], strokes: [4.6, 5.5, 6.2] });
assert.strictEqual(meanDak(half), 0.5, 'the ΔΑΚ of the half analysis');
assert.strictEqual(dakSheet().getRange(menAt(), 5).getNote(), '', 'no note before');
save(half);
assert.strictEqual(rowFor('Ανδρών').n, 14, 'the half analysis does not count');
assert.strictEqual(rowFor('Ανδρών').values.bad1, 0.5, '… but it is in the values');
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask())), Object.assign({}, want, { manual: false }), 'Kinovea: the zones without it');
assert.deepStrictEqual([rowFor('Ανδρών').elite, rowFor('Ανδρών').high, rowFor('Ανδρών').avg], [want.elite, want.high, want.avg], 'the limits of the row without it');
assert.strictEqual(dakSheet().getRange(menAt(), 5).getNote(), 'Δεν μετρά 1 ανάλυση με ΔΑΚ έξω από 5–40 (λάθος της ανάλυσης: σημεία με λάθος ' +
  'χρόνο ή τμήματα χωρίς χεριές):\n0.50 · Race ID bad1', 'the note of «Αναλύσεις»');
save(race50('bad1', 16, 'Ανδρών'));
assert.strictEqual(rowFor('Ανδρών').n, 15, 'corrected: it counts');
assert.strictEqual(dakSheet().getRange(menAt(), 5).getNote(), '', '… and leaves the note');
save(race50('bad1', 16, 'Ανδρών', { dq: true }));
assert.strictEqual(rowFor('Ανδρών').n, 14, 'out again');

// The analysis keeps the zones Kinovea sent (what the video drew).
const kz = { n: 14, elite: 9.1, high: 9.5, avg: 10.3 };
assert.deepStrictEqual(JSON.parse(JSON.stringify(G.swimNormalizeRace_(race50('m1', 1, 'Ανδρών', { dakZones: kz })).dakZones)),
  { n: 14, elite: 9.1, high: 9.5, avg: 10.3, manual: false, min: 8, max: 11.5 }, 'race.dakZones');
assert.ok(!('dakZones' in G.swimNormalizeRace_(race50('m1', 1, 'Ανδρών'))), 'without: the race as before');
assert.strictEqual(G.swimNormalizeRace_(race50('m1', 1, 'Ανδρών', { dakZones: null })).dakZones, null, 'null: null');

// ---------------------------------------------------------------------------------------------
// 3) «Χειροκίνητα» and the menu (all from the index)
// ---------------------------------------------------------------------------------------------
const menRow = rowsOf().findIndex(r => r.gender === 'Ανδρών') + 2;
sh.getRange(menRow, 6, 1, 3).setValues([[9, 9.6, 10.4]]);
sh.getRange(menRow, 11).setValue(true);
assert.deepStrictEqual(JSON.parse(JSON.stringify(ask())), { n: 14, elite: 9, high: 9.6, avg: 10.4, min: 8, max: 11.5, manual: true }, 'the limits typed');
save(race50('m16', 16, 'Ανδρών'));
assert.strictEqual(rowFor('Ανδρών').n, 15, 'a new analysis is counted …');
assert.deepStrictEqual([rowFor('Ανδρών').elite, rowFor('Ανδρών').high, rowFor('Ανδρών').avg], [9, 9.6, 10.4], '… the limits typed stay');

const before = rowsOf();
const res = G.swimDakRebuild_(reports);
assert.strictEqual(res.events, 2, JSON.stringify(res));
assert.strictEqual(res.withZones, 1, 'the men have zones (typed), the women not');
assert.strictEqual(res.counted, 18, 'counted: 15 men + 3 women');
const after = rowsOf();
assert.deepStrictEqual(after.map(r => [r.gender, r.n, r.values]), before.map(r => [r.gender, r.n, r.values]), 'the same values from the index');
assert.deepStrictEqual([after[0].elite, after[0].high, after[0].avg, after[0].manual], [9, 9.6, 10.4, true], 'Χειροκίνητα kept by the menu');
// Without «Χειροκίνητα» the menu computes them again.
sh.getRange(2, 11).setValue(false);
G.swimDakRebuild_(reports);
values = Object.values(rowFor('Ανδρών').values);
const again = expected(values);
assert.deepStrictEqual([rowFor('Ανδρών').elite, rowFor('Ανδρών').high, rowFor('Ανδρών').avg], [again.elite, again.high, again.avg], 'computed again');
// The menu opens a dialog with the counts.
G.swimOpenDakZones();
assert.ok(/Από 18 αναλύσεις/.test(G._ui._dialogs[G._ui._dialogs.length - 1].html), G._ui._dialogs[G._ui._dialogs.length - 1].html);
assert.ok(!/δεν μετρ/.test(G._ui._dialogs[G._ui._dialogs.length - 1].html), 'nothing left out: no line about it');
// 2.31.0: the menu with a half analysis in the index: not counted, in the note of its row and in the dialog; the header says what does not
// count. (Then out, with a DQ, for what follows.)
save(race50('bad2', 16, 'Ανδρών', { checkpoints: [{ d: 15, t: 6.4 }, { d: 50, t: 8.15 }], strokes: [4.6, 5.5, 6.2] }));
const res2 = G.swimDakRebuild_(reports);
assert.deepStrictEqual([res2.counted, res2.skipped, res2.events, res2.withZones], [18, 1, 2, 1], JSON.stringify(res2));
assert.strictEqual(rowFor('Ανδρών').n, 15, 'the men as before');
assert.ok(/\n0\.50 · Race ID bad2$/.test(dakSheet().getRange(menAt(), 5).getNote()), dakSheet().getRange(menAt(), 5).getNote());
assert.strictEqual(dakSheet().getRange(menAt() === 2 ? 3 : 2, 5).getNote(), '', 'the women: no note');
assert.ok(/ούτε ΔΑΚ έξω από 5–40/.test(dakSheet().getRange(1, 5).getNote()), 'the note of the header: ' + dakSheet().getRange(1, 5).getNote());
G.swimOpenDakZones();
assert.ok(/1 ανάλυση με ΔΑΚ έξω από 5–40 δεν μετρά/.test(G._ui._dialogs[G._ui._dialogs.length - 1].html), 'the dialog says it');
save(race50('bad2', 16, 'Ανδρών', { dq: true }));
assert.strictEqual(dakSheet().getRange(menAt(), 5).getNote(), '', 'out with the DQ: no note');
G.swimDakRebuild_(reports);
assert.deepStrictEqual(Object.keys(dakSheet()._notes).filter(k => !/^1:/.test(k)), [], 'the menu leaves no note on the rows');
// The menu item.
G.swimOnOpen();
const items = G._ui._menus[G._ui._menus.length - 1].items.map(x => x.fn);
assert.ok(items.indexOf('swimOpenDakZones') >= 0, 'menu item «Ζώνες ΔΑΚ»');

// ---------------------------------------------------------------------------------------------
// 4) The PB of the dial («ΑΡ»): the mean ΔΑΚ of each analysis of the athlete, and the PB «auto» as the PDF finds it (the best time not
//    after the day of the race)
// ---------------------------------------------------------------------------------------------
const earlier = race50('p1', 1, 'Ανδρών', { date: '10.12.2026', checkpoints: [{ d: 15, t: 6.47 }, { d: 50, t: 24.3 }] });
const later = race50('p2', 1, 'Ανδρών', { date: '25.12.2026', checkpoints: [{ d: 15, t: 6.4 }, { d: 50, t: 24.1 }] });
save(earlier);
save(later);
const pbAnswer = date => call({ action: 'analyses', query: { athleteId: '950001', style: 'fs', distance: 50, relay: false, pool: 50, poolUnit: 'm',
  raceId: 'm1', others: true, gender: 'Ανδρών', pb: 'auto', date } });
let pa = pbAnswer('18.12.2026');
assert.deepStrictEqual(pa.analyses.map(a => a.id), ['p2', 'p1'], 'the analyses of the athlete, the best time first (not the race itself)');
assert.deepStrictEqual(pa.analyses.map(a => a.dak), [meanDak(later), meanDak(earlier)], 'the mean ΔΑΚ of each');
assert.deepStrictEqual(pa.pbAuto, { id: 'p1', dak: meanDak(earlier) }, 'the PB: the best time not after the day of the race');
assert.strictEqual(G.swimAutoPb_(G.swimNormalizeRace_(Object.assign({}, men[0], { date: '18.12.2026' }))), 'p1', 'as the PDF finds it');
pa = pbAnswer('30.12.2026');
assert.deepStrictEqual(pa.pbAuto, { id: 'p2', dak: meanDak(later) }, 'a later race: the best of all');
pa = pbAnswer('01.12.2026');
assert.strictEqual(pa.pbAuto, null, 'no analysis before the race');

// ---------------------------------------------------------------------------------------------
// 5) The numbers of the PDF as the video shows them: rounded half away from zero (toFixed alone wrote 17.50 for 17.505, whose binary value is a
//    hair under it; the dial of Kinovea and the chips of the video 17.51)
// ---------------------------------------------------------------------------------------------
const V2 = U.SwimV2.fmt;
[[17.505, '17.51'], [13.835, '13.84'], [13.834, '13.83'], [9.345, '9.35'], [1.005, '1.01'], [-1.005, '-1.01'], [0, '0.00'], [9.1, '9.10']].forEach(([v, t]) =>
  assert.strictEqual(V2.F(v), t, 'F(' + v + ')'));
assert.strictEqual(V2.F(2.45, 1), '2.5');
assert.strictEqual(V2.F(52.5, 0), '53');
assert.strictEqual(V2.S(-0.125), '−0.13');
assert.strictEqual(V2.S(0.004), '±0.00');
assert.strictEqual(V2.S(0.005), '+0.01');
assert.strictEqual(V2.T(25.615), '25.62');
assert.strictEqual(V2.T(65.005), '1:05.01');
// The same two decimals as the zones of the sheet (swimDak2_) and the dial (SwimDakZones.Round2).
[17.505, 13.835, 9.345, 8.704999, 10.2].forEach(v => assert.strictEqual(V2.F(v), U.swimDak2_(v).toFixed(2), 'F and swimDak2_ of ' + v));

// ---------------------------------------------------------------------------------------------
// 6) 2.31.0: the dial of the ΔΑΚ in the PDF (page 1, the box hanging from the band, as on the video) and the zone on the page of the ΔΑΚ
// ---------------------------------------------------------------------------------------------
{
  const { all } = require('./report_v2/rv2_races');
  const events = all();
  const pdfOf = (key, zones, legZones) => {
    const p = events.find(e => e.ev.key === key);
    const race = U.swimNormalizeRace_(JSON.parse(JSON.stringify(Object.assign({}, p.race, zones === undefined ? {} : { dakZones: zones },
      legZones === undefined ? {} : { legDakZones: legZones }))));
    const pr = U.swimNormalizeRace_(JSON.parse(JSON.stringify(p.pb)));
    const er = U.swimReferenceRace_(p.ref);
    const cmp = { pb: { race: pr, analysis: U.swimAnalyze_(pr), label: 'PB' }, elite: { race: er, analysis: U.swimAnalyze_(er), label: 'Αναφορά' } };
    const x = U.SwimV2.fromScript(race, U.swimAnalyze_(race), cmp);
    const html = U.SwimV2.document(x, {}).html;
    const pages = html.split('<div class="page');
    return { x, html, p1: pages[1], dakPage: pages.find(pg => /<div class="ph-r">ΔΑΚ<\/div>/.test(pg)) || '' };
  };
  const plainText = h => h.replace(/<style>[\s\S]*?<\/style>/g, '').replace(/<[^>]+>/g, ' ').replace(/\s+/g, ' ');
  const fs100 = pdfOf('lc-100-fs');
  const dak = fs100.x.race.avg.dak;
  const zones = { n: 24, elite: U.swimDak2_(dak - 0.55), high: U.swimDak2_(dak + 0.06), avg: U.swimDak2_(dak + 0.6) };
  const z = pdfOf('lc-100-fs', zones);
  assert.ok(/class="heros withpod"/.test(z.p1) && /<div class="pod">/.test(z.p1), 'the box of the ΔΑΚ on page 1');
  assert.ok(/class="band withpod" style="--zc: #22C77A"/.test(z.p1), 'the line of the band in the colour of the zone (ΥΨΗΛΟ green)');
  const box = z.p1.slice(z.p1.indexOf('<div class="pod">'));
  assert.ok(box.indexOf('<div class="pod-v">' + V2.F(dak) + '</div>') > 0, 'the mean ΔΑΚ of the race, as the PDF writes it');
  assert.ok(/<div class="pod-z"[^>]*>ΥΨΗΛΟ<\/div>/.test(box), 'its zone');
  assert.ok(/ΜΕΣΟΣ ΟΡΟΣ · 2 × 50/.test(box), 'what the value is, as under the dial of the video');
  assert.ok(/ΑΡ \d+\.\d\d/.test(plainText(box)) && /Αναφ\. \d+\.\d\d/.test(plainText(box)), 'the PB and the reference under it');
  assert.ok((box.match(/<path d="M[^"]+" fill="url\(#podl\d\)"\/>/g) || []).length >= 2 && /fill="url\(#podt\)"/.test(box), 'the lit segments by colour (ΧΑΜΗΛΟ, ΜΕΤΡΙΟ) and the tip');
  assert.ok(z.p1.indexOf('ΔΑΚ · ο βασικός δείκτης') < 0 && fs100.p1.indexOf('ΔΑΚ · ο βασικός δείκτης') < 0, 'no card of the ΔΑΚ besides the box');
  assert.ok(z.p1.indexOf('class="hc"') < z.p1.indexOf('<div class="pod">') && z.p1.indexOf('class="hc aim"') > z.p1.indexOf('<div class="pod">'), 'the PB, the ΔΑΚ, the phase');
  const zl = plainText(z.dakPage);
  assert.ok(zl.indexOf('Ζώνη ΥΨΗΛΟ (μ.ο. ' + V2.F(dak) + ') από 24 αναλύσεις μας στο αγώνισμα: ELITE ως ' + V2.F(zones.elite) + ' · ΥΨΗΛΟ ως ' + V2.F(zones.high) + ' · ΜΕΤΡΙΟ ως ' + V2.F(zones.avg) + '.') >= 0, 'the zone on the page of the ΔΑΚ: ' + zl.slice(0, 200));
  // ELITE: the race better than the limit
  const elite = pdfOf('lc-100-fs', { n: 30, elite: U.swimDak2_(dak + 0.2), high: U.swimDak2_(dak + 0.5), avg: U.swimDak2_(dak + 1) });
  assert.ok(/<div class="pod-z"[^>]*>ELITE<\/div>/.test(elite.p1) && /--zc: #A86BFF/.test(elite.p1), 'ELITE in purple');
  // Without zones (none sent, or only a count): the ring in the light blue of the video, «ΧΩΡΙΣ ΖΩΝΕΣ», the line of the page of the ΔΑΚ
  [undefined, { n: 6 }].forEach(none => {
    const pl = pdfOf('lc-100-fs', none);
    assert.ok(/<div class="pod">/.test(pl.p1) && /ΧΩΡΙΣ ΖΩΝΕΣ/.test(pl.p1) && /--zc: #38E1FF/.test(pl.p1), 'no zones: the neutral ring');
    assert.ok(plainText(pl.dakPage).indexOf('Χωρίς ζώνες: οι ζώνες ενός αγωνίσματος βγαίνουν από 10 αναλύσεις μας και πάνω.') >= 0, 'no zones on the page of the ΔΑΚ');
  });
  // A 50: the whole 50.
  const b50 = pdfOf('lc-50-br', zones);
  assert.ok(/ΟΛΟ ΤΟ 50/.test(b50.p1), 'a 50: «ΟΛΟ ΤΟ 50»');
  // (2.33.0) A relay: the four dials of its swimmers in place of the cards, each with the mean ΔΑΚ of its leg on the zones of the
  // individual event of its leg (the zones of the race are not of a leg: without the zones of the legs, none); the zone of each leg on
  // the page of the ΔΑΚ.
  const relay = pdfOf('lc-4x100-fs', zones);
  assert.ok(!/<div class="pod">/.test(relay.p1) && /class="heros withpods"/.test(relay.p1) && (relay.p1.match(/class="pds-c"/g) || []).length === 4, 'a relay: the four dials');
  assert.strictEqual((relay.p1.match(/ΧΩΡΙΣ ΖΩΝΕΣ/g) || []).length, 4, 'a relay without the zones of its legs: none on the dials');
  assert.ok(relay.p1.indexOf('ΔΑΚ · ο βασικός δείκτης') < 0, 'no card of the ΔΑΚ besides the dials');
  assert.ok(plainText(relay.dakPage).indexOf('Χωρίς ζώνες: οι ζώνες ενός σκέλους βγαίνουν από 10 αναλύσεις μας και πάνω στο ατομικό αγώνισμα του σκέλους') >= 0, 'a relay without zones: its line');
  const legDaks = relay.x.race.legs.map(l => l.dak);
  const shifts = [[0.2, 0.5, 1], [-0.5, 0.06, 0.6], [-0.8, -0.3, 0.4], [-1.2, -0.8, -0.3]];
  const legZones = legDaks.map((d, i) => ({ n: 20 + i, elite: U.swimDak2_(d + shifts[i][0]), high: U.swimDak2_(d + shifts[i][1]), avg: U.swimDak2_(d + shifts[i][2]) }));
  const relayZ = pdfOf('lc-4x100-fs', zones, legZones);
  const cells = relayZ.p1.split('class="pds-c"').slice(1);
  assert.deepStrictEqual(cells.map(c0 => (c0.match(/<div class="pod-z"[^>]*>([^<]+)<\/div>/) || [])[1]), ['ELITE', 'ΥΨΗΛΟ', 'ΜΕΤΡΙΟ', 'ΧΑΜΗΛΟ'], 'each leg in the zone of its leg');
  cells.forEach((c0, i) => assert.ok(c0.indexOf('<div class="pod-v pds-v">' + V2.F(legDaks[i]) + '</div>') > 0 && c0.indexOf('ΣΚΕΛΟΣ ' + (i + 1)) > 0, 'leg ' + (i + 1) + ': its mean ΔΑΚ'));
  const dz = plainText(relayZ.dakPage);
  assert.ok(dz.indexOf('Οι ζώνες κάθε σκέλους από τις αναλύσεις μας στο ατομικό αγώνισμά του') >= 0 && dz.indexOf('1 ελεύθερο ' + V2.F(legZones[0].elite)) >= 0, 'the zones of the legs on the page of the ΔΑΚ: ' + dz.slice(0, 300));
  assert.deepStrictEqual((relayZ.dakPage.match(/<span class="dzc"[^>]*>([^<]+)<\/span>/g) || []).map(t0 => t0.replace(/<[^>]+>/g, '')), ['ELITE', 'ΥΨΗΛΟ', 'ΜΕΤΡΙΟ', 'ΧΑΜΗΛΟ'], 'the tiles of the legs with their zones');
  const same = pdfOf('lc-4x100-fs', zones, [legZones[1], legZones[1], legZones[1], legZones[1]]);
  assert.ok(plainText(same.dakPage).indexOf('Οι ζώνες των σκελών από τις αναλύσεις μας στο ατομικό 100μ. ελεύθερο (21): ELITE ως ' + V2.F(legZones[1].elite)) >= 0, 'the same zones in every leg: one line');
  // Nothing broken in the pages
  [z, elite, b50, relay, relayZ].forEach(r => assert.ok(!/NaN|undefined|Infinity|\[object/.test(r.html.replace(/<style>[\s\S]*?<\/style>/, '')), 'no NaN in the pages'));
}

console.log('test_dakzones: OK');
