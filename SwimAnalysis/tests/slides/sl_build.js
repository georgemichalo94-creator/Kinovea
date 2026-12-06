// sl_build.js (2.39.0): the slides of a few FICTIONAL races (report_v2/rv2_races.js, no real athlete) as the Apps Script 2.26.0 sends
// them to Kinovea with the PDF of a package: <key>.html (the places of the logo and of the frame of the video kept) and <key>.json
// ({ video, social }: the slides of the video and the posts).
//   node sl_build.js <folder> <race key>...   (2.39.0: tech-full, tech-snaps, tech-turn: a technique analysis)
'use strict';
const fs = require('fs');
const path = require('path');
const { makeContext } = require('../mock_gas');
const { all } = require('../report_v2/rv2_races');

const out = process.argv[2];
const keys = process.argv.slice(3);
if (!out || !keys.length) {
  console.error('node sl_build.js <folder> <race key>...');
  process.exit(2);
}
fs.mkdirSync(out, { recursive: true });
const G = makeContext({ athletes: [['unique_id', 'ΟΝΟΜΑΤΕΠΩΝΥΜΟ', 'ΦΥΛΟ'], [990001, 'Αθλητής Δείγμα', 'Ανδρών'], [500301, 'ΦΑΝΤΑΣΤΙΚΟΣ ΚΟΛΥΜΒΗΤΗΣ', 'Ανδρών']] });
let made = 0;
// (2.39.0) The slides of a FICTIONAL technique analysis (tech_analyses.js) as the Apps Script 2.39.0 sends them with the PDF of the sheet of
// the package (techSlides): tech-full (3 starts and 3 turns, the previous analysis and elite, the evaluation, two snapshots), tech-snaps
// (six snapshots), tech-turn (one turn alone). <key>.json also has the seconds the slides of the video ask for and the ids of the snapshots.
let tech = null;
function techSlides(key) {
  const T = require('./tech_analyses');
  if (!tech) {
    G.swimShowConnectionInfo = () => {};
    G.swimSetup();
    tech = body => JSON.parse(G.swimDoPost({ postData: { contents: JSON.stringify(Object.assign({ token: 'tok', app: 'kinovea-swim' }, body)) } }).text);
    const prev = tech({ action: 'update', race: T.analysis('slP', '12.11.2026', { k: 0.06 }) });
    if (!prev.ok) throw new Error('the previous analysis: ' + JSON.stringify(prev).slice(0, 300));
  }
  const elite = { type: 'final', label: 'Τελικός δείγμα', values: { start: T.startValues(-0.04), turn: T.turnValues(-0.08) } };
  const race = key === 'tech-turn' ? T.analysis('slT', '06.12.2026', { starts: [], turns: [0] })
    : T.analysis(key === 'tech-snaps' ? 'slS' : 'slA', '05.12.2026', { moreSnaps: key === 'tech-snaps' ? 5 : 0, extra: key === 'tech-full' ? { compare: { techPrev: 'auto', techElite: elite } } : {} });
  const r = tech({ action: 'pdf', race, slides: true });
  if (!r.techSlides) throw new Error('no slides for ' + key + ': ' + (r.techSlidesError || JSON.stringify(r).slice(0, 300)));
  return r.techSlides;
}
keys.forEach(key => {
  if (/^tech-/.test(key)) {
    const s0 = techSlides(key);
    const seconds = Array.from(s0.html.matchAll(/<section class="sl v[^"]*"(?: data-seconds="(\d+)")?/g), m => Number(m[1] || 0));
    const snaps = Array.from(new Set(Array.from(s0.html.matchAll(/\{\{SNAP:([0-9A-Za-z_\-]{1,64})\}\}/g), m => m[1])));
    const kinds = Array.from(s0.html.matchAll(/<section class="sl v[^"]*"[\s\S]*?<h1><span class="tmark"><\/span>([^<]*)<\/h1>/g), m => m[1]);
    fs.writeFileSync(path.join(out, key + '.html'), s0.html);
    fs.writeFileSync(path.join(out, key + '.json'), JSON.stringify({ video: s0.video, social: s0.social, seconds, snaps, snapsSlide: kinds.indexOf('Στιγμιότυπα') }));
    console.log('slides ' + key + ': ' + s0.video + ' of the video, ' + s0.social + ' posts, ' + snaps.length + ' snapshots, ' + Math.round(s0.html.length / 1024) + ' KB');
    made++;
    return;
  }
  const p = all().find(q => q.ev.key === key);
  if (!p) throw new Error('no fictional race ' + key);
  const race = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.race)));
  const pr = G.swimNormalizeRace_(JSON.parse(JSON.stringify(p.pb)));
  const er = G.swimReferenceRace_(p.ref);
  const src = { race, analysis: G.swimAnalyze_(race), extras: {
    pb: { race: pr, analysis: G.swimAnalyze_(pr), label: 'PB: δείγμα' }, elite: { race: er, analysis: G.swimAnalyze_(er), label: 'Αναφορά δείγμα' } } };
  const v2 = G.swimV2Pages_(src, { short: false, full: true }, true);
  if (!v2.slides) throw new Error('no slides for ' + key + ': ' + v2.slidesError);
  fs.writeFileSync(path.join(out, key + '.html'), v2.slides.html);
  fs.writeFileSync(path.join(out, key + '.json'), JSON.stringify({ video: v2.slides.video, social: v2.slides.social }));
  console.log('slides ' + key + ': ' + v2.slides.video + ' of the video, ' + v2.slides.social + ' posts, ' + Math.round(v2.slides.html.length / 1024) + ' KB');
  made++;
});
console.log('sl_build: ' + made + ' races');
