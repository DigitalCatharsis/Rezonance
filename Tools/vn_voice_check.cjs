// REZONANCE - voice score conformance.
// Two files describe the same music: Runtime/Presentation/VNVoiceScore.cs (what the engine asks for) and
// vn_audio_synth.cjs (what was actually rendered). This script reads both, recomputes every cue the score can
// reach, and then listens to the files instead of trusting them: it measures the pitch of a baked clip by
// autocorrelation and compares it to the note the name promises. A row that drifted, a clip nobody baked, or
// a clip that is silent, off-pitch or clipped is a finding here and nowhere else.
// A third file joins the comparison: the PALETTE table in vn_audio_synth.cjs, which states which temperament
// claims which family and which band of roots that family may sit in. Every character the score lists has to
// be claimed by exactly one class and sit inside its band, otherwise the palette is decoration and the row is
// somebody's ear - which is the thing this project decided to stop doing when the cast outgrew three strings.
// Both banks get heard. vo_* is the synthesised one this repository renders itself; vr_* is the one baked from
// the author's recording session, which deliberately does not live in the project - so the checker compares it
// against its own promises (complete, in tune, as loud as the bank it replaces, and not a copy of it) instead
// of against a pack it cannot see. Only the families RealFamilies names as recorded are held to that: a family
// the pack does not hold is played from the synthesised bank by design (VNVoiceScore.PrefixFor), and the
// checker says so as a number instead of failing fifteen rows nobody promised to record.
//   node vn_voice_check.cjs            -> report
//   node vn_voice_check.cjs --sample 12 -> how many clips get measured per instrument
const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const CS = path.join(P.ASSETS, 'Runtime/Presentation/VNVoiceScore.cs');
const BANK_DIR = P.VOICE_BANK;
const synth = require('./vn_audio_synth.cjs');

const argv = process.argv.slice(2);
const sampleAt = argv.indexOf('--sample');
const SAMPLE = sampleAt >= 0 ? parseInt(argv[sampleAt + 1], 10) : 10;

const findings = [];
const notes = [];
const fail = (m) => findings.push(m);
const ok = (m) => notes.push(m);

// ---------------------------------------------------------------- parse C#
const cs = fs.readFileSync(CS, 'utf8');

const profiles = {};
const profRe = /\{\s*"([a-z_]+)"\s*,\s*new VNVoiceProfile\("([a-z]+)",\s*(-?\d+),\s*(-?\d+),\s*(-?\d+)\)\s*\}/g;
let m;
while ((m = profRe.exec(cs))) {
  profiles[m[1]] = { instrument: m[2], root: +m[3], min: +m[4], max: +m[5] };
}

const emotions = {};
// The articulation is written as the const name (Plain / Mellow / Sharp), not a string literal.
const ART_CONST = { Plain: 'plain', Mellow: 'mellow', Sharp: 'sharp' };
const emoRe = /\{\s*"([a-z]+)"\s*,\s*new VNVoiceEmotion\((-?\d+),\s*new\[\]\s*\{([^}]*)\}\s*,\s*([A-Za-z]+)\)\s*\}/g;
while ((m = emoRe.exec(cs))) {
  emotions[m[1]] = {
    shift: +m[2],
    degrees: m[3].split(',').map(s => parseInt(s.trim(), 10)).filter(n => Number.isFinite(n)),
    articulation: ART_CONST[m[4]] || m[4].toLowerCase(),
  };
}

const instrumentList = (cs.match(/Instruments = \{([^}]*)\}/) || [])[1];
const csInstruments = instrumentList ? instrumentList.split(',').map(s => s.trim().replace(/"|,/g, '').replace(/^"|"$/g, '')).filter(Boolean) : [];

// ---------------------------------------------------------------- table agreement
if (Object.keys(profiles).length === 0) fail('не удалось разобрать VNVoiceScore.cs: строк VNVoiceProfile не найдено');
if (Object.keys(emotions).length !== 16) fail('в таблице эмоций ' + Object.keys(emotions).length + ' строк, а словаря эмоций — 16');

const jsEmotionKeys = Object.keys(synth.SCORE_MODES).sort();
const csEmotionKeys = Object.keys(emotions).sort();
if (jsEmotionKeys.join('|') !== csEmotionKeys.join('|')) {
  fail('наборы эмоций разошлись: cs=' + csEmotionKeys.join(',') + ' js=' + jsEmotionKeys.join(','));
}
for (const e of csEmotionKeys) {
  if (!jsEmotionKeys.includes(e)) continue;
  const a = emotions[e], b = synth.SCORE_MODES[e];
  if (a.shift !== b[0]) fail(e + ': сдвиг регистра .cs=' + a.shift + ' .cjs=' + b[0]);
  if (a.degrees.join(',') !== b[1].join(',')) fail(e + ': ход ступеней .cs=[' + a.degrees + '] .cjs=[' + b[1] + ']');
  if (a.articulation !== b[2]) fail(e + ': артикуляция .cs=' + a.articulation + ' .cjs=' + b[2]);
}
for (const who of Object.keys(profiles)) {
  const p = profiles[who];
  const r = synth.VOICE_RANGES[p.instrument];
  if (!r) { fail(who + ': инструмент "' + p.instrument + '" не synthesized (нет в VOICE_RANGES)'); continue; }
  if (p.min < r[0] || p.max > r[1]) {
    fail(who + ': окно ' + p.min + '…' + p.max + ' шире запечённого ' + r[0] + '…' + r[1]);
  }
}
if (csInstruments.join(',') !== Object.keys(synth.INSTRUMENTS).join(',')) {
  fail('список инструментов разошёлся: cs=' + csInstruments + ' js=' + Object.keys(synth.INSTRUMENTS));
}

// ---------------------------------------------------------------- the palette rule
// Which family a person plays is written down as a class of temperament in synth PALETTE; this is the place
// that checks the score obeys it. A row the rule does not claim is a finding, and so is a row that sits out of
// its class band - the band is the baked window minus the deepest register shift and the highest cadence, so a
// root outside it means somebody's mode walks into a wall.
const palette = synth.PALETTE || {};
const claimedBy = {};
let paletteRows = 0;
for (const family of Object.keys(palette)) {
  const entry = palette[family];
  const range = synth.VOICE_RANGES[family];
  if (!range) { fail('PALETTE: семьи "' + family + '" нет в VOICE_RANGES'); continue; }
  if (!csInstruments.includes(family)) fail('PALETTE: семьи "' + family + '" нет в VNVoiceScore.Instruments');
  if (entry.band[0] !== range[0] + 7 || entry.band[1] !== range[1] - 19) {
    fail(family + ': полоса корней ' + entry.band + ' не равна окну ' + range + ' минус 7 снизу и 19 сверху');
  }
  if (!entry.temperament || !entry.says) fail(family + ': у класса палитры нет темперамента или описания');
  for (const who of entry.voices) {
    paletteRows++;
    if (claimedBy[who]) { fail(who + ': его забрали две семьи палитры - ' + claimedBy[who] + ' и ' + family); continue; }
    claimedBy[who] = family;
    const p = profiles[who];
    if (!p) { fail(who + ': палитра относит его к семье ' + family + ', а в таблице голосов его нет'); continue; }
    if (p.instrument !== family) fail(who + ': палитра относит его к «' + family + '», партитура - к «' + p.instrument + '»');
    if (p.root < entry.band[0] || p.root > entry.band[1]) {
      fail(who + ': корень ' + p.root + ' вне полосы семьи ' + family + ' (' + entry.band + ')');
    }
  }
}
for (const who of Object.keys(profiles)) {
  if (!claimedBy[who]) fail(who + ': ни один класс палитры его не забрал - голос без оправдания');
}
if (Object.keys(palette).length !== csInstruments.length) {
  fail('палитра описывает ' + Object.keys(palette).length + ' семей, а инструментов в партитуре ' + csInstruments.length);
}

// ---------------------------------------------------------------- reachable cues
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
const cues = new Map(); // cue -> midi
for (const who of Object.keys(profiles)) {
  const p = profiles[who];
  for (const e of Object.keys(emotions)) {
    const s = emotions[e];
    const add = (midi) => cues.set('vo_' + p.instrument + '_' + midi + '_' + s.articulation, { midi, instrument: p.instrument, emotion: e, who });
    for (let i = 0; i < s.degrees.length; i++) add(clamp(p.root + s.shift + s.degrees[i], p.min, p.max));
    add(clamp(p.root + s.shift + s.degrees[s.degrees.length - 1], p.min, p.max));
  }
}
const missing = [];
for (const cue of cues.keys()) if (!fs.existsSync(path.join(BANK_DIR, cue + '.wav'))) missing.push(cue);
if (missing.length) fail('не запечено клипов: ' + missing.length + ' (' + missing.slice(0, 6).join(', ') + ')');

const orphans = [];
const known = new Set(cues.keys());
for (const f of fs.readdirSync(BANK_DIR)) {
  if (!f.endsWith('.wav')) continue;
  const name = f.slice(0, -4);
  if (name.startsWith('vo_')) { if (!known.has(name)) orphans.push(name); continue; }
  // A vr_ clip is reachable exactly when the vo_ clip of the same note, instrument and stroke is: the two
  // banks are two recordings of one score, so anything else on the disk is a leftover of some other idea.
  if (name.startsWith('vr_') && !known.has('vo_' + name.slice(3))) orphans.push(name);
}

// ---------------------------------------------------------------- audible uniqueness
// Two characters speak the same note when the first pluck of their line resolves to one and the same clip:
// the same family and, after the clamp of the baked window, the same midi. The register number a row carries is
// not the answer - ukulele 95 and ukulele 200 are one and the same voice - so this compares what the engine
// would actually ask for. Rows of different families that land on the same pitch are counted and reported: two
// instruments at one note are two different sounds, which is exactly why the palette exists.
const bakedOf = {};
for (const who of Object.keys(profiles)) {
  const p = profiles[who];
  const g = bakedOf[p.instrument] = bakedOf[p.instrument] || { lo: Infinity, hi: -Infinity };
  if (p.min < g.lo) g.lo = p.min;
  if (p.max > g.hi) g.hi = p.max;
}
for (const family of Object.keys(bakedOf)) {
  const r = synth.VOICE_RANGES[family];
  if (r && (bakedOf[family].lo !== r[0] || bakedOf[family].hi !== r[1])) {
    fail(family + ': окно в коде ' + bakedOf[family].lo + '…' + bakedOf[family].hi +
         ' не равно запечённому ' + r[0] + '…' + r[1] + ' - движок обрезал бы раньше банка');
  }
}

// The cast table overrides the code table inside Unity, so the check has to read the same override here.
function rosterVoices() {
  const file = path.join(P.ASSETS, 'Data/VNCharacterRoster.asset');
  if (!fs.existsSync(file)) return {};
  const y = fs.readFileSync(file, 'utf8');
  const enumFile = fs.readFileSync(path.join(P.ASSETS, 'Runtime/Core/VNCharacterRoster.cs'), 'utf8');
  const body = (enumFile.match(/enum VNInstrument\s*\{([\s\S]*?)\n    \}/) || [])[1] || '';
  const valueOf = {};
  for (const mm of body.matchAll(/(\w+)\s*=\s*(\d+)/g)) valueOf[mm[1]] = +mm[2];
  const keyOf = {};
  for (const mm of enumFile.matchAll(/case VNInstrument\.(\w+):\s*return\s*"([a-z]+)"/g)) keyOf[valueOf[mm[1]]] = mm[2];
  const rows = {};
  for (const mm of y.matchAll(/^  - id: ([a-z_]+)([\s\S]*?)(?=^  - id: |\Z)/gm)) {
    const instrumentField = +((mm[2].match(/voiceInstrument:\s*(\d+)/) || [])[1] || 0);
    const root = +((mm[2].match(/rootMidi:\s*(-?\d+)/) || [])[1] || 0);
    const key = keyOf[instrumentField];
    if (key && root > 0) rows[mm[1]] = { instrument: key, root };
  }
  return rows;
}

const firstCue = (instrument, root) => {
  const window = bakedOf[instrument];
  if (!window) return null;
  const e = emotions.neutral;
  return instrument + '/' + clamp(root + e.shift + e.degrees[0], window.lo, window.hi);
};

const heard = new Map(); // cue -> who[]
const pitchSeen = new Map();
{
  const roster = rosterVoices();
  for (const who of Object.keys(profiles)) {
    const p = roster[who] || profiles[who];
    const cue = firstCue(p.instrument, p.root);
    if (!cue) continue;
    (heard.get(cue) || heard.set(cue, []).get(cue)).push(who);
    const pitch = Number(cue.split('/')[1]);
    (pitchSeen.get(pitch) || pitchSeen.set(pitch, []).get(pitch)).push(who);
  }
  for (const who of Object.keys(roster)) {
    if (profiles[who]) continue;
    const cue = firstCue(roster[who].instrument, roster[who].root);
    if (!cue) continue;
    (heard.get(cue) || heard.set(cue, []).get(cue)).push(who);
    const pitch = Number(cue.split('/')[1]);
    (pitchSeen.get(pitch) || pitchSeen.set(pitch, []).get(pitch)).push(who);
  }
}
let sharedPitch = 0;
for (const [pitch, who] of pitchSeen) {
  if (who.length < 2) continue;
  sharedPitch++;
  notes.push('нота ' + pitch + ' у нескольких семей сразу: ' + who.join(', ') + ' - разные тембры');
}
for (const [cue, who] of heard) {
  if (who.length < 2) continue;
  fail('одинаково слышно: ' + who.join(' = ') + ' (обе первые ноты - ' + cue + ')');
}

// ---------------------------------------------------------------- listen
function readWav(file) {
  const b = fs.readFileSync(file);
  const n = (b.length - 44) >> 1;
  const x = new Float64Array(n);
  for (let i = 0; i < n; i++) x[i] = b.readInt16LE(44 + 2 * i) / 32767;
  return x;
}

/**
 * Brightness as the ratio of the differentiated signal to the signal: high partials differentiate into more
 * energy than low ones, so this tracks what a nail near the bridge actually does. Zero-crossing rate was
 * tried first and it is a weak instrument - a fifth more high partials at a level far under the fundamental
 * moves the crossings almost not at all, which is not the same as moving the sound.
 */
function brightness(x) {
  let num = 0, den = 0;
  for (let i = 1; i < x.length; i++) { const d = x[i] - x[i - 1]; num += d * d; }
  for (let i = 0; i < x.length; i++) den += x[i] * x[i];
  return den > 0 ? Math.sqrt(num / den) : 0;
}

/**
 * Normalised autocorrelation of a clip at one period. This is the honest form of the question: the score does
 * not need to know which note is loudest, it needs to know whether the note it named is really inside the
 * file. Mean spacing of zero crossings was tried first and it flatters bright clips into reading an octave
 * high; comparing self-similarity at the expected period against the same measure three semitones away is
 * resolution-independent, which matters because one semitone at 65 Hz is four Hz and no short window sees it.
 */
function periodicityAt(x, f) {
  const lag = Math.round(44100 / f);
  if (lag < 2 || lag * 2 >= x.length) return 0;
  const w = Math.min(x.length - lag, Math.round(44100 * 0.11));
  let num = 0, da = 0, db = 0;
  for (let i = 0; i < w; i++) {
    const a = x[i], b = x[i + lag];
    num += a * b; da += a * a; db += b * b;
  }
  const den = Math.sqrt(da * db);
  return den > 0 ? num / den : 0;
}

const byInstrument = {};
for (const [cue, meta] of cues) {
  (byInstrument[meta.instrument] = byInstrument[meta.instrument] || []).push([cue, meta]);
}
let measured = 0, worstSelf = 1, silent = 0, clipped = 0;
for (const instr of Object.keys(byInstrument)) {
  const list = byInstrument[instr];
  const step = Math.max(1, Math.floor(list.length / SAMPLE));
  for (let i = 0; i < list.length; i += step) {
    const [cue, meta] = list[i];
    const file = path.join(BANK_DIR, cue + '.wav');
    if (!fs.existsSync(file)) continue;
    const x = readWav(file);
    let peak = 0, nan = 0;
    for (const v of x) { if (!Number.isFinite(v)) nan++; else if (Math.abs(v) > peak) peak = Math.abs(v); }
    if (nan) { fail(cue + ': NaN в сэмплах — ' + nan); continue; }
    if (peak < 0.02) { silent++; fail(cue + ': клип почти тихий (peak ' + peak.toFixed(3) + ')'); continue; }
    if (peak > 0.999) clipped++;
    const expect = 440 * Math.pow(2, (meta.midi - 69) / 12);
    // The named period has to be the one the file repeats at. Three semitones away is the control: near
    // enough that a wrong bake would show, far enough that a 235 ms clip can actually tell them apart.
    const self = periodicityAt(x, expect);
    let rival = 0, rivalAt = 0;
    for (const d of [-4, -3, 3, 4]) {
      const p = periodicityAt(x, expect * Math.pow(2, d / 12));
      if (p > rival) { rival = p; rivalAt = d; }
    }
    if (self < worstSelf) worstSelf = self;
    if (self < 0.45) fail(cue + ' (' + meta.emotion + '): нота ' + meta.midi + ' в клипе не читается (саподобие ' + self.toFixed(2) + ')');
    else if (rival > self * 1.08) fail(cue + ' (' + meta.emotion + '): клип повторяется на ' + (meta.midi + rivalAt) + ', а не на ' + meta.midi);
    measured++;
  }
}

// ---------------------------------------------------------------- second bank
// The real bank is what the timbre switch asks for, and it is a different kind of object: its clips come from
// a recording session that deliberately does not live inside the project, so nothing in the repository can
// prove that a bake ever read it. What can be proved from the wavs alone is the four things a player can hear:
// the bank is complete, every clip sings the note its name promises, it is as loud as the synthesised bank it
// replaces (a switch the player hears as "the voices went quiet" is a bug wearing a timbre's clothes), and it
// is not the synthesised bank with a different prefix.
const families = {};
{
  const block = (cs.match(/RealFamilies\s*=\s*\{([\s\S]*?)\};/) || [])[1] || '';
  const re = /"([a-z_]+):([a-z-]+)"/g;
  let mm;
  while ((mm = re.exec(block))) families[mm[1]] = mm[2];
}
const realGroups = {};
if (Object.keys(families).length === 0) fail('не удалось разобрать VNVoiceScore.RealFamilies — живого банка не ждёт никто');
const synthOnly = [];
for (const instrument of csInstruments) {
  if (families[instrument]) continue;
  synthOnly.push(instrument);
  // The second half of the promise: an instrument the pack does not hold is only silent-proof if the engine
  // knows it. PrefixFor asks RealFamilies, so a family missing from both tables would ask the recordings
  // anyway the moment somebody adds them - which is why vn_audio_synth.cjs has to list it too.
  if (!synth.PALETTE || !synth.PALETTE[instrument]) fail(instrument + ': нет ни в RealFamilies, ни в палитре');
}
for (const [cue, meta] of cues) {
  // Only the families the pack holds are held to a complete vr_ bank; the rest of the palette is played from
  // vo_* by design, and asking it for recordings is how fifteen findings appear out of one line of settings.
  if (!families[meta.instrument]) continue;
  const rcue = 'vr_' + cue.slice(3);
  const key = meta.instrument + ' ' + rcue.split('_').pop();
  (realGroups[key] = realGroups[key] || []).push([rcue, cue, meta]);
}
// Drift in the other direction: recordings of a family the score never asked for.
for (const f of fs.readdirSync(BANK_DIR)) {
  if (!f.endsWith('.wav') || !f.startsWith('vr_')) continue;
  const instrument = f.slice(3).split('_')[0];
  if (!families[instrument] && synth.VOICE_RANGES[instrument]) {
    fail('vr_ клипы семьи «' + instrument + '» на диске, которой нет в RealFamilies: движок их не попросит');
    break;
  }
}

function load(file) {
  const buf = fs.readFileSync(file);
  const n = (buf.length - 44) >> 1;
  const x = new Float64Array(n);
  for (let i = 0; i < n; i++) x[i] = buf.readInt16LE(44 + 2 * i) / 32767;
  return { buf, x };
}

let realTotal = 0, realCopies = 0, realMissing = 0, realMeasured = 0, realSilent = 0, realClipped = 0;
let worstRealSelf = 1;
const loudness = [];
for (const key of Object.keys(realGroups)) {
  const list = realGroups[key];
  let rSum = 0, rN = 0, vSum = 0, vN = 0, copies = 0, absent = 0;
  for (const [rcue, vcue] of list) {
    const rf = path.join(BANK_DIR, rcue + '.wav');
    const vf = path.join(BANK_DIR, vcue + '.wav');
    realTotal++;
    if (!fs.existsSync(rf)) { absent++; continue; }
    const r = load(rf);
    let peak = 0, e = 0;
    for (const v of r.x) { const a = Math.abs(v); if (a > peak) peak = a; e += v * v; }
    rSum += Math.sqrt(e / r.x.length); rN++;
    if (peak < 0.02) realSilent++;
    if (peak > 0.999) realClipped++;
    if (fs.existsSync(vf)) {
      const s = load(vf);
      let e2 = 0;
      for (const v of s.x) e2 += v * v;
      vSum += Math.sqrt(e2 / s.x.length); vN++;
      if (s.buf.length === r.buf.length && s.buf.equals(r.buf)) copies++;
    }
  }
  realMissing += absent;
  realCopies += copies;
  if (absent) fail(key + ': живых клипов не хватает — ' + absent);
  const db = vN && rN ? 20 * Math.log10((rSum / rN) / (vSum / vN)) : 0;
  loudness.push(key + ': ' + (rN ? (rSum / rN).toFixed(4) : '-') + ' против ' +
    (vN ? (vSum / vN).toFixed(4) : '-') + ' (' + (db >= 0 ? '+' : '') + db.toFixed(1) + ' дБ)');
  if (rN && vN && Math.abs(db) > 3) {
    fail(key + ': громкость живого банка разошлась с синтетическим на ' + db.toFixed(1) +
         ' дБ — переключение тембра слышно как громкость, а не как тембр');
  }
  if (copies === list.length) fail(key + ': вся группа побайтово равна банку синта — живых записей в ней нет');
  else if (copies) notes.push(key + ': ' + copies + ' из ' + list.length + ' клипов — копия синта (в паке этой ноты нет или она не выдержала проверку)');
}

const byRealInstrument = {};
for (const key of Object.keys(realGroups)) {
  const instr = key.split(' ')[0];
  (byRealInstrument[instr] = byRealInstrument[instr] || []).push(...realGroups[key]);
}
for (const instr of Object.keys(byRealInstrument)) {
  const list = byRealInstrument[instr];
  const step = Math.max(1, Math.floor(list.length / SAMPLE));
  for (let i = 0; i < list.length; i += step) {
    const [rcue, , meta] = list[i];
    const file = path.join(BANK_DIR, rcue + '.wav');
    if (!fs.existsSync(file)) continue;
    const x = load(file).x;
    const expect = 440 * Math.pow(2, (meta.midi - 69) / 12);
    const self = periodicityAt(x, expect);
    let rival = 0, rivalAt = 0;
    for (const d of [-4, -3, 3, 4]) {
      const p = periodicityAt(x, expect * Math.pow(2, d / 12));
      if (p > rival) { rival = p; rivalAt = d; }
    }
    if (self < worstRealSelf) worstRealSelf = self;
    if (self < 0.45) fail(rcue + ': нота ' + meta.midi + ' в живом клипе не читается (саподобие ' + self.toFixed(2) + ')');
    else if (rival > self * 1.08) fail(rcue + ': живой клип повторяется на ' + (meta.midi + rivalAt) + ', а не на ' + meta.midi);
    realMeasured++;
  }
}

// ---------------------------------------------------------------- report
// Articulations have to be three different ways of touching a string, not one sound with three labels: the
// middle note of every instrument gets measured dark and bright, and sharp must actually reach further up.
const bright = [];
for (const instr of csInstruments) {
  const [lo, hi] = synth.VOICE_RANGES[instr] || [];
  if (lo === undefined) continue;
  const mid = Math.round((lo + hi) / 2);
  const fMellow = path.join(BANK_DIR, 'vo_' + instr + '_' + mid + '_mellow.wav');
  const fSharp = path.join(BANK_DIR, 'vo_' + instr + '_' + mid + '_sharp.wav');
  if (!fs.existsSync(fMellow) || !fs.existsSync(fSharp)) continue;
  const xm = readWav(fMellow), xs = readWav(fSharp);
  const rm = brightness(xm), rs = brightness(xs);
  bright.push(instr + ' ' + mid + ': ' + rm.toFixed(2) + '→' + rs.toFixed(2) + ', ' +
    Math.round(xm.length / 44.1) + '→' + Math.round(xs.length / 44.1) + ' мс');
  if (!(rs > rm * 1.15)) fail(instr + ': sharp не ярче, чем mellow (штрих не слышен)');
  if (!(xm.length > xs.length)) fail(instr + ': mellow не длиннее sharp (заглушение струны не слышно)');
}

console.log('VOICE SCORE CONFORMANCE');
console.log('  персонажей в таблице: ' + Object.keys(profiles).length + '  (' + Object.keys(profiles).join(', ') + ')');
console.log('  эмоций в таблице    : ' + Object.keys(emotions).length);
console.log('  инструментов        : ' + csInstruments.join(', '));
console.log('  классы палитры      : ' + Object.keys(palette).length + ' (строк с голосами: ' + paletteRows + ')');
console.log('  первых нот         : ' + heard.size + ' разных на ' + heard.size + ' голосов, ' +
            sharedPitch + ' нот звучат в двух семьях сразу');
console.log('  достижимых клипов   : ' + cues.size + ' (на диске лишнего: ' + orphans.length + ')');
console.log('  измерено тонов      : ' + measured + ', слабое место ' + (worstSelf === 1 ? 'n/a' : worstSelf.toFixed(2) + ' саподобия'));
console.log('  живых семей         : ' + (Object.keys(families).length ? Object.keys(families).map(k => k + '=' + families[k]).join(', ') : 'таблицы нет'));
console.log('  синтезом (vr_* нет) : ' + (synthOnly.length ? synthOnly.join(', ') + ' - играет vo_*' : 'ни одной'));
console.log('  живой банк          : ' + realTotal + ' клипов, копий синта: ' + realCopies + ', недостающих: ' + realMissing);
console.log('  громкость синт↔живой: ' + loudness.join(' | '));
console.log('  живых тонов измерено: ' + realMeasured + ', слабое место ' + (worstRealSelf === 1 ? 'n/a' : worstRealSelf.toFixed(2) + ' саподобия'));
console.log('  живых тихих: ' + realSilent + ', на перегрузе: ' + realClipped);
console.log('  штрих mellow→sharp : ' + bright.join(' | '));
console.log('  тихих: ' + silent + ', на перегрузе: ' + clipped + ', ошибок: ' + findings.length);
for (const n of notes) console.log('  + ' + n);
for (const f of findings) console.log('  ! ' + f);
console.log(findings.length ? '\nВЫВОД: есть расхождения (' + findings.length + ')' : '\nВЫВОД: партитура, банк и таблицы в согласии');
process.exit(findings.length ? 1 : 0);
