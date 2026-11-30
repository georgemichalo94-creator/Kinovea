// 2.29.0 (with Kinovea 2.43.0): the heats of a day for the iPhone shortcut «Σειρά». The action «heats» (the token, no lock, as the
// shortcut sends it with app «kinovea-swim» to the doPost of the KOE App) answers the heats of the KOE live results of the day in the
// order of their time: «ώρα · αγώνισμα · σειρά» → «KSW2;αγώνας;σειρά;ημέρα;τίτλος σε base64url» (Latin letters only in the QR label),
// with «↻ Ενημέρωση λίστας» → «UPDATE» first; the relays, the categories, a time in UTC, a heat of another day, an event without a
// time; the Referer the live results want; 5 minutes in the cache; a wrong date, a wrong token, a day without heats. Fictional meet
// and codes only: no athletes.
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

function setup() {
  const G = makeContext({ cache: true });
  G.swimShowConnectionInfo = () => {};
  G.swimSetup();
  const asked = [];
  G.UrlFetchApp = { fetch: (url, options) => {
    asked.push({ url, headers: (options && options.headers) || {} });
    const body = url.indexOf('/api-gen/Organizations') >= 0 ? (url.indexOf('RacingSeason=2027') >= 0 ? ORGS : { Organizations: [] }) : SCHEDULE;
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

// ---- The heats of the day, in the order of their time.
{
  const { call, asked } = setup();
  const out = call({ action: 'heats', date: '2026-12-18' });
  assert.strictEqual(out.ok, true, JSON.stringify(out));
  assert.strictEqual(out.date, '2026-12-18');
  assert.strictEqual(out.count, 5, 'the heats of the day (not the warm up, not the heat of the next day): ' + out.count);
  assert.deepStrictEqual(out.competitions, ['Δοκιμαστικός αγώνας'], 'the swimming meet of the day only');
  const keys = Object.keys(out.heats);
  assert.strictEqual(keys[0], '↻ Ενημέρωση λίστας');
  assert.strictEqual(out.heats[keys[0]], 'UPDATE');
  assert.deepStrictEqual(keys.slice(1), [
    '01 · 400 Μικτή Ανδρών · Τελικός Α',
    '18:44 · 200 Ελεύθερο Γυναικών · Τελικός Β',
    '18:48 · 200 Ελεύθερο Γυναικών · Τελικός Α',
    '18:58 · 50 Ύπτιο Γυναικών · Σειρά 2',
    '19:30 · 4x100 Μικτή Α+Γ · Juniors · Σειρά 3'], 'the order of the time (UTC turned to the time of Greece; no time first): ' + keys.join(' | '));
  assert.strictEqual(Object.keys(out.heats).length, 6, 'five heats and the update: ' + keys.length);

  const final = out.heats['18:48 · 200 Ελεύθερο Γυναικών · Τελικός Α'];
  const v = fromLabel(final);
  assert.deepStrictEqual(v.p.slice(0, 4), ['KSW2', '9001', U(1), '2026-12-18'], final);
  assert.strictEqual(v.label, '200 Ελεύθερο Γυναικών · Τελικός Α', 'the title back from its base64url: ' + v.label);
  assert.strictEqual(v.p.length, 5, 'the shortcut adds the time of the label as the sixth part');
  keys.slice(1).forEach(k => {
    assert.ok(/^[\x20-\x7e]+$/.test(out.heats[k]), 'a label of Latin letters only (the same on any computer): ' + out.heats[k]);
    assert.strictEqual(fromLabel(out.heats[k]).label, k.replace(/^\S+ · /, ''), 'the title of the label is the title of the list: ' + k);
  });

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
  assert.deepStrictEqual(Object.keys(none.heats), ['↻ Ενημέρωση λίστας', '⚠ Καμία σειρά στα live για 2026-12-25']);
  assert.strictEqual(none.heats['⚠ Καμία σειρά στα live για 2026-12-25'], 'NONE');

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
