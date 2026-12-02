// (2.35.0) The labels over the moments of the start and turn strips never touch: a breakout near 15 m put its label over the one of
// 15 m (in the pages, the slides and the posts). The labels keep their places where they have room, move just enough where they
// do not, and stay inside the strip. Fictional numbers only.
'use strict';
const assert = require('assert');
const { makeContext } = require('./mock_gas');
const G = makeContext({});
const { startStrip, turnStrip, spreadLabels, textW } = G.SwimV2.strips;

// The spreading alone: room enough → the same places; too close → side by side, in order, inside [lo, hi].
const free = spreadLabels([{ x: 0, w: 40, anchor: 'start' }, { x: 300, w: 60, anchor: 'middle' }, { x: 600, w: 40, anchor: 'end' }], 0, 600, 10);
assert.deepStrictEqual(free.map(q => q.anchor), ['start', 'middle', 'end'], 'labels with room keep their anchors');
assert.deepStrictEqual(free.map(q => q.x), [0, 300, 600], 'labels with room keep their places');
const items = [{ x: 0, w: 40, anchor: 'start' }, { x: 560, w: 100, anchor: 'middle' }, { x: 600, w: 40, anchor: 'end' }];
const tight = spreadLabels(items, 0, 600, 10);
const box = (q, it) => q.anchor === 'start' ? [q.x, q.x + it.w] : q.anchor === 'end' ? [q.x - it.w, q.x] : [q.x - it.w / 2, q.x + it.w / 2];
const boxes = tight.map((q, i) => box(q, items[i]));
for (let i = 1; i < boxes.length; i++) assert.ok(boxes[i][0] >= boxes[i - 1][1] + 10 - 1e-6, 'side by side: ' + JSON.stringify(boxes));
assert.ok(boxes[0][0] >= 0 && boxes[2][1] <= 600 + 1e-6, 'inside the strip');

// The labels of a strip: each text of the row at y, with its anchor, and the box its letters take.
function labels(svg, y, size, k) {
  const out = [];
  const re = new RegExp('<text x="([-0-9.]+)" y="' + y + '" class="[a-z0-9]+" text-anchor="(start|middle|end)">([^<]*)</text>', 'g');
  let m;
  while ((m = re.exec(svg))) {
    const x = Number(m[1]), w = textW(m[3], size, k);
    out.push(m[2] === 'start' ? [x, x + w] : m[2] === 'end' ? [x - w, x] : [x - w / 2, x + w / 2]);
  }
  return out;
}
function apart(rows, w, what) {
  rows.forEach(r => {
    for (let i = 1; i < r.length; i++) assert.ok(r[i][0] >= r[i - 1][1] - 0.5, what + ': two labels touch ' + JSON.stringify(r));
    r.forEach(b => assert.ok(b[0] >= -0.5 && b[1] <= w + 0.5, what + ': a label out of the strip ' + JSON.stringify(b)));
  });
}
const fmt = v => v.toFixed(2);
// Starts with the breakout from mid-pool to just before 15 m, with and without the entry; turns with the breakout from 5 to 14.9 m.
[10, 12, 13.5, 14.1, 14.6, 14.9].forEach(bd => {
  const s = { block: 0.58, entryDist: 3.4, entryT: 0.96, entryHead: true, bd, bt: 5.4 * bd / 14.1, t15: 6.2, sigEntryVel: 3.5, entryBoVel: 2.2, bo15Vel: 1.6, kicks: 9 };
  const svg = startStrip({ w: 680, s, fmt });
  apart([labels(svg, 16, 11.5, 1.08), labels(svg, 30, 10), labels(svg, 124, 11, 1.08), labels(svg, 138, 10)], 680, 'start ' + bd);
  const t = { bd, in5: 2.98, out15: 7.18, turnTime: 1.1, uw: 5.2, vUw: 1.85, vBo15: 1.5, kicks: 10 };
  const tv = turnStrip({ w: 680, t, fmt });
  apart([labels(tv, 13, 11.5, 1.08), labels(tv, 27, 10), labels(tv, 116, 10)], 680, 'turn ' + bd);
});
console.log('test_strips: ok');
