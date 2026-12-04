// test_cmpkey.js (2.38.0): who the PB and the reference are, on the slides and on the pages (the analyst: «να φαίνεται κάπου από ποιον
// αθλητή αναφορά την διοργάνωση και από το ατομικό ρεκόρ … από ποια διοργάνωση με ημερομηνία», «πιο μεγάλα και πιο έντονα»): the
// competition and the date of the PB, the athlete and the competition of the reference; at the foot of the slides of the video that
// compare (two lines; not the slide at a glance, the legs and the exchanges of a relay, the posts), in the key of the indicators of the
// first page (in place of the note under them) and at the foot of the other pages. Without them as before. Fictional races and names only
// (report_v2/rv2_races.js).
'use strict';
const assert = require('assert');
const { makeContext } = require('./mock_gas');
const { all } = require('./report_v2/rv2_races');

const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [990001, 'Αθλητής Δείγμα', 'Ανδρών']] });
const V2 = G.SwimV2;
const PB = { competition: 'Χειμερινό Πρωτάθλημα δείγμα', date: '15.2.2026' };
const REF = { name: 'Αθλητής Αναφοράς', source: 'Ευρωπαϊκό Πρωτάθλημα δείγμα 2026 · Τελικός' };
const NB = ' ';
const PB_TEXT = 'Χειμερινό Πρωτάθλημα δείγμα</span><span class="c-d">' + NB + '· 15.2.2026</span>';
const REF_TEXT = 'Αθλητής Αναφοράς · Ευρωπαϊκό Πρωτάθλημα δείγμα 2026 · Τελικός</span>';
const OLD_FOOT = 'Kinovea Swim · Ανάλυση αγώνα · Αγώνας δείγμα';

/** The model of the report of a fictional race: its PB from another fictional competition, its reference of the sheet (or ref). */
function model(raw, p, v, ref) {
  const race = G.swimNormalizeRace_(JSON.parse(JSON.stringify(raw)));
  const cmp = {};
  if (v.pb) {
    const pr = G.swimNormalizeRace_(Object.assign(JSON.parse(JSON.stringify(p.pb)), PB));
    cmp.pb = { race: pr, analysis: G.swimAnalyze_(pr), label: 'PB: ' + G.swimRaceLabel_(pr, G.swimAnalyze_(pr)) };
  }
  if (v.ref) {
    const rr = Object.assign(JSON.parse(JSON.stringify(p.ref)), ref || REF);
    const er = G.swimReferenceRace_(rr);
    cmp.elite = { race: er, analysis: G.swimAnalyze_(er), label: rr.name, who: G.swimRefWho_(rr) };
  }
  return V2.fromScript(race, G.swimAnalyze_(race), cmp);
}

/** The key of the comparisons has the PB and the reference that are there, with who they are. */
function keyHas(part, v, relay, tag) {
  const pbName = relay ? 'Ρεκ. ομάδας' : 'ΑΡ';
  assert.strictEqual(part.indexOf('<b>' + pbName + '</b>') >= 0 && part.indexOf(PB_TEXT) >= 0, !!v.pb, tag + ': the PB in the key');
  assert.strictEqual(part.indexOf('<b>Αναφορά</b>') >= 0 && part.indexOf(REF_TEXT) >= 0, !!v.ref, tag + ': the reference in the key');
}

const VARIANTS = [{ name: 'full', pb: true, ref: true }, { name: 'pb', pb: true }, { name: 'ref', ref: true }, { name: 'none' }];
const NO_KEY = ['gl', 'lgs', 'xsl'];
let slides = 0, keyed = 0, pages = 0;
all().forEach(p => VARIANTS.forEach(v => {
  const x = model(p.race, p, v);
  const tag = p.ev.key + '/' + v.name, relay = !!p.race.relay, any = !!(v.pb || v.ref);
  // The slides of the video: the key at the foot of those that compare, in two lines in place of the name of the report.
  const r = V2.slides(x, {});
  const secs = r.html.replace(/<style>[\s\S]*?<\/style>/, '').split('<section').slice(1);
  secs.forEach((s0, i) => {
    const m0 = s0.match(/^ class="sl (v|s)( [^"]*)?"/);
    assert.ok(m0, tag + ': section ' + i);
    const cls = (m0[2] || '').trim(), foot = s0.slice(s0.indexOf('<div class="sl-ft'));
    const want = m0[1] === 'v' && any && NO_KEY.indexOf(cls) < 0;
    assert.strictEqual(foot.indexOf('<span class="sl-k">') >= 0, want, tag + ': the key at the foot of slide ' + (i + 1) + ' (' + m0[1] + ' ' + cls + ')');
    if (want) {
      assert.ok(/^<div class="sl-ft k2"><span class="sl-k">/.test(foot), tag + ': the foot of two lines');
      keyHas(foot, v, relay, tag + ' slide ' + (i + 1));
      assert.ok(foot.indexOf(OLD_FOOT) < 0, tag + ': the key in place of the name of the report');
      keyed++;
    } else assert.ok(foot.indexOf('<span>' + OLD_FOOT + '</span>') >= 0, tag + ': the name of the report at the foot of slide ' + (i + 1));
    slides++;
  });
  // The pages: the key in the key of the indicators of the first page (no note under them) and at the foot of the others.
  const d = V2.document(x, {});
  const pg = d.html.split('<div class="page').slice(1);
  assert.strictEqual(pg.length, d.pages, tag);
  assert.strictEqual(pg[0].indexOf('<span class="k1">') >= 0, any, tag + ': the key of the first page');
  if (any) {
    keyHas(pg[0].slice(pg[0].indexOf('<span class="k1">'), pg[0].indexOf('<div class="box">', pg[0].indexOf('<span class="k1">'))), v, relay, tag + ' page 1');
    assert.ok(pg[0].indexOf('class="cmpn"') < 0, tag + ': no note under the indicators');
  } else assert.ok(/<div class="cmpn">Χωρίς (ΑΡ|ρεκόρ ομάδας) και αναφορά στην ανάλυση/.test(pg[0]), tag + ': the note without a comparison');
  assert.ok(pg[0].indexOf('<div class="pf"><span>' + OLD_FOOT + '</span>') >= 0, tag + ': the first page with the name of the report');
  pg.slice(1).forEach((s0, i) => {
    const foot = s0.slice(s0.indexOf('<div class="pf">'));
    const m1 = foot.match(/^<div class="pf"><span><span class="pf-k" style="font-size:([0-9.]+)px">/);
    assert.strictEqual(!!m1, any, tag + ': the key at the foot of page ' + (i + 2));
    if (m1) {
      assert.ok(Number(m1[1]) >= 9 && Number(m1[1]) <= 10.5, tag + ': its size ' + m1[1]);
      keyHas(foot, v, relay, tag + ' page ' + (i + 2));
    } else assert.ok(foot.indexOf(OLD_FOOT) >= 0, tag + ': the name of the report at the foot of page ' + (i + 2));
    pages++;
  });
}));

// A relay with its swimmers and the frames of its exchanges: the legs and the exchanges without the key (the race's own numbers), the team
// and the passings with it.
{
  const p = all().find(q => q.ev.key === 'lc-4x100-im');
  const at = d => (p.race.checkpoints.find(c0 => c0.d === d) || {}).t;
  const raw = Object.assign({}, p.race, { id: '0123456789abcdef0123456789abcd38', athlete: 'Ομάδα Δείγμα',
    relayLegs: [1, 2, 3, 4].map(n => ({ leg: n, style: ['bk', 'br', 'fly', 'fs'][n - 1], athlete: 'Κολυμβητής ' + 'ΑΒΓΔ'[n - 1], athleteId: '', match: '' })),
    relayExchanges: [1, 2, 3].map(n => ({ n, wall: 100 * n, touch: at(100 * n), touchSnap: 't' + n + 'x'.repeat(20), offSnap: 'o' + n + 'x'.repeat(20), entryDist: 3.3 })) });
  const r = V2.slides(model(raw, p, { pb: true, ref: true }), {});
  assert.strictEqual(r.kinds.join(','), 'overview,leg,exchange,leg,exchange,leg,exchange,leg,splits', 'the slides of the relay');
  const vids = r.html.split('<section').slice(1).filter(s0 => /^ class="sl v/.test(s0));
  const withKey = vids.map(s0 => s0.indexOf('<span class="sl-k">') >= 0);
  // (Array.from: the arrays of the script are of its own context.)
  assert.deepStrictEqual(withKey, Array.from(r.kinds, k0 => k0 === 'overview' || k0 === 'splits'), 'the key on the team and the passings only');
  keyHas(vids[0], { pb: true, ref: true }, true, 'relay team');
}

// The name of a reference with its competition in it: the source without what the name has, its date apart (never cut); its athlete,
// competition and date from the analysis it came from (swimRefWho_ with a Race ID of the index: test_v2.js).
{
  const p = all().find(q => q.ev.key === 'lc-200-fs');
  const x = model(p.race, p, { ref: true }, { name: 'EJC 2025 Final – 1ος', source: 'EJC 2025 · Final · 5.7.2025' });
  assert.deepStrictEqual(Object.assign({}, x.details.refFrom), { who: 'EJC 2025 Final – 1ος', where: '', when: '5.7.2025' }, 'the source without the name');
  const y = model(p.race, p, { ref: true }, { name: 'Αθλητής Αναφοράς', source: '' });
  assert.deepStrictEqual(Object.assign({}, y.details.refFrom), { who: 'Αθλητής Αναφοράς', where: '', when: '' }, 'a reference without its source');
  const z = V2.fromScript(G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.race))), G.swimAnalyze_(G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.race)))),
    { elite: { race: G.swimReferenceRace_(p.ref), analysis: G.swimAnalyze_(G.swimReferenceRace_(p.ref)), label: 'Όνομα μόνο' } });
  assert.deepStrictEqual(Object.assign({}, z.details.refFrom), { who: 'Όνομα μόνο', where: '', when: '' }, 'a reference of before (no swimRefWho_): its name');
  // A long name: the date in its own part (the competition is cut at its end, the date never).
  const w = model(p.race, p, { pb: true, ref: true }, { name: 'Αθλητής Αναφοράς Με Ένα Πολύ Μεγάλο Όνομα', source: 'Ολυμπιακοί Αγώνες δείγμα 2024 · Τελικός · 31.7.2024' });
  const sl = V2.slides(w, {}).html;
  assert.ok(sl.indexOf('Αθλητής Αναφοράς Με Ένα Πολύ Μεγάλο Όνομα · Ολυμπιακοί Αγώνες δείγμα 2024 · Τελικός</span><span class="c-d">' + NB + '· 31.7.2024</span>') > 0, 'the date of the reference apart');
}

// English: the names of the key in English, the data as they are; the key of the first page with «race».
{
  G.SWIM_LANG_ = 'en';
  try {
    const p = all().find(q => q.ev.key === 'lc-200-fs');
    const x = model(p.race, p, { pb: true, ref: true });
    const sl = V2.slides(x, {}).html, d = V2.document(x, {}).html;
    assert.ok(sl.indexOf('<b>PB</b>') > 0 && sl.indexOf('<b>Reference</b>') > 0 && sl.indexOf('<b>Αναφορά</b>') < 0, 'the key of the slides in English');
    assert.ok(sl.indexOf('Ευρωπαϊκό Πρωτάθλημα δείγμα 2026 · Final</span>') > 0, 'the round of the data in English, the rest as typed');
    assert.ok(/<span class="k1"><span class="kk"><span class="k a"><\/span>race<\/span>/.test(d) && d.indexOf('blue: better, orange: worse.') > 0, 'the key of the first page in English');
    assert.ok(/<div class="pf"><span><span class="pf-k"[^>]*>.*<b>PB<\/b>.*<\/span><span>Page 2 of \d+<\/span><\/div>/.test(d), 'the foot of the pages in English');
  } finally { G.SWIM_LANG_ = 'el'; }
}

assert.ok(slides > 1500 && keyed > 900 && pages > 1500, 'checked: ' + slides + ' slides, ' + keyed + ' with the key, ' + pages + ' pages');
console.log('test_cmpkey: ' + slides + ' slides (' + keyed + ' with the key of the PB and the reference), ' + pages + ' pages');
