// Измерение готового банка: что реально лежит в wav, а не что мы хотели в них записать.
// node Tools/probes/measure_bank.cjs vr_ukulele [шаг]
'use strict';
const fs = require('fs');
const path = require('path');
const P = require('../paths.cjs');

const prefix = process.argv[2] || 'vr_ukulele';
const stepAt = process.argv.indexOf('--step');
const STEP = stepAt >= 0 ? parseInt(process.argv[stepAt + 1], 10) : 1;
const RATE = 44100;

function readWav(file) {
  const b = fs.readFileSync(file);
  const n = (b.length - 44) >> 1;
  const x = new Float64Array(n);
  for (let i = 0; i < n; i++) x[i] = b.readInt16LE(44 + 2 * i) / 32767;
  return x;
}

function periodicityAt(x, f) {
  const lag = Math.round(RATE / f);
  if (lag < 2 || lag * 2 >= x.length) return -1;
  const w = Math.min(x.length - lag, Math.round(RATE * 0.11));
  let num = 0, da = 0, db = 0;
  for (let i = 0; i < w; i++) {
    const a = x[i], c = x[i + lag];
    num += a * c; da += a * a; db += c * c;
  }
  const den = Math.sqrt(da * db);
  return den > 0 ? num / den : 0;
}

// лаг-пик в полосе ±5 полутонов от ожидаемой ноты: то же, что делает движок в Metrics
function f0(x, expectHz) {
  const centre = RATE / expectHz;
  const minLag = Math.max(2, Math.round(centre / Math.pow(2, 5 / 12)));
  const maxLag = Math.min(Math.floor(x.length / 2), Math.round(centre * Math.pow(2, 5 / 12)));
  if (maxLag <= minLag) return { hz: 0, conf: 0 };
  let bestLag = 0, bestVal = -1;
  const w = Math.min(x.length - maxLag, Math.round(RATE * 0.11));
  for (let lag = minLag; lag <= maxLag; lag++) {
    let num = 0, da = 0, db = 0;
    for (let i = 0; i < w; i++) {
      const a = x[i], c = x[i + lag];
      num += a * c; da += a * a; db += c * c;
    }
    const den = Math.sqrt(da * db);
    const v = den > 0 ? num / den : 0;
    if (v > bestVal) { bestVal = v; bestLag = lag; }
  }
  if (!bestLag) return { hz: 0, conf: 0 };
  return { hz: RATE / bestLag, conf: bestVal };
}

const dir = P.VOICE_BANK;
const files = fs.readdirSync(dir).filter(f => f.startsWith(prefix) && f.endsWith('.wav')).sort();
let peakMax = 0, rmsSum = 0, n = 0, off = 0, bad = 0;
const rows = [];
files.forEach((f, idx) => {
  if (idx % STEP) return;
  const m = /^vr?_([a-z]+)_(\d+)_(\w+)\.wav$/.exec(f);
  if (!m) return;
  const x = readWav(path.join(dir, f));
  let peak = 0, e = 0;
  for (const v of x) { const a = Math.abs(v); if (a > peak) peak = a; e += v * v; }
  const rms = Math.sqrt(e / x.length);
  const midi = +m[2];
  const expect = 440 * Math.pow(2, (midi - 69) / 12);
  const self = periodicityAt(x, expect);
  let rival = 0, rd = 0;
  for (const d of [-4, -3, 3, 4]) {
    const p = periodicityAt(x, expect * Math.pow(2, d / 12));
    if (p > rival) { rival = p; rd = d; }
  }
  const p0 = f0(x, expect);
  const cents = p0.hz > 0 ? 1200 * Math.log2(p0.hz / expect) : 0;
  peakMax = Math.max(peakMax, peak);
  rmsSum += rms; n++;
  if (Math.abs(cents) > 60) { off++; }
  if (self < 0.45 || rival > self * 1.08) bad++;
  rows.push([m[3], midi, Math.round(x.length / RATE * 1000), peak.toFixed(3), rms.toFixed(4),
    self.toFixed(2), rival.toFixed(2) + '/' + rd, p0.conf.toFixed(2), Math.round(cents)].join('\t'));
});
console.log('файлов: ' + rows.length + '  макс. пик ' + peakMax.toFixed(3) +
  '  средняя RMS ' + (rmsSum / Math.max(1, n)).toFixed(4) +
  '  мимо ноты (|cents|>60): ' + off + '  по мерке чекера плохо: ' + bad);
console.log('арт\tнота\tмс\tпик\trms\tсамо\tчужое\tдоверие\tценты');
for (const r of rows) console.log(r);
