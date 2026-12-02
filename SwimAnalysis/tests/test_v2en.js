// (2.34.0) The report of the 2nd version in English: the pages (full and short), the slides and the posts of every fictional event
// (report_v2/rv2_races.js) with the PB and the reference, with the reference only and with none. Every text has its English
// (SwimV2.missing() empty), no Greek word is left but the names that came with the race, no NaN / undefined, the same pages, tables,
// charts and slides as in Greek (the tags and their classes in the same order: only the words change), the Greek as before (the same
// pages with the language back to Greek), and the web app answers an English request with the pages (not the PDF of the sheet).
// Fictional races and names only.
'use strict';
const assert = require('assert');
const { makeContext } = require('./mock_gas');
const { all } = require('./report_v2/rv2_races');

const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [990001, 'Αθλητής Δείγμα', 'Ανδρών']] });
const V2 = G.SwimV2;
const BAD = /NaN|undefined|Infinity|\[object|null(?![a-zA-Zά-ώ])/;
const GREEK = /[Ͱ-Ͽἀ-῿]+/g;
// The names of the fictional races (athletes, teams, competitions, places) and Δ, the sign of a difference in both languages.
const DATA = new Set(['Δ', 'Αθλητής', 'Δείγμα', 'δείγμα', 'Αγώνας', 'Ομάδα', 'Πόλη', 'Όμιλος', 'Αναφορά', 'Ρεκόρ']);

function model(p, v, lang) {
  G.SWIM_LANG_ = lang;
  const race = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.race)));
  const cmp = {};
  if (v.pb) {
    const pr = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.pb)));
    cmp.pb = { race: pr, analysis: G.swimAnalyze_(pr), label: 'PB: δείγμα' };
  }
  if (v.ref) {
    const er = G.swimReferenceRace_(p.ref);
    cmp.elite = { race: er, analysis: G.swimAnalyze_(er), label: 'Αναφορά δείγμα' };
  }
  return V2.fromScript(race, G.swimAnalyze_(race), cmp);
}

function build(p, v, lang) {
  const x = model(p, v, lang);
  const out = { pages: V2.document(x, {}), short: V2.document(x, { short: 3 }), slides: V2.slides(x, {}), slidesShort: V2.slides(x, { short: 3 }) };
  G.SWIM_LANG_ = 'el';
  return out;
}

const body = h => h.replace(/<style>[\s\S]*?<\/style>/g, '');
const skeleton = h => body(h).match(/<\/?[a-zA-Z0-9]+(?:\s+class="[^"]*")?/g) || [];
const VARIANTS = [{ name: 'full', pb: true, ref: true }, { name: 'ref', pb: false, ref: true }, { name: 'none', pb: false, ref: false }];
let built = 0;
all().forEach(p => VARIANTS.forEach(v => {
  const tag = p.ev.key + '/' + v.name;
  const el = build(p, v, 'el'), en = build(p, v, 'en');
  ['pages', 'short', 'slides', 'slidesShort'].forEach(k => {
    const a = el[k].html, b = en[k].html;
    const bad = body(b).match(BAD);
    assert.ok(!bad, tag + ' ' + k + ': ' + (bad ? body(b).slice(Math.max(0, bad.index - 120), bad.index + 40) : ''));
    const words = (body(b).replace(/<[^>]+>/g, ' ').match(GREEK) || []).filter(w => !DATA.has(w));
    assert.deepStrictEqual(Array.from(new Set(words)), [], tag + ' ' + k + ': Greek in the English');
    assert.deepStrictEqual(skeleton(b), skeleton(a), tag + ' ' + k + ': the same pages in both languages');
    assert.ok(b.indexOf('<html lang="en">') >= 0 && a.indexOf('<html lang="el">') >= 0, tag + ' ' + k + ': the language of the page');
  });
  assert.strictEqual(en.pages.pages, el.pages.pages, tag + ': the same number of pages');
  assert.strictEqual(en.slides.video + ':' + en.slides.social, el.slides.video + ':' + el.slides.social, tag + ': the same slides and posts');
  // The posts: the race's own numbers, never the PB or the reference (as in Greek, test_slides.js).
  const posts = en.slides.html.slice(en.slides.html.search(/<section class="sl s[ "]/));
  assert.ok(!/\bRef\.|\breference\b|\bReference\b|\bPB\b|personal best|team record/.test(body(posts)), tag + ': a comparison in the posts');
  // The Greek as it was: the same pages again after the English.
  const again = build(p, v, 'el');
  assert.strictEqual(again.pages.html, el.pages.html, tag + ': the Greek after the English');
  built++;
}));
assert.deepStrictEqual(V2.missing(), [], 'texts without English');
assert.ok(built >= 150, 'built ' + built);

// The words of the zones and of the strokes as the video says them (Kinovea SwimLangEnglish: SPI, HIGH, MEDIUM, LOW).
const en = V2.english();
['ΔΑΚ', 'ΥΨΗΛΟ', 'ΜΕΤΡΙΟ', 'ΧΑΜΗΛΟ', 'Ελεύθερο', 'Ύπτιο', 'Πρόσθιο', 'Πεταλούδα'].forEach((k, i) =>
  assert.strictEqual(en[k], ['SPI', 'HIGH', 'MEDIUM', 'LOW', 'Freestyle', 'Backstroke', 'Breaststroke', 'Butterfly'][i], k));

// The web app: a request in English with v2 answers with the pages in English (until 2.33.0 the PDF of the sheet).
G.swimShowConnectionInfo = () => {};
G.swimSetup();
const post = b => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({}, b, { token: 'tok', app: 'kinovea-swim' })) } }).text);
const first = all()[0];
const race = JSON.parse(JSON.stringify(first.race));
race.lang = 'en';
const r = post({ action: 'pdf', race, v2: true, slides: true, pdfParts: { short: true, full: true, separate: true } });
assert.ok(r.ok && r.v2 && r.v2.html, 'the pages in English: ' + JSON.stringify(r).slice(0, 300));
assert.ok(r.v2.html.indexOf('<html lang="en">') >= 0 && /Final time/.test(r.v2.html), 'English pages');
assert.ok(r.v2.slides && /Final time/.test(r.v2.slides.html), 'English slides');
assert.strictEqual(G.SWIM_LANG_, 'el', 'the language back to Greek after the request');
const rEl = post({ action: 'pdf', race: JSON.parse(JSON.stringify(first.race)), v2: true });
assert.ok(rEl.ok && rEl.v2 && rEl.v2.html.indexOf('<html lang="el">') >= 0 && /Τελικός χρόνος/.test(rEl.v2.html), 'Greek pages');
console.log('v2 in English: ' + built + ' reports × 4 (pages, short, slides, short slides), ' + Object.keys(en).length + ' texts; the web app in both languages');
