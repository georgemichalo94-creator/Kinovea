// 2.36.0: a pool in yards (Kinovea 2.49.0 sends mark15 = 15 / 0.9144): the «15» of every length is the 15 m mark at 16.4 yd. The
// distances and the speeds from it, its label «16.4» in the sheet, the PDF and the slides, the stroke rate of the clean swimming from all
// the cycles of the length; a race in yards without mark15 (before Kinovea 2.49.0) and every race in metres exactly as before.
// A fictional race only.
const assert = require('assert');
const { makeContext } = require('./mock_gas');

const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [500002, 'ΦΑΝΤΑΣΤΙΚΟΣ ΚΟΛΥΜΒΗΤΗΣ', 'Ανδρών']] });
G.swimShowConnectionInfo = () => {};
G.swimSetup();
const near = (a, b, eps) => Math.abs(a - b) < (eps || 1e-9);
const MARK = 15 / 0.9144;

// A fictional 100 yd butterfly: the checkpoints of a 25 yd pool (15, 20, 25 in every length), one stroke per cycle every ~1.05 s.
const cps = []; for (let w = 0; w < 100; w += 25) [15, 20, 25].forEach(p => cps.push(w + p));
const times = [5.70, 7.48, 9.98, 17.40, 19.22, 21.80, 29.30, 31.15, 33.78, 41.35, 43.25, 45.96];
const walls = [9.98, 21.80, 33.78, 45.96];
const strokes = [];
[[6.2, 1.02], [17.9, 1.04], [29.8, 1.06], [41.8, 1.08]].forEach(([t0, c], L) => {
  for (let t = t0; t < walls[L] - 0.3; t += c) strokes.push(Math.round(t * 100) / 100);
});
const base = { id: 'yd-mark', athlete: 'ΦΑΝΤΑΣΤΙΚΟΣ ΚΟΛΥΜΒΗΤΗΣ', athleteId: '500002', gender: 'Ανδρών', style: 'fly', distance: 100, pool: 25, poolUnit: 'yd',
  competition: 'Fictional Invitational', date: '1.12.2026', round: 'Final', checkpoints: cps.map((d, i) => ({ d, t: times[i] })), strokes };
const withMark = Object.assign({}, base, { mark15: MARK });

// 1. The place and the label of the checkpoints.
const race = G.swimNormalizeRace_(withMark);
assert.ok(near(race.mark15, MARK), 'mark15 kept');
assert.ok(near(G.swimPos_(race, 15), MARK) && near(G.swimPos_(race, 40), 25 + MARK) && G.swimPos_(race, 20) === 20 && G.swimPos_(race, 100) === 100, 'places');
assert.strictEqual(G.swimDLabel_(race, 15), '16.4');
assert.strictEqual(G.swimDLabel_(race, 65), '66.4');
assert.strictEqual(G.swimDLabel_(race, 45), '45');
assert.strictEqual(G.swimMark15Text_(race, 'ΕΚΚΙΝΗΣΗ 0-15'), 'ΕΚΚΙΝΗΣΗ 0-16.4');
assert.strictEqual(G.swimMark15Text_(race, 'Χρόνος -5/+15yd (s)'), 'Χρόνος -5/+16.4yd (s)');
assert.strictEqual(G.swimMark15Text_(race, 'στα 1.15 s, 150 και 15.3'), 'στα 1.15 s, 150 και 15.3', 'no other numbers');
// Not in metres, not in yards without mark15, not a mark15 out of place.
const m50 = G.swimNormalizeRace_(Object.assign({}, base, { pool: 50, poolUnit: 'm', mark15: MARK }));
assert.strictEqual(m50.mark15, undefined, 'mark15 only in yards');
assert.strictEqual(G.swimPos_(m50, 15), 15);
assert.strictEqual(G.swimMark15Text_(m50, 'ΕΚΚΙΝΗΣΗ 0-15'), 'ΕΚΚΙΝΗΣΗ 0-15');
const old = G.swimNormalizeRace_(base);
assert.strictEqual(old.mark15, undefined);
assert.strictEqual(G.swimNormalizeRace_(Object.assign({}, base, { mark15: 3 })).mark15, undefined, 'a mark15 out of place is not taken');

// 2. The analysis: the speeds from the 15 m mark, the stroke rate from all the cycles of the length.
const an = G.swimAnalyze_(race);
const row = d => an.rows.find(r => r.d === d);
assert.ok(near(row(15).vel, 15 / 5.70), 'signal → 15 m mark: 15 m: ' + row(15).vel);
assert.ok(near(row(15).velYd, MARK / 5.70));
assert.ok(near(row(20).vel, (20 - MARK) * 0.9144 / (7.48 - 5.70)), '15 m mark → 20 yd');
assert.ok(near(row(40).vel, (25 + MARK - 25) * 0.9144 / (17.40 - 9.98)), 'wall → +15 m');
assert.ok(near(row(25).vel, 5 * 0.9144 / (9.98 - 7.48)), 'the last 5 yd as before');
assert.ok(near(row(15).avgVel, 15 / 5.70), 'average speed to the 15 m mark');
// The rate of every length: 60 × the cycles ÷ their time, the strokes of the length from the signal or the wall to the next wall.
const rateOf = (a, b) => { const s = strokes.filter(t => t > a && t < b); return 60 * (s.length - 1) / (s[s.length - 1] - s[0]); };
[[20, 0, 9.98], [45, 9.98, 21.80], [70, 21.80, 33.78], [95, 33.78, 45.96]].forEach(([d, a, b]) => {
  const r = row(d);
  assert.ok(r.srLength && r.srTimes, 'the rate of the length at ' + d);
  assert.ok(near(r.sr, rateOf(a, b), 1e-9), `rate at ${d}: ${r.sr} vs ${rateOf(a, b)}`);
  assert.ok(near(r.sl, r.vel * 60 / r.sr) && near(r.dps, r.sl), 'cycle length = speed × 60 ÷ rate (1 stroke per cycle)');
});
// A correction of the strokes of the segment by the analyst: strokes ÷ time, as in metres.
const typed = G.swimNormalizeRace_(Object.assign({}, withMark, { segmentStrokes: { 20: 4 } }));
const anT = G.swimAnalyze_(typed), rT = anT.rows.find(r => r.d === 20);
assert.ok(!rT.srTimes && near(rT.sr, 4 * 60 / (7.48 - 5.70)), 'the analyst\'s strokes: strokes ÷ time');
// The ΔΑΚ: from the 15 m mark to the wall, (25 − 16.4) yd in every length.
const b0 = an.blocks[0];
assert.ok(near(b0.dakWindow, 2 * (25 - MARK) * 0.9144 / 10), 'the window of the ΔΑΚ: ' + b0.dakWindow);
const s0 = row(20).strokes + row(25).strokes + row(45).strokes + row(50).strokes;
assert.ok(near(b0.dak, ((9.98 - 5.70) + (21.80 - 17.40) + s0) / (2 * (25 - MARK) * 0.9144 / 10)), 'ΔΑΚ');
// The same race without mark15: as before (the 15 at 15 yd, the rate of the segment).
const anOld = G.swimAnalyze_(old), ro = d => anOld.rows.find(r => r.d === d);
assert.ok(near(ro(15).vel, 15 * 0.9144 / 5.70) && near(ro(20).vel, 5 * 0.9144 / (7.48 - 5.70)), 'without mark15 as before');
assert.ok(!ro(20).srLength, 'without mark15 the rate of the segment');
assert.ok(near(anOld.blocks[0].dakWindow, 2 * 10 * 0.9144 / 10));

// 3. The sheet: the place of the mark in column A (16.4), the formulas from it, the labels.
const layout = G.swimBuildLayout_(race, an, {});
const g = layout.grid, T0 = layout.T0;
const i15 = an.rows.findIndex(r => r.d === 15), i20 = an.rows.findIndex(r => r.d === 20);
assert.ok(near(g.get(T0 + i15, 1).v, MARK) && g.get(T0 + i15, 1).fmt === '0.0', 'column A: 16.4 at the 15');
assert.strictEqual(g.get(T0 + i20, 1).v, 20);
assert.ok(/^=IF\(OR\(H\d+="",H\d+=0,K\d+=""\),"",IF\(ABS\(H\d+-[\d.]+\)<=0\.25,[\d.]+,/.test(g.get(T0 + i20, 9).v), 'the rate of the length in column I: ' + g.get(T0 + i20, 9).v);
const texts = Object.values(g.cells).filter(c => typeof c.v === 'string').map(c => c.v);
assert.ok(texts.some(t => /^ΕΚΚΙΝΗΣΗ 0-16\.4YD$/.test(t)), 'the tile of the start: ' + texts.filter(t => /ΕΚΚΙΝΗΣΗ/.test(t)));
assert.ok(texts.some(t => t === 'Χρόνος -5/+16.4yd (s)'), 'the turns');
assert.ok(texts.some(t => t === 'Χρόνος 16.4yd (sec)'), 'the start');
// (The last 15 yd before the finish are 15 yd: no checkpoint there in a pool in yards, the column of the finish stays empty.)
const left = texts.filter(t => /(^|[^0-9.,])15yd/.test(t) && !/τελευταίων 15yd/.test(t));
assert.ok(!left.length, 'no «15yd» left: ' + left);
assert.ok(texts.some(t => /16\.4yd\)· η StrRate από όλους τους κύκλους/.test(t)), 'the note');
// The ΔΑΚ of the sheet from the mark: ÷ (2 × 8.5958 × 0.9144 / 10).
const per50 = layout.per50;
assert.ok(per50 && String(g.get(per50.first, 8).v).indexOf('/' + String(Math.round(2 * (25 - MARK) * 0.9144 / 10 * 1e6) / 1e6) + ')') > 0, 'ΔΑΚ formula: ' + g.get(per50.first, 8).v);

// 4. The PDF and the slides: 16.4 everywhere the 15 of the start and of the turns is, never «15 yd».
const x = G.SwimV2.fromScript(race, an, {});
assert.ok(near(x.ev.mark, MARK), 'ev.mark');
const doc = G.SwimV2.document(x, {});
const html = doc.html.replace(/<style>[\s\S]*?<\/style>/, '');
assert.ok(!/NaN|undefined|Infinity/.test(html), 'no NaN');
['16.4–20', '0–16.4', 'Εκκίνηση 16.4 yd', '−5/+16.4', 'Τοίχος<br>→ +16.4', 'Η συχνότητα από όλους τους κύκλους του μήκους.', 'από τα 16.4 yd ως τον τοίχο'].forEach(t =>
  assert.ok(html.indexOf(t) >= 0, 'the PDF has «' + t + '»'));
assert.ok(!/(^|[^0-9.,])15 yd/.test(html.replace(/<[^>]+>/g, ' ')), 'no «15 yd»: ' + (html.replace(/<[^>]+>/g, ' ').match(/.{40}[^0-9.,]15 yd.{20}/) || [''])[0]);
assert.ok(!/>15–20</.test(html) && !/0–15 yd/.test(html), 'no 15–20');
const sl = G.SwimV2.slides(x, {});
const slText = (sl.html + sl.social).replace(/<style>[\s\S]*?<\/style>/g, '');
assert.ok(slText.indexOf('16.4 yd') >= 0 && !/(^|[^0-9.,])15 yd/.test(slText.replace(/<[^>]+>/g, ' ')), 'the slides');
// In English the same, without Greek.
const en = G.swimWithLang_('en', () => G.SwimV2.document(G.SwimV2.fromScript(race, an, {}), {}).html);
assert.ok(en.indexOf('16.4–20') >= 0 && en.indexOf('Start 16.4 yd') >= 0, 'English: ' + (en.match(/.{20}16\.4.{20}/) || [''])[0]);
assert.ok(G.SwimV2.missing ? G.SwimV2.missing().length === 0 : true, 'English: nothing missing ' + (G.SwimV2.missing ? G.SwimV2.missing().slice(0, 3) : ''));

// 5. The same race without mark15: its PDF as before (15).
const xOld = G.SwimV2.fromScript(old, anOld, {});
assert.strictEqual(xOld.ev.mark, undefined);
const htmlOld = G.SwimV2.document(xOld, {}).html;
assert.ok(htmlOld.indexOf('15–20') >= 0 && htmlOld.indexOf('16.4') < 0, 'without mark15 as before');

// 5b. The sheet's pages of the 2nd version (without a browser): the phases with 16.4.
const dv = G.swimV2Data_(race, an, {}, {});
assert.ok(dv.m15race && G.swimV2PhaseRange_({ kind: 'start', from: 0, to: 15 }, 'yd', dv) === '0–16.4yd', 'phase range');
assert.strictEqual(G.swimV2PhaseRange_({ kind: 'turn', group: true, count: 3 }, 'yd', dv), '3 × −5/+16.4yd');
assert.strictEqual(G.swimV2PhaseRange_({ kind: 'start', from: 0, to: 15 }, 'yd', G.swimV2Data_(old, anOld, {}, {})), '0–15yd');

// 5c. A race to compare with in yards without mark15 (an older analysis, a reference) takes the mark of the race.
const ref = G.swimSameMark_(G.swimNormalizeRace_(base), race);
assert.ok(near(ref.mark15, MARK), 'the reference with the mark of the race');
assert.strictEqual(G.swimSameMark_(G.swimNormalizeRace_(base), old).mark15, undefined, 'not from a race without it');
assert.strictEqual(G.swimSameMark_(m50, race).mark15, undefined, 'not in metres');

// 6. Through the web app: the race with mark15 is kept with it (its PB and the summary of later races).
const call = body => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({ token: 'tok', app: 'kinovea-swim' }, body)) } }).text);
const res = call({ action: 'update', race: withMark });
assert.ok(res.ok, JSON.stringify(res).slice(0, 300));
const r15 = res.rows.find(r => r.d === 15);
assert.ok(near(r15.vel, 15 / 5.70), 'the response');
console.log('test_yards: the 15 m mark at 16.4 yd, the rate of the length, the labels; without mark15 and in metres as before');
