// (2.26.0) The slides of the report: the pages as a presentation at the end of the video (16:9, 3 s each) and the posts for
// the social media (4:5). Every event of the templates with the PB and the reference, with the reference only, with none, and the
// short analysis: built without an error, without NaN / undefined, one slide for each page of the report in its order (the passings
// last), the posts with the race's own numbers only (no PB, no reference). Fictional races and names only (report_v2/rv2_races.js).
// (2.37.0) The race at a glance second (a race of one swimmer, also in the short one), 8 s in the video (data-seconds), and the 2nd post:
// its numbers those of the race and of the other slides (the passings, the ΔΑΚ of the first slide, the type of the pace).
'use strict';
const assert = require('assert');
const { makeContext } = require('./mock_gas');
const { all } = require('./report_v2/rv2_races');

const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [990001, 'Αθλητής Δείγμα', 'Ανδρών']] });
const V2 = G.SwimV2;
const BAD = /NaN|undefined|Infinity|\[object|null(?![a-zA-Zά-ώ])/;

function model(p, variant) {
  const race = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.race)));
  const cmp = {};
  if (variant.pb) {
    const pr = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.pb)));
    cmp.pb = { race: pr, analysis: G.swimAnalyze_(pr), label: 'PB: δείγμα' };
  }
  if (variant.ref) {
    const er = G.swimReferenceRace_(p.ref);
    cmp.elite = { race: er, analysis: G.swimAnalyze_(er), label: 'Αναφορά δείγμα' };
  }
  return V2.fromScript(race, G.swimAnalyze_(race), cmp);
}

const T = V2.fmt.T, F = V2.fmt.F;
/**
 * (2.37.0) The slide at a glance of a race of one swimmer: second, 8 s in the video (the only slide with its own seconds), the 2nd post; the
 * time to the end of each part that of the race (each segment of a 50, each 25 of a 100, each 50 or group of 50s beyond), the same as on the
 * slide of the passings when they go by the same parts; the race in the last row (its time, strokes, rate, cycle length, ΔΑΚ); its ΔΑΚ the
 * one of the first slide; its pace the type of the slide of the pace.
 */
function glance(x, r, html, tag) {
  const a = x.race, secs = html.split('<section').slice(1);
  const vids = secs.filter(s0 => /^ class="sl v[ "]/.test(s0)), posts = secs.filter(s0 => /^ class="sl s[ "]/.test(s0));
  assert.ok(/^ class="sl v gl" data-seconds="8">/.test(vids[1]), tag + ': the race at a glance the 2nd slide, 8 s');
  assert.strictEqual((html.match(/data-seconds=/g) || []).length, 1, tag + ': only the race at a glance with its own seconds');
  assert.ok(/^ class="sl s gl gls">/.test(posts[1]), tag + ': the race at a glance the 2nd post');
  const nb = a.blocks.length, k = Math.max(1, Math.ceil(nb / 8));
  const rowT = d => (a.rows.find(r0 => Math.abs(r0.d - d) < 1e-6) || {}).t;
  let cums;
  // (Array.from: the arrays of the script are of its own context.)
  if (nb <= 1) cums = Array.from(a.rows, r0 => T(r0.t));
  else if (x.ev.distance <= 100) cums = [25, 50, 75, 100].filter(d => d <= x.ev.distance).map(d => T(rowT(d)));
  else cums = Array.from(a.blocks.filter((bk, i) => (i + 1) % k === 0 || i === nb - 1), bk => T(bk.cum));
  [vids[1], posts[1]].forEach((s0, j) => {
    const body = s0.slice(s0.indexOf('<tbody>'), s0.indexOf('</tbody>'));
    const got = (body.match(/<td class="c">([^<]*)<\/td>/g) || []).map(m0 => m0.replace(/<[^>]+>/g, ''));
    assert.deepStrictEqual(got, cums, tag + (j ? ' post' : ' slide') + ': the times of the race at a glance');
    const foot = s0.slice(s0.indexOf('<tfoot>'), s0.indexOf('</tfoot>')).replace(/<[^>]+>/g, ' ');
    [T(a.final), F(a.avg.sr, 1), F(a.avg.sl)].concat(nb > 1 ? [F(a.avg.dak)] : []).forEach(v0 => assert.ok(foot.indexOf(v0) >= 0, tag + ': the race in the last row: ' + v0 + ' in ' + foot));
    const tile = (lab, sec) => { const m0 = sec.match(new RegExp('<div class="lab">' + lab + '</div><div class="val[^"]*">([^<]*)<')); return m0 ? m0[1] : null; };
    assert.strictEqual(tile('ΔΑΚ · μ.ο. 50άρι', s0), F(a.avg.dak), tag + ': the ΔΑΚ of the race at a glance');
    const ov = vids[0].match(/<div class="hc2 dak"><div class="lab">[^<]*<\/div><div class="val">([^<]*)</);
    if (ov) assert.strictEqual(tile('ΔΑΚ · μ.ο. 50άρι', s0), ov[1], tag + ': the ΔΑΚ of the first slide');
    const pace = r.kinds.indexOf('pace');
    if (pace >= 0 && x.ev.style !== 'im') assert.strictEqual(tile('Ρυθμός αγώνα', s0), tile('Ρυθμός αγώνα', vids[pace]), tag + ': the type of the pace');
  });
  // The passings by the same parts: the same times to their ends.
  const step = x.ev.distance <= 400 ? 50 : x.ev.distance <= 800 ? 100 : 200;
  const sp = vids[r.kinds.indexOf('splits')];
  if (sp && nb > 1 && x.ev.distance > 100 && 50 * k === step) {
    const spl = (sp.match(/<td class="c">([^<]*)<\/td>/g) || []).map(m0 => m0.replace(/<[^>]+>/g, ''));
    assert.deepStrictEqual(cums, spl, tag + ': the times of the race at a glance as the passings');
  }
}

const VARIANTS = [{ name: 'full', pb: true, ref: true }, { name: 'ref', pb: false, ref: true }, { name: 'none', pb: false, ref: false },
  { name: 'short', pb: true, ref: true, short: true }];
let built = 0, speedPosts = 0, glances = 0;
all().forEach(p => VARIANTS.forEach(v => {
  const x = model(p, v);
  const r = V2.slides(x, v.short ? { short: 3 } : {});
  const tag = p.ev.key + '/' + v.name;
  const html = r.html.replace(/<style>[\s\S]*?<\/style>/, '');
  const bad = html.match(BAD);
  assert.ok(!bad, tag + ': ' + (bad ? html.slice(Math.max(0, bad.index - 120), bad.index + 40) : ''));
  // One section for each slide and post, each its own size.
  const video = html.match(/<section class="sl v[ "]/g) || [], social = html.match(/<section class="sl s[ "]/g) || [];
  assert.strictEqual(video.length, r.video, tag);
  assert.strictEqual(social.length, r.social, tag);
  // The slides: the pages of the report in their order (the phases only with a comparison), the passings last (not in the short one).
  // (2.33.0) A relay: the team, then each leg as its own race (its exchange with its frames before it, when they are there), the passings
  // last; the short one the team and the legs.
  const relay = !!p.race.relay;
  assert.strictEqual(r.kinds[0], 'overview', tag);
  if (relay) assert.strictEqual(r.kinds.filter(k0 => k0 !== 'exchange').join(','), ['overview', 'leg', 'leg', 'leg', 'leg'].concat(v.short ? [] : ['splits']).join(','), tag);
  else if (v.short) assert.ok(r.video <= 5 && r.kinds.indexOf('splits') < 0, tag);
  else assert.strictEqual(r.kinds[r.kinds.length - 1], 'splits', tag);
  if (!relay) assert.strictEqual(r.kinds[1], 'glance', tag + ': the race at a glance second');
  if ((v.pb || v.ref) && !relay) assert.ok(r.kinds.indexOf('phases') === 2, tag + ': the comparison by phase after the race at a glance');
  // The counter of each slide.
  for (let i = 1; i <= r.video; i++) assert.ok(html.indexOf(`<span class="sl-n">${i} / ${r.video}</span>`) >= 0, tag + ': slide ' + i);
  // The posts: the race's own numbers, never the PB or the reference.
  const posts = html.slice(html.search(/<section class="sl s[ "]/));
  assert.ok(!/Αναφ\.|αναφορά|Αναφορά|ΑΡ |Ατομικό ρεκόρ|Ρεκόρ ομάδας/.test(posts.replace(/ΑΝΑΛΥΣΗ ΑΓΩΝΑ/g, '')), tag + ': a comparison in the posts');
  if (relay) assert.strictEqual(r.social, 6, tag + ': the cover, the team and the four legs (no frames of the exchanges here)');
  else assert.ok(r.social >= 5 && r.social <= 8, tag + ': ' + r.social + ' posts');
  // The images Kinovea puts in: the logo on every slide and post, the frame on the cover.
  assert.strictEqual((r.html.match(/src="\{\{LOGO\}\}"/g) || []).length, r.video + r.social, tag);
  assert.ok(r.html.indexOf('{{FRAME}}') > 0, tag);
  // (2.26.1) The post of the speed: every segment from the start, the start (0–15) the first point of its chart, as the PDF.
  const sp = posts.split('<section').find(s => /<h1><span class="tmark"><\/span>Ταχύτητα<\/h1>/.test(s));
  if (sp && x.race.rows.length) {
    const dots = (sp.match(/<circle /g) || []).length;
    const timed = x.race.rows.filter(row => typeof row.vel === 'number' && isFinite(row.vel)).length;
    assert.strictEqual(dots, timed, tag + ': the speed post has every segment');
    assert.ok(x.race.rows[0].prevD === 0, tag + ': the first segment is the start');
    assert.ok(sp.indexOf('από το σήμα ως τον τερματισμό') > 0, tag);
    speedPosts++;
  }
  if (!relay) { glance(x, r, html, tag); glances++; }
  built++;
}));
// The web app: the slides with the pages of the PDF only when the package asks for them (req.slides), of the same pages (the short
// analysis alone: its own slides); the pages the same with or without them.
{
  const p = all().find(q => q.ev.key === 'lc-200-fs');
  const race = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.race)));
  const er = G.swimReferenceRace_(p.ref);
  const src = { race, analysis: G.swimAnalyze_(race), extras: { elite: { race: er, analysis: G.swimAnalyze_(er), label: 'Αναφορά δείγμα' } } };
  const plain = G.swimV2Pages_(src, { short: false, full: true });
  const asked = G.swimV2Pages_(src, { short: false, full: true }, true);
  const short = G.swimV2Pages_(src, { short: true, full: false }, true);
  assert.ok(!plain.slides, 'no slides when not asked');
  assert.ok(asked.slides && asked.slides.html.indexOf('<section class="sl v') > 0 && asked.slides.video >= 8 && asked.slides.social >= 6, 'the slides when asked');
  assert.strictEqual(asked.html, plain.html, 'the pages the same with the slides');
  assert.ok(short.slides && short.slides.video <= 5 && /<section class="sl v gl" data-seconds="8">/.test(short.slides.html), 'the slides of the short analysis: ' + (short.slides && short.slides.video));
  assert.strictEqual(asked.version, '2.38.0');
}
// (2.33.0) A relay with its swimmers, the frames of its exchanges and the zones of its legs (FICTIONAL): each leg as its own race (its time
// from the touch before it, as the PDF), each exchange with its two frames ({{SNAP:id}}, put in by Kinovea) before the leg it starts, the
// dial of each leg with its zone; the posts the same way.
{
  const p = all().find(q => q.ev.key === 'lc-4x100-im');
  const at = d => (p.race.checkpoints.find(c0 => c0.d === d) || {}).t;
  const legs = [1, 2, 3, 4].map(n => ({ leg: n, style: ['bk', 'br', 'fly', 'fs'][n - 1], athlete: 'Κολυμβητής ' + 'ΑΒΓΔ'[n - 1], athleteId: '', match: '' }));
  const ex = [1, 2, 3].map(n => ({ n, wall: 100 * n, touch: at(100 * n), touchSnap: 't' + n + 'x'.repeat(20), offSnap: 'o' + n + 'x'.repeat(20), entryDist: 3.3 }));
  const raw = Object.assign({}, p.race, { id: '0123456789abcdef0123456789abcd09', athlete: 'Ομάδα Δείγμα', relayLegs: legs, relayExchanges: ex,
    legDakZones: [{ n: 18, elite: 13.9, high: 14.6, avg: 15.4 }, { n: 15, elite: 11.2, high: 11.8, avg: 12.6 }, null, { n: 31, elite: 12.9, high: 13.4, avg: 14.0 }] });
  const race = G.swimNormalizeRace_(JSON.parse(JSON.stringify(raw)));
  assert.strictEqual(race.legDakZones.length, 4, 'the zones of the legs kept with the race');
  assert.strictEqual(race.legDakZones[2], null, 'a leg without zones');
  const x = V2.fromScript(race, G.swimAnalyze_(race), {});
  const r = V2.slides(x, {});
  assert.strictEqual(r.kinds.join(','), 'overview,leg,exchange,leg,exchange,leg,exchange,leg,splits', 'the slides of the relay');
  assert.strictEqual(r.social, 9, 'the posts: the cover, the team, the legs and the exchanges');
  const secs = r.html.split('<section').slice(1);
  ex.forEach(e => {
    const v0 = secs.filter(s0 => s0.indexOf('{{SNAP:' + e.touchSnap + '}}') >= 0 && s0.indexOf('{{SNAP:' + e.offSnap + '}}') >= 0);
    assert.strictEqual(v0.length, 2, 'the two frames of exchange ' + e.n + ' on its slide and its post');
  });
  x.race.legs.forEach((l, i) => {
    const slide = secs.find(s0 => / v lgs/.test(s0.slice(0, 40)) && s0.indexOf('Σκέλος ' + (i + 1) + ' · Κολυμβητής ') >= 0);
    assert.ok(slide && new RegExp('<div class="big( long)?">' + V2.fmt.T(l.split).replace('.', '\\.') + '</div>').test(slide), 'leg ' + (i + 1) + ': its time from the touch, as the PDF (' + V2.fmt.T(l.split) + ')');
    const zone = i === 2 ? 'ΧΩΡΙΣ ΖΩΝΕΣ' : ['ELITE', 'ΥΨΗΛΟ', 'ΜΕΤΡΙΟ', 'ΧΑΜΗΛΟ'][G.swimDakZoneOf_(raw.legDakZones[i], l.dak)];
    assert.ok(slide.indexOf('>' + zone + '</text>') > 0, 'leg ' + (i + 1) + ': the dial with the zone of its leg (' + zone + ')');
  });
  const html = r.html.replace(/<style>[\s\S]*?<\/style>/, '');
  assert.ok(!BAD.test(html), 'no NaN in the slides of the relay: ' + (html.match(BAD) || [''])[0]);
  // The track of the start of a leg: without its entry (not marked, no distance) the stretch from the exchange to the breakout is the flight
  // and the under water together, never the flight alone; with it, the flight to the entry and then the under water.
  const names = sec => (sec.match(/fill="#0B111A">([^<]*)<\/text>/g) || []).map(m0 => m0.replace(/^[^>]*>|<\/text>$/g, '')).join('|');
  const raw2 = Object.assign({}, raw, { entries: (p.race.entries || []).slice(0, 1), relayExchanges: ex.map(e => Object.assign({}, e, { entryDist: null })) });
  const race2 = G.swimNormalizeRace_(JSON.parse(JSON.stringify(raw2)));
  const r2 = V2.slides(V2.fromScript(race2, G.swimAnalyze_(race2), {}), {});
  const legSecs = r2.html.split('<section').slice(1).filter(s0 => / v lgs/.test(s0.slice(0, 40)));
  assert.strictEqual(legSecs.length, 4, 'the four legs');
  legSecs.slice(1).forEach((s0, i) => {
    const n0 = names(s0);
    assert.ok(/^Πτ(ήση|\.) \+ υποβρ/.test(n0) && n0.indexOf('Πτήση|') < 0, 'leg ' + (i + 2) + ' without its entry: ' + n0);
  });
  assert.ok(/^Πτήση\|Υποβρύχια/.test(names(legSecs[0])), 'leg 1 with its entry: ' + names(legSecs[0]));
}
assert.ok(speedPosts > 100, 'speed posts checked: ' + speedPosts);
assert.ok(glances > 150, 'races at a glance checked: ' + glances);
console.log('test_slides: ' + built + ' slide sets OK (' + speedPosts + ' speed posts with the start, ' + glances + ' races at a glance)');
