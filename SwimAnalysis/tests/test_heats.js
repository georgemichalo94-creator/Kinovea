// 2.29.0 (with Kinovea 2.43.0): the heats of a day for the iPhone shortcut «Σειρά». The action «heats» (the token, no lock, as the
// shortcut sends it with app «kinovea-swim» to the doPost of the KOE App) answers the heats of the KOE live results of the day in the
// order of their time: «ώρα · αγώνισμα · σειρά» → «KSW2;αγώνας;σειρά;ημέρα;τίτλος σε base64url» (Latin letters only in the QR label),
// with «↻ Ενημέρωση λίστας» → «UPDATE» first; the relays, the categories, a time in UTC, a heat of another day, an event without a
// time; the Referer the live results want; 5 minutes in the cache; a wrong date, a wrong token, a day without heats. Fictional meet
// and codes only: no athletes.
// 2.29.1: the iPhone does not keep the order of the keys of a dictionary, so heats.list gives the lines in the order of their time
// (the shortcut shows that list and takes the code of the line from the dictionary); a line says «time · round · event» first (the
// iPhone cuts a long line); no full stop in a line (the iPhone reads «a.b» as «b inside a»); «⚠ Καμία σειρά…» brings the list again;
// two meets on one day; an answer of 2.29.0 in the cache is not given.
// 2.29.2: on a day with many meets the heats of all came together, so meets gives one dictionary per meet, like heats but with the
// heats of that meet only and without its name in the line: the shortcut «Σειρές» asks «Ποιος αγώνας;» once and keeps that one, and
// «Σειρά» (the same) shows its heats; heats (all the meets) is now by meet, not mixed.
// 2.29.3: «Ποιος αγώνας;» showed each meet by the contents of its dictionary (the iPhone shows the name only for a value of text),
// so the value of each meet in meets is its dictionary as JSON text: the list shows the names, «Σειρές» saves the text, and «Σειρά»
// reads it as before (Get Dictionary from Input).
// 2.29.4: the iPhone cuts a long title, so two meets with the same start looked the same: the title keeps the start and the part that
// tells them apart; the text of each meet starts with «N σειρές · times» (a key → INFO that «Σειρά» does not show), shown under it.
const assert = require('assert');
const { makeContext } = require('./mock_gas');

const ORGS = { Organizations: [
  { SportCode: 1, CompetitionCode: 9001, Description: 'Δοκιμαστικός αγώνας', Description_ENG: 'Test meet', DateOfStart: '2026-12-18T00:00:00', DateOfEnd: '2026-12-20T00:00:00' },
  { SportCode: 2, CompetitionCode: 9002, Description: 'Υδατοσφαίριση', DateOfStart: '2026-12-18T00:00:00', DateOfEnd: '2026-12-18T00:00:00' },
  { SportCode: 1, CompetitionCode: 9003, Description: 'Άλλος αγώνας', DateOfStart: '2026-12-01T00:00:00', DateOfEnd: '2026-12-02T00:00:00' }] };
const U = n => '0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F' + n;
const SCHEDULE = { Schedules: [{ Schedules: { Schedule: [
  { UnitCode: U(1), Event_Description_ENG: '200m FREESTYLE', GenderCode_ENG: 'W', Category_Description_ENG: 'WOMEN - GENERAL', PhaseType_ENG: 'FINAL', PhaseDescription_ENG: 'FINAL A', UnitNum: 1, StartDate: '2026-12-18T18:48:00' },
  { UnitCode: U(0), Event_Description_ENG: '200m FREESTYLE', GenderCode_ENG: 'W', Category_Description_ENG: 'WOMEN - GENERAL', PhaseType_ENG: 'FINAL', PhaseDescription_ENG: 'FINAL B', UnitNum: 1, StartDate: '2026-12-18T18:44:00' },
  { UnitCode: U(2), Event_Description_ENG: '50m BACKSTROKE', GenderCode_ENG: 'W', Category_Description_ENG: 'WOMEN - GENERAL', PhaseType_ENG: 'HEATS', PhaseDescription_ENG: 'HEATS', UnitNum: 2, StartDate: '2026-12-18T18:58:00' },
  { UnitCode: U(3), Event_Description_ENG: '4x100m MEDLEY RELAY', GenderCode_ENG: 'X', Category_Description_ENG: 'MIXED - JUNIORS', PhaseType_ENG: 'TIMED FINAL', PhaseDescription_ENG: 'TIMED FINAL', UnitNum: 3, StartDate: '2026-12-18T17:30:00Z' },
  { UnitCode: U(4), Event_Description_ENG: '100m BUTTERFLY', GenderCode_ENG: 'M', PhaseType_ENG: 'SEMIFINAL', PhaseDescription_ENG: 'SEMIFINAL 2', UnitNum: 2, StartDate: '2026-12-19T10:00:00' },
  { UnitCode: U(5), Event_Description_ENG: '400m INDIVIDUAL MEDLEY', GenderCode_ENG: 'M', PhaseType_ENG: 'FINAL', PhaseDescription_ENG: 'A FINAL', UnitNum: 1, StartDate: '2026-12-18T00:00:00' },
  { UnitCode: U(6), Event_Description_ENG: 'WARM UP', PhaseType_ENG: '', StartDate: '2026-12-18T16:00:00' }] } }] };

// The day and the time of Greece as Apps Script writes them (Utilities.formatDate with a time zone).
function formatDate(d, tz, pattern) {
  const p = new Intl.DateTimeFormat('en-GB', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit',
    hour12: false }).formatToParts(d).reduce((a, x) => { a[x.type] = x.value; return a; }, {});
  return String(pattern).replace(/yyyy|MM|dd|HH|mm/g, k => ({ yyyy: p.year, MM: p.month, dd: p.day, HH: p.hour === '24' ? '00' : p.hour, mm: p.minute })[k]);
}

function setup(orgs = ORGS, scheduleOf = () => SCHEDULE) {
  const G = makeContext({ cache: true });
  G.swimShowConnectionInfo = () => {};
  G.swimSetup();
  const asked = [];
  G.UrlFetchApp = { fetch: (url, options) => {
    asked.push({ url, headers: (options && options.headers) || {} });
    const comp = (url.match(/CompetitionCode=(\d+)/) || [])[1];
    const body = url.indexOf('/api-gen/Organizations') >= 0 ? (url.indexOf('RacingSeason=2027') >= 0 ? orgs : { Organizations: [] }) : scheduleOf(comp);
    return { getResponseCode: () => 200, getContentText: () => JSON.stringify(body) };
  } };
  // Apps Script's base64 of a text in UTF-8 for the web (- and _, with its padding).
  G.Utilities.base64EncodeWebSafe = (text, charset) => {
    assert.strictEqual(charset, 'UTF-8', 'the label in UTF-8');
    return Buffer.from(String(text), 'utf8').toString('base64').replace(/\+/g, '-').replace(/\//g, '_');
  };
  G.Utilities.Charset = { UTF_8: 'UTF-8' };
  G.Utilities.formatDate = formatDate;
  // As the shortcut sends it to the doPost of the KOE App (its own doPost passes «kinovea-swim» on: swimTryHandlePost).
  const call = body => {
    const answer = G.swimTryHandlePost({ postData: { contents: JSON.stringify(Object.assign({ token: 'tok', app: 'kinovea-swim' }, body)) } });
    return answer ? JSON.parse(answer.text) : null;
  };
  return { G, call, asked };
}

const fromLabel = value => {
  const p = value.split(';');
  return { p, label: Buffer.from(p[4].replace(/-/g, '+').replace(/_/g, '/'), 'base64').toString('utf8') };
};

// What the shortcut «Σειρά» does on the iPhone with the dictionary it kept: it shows heats.list (a list keeps its order; the keys of a
// dictionary do not), takes the code of the line pressed from the same dictionary (Get Dictionary Value: a key with a full stop would be
// read as a path), stops on UPDATE (it brings the list again), and otherwise puts the time of the moment after the code.
function shortcut(heats, pressed) {
  assert.ok(Array.isArray(heats.list), 'heats.list is a list');
  assert.ok(heats.list.indexOf(pressed) >= 0, 'a line of the list: ' + pressed);
  assert.ok(pressed.indexOf('.') < 0, 'no full stop in a key: ' + pressed);
  const code = heats[pressed];
  assert.strictEqual(typeof code, 'string', 'the code of ' + pressed);
  return code === 'UPDATE' ? 'UPDATE' : code + ';2026-12-18T18:47:12+02:00';
}

// What the shortcut «Σειρές» keeps: it asks «Ποιος αγώνας;» with meets (a list made from a dictionary shows its keys when the
// values are text, 2.29.3, and gives the value of the one pressed), saves that text to the file «Σειρά» reads, and «Σειρά» reads it
// as a dictionary (Get Dictionary from Input).
function seires(out, meet) {
  assert.ok(out.meets && typeof out.meets === 'object' && !Array.isArray(out.meets), 'meets is a dictionary');
  assert.ok(Object.prototype.hasOwnProperty.call(out.meets, meet), 'a meet of the list: ' + meet + ' | ' + Object.keys(out.meets).join(' | '));
  Object.keys(out.meets).forEach(k => assert.strictEqual(typeof out.meets[k], 'string', 'the value of a meet is text (its name shows): ' + k));
  const kept = JSON.parse(out.meets[meet]);
  assert.ok(kept && typeof kept === 'object' && Array.isArray(kept.list), 'the text is the dictionary of the meet with its list');
  return kept;
}

// What the iPhone shows under the title of a meet (2.29.4): the start of its text, the first key, «N σειρές · times» → INFO, which is
// not a line of the list.
function about(out, meet) {
  const first = Object.keys(JSON.parse(out.meets[meet]))[0];
  assert.ok(out.meets[meet].startsWith('{' + JSON.stringify(first) + ':"INFO"'), 'the text starts with what is shown: ' + out.meets[meet].slice(0, 60));
  assert.ok(JSON.parse(out.meets[meet]).list.indexOf(first) < 0, 'not a line of the list');
  assert.ok(first.indexOf('.') < 0, 'no full stop');
  return first;
}
const noAbout = kept => { const o = Object.assign({}, kept); delete o[Object.keys(kept)[0]]; return o; };

// ---- The heats of the day, in the order of their time.
{
  const { call, asked } = setup();
  const out = call({ action: 'heats', date: '2026-12-18' });
  assert.strictEqual(out.ok, true, JSON.stringify(out));
  assert.strictEqual(out.version, '2.30.0');
  assert.strictEqual(out.date, '2026-12-18');
  assert.strictEqual(out.count, 5, 'the heats of the day (not the warm up, not the heat of the next day): ' + out.count);
  assert.deepStrictEqual(out.competitions, ['Δοκιμαστικός αγώνας'], 'the swimming meet of the day only');
  const list = out.heats.list;
  assert.deepStrictEqual(list, [
    '↻ Ενημέρωση λίστας',
    '01 · Τελικός Α · 400 Μικτή Ανδρών',
    '18:44 · Τελικός Β · 200 Ελεύθερο Γυναικών',
    '18:48 · Τελικός Α · 200 Ελεύθερο Γυναικών',
    '18:58 · Σειρά 2 · 50 Ύπτιο Γυναικών',
    '19:30 · Σειρά 3 · 4x100 Μικτή Α+Γ · Juniors'], 'the order of the time (UTC turned to the time of Greece; no time first), the round '
    + 'before the event: ' + list.join(' | '));
  assert.strictEqual(out.heats[list[0]], 'UPDATE');
  assert.deepStrictEqual(Object.keys(out.heats).filter(k => k !== 'list').sort(), list.slice().sort(), 'a code for each line, no other');

  const final = out.heats['18:48 · Τελικός Α · 200 Ελεύθερο Γυναικών'];
  const v = fromLabel(final);
  assert.deepStrictEqual(v.p.slice(0, 4), ['KSW2', '9001', U(1), '2026-12-18'], final);
  assert.strictEqual(v.label, '200 Ελεύθερο Γυναικών · Τελικός Α', 'the title in the code as in 2.29.0 (Kinovea shows it): ' + v.label);
  assert.strictEqual(v.p.length, 5, 'the shortcut adds the time of the label as the sixth part');
  list.slice(1).forEach(k => {
    assert.ok(/^[\x20-\x7e]+$/.test(out.heats[k]), 'a label of Latin letters only (the same on any computer): ' + out.heats[k]);
    assert.deepStrictEqual(fromLabel(out.heats[k]).label.split(' · ').sort(), k.split(' · ').slice(1).sort(),
      'the title of the label has the parts of the line: ' + k);
  });

  // One meet on the day: «Ποιος αγώνας;» has one line, and its dictionary is the list of the day.
  assert.deepStrictEqual(Object.keys(out.meets), ['Δοκιμαστικός αγώνας']);
  assert.strictEqual(about(out, 'Δοκιμαστικός αγώνας'), '5 σειρές · 18:44–19:30', 'under the title: the heats and their times');
  assert.deepStrictEqual(noAbout(seires(out, 'Δοκιμαστικός αγώνας')), out.heats, 'one meet: the same lines and codes as heats');

  // The shortcut: the line pressed gives the label of the QR; the first line brings the list again.
  assert.strictEqual(shortcut(out.heats, list[3]), final + ';2026-12-18T18:47:12+02:00');
  assert.ok(/^KSW2;\d+;[0-9A-F-]+;\d{4}-\d{2}-\d{2};[A-Za-z0-9_-]+=*;2026-12-18T18:47:12\+02:00$/.test(shortcut(out.heats, list[5])),
    'the text of the QR as Kinovea reads it (SwimHeatLabel.Parse): ' + shortcut(out.heats, list[5]));
  assert.strictEqual(shortcut(out.heats, list[0]), 'UPDATE');

  // As the iPhone keeps it: the dictionary written to the file and read again (its keys in another order, the list as it was).
  const kept = JSON.parse(JSON.stringify(Object.keys(out.heats).reverse().reduce((o, k) => { o[k] = out.heats[k]; return o; }, {})));
  assert.deepStrictEqual(kept.list, list, 'the list keeps its order whatever the order of the keys');

  // The live results want the page the call comes from.
  assert.ok(asked.length >= 3, 'the meets of two seasons and the program of the meet: ' + asked.length);
  asked.forEach(a => assert.strictEqual(a.headers.Referer, 'https://live.koe.org.gr/', 'Referer of ' + a.url));
  assert.ok(asked.some(a => a.url.indexOf('/api/Schedules?OrganizationID=&CompetitionCode=9001') >= 0), 'the program of the meet');

  // Five minutes in the cache: the second call does not ask the live results again.
  const before = asked.length;
  const again = call({ action: 'heats', date: '2026-12-18' });
  assert.deepStrictEqual(again, out, 'the same answer from the cache');
  assert.strictEqual(asked.length, before, 'from the cache: no new call');
}

// ---- An answer of 2.29.0 (no list), 2.29.1 (no meets) or 2.29.2 (meets of dictionaries) in the cache is not given: the live results
// are asked again.
{
  const { G, call, asked } = setup();
  G._cache.store['swimHeats|2026-12-18|'] = JSON.stringify({ ok: true, version: '2.29.0', date: '2026-12-18', count: 0, competitions: [],
    heats: { '↻ Ενημέρωση λίστας': 'UPDATE' } });
  G._cache.store['swimHeats2|2026-12-18|'] = JSON.stringify({ ok: true, version: '2.29.1', date: '2026-12-18', count: 0, competitions: [],
    heats: { '↻ Ενημέρωση λίστας': 'UPDATE', list: ['↻ Ενημέρωση λίστας'] } });
  G._cache.store['swimHeats3|2026-12-18|'] = JSON.stringify({ ok: true, version: '2.29.2', date: '2026-12-18', count: 0, competitions: [],
    heats: { '↻ Ενημέρωση λίστας': 'UPDATE', list: ['↻ Ενημέρωση λίστας'] }, meets: { 'Αγώνας · 0 σειρές': { list: [] } } });
  G._cache.store['swimHeats4|2026-12-18|'] = JSON.stringify({ ok: true, version: '2.29.3', date: '2026-12-18', count: 0, competitions: [],
    heats: { '↻ Ενημέρωση λίστας': 'UPDATE', list: ['↻ Ενημέρωση λίστας'] }, meets: { 'Αγώνας · 0 σειρές': '{"list":[]}' } });
  const out = call({ action: 'heats', date: '2026-12-18' });
  assert.strictEqual(out.version, '2.30.0');
  assert.ok(out.meets, 'meets');
  assert.strictEqual(out.heats.list.length, 6, 'the heats of the live results: ' + out.heats.list.length);
  assert.ok(asked.length >= 3, 'the live results asked: ' + asked.length);
}

// ---- Three meets on one day: by meet (the one with the earliest heat first), not mixed by the time. In heats (all the meets) the
// name of the meet at the end of the line, a full stop in it shown as «․» (only in the line); in meets one dictionary per meet, its
// lines and titles without the name of the meet.
{
  const orgs = { Organizations: ORGS.Organizations.concat([
    { SportCode: 1, CompetitionCode: 9004, Description: 'Κύπελλο Ν.Ο. Δοκιμής', DateOfStart: '2026-12-18T00:00:00', DateOfEnd: '2026-12-18T00:00:00' },
    { SportCode: 1, CompetitionCode: 9005, Description: 'Πρωινός αγώνας', DateOfStart: '2026-12-17T00:00:00', DateOfEnd: '2026-12-18T00:00:00' }]) };
  const other = { Schedules: [{ Schedules: { Schedule: { UnitCode: U(7), Event_Description_ENG: '100m BREASTSTROKE', GenderCode_ENG: 'M',
    Category_Description_ENG: 'MEN - U.16', PhaseType_ENG: 'HEATS', PhaseDescription_ENG: 'HEATS', UnitNum: 1, StartDate: '2026-12-18T18:48:00' } } }] };
  const morning = { Schedules: [{ Schedules: { Schedule: [
    { UnitCode: U(8), Event_Description_ENG: '50m BUTTERFLY', GenderCode_ENG: 'W', PhaseType_ENG: 'HEATS', PhaseDescription_ENG: 'HEATS', UnitNum: 2, StartDate: '2026-12-18T07:30:00' },
    { UnitCode: U(9), Event_Description_ENG: '50m BUTTERFLY', GenderCode_ENG: 'W', PhaseType_ENG: 'HEATS', PhaseDescription_ENG: 'HEATS', UnitNum: 1, StartDate: '2026-12-18T07:30:00' },
    { UnitCode: U(10), Event_Description_ENG: '50m BUTTERFLY', GenderCode_ENG: 'W', PhaseType_ENG: 'HEATS', PhaseDescription_ENG: 'HEATS', UnitNum: 1, StartDate: '2026-12-17T07:30:00' }] } }] };
  const { call } = setup(orgs, comp => (comp === '9004' ? other : comp === '9005' ? morning : SCHEDULE));
  const out = call({ action: 'heats', date: '2026-12-18' });
  assert.strictEqual(out.count, 8, 'the heats of the three meets on the day: ' + out.count);
  assert.deepStrictEqual(out.competitions, ['Δοκιμαστικός αγώνας', 'Κύπελλο Ν.Ο. Δοκιμής', 'Πρωινός αγώνας']);
  const line = '18:48 · Σειρά 1 · 100 Πρόσθιο Ανδρών · U\u202416 · Κύπελλο Ν\u2024Ο\u2024 Δοκιμής';
  assert.deepStrictEqual(out.heats.list, [
    '↻ Ενημέρωση λίστας',
    '01 · Τελικός Α · 400 Μικτή Ανδρών · Δοκιμαστικός αγώνας',
    '18:44 · Τελικός Β · 200 Ελεύθερο Γυναικών · Δοκιμαστικός αγώνας',
    '18:48 · Τελικός Α · 200 Ελεύθερο Γυναικών · Δοκιμαστικός αγώνας',
    '18:58 · Σειρά 2 · 50 Ύπτιο Γυναικών · Δοκιμαστικός αγώνας',
    '19:30 · Σειρά 3 · 4x100 Μικτή Α+Γ · Juniors · Δοκιμαστικός αγώνας',
    '07:30 · Σειρά 2 · 50 Πεταλούδα Γυναικών · Πρωινός αγώνας',
    '07:30 · Σειρά 1 · 50 Πεταλούδα Γυναικών · Πρωινός αγώνας',
    line], 'by meet (a heat without time first, then the meet at 07:30, then the one at 18:48), in each the time then the program: '
    + out.heats.list.join(' | '));
  out.heats.list.forEach(k => assert.ok(k.indexOf('.') < 0, 'no full stop in a line: ' + k));
  const v = fromLabel(shortcut(out.heats, line));
  assert.deepStrictEqual(v.p.slice(0, 4), ['KSW2', '9004', U(7), '2026-12-18']);
  assert.strictEqual(v.label, '100 Πρόσθιο Ανδρών · U.16 · Σειρά 1 · Κύπελλο Ν.Ο. Δοκιμής', 'the title in the code keeps its full stops: ' + v.label);

  // «Σειρές» asks «Ποιος αγώνας;»: one line per meet with its heats, and «Σειρά» shows only the heats of the meet kept.
  assert.deepStrictEqual(Object.keys(out.meets).sort(), ['Δοκιμαστικός αγώνας', 'Κύπελλο Ν.Ο. Δοκιμής', 'Πρωινός αγώνας'].sort(),
    'names without a common start stay as they are');
  assert.strictEqual(about(out, 'Κύπελλο Ν.Ο. Δοκιμής'), '1 σειρά · 18:48');
  assert.strictEqual(about(out, 'Πρωινός αγώνας'), '2 σειρές · 07:30', 'one time when all are at the same time');
  const cup = seires(out, 'Κύπελλο Ν.Ο. Δοκιμής');
  assert.deepStrictEqual(cup.list, ['↻ Ενημέρωση λίστας', '18:48 · Σειρά 1 · 100 Πρόσθιο Ανδρών · U\u202416'], 'without the name of the meet');
  const c = fromLabel(shortcut(cup, cup.list[1]));
  assert.deepStrictEqual(c.p.slice(0, 4), ['KSW2', '9004', U(7), '2026-12-18'], 'the same heat');
  assert.strictEqual(c.label, '100 Πρόσθιο Ανδρών · U.16 · Σειρά 1', 'the title without the name of the meet: ' + c.label);
  assert.strictEqual(shortcut(cup, cup.list[0]), 'UPDATE');
  const test = seires(out, 'Δοκιμαστικός αγώνας');
  assert.deepStrictEqual(test.list, ['↻ Ενημέρωση λίστας', '01 · Τελικός Α · 400 Μικτή Ανδρών', '18:44 · Τελικός Β · 200 Ελεύθερο Γυναικών',
    '18:48 · Τελικός Α · 200 Ελεύθερο Γυναικών', '18:58 · Σειρά 2 · 50 Ύπτιο Γυναικών', '19:30 · Σειρά 3 · 4x100 Μικτή Α+Γ · Juniors']);
  test.list.slice(1).forEach(k => {
    assert.ok(/^KSW2;9001;/.test(test[k]), 'a heat of the meet: ' + k);
    assert.deepStrictEqual(fromLabel(test[k]).label.split(' · ').sort(), k.split(' · ').slice(1).sort(), 'the title of the line: ' + k);
  });
  const morningKept = seires(out, 'Πρωινός αγώνας');
  assert.deepStrictEqual(morningKept.list, ['↻ Ενημέρωση λίστας', '07:30 · Σειρά 2 · 50 Πεταλούδα Γυναικών', '07:30 · Σειρά 1 · 50 Πεταλούδα Γυναικών'],
    'the same time: the order of the program (not the heat of the day before)');
}

// ---- Two meets with the same start in their names (the iPhone cuts the title): the start and the part that tells them apart.
{
  const orgs = { Organizations: [
    { SportCode: 1, CompetitionCode: 9101, Description: 'Κύπελλο Δοκιμής Νέων Αγωνιστικά', DateOfStart: '2026-12-18T00:00:00', DateOfEnd: '2026-12-18T00:00:00' },
    { SportCode: 1, CompetitionCode: 9102, Description: 'Κύπελλο Δοκιμής Νέων Προαγωνιστικά', DateOfStart: '2026-12-18T00:00:00', DateOfEnd: '2026-12-18T00:00:00' }] };
  const one = n => ({ Schedules: [{ Schedules: { Schedule: { UnitCode: U(20 + n), Event_Description_ENG: '50m FREESTYLE', GenderCode_ENG: 'W',
    PhaseType_ENG: 'HEATS', PhaseDescription_ENG: 'HEATS', UnitNum: n, StartDate: '2026-12-18T09:00:00' } } }] });
  const { G, call } = setup(orgs, comp => one(comp === '9101' ? 1 : 2));
  const out = call({ action: 'heats', date: '2026-12-18' });
  assert.deepStrictEqual(Object.keys(out.meets).sort(), ['Κύπελλο … Αγωνιστικά', 'Κύπελλο … Προαγωνιστικά'], Object.keys(out.meets).join(' | '));
  assert.ok(Object.keys(out.meets).every(k => k.length <= 24), 'short enough for the title of the iPhone');
  assert.deepStrictEqual(seires(out, 'Κύπελλο … Προαγωνιστικά').list, ['↻ Ενημέρωση λίστας', '09:00 · Σειρά 2 · 50 Ελεύθερο Γυναικών']);
  assert.strictEqual(fromLabel(seires(out, 'Κύπελλο … Αγωνιστικά')['09:00 · Σειρά 1 · 50 Ελεύθερο Γυναικών']).p[1], '9101', 'the heat of that meet');

  // The rule alone: no common start of 12 letters → the name; the part from the word where the names part; the same names; a name
  // that is the start of another; a start that already holds the part.
  const t = names => G.swimMeetTitles_(names);
  assert.deepStrictEqual(t(['Χειμερινό Πρωτάθλημα', 'Κύπελλο Νέων']), ['Χειμερινό Πρωτάθλημα', 'Κύπελλο Νέων']);
  assert.deepStrictEqual(t(['6ο ΚΥΠΕΛΛΟ ΚΟΛΥΜΒΗΣΗΣ ΔΟΚΙΜΗΣ ΑΓΩΝΙΣΤΙΚΑ', '6ο ΚΥΠΕΛΛΟ ΚΟΛΥΜΒΗΣΗΣ ΔΟΚΙΜΗΣ ΠΡΟΑΓΩΝΙΣΤΙΚΑ', 'ΑΛΛΟΣ ΑΓΩΝΑΣ']),
    ['6ο ΚΥΠΕΛΛΟ … ΑΓΩΝΙΣΤΙΚΑ', '6ο ΚΥΠΕΛΛΟ … ΠΡΟΑΓΩΝΙΣΤΙΚΑ', 'ΑΛΛΟΣ ΑΓΩΝΑΣ']);
  assert.deepStrictEqual(t(['ΔΟΚΙΜΑΣΤΙΚΟ ΚΥΠΕΛΛΟ ΝΕΩΝ Α', 'ΔΟΚΙΜΑΣΤΙΚΟ ΚΥΠΕΛΛΟ ΝΕΩΝ Β']), ['ΔΟΚΙΜΑΣΤΙΚΟ … Α', 'ΔΟΚΙΜΑΣΤΙΚΟ … Β']);
  assert.deepStrictEqual(t(['ΔΙΑΣΥΛΛΟΓΙΚΗ ΗΜΕΡΙΔΑ ΔΟΚΙΜΗΣ', 'ΔΙΑΣΥΛΛΟΓΙΚΗ ΠΕΡΙΦΕΡΕΙΑΚΗ ΔΟΚΙΜΗΣ']), ['ΔΙΑΣΥΛΛΟΓΙΚΗ ΗΜΕΡΙΔΑ ΔΟΚΙΜΗΣ',
    'ΔΙΑΣΥΛΛΟΓΙΚΗ ΠΕΡΙΦΕΡΕΙΑΚΗ ΔΟΚΙΜΗΣ'], 'the start already shows the part that tells them apart');
  assert.deepStrictEqual(t(['ΚΥΠΕΛΛΟ ΔΟΚΙΜΗΣ ΝΕΩΝ', 'ΚΥΠΕΛΛΟ ΔΟΚΙΜΗΣ ΝΕΩΝ']), ['ΚΥΠΕΛΛΟ … ΝΕΩΝ', 'ΚΥΠΕΛΛΟ … ΝΕΩΝ'], 'the same names (told apart below)');
  assert.deepStrictEqual(t(['ΚΥΠΕΛΛΟ ΔΟΚΙΜΗΣ ΝΕΩΝ', 'ΚΥΠΕΛΛΟ ΔΟΚΙΜΗΣ ΝΕΩΝ ΚΑΙ ΠΑΙΔΩΝ']), ['ΚΥΠΕΛΛΟ … ΝΕΩΝ', 'ΚΥΠΕΛΛΟ … ΚΑΙ ΠΑΙΔΩΝ']);
  assert.deepStrictEqual(t(['Ένας']), ['Ένας']);
}

// ---- A meet given by its code (the program of that meet only).
{
  const { call, asked } = setup();
  const out = call({ action: 'heats', date: '2026-12-18', competition: '9001' });
  assert.strictEqual(out.ok, true);
  assert.strictEqual(out.count, 5);
  assert.ok(!asked.some(a => a.url.indexOf('Organizations') >= 0), 'no list of meets when the meet is given');
}

// ---- A day without heats, a wrong date, a wrong token, a request that is not the shortcut's.
{
  const { call } = setup();
  const none = call({ action: 'heats', date: '2026-12-25' });
  assert.strictEqual(none.ok, true);
  assert.strictEqual(none.count, 0);
  assert.deepStrictEqual(none.heats.list, ['↻ Ενημέρωση λίστας', '⚠ Καμία σειρά στα live για 2026-12-25']);
  assert.strictEqual(shortcut(none.heats, '⚠ Καμία σειρά στα live για 2026-12-25'), 'UPDATE', 'no heats: pressing it brings the list again');
  assert.deepStrictEqual(Object.keys(none.meets), ['⚠ Καμία σειρά στα live για 2026-12-25'], '«Ποιος αγώνας;» says there is none');
  const kept = seires(none, '⚠ Καμία σειρά στα live για 2026-12-25');
  assert.deepStrictEqual(kept, none.heats, 'and «Σειρά» shows the update and the warning');

  const wrongDate = call({ action: 'heats', date: '18/12/2026' });
  assert.strictEqual(wrongDate.ok, false);
  assert.ok(/yyyy-MM-dd/.test(wrongDate.error), wrongDate.error);

  const wrongToken = call({ action: 'heats', token: 'other' });
  assert.strictEqual(wrongToken.ok, false);
  assert.ok(/token/.test(wrongToken.error), wrongToken.error);
}
{
  const { G } = setup();
  const notOurs = G.swimTryHandlePost({ postData: { contents: JSON.stringify({ action: 'heats', token: 'tok' }) } });
  assert.strictEqual(notOurs, null, 'without app «kinovea-swim» the request is left to the doPost of the KOE App');
}

console.log('test_heats: all passed');
