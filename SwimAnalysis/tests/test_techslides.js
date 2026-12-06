// 2.39.0: the slides of a technique analysis (the starts and the turns of a training video) for the package of Kinovea 2.53.0: asked with
// the PDF of the sheet ('slides'), made by SwimV2.techSlides from swimTechSlideData_, with the numbers of the PDF: the tiles at a glance
// as the tiles of its first page (the same values, decimals, Δ and colours with the previous analysis and elite), the attempts as its
// table of the values of each attempt (the value of the cell shown with its format, the mean of the cells), the best start and turn as
// the panel of Kinovea in the PDF (BestPhase). The video (16:9) and the posts (4:5, the analysis's own numbers only), the frames of the
// snapshots as {{SNAP:id}} (Kinovea puts them in), the seconds of each slide, the English. FICTIONAL athletes and values only.
'use strict';
const assert = require('assert');
const { makeContext } = require('./mock_gas');

const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [500301, 'ΦΑΝΤΑΣΤΙΚΟΣ ΚΟΛΥΜΒΗΤΗΣ', 'Ανδρών'], [500302, 'ΦΑΝΤΑΣΤΙΚΗ ΚΟΛΥΜΒΗΤΡΙΑ', 'Γυναικών']] });
G.swimShowConnectionInfo = () => {};
G.swimSetup();
const V2 = G.SwimV2;
const call = body => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({ token: 'tok', app: 'kinovea-swim' }, body)) } }).text);
const reports = G._all[Object.keys(G._all).find(k => k !== 'DATA')];
const sheetOf = r => reports.getSheets().find(s => s.getSheetId() === r.sheetId);
const cell = (sh, r, c) => { const x = sh._cells[r + ':' + c]; return x ? x.v : undefined; };
const F = V2.fmt.F, S = V2.fmt.S;
const ID = /\{\{SNAP:([0-9A-Za-z_\-]{1,64})\}\}/g;
const sections = (html, kind) => html.split('<section').slice(1).filter(s0 => s0.startsWith(` class="sl ${kind}`));

const { startValues, turnValues, hex, analysis } = require('./slides/tech_analyses');

// ---- 1) The previous analysis (sent before) and today's with the comparisons, as the package asks for its PDF.
let r = call({ action: 'update', race: analysis('tsP', '12.11.2026', { k: 0.06 }) });
assert.ok(r.ok, JSON.stringify(r));
const elite = { type: 'final', label: 'Τελικός δείγμα', values: { start: startValues(-0.04), turn: turnValues(-0.08) } };
const today = analysis('tsA', '05.12.2026', { extra: { compare: { techPrev: 'auto', techElite: elite } } });
r = call({ action: 'pdf', race: today, slides: true });
assert.ok(r.ok && r.pdf && r.pdf.url, 'the PDF of the sheet as always: ' + JSON.stringify(r).slice(0, 300));
assert.ok(r.techSlides && !r.techSlidesError, 'the slides with it: ' + (r.techSlidesError || ''));
const ts = r.techSlides, html = ts.html;
assert.strictEqual(ts.video, 6, 'six slides for the video');
assert.strictEqual(ts.social, 5, 'five posts');
assert.strictEqual(sections(html, 'v').length, 6);
assert.strictEqual(sections(html, 's').length, 5);
assert.strictEqual(r.version, '2.39.0');
const titleOf = s0 => (s0.match(/<h1><span class="tmark"><\/span>([^<]*)<\/h1>/) || [])[1];
assert.deepStrictEqual(sections(html, 'v').map(titleOf), ['Με μια ματιά', 'Εκκίνηση', 'Στροφή', 'Οι προσπάθειες', 'Στιγμιότυπα', 'Αξιολόγηση τεχνικής'], 'the slides of the video');
assert.deepStrictEqual(sections(html, 's').map(titleOf), [undefined, 'Εκκίνηση', 'Στροφή', 'Οι προσπάθειες', 'Στιγμιότυπα'], 'the posts (the cover first)');
// The seconds of the slides of the video (Kinovea 2.50.0 reads them): the glance and the evaluation 8, the others 6.
assert.deepStrictEqual(sections(html, 'v').map(s0 => Number((s0.match(/data-seconds="(\d+)"/) || [])[1])), [8, 6, 6, 6, 6, 8]);
assert.ok(sections(html, 's').every(s0 => !/data-seconds/.test(s0)), 'the posts do not ask for seconds');
// The logo on every slide and post, the frame of the video on the cover.
assert.strictEqual((html.match(/src="\{\{LOGO\}\}"/g) || []).length, 11);
assert.ok(sections(html, 's')[0].indexOf('{{FRAME}}') < 0 && html.indexOf('url({{FRAME}})') > 0, 'the frame of the cover from the styles');
assert.ok(!/NaN|undefined|Infinity|\[object|null(?![a-zA-Zά-ώ])/.test(html.replace(/<style>[\s\S]*?<\/style>/g, '')), 'no missing value written');

// ---- 2) The tiles at a glance: the same as the tiles of the first page of the PDF (the sheet the request made).
const sh = sheetOf(r);
const data = G.swimTechSlideData_(G.swimNormalizeRace_(JSON.parse(JSON.stringify(today))), { techCompare: G.swimTechCompare_(G.swimNormalizeRace_(JSON.parse(JSON.stringify(today)))) });
const CAP = { blockTime: 'ΑΠΟΔΕΣΜΕΥΣΗ', t15: 'ΣΤΑ 15Μ.', entryDist: 'ΕΙΣΟΔΟΣ ΚΕΦΑΛΙΟΥ', turnTime: 'ΧΡΟΝΟΣ ΣΤΡΟΦΗΣ', out15: 'ΤΟΙΧΟΣ → +15Μ.', inOut15: '-5 → +15Μ.' };
assert.deepStrictEqual(Array.from(data.tiles, t => t.key), ['blockTime', 't15', 'entryDist', 'turnTime', 'out15', 'inOut15'], 'the tiles of the PDF');
const cells = Object.keys(sh._cells).map(k => { const [rr, cc] = k.split(':').map(Number); return { r: rr, c: cc, v: sh._cells[k].v }; });
const capRow = cells.find(x => x.v === 'ΑΠΟΔΕΣΜΕΥΣΗ').r;
const glance = sections(html, 'v')[0];
data.tiles.forEach(t => {
  const at = cells.find(x => x.r === capRow && x.v === CAP[t.key]);
  assert.ok(at, 'the tile ' + t.key + ' in the PDF');
  assert.ok(Math.abs(cell(sh, capRow + 1, at.c) - t.v) < 1e-9, t.key + ': the value of the PDF ' + cell(sh, capRow + 1, at.c) + ', the slide ' + t.v);
  // The line under it (the PDF with a decimal comma), the previous analysis and elite with their Δ.
  const sub = cell(sh, capRow + 2, at.c);
  assert.ok(glance.indexOf(sub.replace(/(\d),(\d)/g, '$1.$2')) > 0, t.key + ': «' + sub + '» on the slide');
  [[t.prev, 3], [t.elite, 4]].forEach(([side, k]) => {
    const text = cell(sh, capRow + k, at.c), d = cell(sh, capRow + k, at.c + 1);
    assert.strictEqual(text.replace(/(\d),(\d)/g, '$1.$2'), side.label + ' ' + F(side.v, t.n), t.key + ': the line of ' + side.label);
    assert.ok(Math.abs(d - side.d) < 1e-9, t.key + ': the Δ of the PDF ' + d + ', the slide ' + side.d);
    const chip = `<span class="chip ${side.st === 'g' ? 'g' : side.st === 'r' ? 'l' : 'n'}">${S(side.d, t.n)}</span>`;
    assert.ok(glance.indexOf(`${side.label} ${F(side.v, t.n)} ${chip}`) > 0, t.key + ': ' + side.label + ' on the slide');
  });
  assert.ok(glance.indexOf(`<div class="val">${F(t.v, t.n)}`) > 0, t.key + ': the value on the slide');
});
// The colours: the release 0.69 against 0.75 (better: blue), against elite 0.64 (worse: orange); the entry 3.6 against 3.5 (better).
assert.strictEqual(data.tiles[0].prev.st, 'g');
assert.strictEqual(data.tiles[0].elite.st, 'r');
assert.strictEqual(data.tiles[2].prev.st, 'g');
assert.strictEqual(data.tiles[2].n, 1, 'the distances of the tiles with one decimal, as the PDF');
// The evaluation: as the tile of the PDF (good/scored, %), each kind, the previous one with its Δ.
const evRow = cells.find(x => x.v === 'ΑΞΙΟΛΟΓΗΣΗ');
assert.ok(evRow, 'the tile of the evaluation in the PDF');
assert.strictEqual(cell(sh, evRow.r + 1, evRow.c), data.eval.good + '/' + data.eval.scored);
assert.strictEqual(data.eval.good + '/' + data.eval.scored, '8/11', 'the evaluation: ' + data.eval.good + '/' + data.eval.scored);
assert.deepStrictEqual(JSON.parse(JSON.stringify([data.eval.byKind.start, data.eval.byKind.turn])), [{ good: 3, scored: 4 }, { good: 5, scored: 7 }]);
assert.ok(glance.indexOf('8<small>/11</small>') > 0 && glance.indexOf('σωστά · 73%') > 0, 'the evaluation on the slide');
assert.ok(data.eval.prev && data.eval.prev.good === 6 && data.eval.prev.scored === 11 && data.eval.prev.d === 2 && data.eval.prev.st === 'g', 'the previous one: ' + JSON.stringify(data.eval.prev));
assert.ok(glance.indexOf('12/11 6/11 <span class="chip g">+2</span>') > 0, 'the previous one on the slide, as the PDF');
assert.strictEqual(cell(sh, evRow.r + 3, evRow.c), '12/11 6/11', 'the previous one in the PDF');
// The key under the tiles: who the previous analysis and elite are.
assert.ok(glance.indexOf('η προηγούμενη ανάλυση του ίδιου αθλητή (12.11.2026)') > 0 && glance.indexOf('<b class="kk">elite</b>Τελικός δείγμα') > 0, 'the key');

// ---- 3) The attempts: as the table of the values of each attempt in the PDF (the value of its cell, shown with its format).
const tableRow = (label, kind) => {
  const title = kind === 'turn' ? 'Στροφές: τιμές ανά προσπάθεια (χρόνοι από την επαφή στον τοίχο)' : 'Εκκινήσεις: τιμές ανά προσπάθεια (χρόνοι από το σήμα)';
  const t0 = cells.find(x => x.v === title).r;
  return cells.filter(x => x.v === label && x.r > t0).sort((a, b) => a.r - b.r)[0].r;
};
[['start', 'blockTime', 'Αποδέσμευση (μπροστινό πόδι) (s)'], ['start', 'entryDist', 'Απόσταση εισόδου κεφαλιού (μ.)'], ['start', 't15', 'Χρόνος στα 15μ. (s)'],
  ['turn', 'in5', 'Προσέγγιση: -5 → τοίχος (s)'], ['turn', 'out15', 'Τοίχος → +15μ. (s)'], ['turn', 'breakoutDist', 'Απόσταση εξόδου (κεφάλι) (μ.)']].forEach(([kind, key, label]) => {
  const row = tableRow(label, kind), list = kind === 'turn' ? data.turns : data.starts;
  list.forEach((a, j) => assert.ok(Math.abs(cell(sh, row, 4 + j) - a.v[key]) < 1e-9, `${kind} ${key} ${j + 1}: the PDF ${cell(sh, row, 4 + j)}, the slide ${a.v[key]}`));
  const mean = list.reduce((s0, a) => s0 + a.v[key], 0) / list.length;
  assert.ok(Math.abs(data.means[kind].v[key] - mean) < 1e-9, `${kind} ${key}: the mean of the cells`);
});
const attemptsV = sections(html, 'v')[3];
assert.ok(attemptsV.indexOf(`<td class="c">${F(data.starts[1].v.entryDist, 2)}</td>`) > 0 && F(data.starts[1].v.entryDist, 2) === '3.54', 'a distance of an attempt with two decimals, as the table of the PDF');
assert.ok(attemptsV.indexOf(`<td>${F(data.means.start.v.entryDist, 2)}</td>`) > 0 && F(data.means.start.v.entryDist, 2) === '3.61', 'the mean of the cells (3.62, 3.54, 3.66)');
assert.strictEqual((attemptsV.match(/class="bst"/g) || []).length, 2, 'the best of each kind marked');
// The best start and turn: as the panel of Kinovea in the PDF (the 15, −5 → +15).
assert.strictEqual(data.best.start, 2, 'the best start: the 3rd (6.03 at 15)');
assert.strictEqual(data.best.turn, 1, 'the best turn: the 2nd (9.42)');
assert.strictEqual(data.bestKey.start, 't15');
assert.strictEqual(data.bestKey.turn, 'inOut15');
const startV = sections(html, 'v')[1];
assert.ok(startV.indexOf('Η καλύτερη από 3 (3η)') > 0 && startV.indexOf('<div class="val">6.03<small> s</small></div><div class="sub">μ.ό. 3: 6.06</div>') > 0, 'the start: the best with the mean');
assert.ok(startV.indexOf('Υποβρύχια φάση · 6 δελφ.') > 0 && startV.indexOf('3.69 <tspan') > 0 && startV.indexOf('1.94 <tspan') > 0, 'the strip of the start with its speeds');
assert.ok(startV.indexOf('Ταχύτητα ανά 5 μ.') > 0 && startV.indexOf('3.05<small> m/s</small>') > 0, 'the speed by 5');
const turnV = sections(html, 'v')[2];
assert.ok(turnV.indexOf('Η καλύτερη από 3 (2η)') > 0 && turnV.indexOf('−2.62 s') > 0 && turnV.indexOf('Προσέγγιση') > 0, 'the turn: −5 before the wall');
assert.ok(turnV.indexOf(F(5 / 2.62)) > 0, 'the speed of the approach (5 / the −5)');

// ---- 4) The snapshots: the frames of Kinovea ({{SNAP:id}}) of the snapshots (not of the errors of an evaluation), the angle of the same frame.
const snapIds = Array.from(html.matchAll(ID)).map(m => m[1]);
assert.deepStrictEqual(Array.from(new Set(snapIds)), [hex('tsAsa'), hex('tsAtc')], 'the snapshots, not the frame of an error');
const snapsV = sections(html, 'v')[4];
assert.ok(snapsV.indexOf('Γωνία γονάτου μπροστινού ποδιού</i><em>132°</em>') > 0 && snapsV.indexOf('Γωνία σε άλλο καρέ') < 0, 'the angle of the same frame only');
assert.ok(snapsV.indexOf('Εκκίνηση 1 · Βατήρας') > 0 && snapsV.indexOf('Στροφή 2 · Επαφή') > 0, 'the attempt and the stage of each');

// ---- 5) The evaluation: done well (in every attempt), to improve (the errors, how many times).
const evalV = sections(html, 'v')[5];
assert.ok(evalV.indexOf('Σημείο στροφής τρία <em class="xn">2/2</em>') > 0, 'an error in both turns: 2/2');
assert.ok(evalV.indexOf('Σημείο εκκίνησης τρία') > 0 && evalV.indexOf('<small>Διόρθωση τρία</small>') > 0, 'an error with what to correct');
assert.ok(/✓ Σωστά[\s\S]*Σημείο στροφής τέσσερα[\s\S]*↗ Να βελτιωθούν/.test(evalV), 'a point done well (the not applicable one does not count)');
assert.ok(evalV.indexOf('12/11: 6/11 <span class="chip g">+2</span>') > 0, 'the previous score');

// ---- 6) The posts: the analysis's own numbers only (no previous analysis, no elite, no evaluation).
const posts = sections(html, 's').join('');
assert.ok(!/12\/11|elite|Τελικός δείγμα|Αξιολόγηση|chip/.test(posts), 'no comparison in the posts');
assert.ok(posts.indexOf('ΕΚΚΙΝΗΣΕΙΣ &amp; ΣΤΡΟΦΕΣ') > 0 && posts.indexOf('ΦΑΝΤΑΣΤΙΚΟΣ ΚΟΛΥΜΒΗΤΗΣ') > 0 && posts.indexOf('Όμιλος Δείγμα') > 0, 'the cover');
assert.ok(posts.indexOf('Εκκίνηση · 15 μ.') > 0 && posts.indexOf('<div class="big">6.03</div>') > 0 && posts.indexOf('Στροφή · −5 → +15 μ.') > 0 && posts.indexOf('<div class="big">9.42</div>') > 0, 'the best start and turn on the cover');

// ---- 7) Only what there is: one turn of a swimmer, no comparison, no evaluation; a start without the 15 does not win.
r = call({ action: 'pdf', race: analysis('tsB', '06.12.2026', { starts: [], turns: [0], noEvals: true, athlete: 'ΦΑΝΤΑΣΤΙΚΗ ΚΟΛΥΜΒΗΤΡΙΑ', athleteId: '500302', gender: 'Γυναικών' }), slides: true });
assert.ok(r.techSlides, 'one turn: ' + (r.techSlidesError || ''));
assert.deepStrictEqual(sections(r.techSlides.html, 'v').map(titleOf), ['Με μια ματιά', 'Στροφή', 'Στιγμιότυπα'], 'one turn: no attempts, no evaluation');
assert.deepStrictEqual(sections(r.techSlides.html, 's').map(titleOf), [undefined, 'Στροφή', 'Στιγμιότυπα']);
const bodyB = r.techSlides.html.replace(/<style>[\s\S]*?<\/style>/g, '');
assert.ok(bodyB.indexOf('ΣΤΡΟΦΕΣ') > 0 && bodyB.indexOf('μία προσπάθεια') > 0 && bodyB.indexOf('class="chip') < 0 && bodyB.indexOf('class="kk"') < 0, 'no comparison');
assert.ok(sections(r.techSlides.html, 'v')[0].indexOf('οι τιμές της προσπάθειας') > 0, 'the values of the attempt (not means)');
const noT15 = analysis('tsC', '06.12.2026', { turns: [], noEvals: true, startPatch: i => i === 1 ? { t15: undefined, t10: 3.0 } : {} });
noT15.tech.phases[1].values = JSON.parse(JSON.stringify(noT15.tech.phases[1].values));
const dC = G.swimTechSlideData_(G.swimNormalizeRace_(JSON.parse(JSON.stringify(noT15))), {});
assert.strictEqual(dC.best.start, 2, 'the best start by the 15 (the 2nd has the fastest 10 but no 15)');
// Not asked: no slides; a race (not a training video): never these.
r = call({ action: 'pdf', race: analysis('tsD', '06.12.2026', {}) });
assert.ok(r.ok && !r.techSlides && !r.techSlidesError, 'no slides when not asked');

// ---- 8) Yards: the distances in yd; the English: every text has its English, no Greek but the names that came with the analysis.
r = call({ action: 'pdf', race: analysis('tsY', '06.12.2026', { yd: true }), slides: true });
assert.ok(r.techSlides && r.techSlides.html.indexOf('11.20 yd') > 0 && r.techSlides.html.indexOf('Ταχύτητα ανά 5 yd') > 0, 'yards');
r = call({ action: 'pdf', race: today, slides: true, lang: 'en' });
assert.ok(r.techSlides, 'in English: ' + (r.techSlidesError || ''));
G.SWIM_LANG_ = 'en';
const missing = V2.missing().filter(k => /[Ͱ-Ͽ]/.test(k) && sections(r.techSlides.html, 'v').concat(sections(r.techSlides.html, 's')).length);
G.SWIM_LANG_ = 'el';
const DATA = new Set(['ΦΑΝΤΑΣΤΙΚΟΣ', 'ΚΟΛΥΜΒΗΤΗΣ', 'Όμιλος', 'Δείγμα', 'Προπόνηση', 'δείγμα', 'Τελικός', 'Θέση', 'στον', 'βατήρα', 'Γωνία', 'γονάτου',
  'μπροστινού', 'ποδιού', 'Αποκόλληση', 'από', 'τον', 'τοίχο', 'γονάτων', 'στην', 'επαφή', 'Σχόλιο', 'Σημείο', 'εκκίνησης', 'ένα', 'δύο', 'τρία',
  'τέσσερα', 'στροφής', 'Διόρθωση', 'Βατήρας', 'Επαφή', 'Δ']);
const enBody = r.techSlides.html.replace(/<style>[\s\S]*?<\/style>/g, '').replace(/<[^>]+>/g, ' ');
const greek = Array.from(new Set((enBody.match(/[Ͱ-Ͽἀ-῿]+/g) || []).filter(w => !DATA.has(w))));
assert.deepStrictEqual(greek, [], 'Greek in the English slides');
assert.deepStrictEqual(missing.filter(k => !/^(Θέση|Αποκόλληση|Γωνία)/.test(k)), [], 'every text with its English');
assert.ok(r.techSlides.html.indexOf('<html lang="en">') > 0 && r.techSlides.html.indexOf('At a glance') > 0 && r.techSlides.html.indexOf('TECHNIQUE ANALYSIS') > 0, 'the English slides');
assert.strictEqual(r.techSlides.video + ':' + r.techSlides.social, '6:5', 'the same slides in English');

console.log('test_techslides OK: the tiles and the attempts as the PDF, the best as the panel, the snapshots, the evaluation, the posts, one turn, yards, English');
