// tech_analyses.js (2.39.0): FICTIONAL technique analyses (the starts and the turns of a training video, no real athlete) for the checks
// of the slides of a technique analysis (test_techslides.js, sl_build.js): the values of Kinovea for each start and turn, the snapshots
// (one with an angle on its frame), the evaluations with two fictional sheets of criteria.
'use strict';
const startValues = k => ({ reaction: 0.42 + k, handsOff: 0.55 + k, blockTime: 0.68 + k, flight: 0.30, entryTime: 0.98 + k, entryDist: 3.62 - 2 * k,
  sigEntryVel: 3.69, underwater: 3.27, kicks: 6, kickRate: 1.9, kickDist: 1.16, uwVel: 2.32, breakoutTime: 4.25 + k, breakoutDist: 11.2,
  bo15Vel: 1.94, t5: 1.64 + k, t10: 3.78 + k, t15: 6.05 + k, v0_5: 3.05, v5_10: 2.34, v10_15: 2.2 });
const turnValues = k => ({ in5: 2.62 + k, lastStrokeGap: 0.50, rotation: 0.6, contact: 0.32, turnTime: 0.95 + k, out5: 1.92 + k, out10: 4.30 + k,
  out15: 6.80 + k, inOut5: 4.54 + 2 * k, inOut10: 6.92 + 2 * k, inOut15: 9.42 + 2 * k, v0_5: 2.6, v5_10: 2.1, v10_15: 1.98, underwater: 3.1,
  kicks: 5 + (k > 0.02 ? 1 : 0), kickRate: 1.8, kickDist: 1.4, uwVel: 2.31, breakoutTime: 3.48 + k, breakoutDist: 8.9 + 3 * k, bo15Vel: 1.84 });
const sheetS = { title: 'Δοκιμαστικό φύλλο εκκίνησης', source: 'Δοκιμή', scored: true, groups: [
  { label: 'Βατήρας', items: [{ n: '1', key: 's1', text: 'Σημείο εκκίνησης ένα' }, { n: '2', key: 's2', text: 'Σημείο εκκίνησης δύο' }] },
  { label: 'Νερό', items: [{ n: '3', key: 's3', text: 'Σημείο εκκίνησης τρία', cue: 'Διόρθωση τρία' }, { n: '4', key: 's4', text: 'Σημείο εκκίνησης τέσσερα' }] }] };
const sheetT = { title: 'Δοκιμαστικό φύλλο στροφής', source: 'Δοκιμή', scored: true, groups: [
  { label: 'Προσέγγιση', items: [{ n: '1', key: 't1', text: 'Σημείο στροφής ένα' }, { n: '2', key: 't2', text: 'Σημείο στροφής δύο', cue: 'Διόρθωση δύο' }] },
  { label: 'Ώθηση', items: [{ n: '3', key: 't3', text: 'Σημείο στροφής τρία', cue: 'Διόρθωση τρία' }, { n: '4', key: 't4', text: 'Σημείο στροφής τέσσερα' }] }] };
const hex = (s0, n) => (s0 + 'q'.repeat(40)).replace(/[^0-9a-z]/g, 'q').slice(0, n || 32);

/** A fictional technique analysis: starts and turns (offsets of their values), snapshots with an angle on two of them, evaluations. */
function analysis(id, date, o) {
  o = o || {};
  const starts = o.starts === undefined ? [0, 0.04, -0.02] : o.starts, turns = o.turns === undefined ? [0.03, 0, 0.05] : o.turns, k = o.k || 0;
  const ph = [];
  starts.forEach((d, i) => ph.push({ id: id + '-s' + i, kind: 'start', attempt: i + 1, entryHead: true, values: Object.assign(startValues(k + d), o.startPatch ? o.startPatch(i) : {}) }));
  turns.forEach((d, i) => ph.push({ id: id + '-t' + i, kind: 'turn', attempt: i + 1, values: turnValues(k + d) }));
  const snaps = [], angles = [], evals = [];
  if (starts.length) {
    snaps.push({ id: hex(id + 'sa'), t: 0.40, phase: id + '-s0', stage: 'Βατήρας', event: 'Θέση στον βατήρα', comment: '', fileId: 'f-' + id + '-1' });
    angles.push({ id: id + 'a1', name: 'Γωνία γονάτου μπροστινού ποδιού', t: 0.40, deg: 132.4, phase: id + '-s0' });
    angles.push({ id: id + 'a3', name: 'Γωνία σε άλλο καρέ', t: 0.9, deg: 20, phase: id + '-s0' });
    evals.push({ id: id + '-e1', phase: id + '-s0', phaseLabel: 'Εκκίνηση 1', phaseKind: 'start', sheet: 'S', date,
      scores: { s1: { v: 1 }, s2: { v: 1 }, s3: { v: 0 }, s4: { v: k > 0 ? 0 : 1 } } });
  }
  // More snapshots of the first start (the slides with four and six of them).
  for (let i = 0; i < (o.moreSnaps || 0) && starts.length; i++) {
    snaps.push({ id: hex(id + 'm' + i), t: 1.0 + 0.4 * i, phase: id + '-s0', stage: 'Υποβρύχια', event: 'Στιγμή δείγμα ' + (i + 1), comment: '', fileId: 'f-' + id + '-m' + i });
  }
  if (turns.length) {
    snaps.push({ id: hex(id + 'tc'), t: 0.10, phase: id + '-t1', stage: 'Επαφή', event: 'Αποκόλληση από τον τοίχο', comment: 'Σχόλιο δείγμα', fileId: 'f-' + id + '-2' });
    snaps.push({ id: hex(id + 'te'), t: 0.5, phase: id + '-t1', stage: 'Ώθηση', event: 'eval:t3', comment: '✗ Σημείο στροφής τρία', fileId: 'f-' + id + '-3' });
    angles.push({ id: id + 'a2', name: 'Γωνία γονάτων στην επαφή', t: 0.10, deg: 104, phase: id + '-t1' });
    evals.push({ id: id + '-e2', phase: id + '-t1', phaseLabel: 'Στροφή 2', phaseKind: 'turn', sheet: 'T', date,
      scores: { t1: { v: 1 }, t2: { v: k > 0 ? 0 : 1 }, t3: { v: 0 }, t4: { v: 1 } } });
    if (turns.length > 2) evals.push({ id: id + '-e3', phase: id + '-t2', phaseLabel: 'Στροφή 3', phaseKind: 'turn', sheet: 'T', date,
      scores: { t1: { v: 1 }, t2: { v: 1 }, t3: { v: 0 }, t4: { v: -1 } } });
  }
  return Object.assign({ id, kind: 'training', athlete: o.athlete || 'ΦΑΝΤΑΣΤΙΚΟΣ ΚΟΛΥΜΒΗΤΗΣ', athleteId: o.athleteId || '500301', gender: o.gender || 'Ανδρών',
    club: 'Όμιλος Δείγμα', style: 'fs', pool: 25, poolUnit: o.yd ? 'yd' : 'm', date, competition: 'Προπόνηση δείγμα', checkpoints: [],
    tech: { phases: ph, angles, snapshots: snaps, values: { notes: '' }, sheets: { S: sheetS, T: sheetT }, evals: o.noEvals ? [] : evals } }, o.extra || {});
}

module.exports = { startValues, turnValues, sheetS, sheetT, hex, analysis };
