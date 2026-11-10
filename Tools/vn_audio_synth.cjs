// REZONANCE - procedural sound effects for the VN engine (no external services, no keys).
//   node vn_audio_synth.cjs              -> write every clip into the Unity project
//   node vn_audio_synth.cjs --dry        -> print the table, write nothing
//   node vn_audio_synth.cjs --peek NAME  -> write one clip into _audio_preview/ for listening
// Why synthesis instead of a sample pack: UI clicks and voice blips need exact length, exact pitch and a
// deterministic character-to-character difference; a pack gives none of that and carries a licence. The
// recipes below are additive synthesis with an envelope, a one-pole low-pass and 1-3 ms edge fades, so no
// clip clicks. Output is 44100 Hz / 16-bit / mono PCM WAV, which Unity imports as-is.
const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const UNITY = P.AUDIO;
const SR = 44100;

// ---------------------------------------------------------------- primitives
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);

/** Deterministic PRNG so a re-run produces byte-identical files. */
function rng(seed) {
  let s = seed >>> 0;
  return () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; };
}

/** One-pole low-pass; alpha = dt/(dt+1/(2*pi*cut)). */
function lowpass(x, cutHz, alpha0 = 0) {
  const dt = 1 / SR, rc = 1 / (2 * Math.PI * cutHz), a = dt / (dt + rc);
  let y = alpha0;
  return x.map(v => (y += a * (v - y)));
}

/** Exponential-ish decay envelope with linear attack and release edges. */
function env(n, attackMs, decayMs, releaseMs, curve = 1) {
  const a = Math.round(SR * attackMs / 1000), r = Math.round(SR * releaseMs / 1000);
  const d = Math.max(1, Math.round(SR * decayMs / 1000));
  const out = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    let v;
    if (i < a) v = a > 0 ? i / a : 1;
    else if (i >= n - r) v = r > 0 ? clamp((n - i) / r, 0, 1) : 0;
    else v = Math.pow(Math.exp(-(i - a) / d), curve);
    out[i] = v;
  }
  return out;
}

/** Sum of harmonics: partials = [[ratio, amplitude], ...]; glide shifts the fundamental over time. */
function partials(ms, base, parts, glide = 0, vibrato = null) {
  const n = Math.round(SR * ms / 1000), out = new Float64Array(n);
  for (let i = 0; i < n; i++) {
    const t = i / SR, k = i / n;
    let f = base * (1 + glide * k);
    if (vibrato) f *= 1 + vibrato.depth * Math.sin(2 * Math.PI * vibrato.rate * t);
    let v = 0;
    for (const [ratio, amp] of parts) v += amp * Math.sin(2 * Math.PI * f * ratio * t);
    out[i] = v;
  }
  return out;
}

/** White noise of a given length. */
function noise(ms, seed) {
  const n = Math.round(SR * ms / 1000), rand = rng(seed), out = new Float64Array(n);
  for (let i = 0; i < n; i++) out[i] = rand() * 2 - 1;
  return out;
}

const mul = (a, b) => a.map((v, i) => v * (typeof b === 'number' ? b : (b[i] || 0)));
// Layering two sounds of different length is normal here (a tone plus a shorter noise transient); the shorter
// one simply contributes nothing past its own end.
const add = (a, b) => a.map((v, i) => v + (typeof b === 'number' ? b : (b[i] || 0)));

/** Normalise to a peak amplitude; NaN never survives, and the last 4 ms always fades out. */
function peak(x, target) {
  let m = 0;
  for (const v of x) if (Number.isFinite(v) && Math.abs(v) > m) m = Math.abs(v);
  const scaled = m > 0 ? x.map(v => (Number.isFinite(v) ? v * (target / m) : 0)) : x.map(() => 0);
  return softEnd(scaled);
}

/** A clip that ends mid-cycle pops on every player; 4 ms of release is inaudible and kills the pop. */
function softEnd(x, ms = 4) {
  const r = Math.min(x.length, Math.round(SR * ms / 1000));
  const out = Float64Array.from(x);
  for (let i = 0; i < r; i++) out[out.length - 1 - i] *= i / r;
  return out;
}

/** 16-bit PCM mono WAV. */
function wav(samples) {
  const n = samples.length, bytes = 44 + 2 * n, buf = Buffer.alloc(bytes);
  buf.write('RIFF', 0); buf.writeUInt32LE(bytes - 8, 4); buf.write('WAVE', 8);
  buf.write('fmt ', 12); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20); buf.writeUInt16LE(1, 22);
  buf.writeUInt32LE(SR, 24); buf.writeUInt32LE(SR * 2, 28); buf.writeUInt16LE(2, 32); buf.writeUInt16LE(16, 34);
  buf.write('data', 36); buf.writeUInt32LE(2 * n, 40);
  for (let i = 0; i < n; i++) buf.writeInt16LE(Math.round(clamp(samples[i], -1, 1) * 32767), 44 + 2 * i);
  return buf;
}

// ---------------------------------------------------------------- UI sounds
// Loudness targets are deliberate: hover and advance must sit under the voice, confirm can be the loudest.
const UI = {
  sfx_ui_hover: () => {
    const x = partials(45, 1180, [[1, 1], [2, 0.18]]);
    return peak(mul(x, env(x.length, 1, 14, 6)), 0.16);
  },
  sfx_ui_click: () => {
    const tone = partials(70, 620, [[1, 1], [2, 0.35], [3, 0.12]]);
    const tick = lowpass(noise(8, 11), 5200);
    const body = add(mul(tone, env(tone.length, 1, 26, 8)), mul(tick, env(tick.length, 0, 4, 2)));
    return peak(mul(body, 1), 0.30);
  },
  sfx_ui_back: () => {
    const x = partials(85, 520, [[1, 1], [2, 0.2]], -0.36);
    return peak(mul(x, env(x.length, 1, 24, 8)), 0.24);
  },
  sfx_ui_open: () => {
    const x = partials(170, 300, [[1, 1], [2, 0.25]], 1.15);
    const air = lowpass(noise(120, 23), 2600);
    const body = add(mul(x, env(x.length, 6, 90, 20)), mul(air, env(air.length, 20, 60, 20)));
    return peak(body, 0.28);
  },
  sfx_ui_close: () => {
    const x = partials(160, 620, [[1, 1], [2, 0.2]], -0.55);
    const air = lowpass(noise(90, 31), 1900);
    const body = add(mul(x, env(x.length, 4, 70, 18)), mul(air, env(air.length, 25, 40, 20)));
    return peak(body, 0.26);
  },
  sfx_ui_choose: () => {
    const a = partials(55, 523, [[1, 1], [2, 0.2]]);
    const b = partials(80, 784, [[1, 1], [2, 0.2]]);
    const both = new Float64Array(a.length + b.length);
    a.forEach((v, i) => { both[i] = v * env(a.length, 1, 30, 8)[i]; });
    b.forEach((v, i) => { both[a.length + i] = v * env(b.length, 1, 45, 12)[i]; });
    return peak(both, 0.30);
  },
  sfx_ui_confirm: () => {
    const notes = [523, 659, 784], step = Math.round(SR * 0.07);
    const out = new Float64Array(step * 3 + Math.round(SR * 0.12));
    notes.forEach((f, k) => {
      const x = partials(150, f, [[1, 1], [2, 0.12], [3, 0.05]]);
      const e = env(x.length, 3, 70, 20);
      x.forEach((v, i) => { const j = k * step + i; if (j < out.length) out[j] += v * e[i] * 0.6; });
    });
    return peak(out, 0.32);
  },
  sfx_ui_error: () => {
    const a = partials(90, 196, [[1, 1], [2, 0.5], [3, 0.25]]);   // square-ish, low
    const b = partials(120, 147, [[1, 1], [2, 0.5], [3, 0.25]]);
    const out = new Float64Array(a.length + b.length);
    a.forEach((v, i) => { out[i] = v * env(a.length, 1, 60, 8)[i]; });
    b.forEach((v, i) => { out[a.length + i] = v * env(b.length, 1, 80, 12)[i]; });
    return peak(out, 0.30);
  },
  sfx_ui_page: () => {
    const n = noise(140, 47);
    const e = new Float64Array(n.length);
    for (let i = 0; i < n.length; i++) {
      const k = i / n.length;
      e[i] = Math.sin(Math.PI * k) * (0.35 + 0.65 * k);
    }
    return peak(lowpass(mul(n, e), 3400), 0.20);
  },
  sfx_ui_toggle_on: () => {
    const x = partials(60, 880, [[1, 1], [2, 0.25]]);
    return peak(mul(x, env(x.length, 1, 20, 6)), 0.22);
  },
  sfx_ui_toggle_off: () => {
    const x = partials(60, 587, [[1, 1], [2, 0.25]]);
    return peak(mul(x, env(x.length, 1, 20, 6)), 0.20);
  },
  sfx_text_advance: () => {
    const x = partials(38, 940, [[1, 1], [3, 0.15]]);
    return peak(mul(x, env(x.length, 0, 10, 4)), 0.14);
  },
  sfx_screen_text: () => {
    // terminal line appears: three crushed square bursts, deterministic
    const rand = rng(913), out = new Float64Array(Math.round(SR * 0.2));
    for (let i = 0; i < out.length; i++) {
      const k = i / out.length;
      const gate = Math.floor(k * 5);
      const f = 420 + gate * 180 + rand() * 60;
      const sq = Math.sign(Math.sin(2 * Math.PI * f * (i / SR))) * 0.6 + Math.sin(2 * Math.PI * f * 2 * (i / SR)) * 0.2;
      out[i] = sq * Math.pow(1 - k, 1.6) * (gate % 2 === 0 ? 1 : 0.55);
    }
    return peak(out, 0.22);
  },
};

// ---------------------------------------------------------------- voice bank
// Speech is a plucked string, not a beep. The score is the Editor's idea, taken literally:
//   a character owns one open string of one instrument, so their identity survives every line;
//   the emotion plays that string in another mode - a register shift, a walk of degrees, an articulation.
// One clip per (instrument, note, articulation) across the range the score declares, which is deliberately
// wider than the notes reachable today: retuning a row in VNVoiceScore.cs must never produce silence.
// VNVoiceScore.ReachableCues() is recomputed against these files by the self-test suite.
const BANK = {};

/** MIDI note number to Hz, A4 = 69 = 440 Hz. */
const mtof = (m) => 440 * Math.pow(2, (m - 69) / 12);

// String models. Stiffness bends the partials sharp the further they sit from the fundamental, which is
// exactly what makes a wound bass string sound like itself and a ukulele string sound "plinky"; pick is where
// the hand plucks (a node there silences that partial, and the difference between 0.18 and 0.30 is the whole
// difference between the instruments at the same note); alpha is how fast the partial spectrum falls away.
//
// tilt is a per-family multiplier on the articulation's spectral slope. It exists because some of the eight
// families below are not nail-on-a-wound-string at all: a hammer, a finger pad, two courses in unison, a long
// open string. What says "hammer" and "finger" is how fast the spectrum falls away from the fundamental, and an
// articulation alone cannot say it - the same nail would otherwise leave a bass and a harp with the same stack
// of partials. tilt is therefore part of the instrument, not of the stroke: the three articulations keep their
// own durations, gains and slopes for every family, and the checker measures that the difference between dark
// and bright is still audible on each of them. A family whose spectrum was pushed toward a single partial would
// fail that measurement honestly - there would be nothing left above the fundamental for a nail to reach.
const INSTRUMENTS = {
  bass: { stiffness: 0.0004, pick: 0.30, noiseMs: 7, decay: 1.05, seed: 3011 },
  cello: { stiffness: 0.0006, pick: 0.26, noiseMs: 6, decay: 1.22, seed: 6011, tilt: 0.95 },
  nylon: { stiffness: 0.0009, pick: 0.22, noiseMs: 4, decay: 1.0, seed: 4103 },
  steel: { stiffness: 0.0013, pick: 0.19, noiseMs: 3.5, decay: 0.9, seed: 6317, tilt: 0.95 },
  ukulele: { stiffness: 0.0016, pick: 0.18, noiseMs: 2.5, decay: 0.72, seed: 5227 },
  // no winding, a finger rather than a nail: the fundamental survives, the top of the spectrum does not
  harp: { stiffness: 0.0005, pick: 0.14, noiseMs: 3, decay: 1.45, seed: 6571, tilt: 0.8 },
  // struck, not plucked: a small hammer on a short thin string. A family whose spectrum is one partial cannot
  // answer the stroke contract at all - there would be nothing above the fundamental for a nail to reach - so
  // the hammer excites a stack of partials and then damps it almost at once: the voice is the attack, not the ring
  dulcimer: { stiffness: 0.0006, pick: 0.09, noiseMs: 1.2, decay: 0.88, seed: 6733, tilt: 0.85 },
  // two courses, a metal pick, a shallow body: bright, buzzy, and it carries across a room of people
  bouzouki: { stiffness: 0.002, pick: 0.11, noiseMs: 3.2, decay: 1.12, seed: 6907, tilt: 0.9 },
};

// How the string is attacked. A plucked string's spectrum is |sin(pi*k*pick)| / k^p: the tilt exponent p is
// the articulation, and the rest belongs to the instrument. Mellow is the flesh of a thumb near the neck,
// sharp is a nail close to the bridge - and a nail leaves far more high partials ringing. open is how far
// above the fundamental the tone is allowed to speak, in multiples of the note itself: a fixed hertz figure
// cannot work across three octaves, because 2 kHz is the top of a ukulele's voice and the bottom of a bass's.
const ARTICULATIONS = {
  mellow: { ms: 235, tilt: 2.30, damp: 1.35, bend: 0.0, gain: 0.30, open: 9, tick: 0.16 },
  plain: { ms: 175, tilt: 1.80, damp: 1.0, bend: 0.004, gain: 0.33, open: 20, tick: 0.24 },
  sharp: { ms: 120, tilt: 1.40, damp: 0.72, bend: 0.010, gain: 0.36, open: 40, tick: 0.34 },
};

/**
 * One plucked note: inharmonic partials shaped by the pluck position, an exponential per-partial decay, a
 * noise transient where the nail leaves the string, and a hard pick's micro-bend at the very attack.
 */
function pluck(midi, instrumentKey, articulationKey) {
  const I = INSTRUMENTS[instrumentKey] || INSTRUMENTS.nylon;
  const A = ARTICULATIONS[articulationKey] || ARTICULATIONS.plain;
  const f0 = mtof(midi);
  const n = Math.round(SR * A.ms / 1000);
  const out = new Float64Array(n);
  const nyq = SR * 0.45;
  const limit = Math.min(24, Math.floor(nyq / f0));
  for (let k = 1; k <= limit; k++) {
    const fk = f0 * k * Math.sqrt(1 + I.stiffness * k * k);
    if (fk >= nyq) break;
    // The initial shape of a plucked string puts no energy into a partial whose node sits under the pick.
    const node = Math.abs(Math.sin(Math.PI * k * I.pick));
    const amp = node / Math.pow(k, A.tilt * (I.tilt || 1));
    if (amp < 0.0008) continue;
    // Higher partials die sooner; damp stretches or shortens the whole rolloff.
    const tau = SR * (I.decay * A.damp) / (22 * Math.pow(k, 0.62));
    for (let i = 0; i < n; i++) {
      const t = i / SR;
      const bend = A.bend > 0 ? 1 + A.bend * Math.exp(-t / 0.004) : 1;
      out[i] += amp * Math.sin(2 * Math.PI * fk * bend * t) * Math.exp(-i / tau);
    }
  }
  // The cut follows the note, not a fixed number of hertz: the tone of a 65 Hz bass string and of a 660 Hz
  // ukulele string live at completely different heights.
  const body = lowpass(out, Math.min(nyq, f0 * A.open));
  const tn = Math.round(SR * I.noiseMs / 1000);
  const tick = lowpass(noise(I.noiseMs, I.seed + midi), Math.min(nyq, f0 * A.open * 1.5));
  const te = env(tn, 0, I.noiseMs * 0.55, 1);
  const mix = new Float64Array(n);
  for (let i = 0; i < n; i++) mix[i] = body[i];
  for (let i = 0; i < tn && i < n; i++) mix[i] += tick[i] * te[i] * A.tick;
  return peak(mix, A.gain);
}

const voiceBank = (instrumentKey, midi, articulationKey) =>
  pluck(midi, instrumentKey, articulationKey);

// Note range baked per instrument, in MIDI numbers. VNVoiceScore.cs declares the same window as the profile
// min/max, and vn_voice_check.cjs compares the two files, so a retuned row without a re-bake is a failure
// instead of a silent character.
//
// The window is sized around the walk, not around the roots. An emotion row reaches from root-7 (cold, angry,
// tired drop a fifth at most) to root+19 (happy and surprised lift a fifth and walk twelve semitones over
// it). Baking root-7 .. root+19 for every root the cast uses is what lets a note walk its whole mode without
// being clamped onto a boundary note, and a clamped note is a step nobody hears.
//   bass    28 .. 71  serves roots 35 .. 52   (Salvator, Operator, Teren, Minerva, Irena-low)
//   cello   33 .. 76  serves roots 40 .. 57   (Adel, Sera, Miron, Elias)
//   nylon   45 .. 88  serves roots 52 .. 69   (Bartender, Agata, Player, Semen, Irena, Rem)
//   steel   47 .. 90  serves roots 54 .. 71   (Ilmar, Taliya, Hemera, Edda)
//   ukulele 52 .. 95  serves roots 59 .. 76   (Nika, Gloria, Liberty, Ruta)
//   harp    50 .. 93  serves roots 57 .. 74   (Liora, Maya, Mora, Eva)
//   dulcimer 60 .. 103 serves roots 67 .. 84   (Tomo, Sayya, Nikta)
//   bouzouki 57 .. 100 serves roots 64 .. 81  (Ina, Pacifica)
//
// Eight families instead of three, because the cast outgrew three: the character cards of V9 list twenty-eight
// individual people, and three instruments cannot give twenty-eight of them a different note each. The order of
// these keys is the order of VNVoiceScore.Instruments - vn_voice_check.cjs compares the two lists as written, not
// as sorted, so a family added here has to be inserted at the same place there.
const VOICE_RANGES = {
  bass: [28, 71],
  cello: [33, 76],
  nylon: [45, 88],
  steel: [47, 90],
  ukulele: [52, 95],
  harp: [50, 93],
  dulcimer: [60, 103],
  bouzouki: [57, 100],
};

for (const instrumentKey of Object.keys(INSTRUMENTS)) {
  const [lo, hi] = VOICE_RANGES[instrumentKey];
  for (const articulationKey of Object.keys(ARTICULATIONS)) {
    for (let midi = lo; midi <= hi; midi++) {
      const name = 'vo_' + instrumentKey + '_' + midi + '_' + articulationKey;
      BANK[name] = () => voiceBank(instrumentKey, midi, articulationKey);
    }
  }
}

/**
 * The palette rule, written down instead of being felt.
 *
 * Twenty-eight individual character cards is more people than three instruments can hand a note each, so the
 * cast has to be spread over eight families - and "spread" needs a reason that is not the ear of whoever typed
 * the row. The reason this project uses is the temperament the card itself states: each card names the kind of
 * person it is holding (a signatory, a worker of procedure, a woman who keeps giving), and one family answers
 * one such kind. The class names below are the eight classes; the voice list is the cast the class claimed; the
 * window line is the band of roots the class is allowed to sit in, which is the baked window minus the deepest
 * register shift (cold, -7) and minus the highest cadence (+19) so that no mode of anybody loses a step.
 *
 * vn_voice_check.cjs reads this table against the profiles in VNVoiceScore.cs and reports every character the
 * rule did not claim, so an assignment is either justified here or it is a finding. The full argument, with the
 * words quoted from the cards, is Docs/INSTRUMENT_PALETTE_V1.md.
 */
const PALETTE = {
  bass: {
    temperament: 'signatory',
    says: 'те, кто подписывал: машина, авторы проекта, уставшая власть',
    band: [35, 52],
    voices: ['salvator', 'operator', 'minerva', 'teren'],
  },
  cello: {
    temperament: 'body-and-price',
    says: 'взрослая тяжесть: руки, которые что-то сделали, и цена, которую за это платят',
    band: [40, 57],
    voices: ['adel', 'sera', 'miron', 'ruta'],
  },
  nylon: {
    temperament: 'street',
    says: 'те, кто ходит по улице, и внутренность протагониста',
    band: [52, 69],
    voices: ['agata', 'bartender', 'player', 'semen', 'irena', 'rem'],
  },
  steel: {
    temperament: 'procedure',
    says: 'смена, регламент, расписание, точный термин: те, кто доверяет порядку',
    band: [54, 71],
    voices: ['ilmar', 'elias', 'taliya', 'hemera', 'edda'],
  },
  ukulele: {
    temperament: 'short-and-bright',
    says: 'самый короткий и светлый звук: реплики, которые прилетают раньше мысли',
    band: [59, 76],
    voices: ['nika', 'gloria', 'liberty'],
  },
  harp: {
    temperament: 'does-not-let-go',
    says: 'то, что не отпускает: горе, забота, вина, которая продолжает звенеть после фразы',
    band: [57, 74],
    voices: ['liora', 'maya', 'mora', 'eva'],
  },
  dulcimer: {
    temperament: 'small-and-struck',
    says: 'малые и ударные: коротким сигналом без нарастания - юные, немые, ночные',
    band: [67, 84],
    voices: ['tomo', 'sayya', 'nikta'],
  },
  bouzouki: {
    temperament: 'addressed-to-a-crowd',
    says: 'обращённые к толпе и опасные: голос, поставленный для шумного помещения',
    band: [64, 81],
    voices: ['ina', 'pacifica'],
  },
};

/**
 * Audition reel: one file per character, a line played the way the runtime plays it - a pluck every two
 * visible characters, the mode walk under it, the cadence on every mark. Listening to one clip tells you
 * nothing; listening to a sentence tells you whether the note fits the person.
 *
 * The rows mirror the code table in VNVoiceScore.cs, which is the default the cast table overrides inside
 * Unity; a hand-edited row is heard in the game, while this reel says what the score table itself claims.
 * Keeping the five emotions of a reel different per character is deliberate - you should hear the mode, not
 * the register, when you compare two people.
 */
const AUDITION = {
  operator: { instrument: 'bass', root: 40, emotions: ['neutral', 'angry', 'cold', 'soft', 'mocking'] },
  player: { instrument: 'nylon', root: 57, emotions: ['neutral', 'thinking', 'sad', 'smile', 'worried'] },
  gloria: { instrument: 'ukulele', root: 64, emotions: ['neutral', 'happy', 'surprised', 'serious', 'tired'] },
  irena: { instrument: 'nylon', root: 64, emotions: ['neutral', 'soft', 'serious', 'angry', 'thinking'] },
  agata: { instrument: 'nylon', root: 52, emotions: ['neutral', 'cold', 'tired', 'sad', 'blank'] },
  liberty: { instrument: 'ukulele', root: 71, emotions: ['neutral', 'tense', 'mocking', 'thinking', 'worried'] },
  bartender: { instrument: 'nylon', root: 55, emotions: ['neutral', 'calm', 'smile', 'serious', 'blank'] },
  minerva: { instrument: 'bass', root: 47, emotions: ['neutral', 'cold', 'serious', 'thinking', 'sad'] },
  salvator: { instrument: 'bass', root: 35, emotions: ['neutral', 'worried', 'tense', 'tired', 'soft'] },
  nika: { instrument: 'ukulele', root: 59, emotions: ['neutral', 'worried', 'sad', 'smile', 'surprised'] },
  ruta: { instrument: 'cello', root: 55, emotions: ['neutral', 'tired', 'blank', 'soft', 'cold'] },
  teren: { instrument: 'bass', root: 52, emotions: ['neutral', 'tired', 'cold', 'serious', 'angry'] },
  semen: { instrument: 'nylon', root: 59, emotions: ['neutral', 'calm', 'worried', 'blank', 'soft'] },
  rem: { instrument: 'nylon', root: 69, emotions: ['neutral', 'blank', 'cold', 'thinking', 'sad'] },

  // the five families the palette added, in the same reel form; the emotions are the ones the card says the
  // character actually uses, so listening to two people of one family hears the mode difference, not the note
  adel: { instrument: 'cello', root: 41, emotions: ['neutral', 'cold', 'serious', 'mocking', 'tired'] },
  sera: { instrument: 'cello', root: 47, emotions: ['neutral', 'serious', 'thinking', 'angry', 'blank'] },
  miron: { instrument: 'cello', root: 52, emotions: ['neutral', 'tired', 'soft', 'thinking', 'calm'] },

  ilmar: { instrument: 'steel', root: 55, emotions: ['neutral', 'thinking', 'mocking', 'worried', 'tired'] },
  elias: { instrument: 'steel', root: 59, emotions: ['neutral', 'serious', 'blank', 'worried', 'cold'] },
  taliya: { instrument: 'steel', root: 62, emotions: ['neutral', 'serious', 'cold', 'thinking', 'sad'] },
  hemera: { instrument: 'steel', root: 67, emotions: ['neutral', 'blank', 'serious', 'tense', 'angry'] },
  edda: { instrument: 'steel', root: 71, emotions: ['neutral', 'smile', 'calm', 'mocking', 'blank'] },

  liora: { instrument: 'harp', root: 57, emotions: ['neutral', 'tense', 'worried', 'soft', 'cold'] },
  maya: { instrument: 'harp', root: 62, emotions: ['neutral', 'sad', 'tired', 'soft', 'thinking'] },
  mora: { instrument: 'harp', root: 66, emotions: ['neutral', 'smile', 'thinking', 'mocking', 'worried'] },
  eva: { instrument: 'harp', root: 71, emotions: ['neutral', 'worried', 'thinking', 'sad', 'surprised'] },

  tomo: { instrument: 'dulcimer', root: 69, emotions: ['neutral', 'smile', 'tired', 'calm', 'blank'] },
  sayya: { instrument: 'dulcimer', root: 74, emotions: ['neutral', 'thinking', 'serious', 'blank', 'soft'] },
  nikta: { instrument: 'dulcimer', root: 81, emotions: ['neutral', 'surprised', 'mocking', 'happy', 'thinking'] },

  ina: { instrument: 'bouzouki', root: 67, emotions: ['neutral', 'cold', 'serious', 'tense', 'angry'] },
  pacifica: { instrument: 'bouzouki', root: 76, emotions: ['neutral', 'happy', 'angry', 'mocking', 'tense'] },
};

// The sixteen emotion rows, mirrored from VNVoiceScore.cs; the self-test in Unity fails if the two drift.
const SCORE_MODES = {
  neutral: [0, [0, 4, 7, 4, 2], 'plain'],
  soft: [7, [0, 3, 7, 5, 3], 'mellow'],
  angry: [-5, [0, 1, 6, 3, 0], 'sharp'],
  sad: [-3, [0, 3, 5, 8, 5], 'mellow'],
  smile: [4, [0, 4, 7, 11, 7], 'plain'],
  happy: [7, [0, 4, 7, 12, 9], 'sharp'],
  surprised: [7, [0, 4, 8, 12, 8], 'sharp'],
  serious: [-2, [0, 3, 7, 5, 3], 'plain'],
  thinking: [0, [0, 2, 3, 7, 10, 7], 'mellow'],
  mocking: [5, [0, 1, 4, 7, 10], 'sharp'],
  worried: [1, [0, 3, 6, 8, 6], 'plain'],
  tense: [-1, [0, 1, 3, 6, 1], 'sharp'],
  cold: [-7, [0, 3, 8, 6, 3], 'mellow'],
  calm: [0, [0, 5, 7, 5, 2], 'mellow'],
  tired: [-5, [0, 3, 5, 3, 0], 'mellow'],
  blank: [0, [0, 0, 0, 0], 'plain'],
};

function audition(who) {
  const cfg = AUDITION[who];
  const gap = Math.round(SR * 0.075);           // the tempo a line of ordinary length plays at
  const phrase = gap * 9;
  const out = new Float64Array(phrase * cfg.emotions.length + SR);
  cfg.emotions.forEach((emo, e) => {
    const [shift, degrees, artic] = SCORE_MODES[emo];
    for (let s = 0; s < 8; s++) {
      const midi = clamp(cfg.root + shift + degrees[s % degrees.length], 24, 96);
      const x = voiceBank(cfg.instrument, midi, artic);
      const at = e * phrase + s * gap;
      for (let i = 0; i < x.length && at + i < out.length; i++) out[at + i] += x[i];
    }
    // the last mark of the sentence takes the cadence degree
    const midi = clamp(cfg.root + shift + degrees[degrees.length - 1], 24, 96);
    const x = voiceBank(cfg.instrument, midi, artic);
    const at = e * phrase + 8 * gap;
    for (let i = 0; i < x.length && at + i < out.length; i++) out[at + i] += x[i];
  });
  return peak(out, 0.5);
}

// ---------------------------------------------------------------- output
// The tables are exported so vn_voice_check.cjs can compare them against Runtime/Presentation/VNVoiceScore.cs;
// rendering stays the CLI's job. main() keeps the historical flat indentation of the output block.
if (require.main === module) main();
module.exports = { INSTRUMENTS, ARTICULATIONS, SCORE_MODES, AUDITION, VOICE_RANGES, PALETTE };

function main() {
const folderFor = (name) => (name.startsWith('vo_') ? 'voice' : 'sfx');
const ALL = Object.assign({}, UI, BANK);
const dry = process.argv.indexOf('--dry') >= 0;
const peekAt = process.argv.indexOf('--peek');
const auditionAt = process.argv.indexOf('--audition');

if (auditionAt >= 0) {
  const who = process.argv[auditionAt + 1];
  if (who && !AUDITION[who]) { console.error('unknown voice "' + who + '"'); process.exit(1); }
  const outDir = P.previewDir();
  fs.mkdirSync(outDir, { recursive: true });
  for (const k of Object.keys(AUDITION)) {
    if (who && k !== who) continue;
    const samples = audition(k);
    fs.writeFileSync(path.join(outDir, 'audition_' + k + '.wav'), wav(samples));
    console.log('audition ' + k.padEnd(9) + ' -> ' + outDir + '/audition_' + k + '.wav  ' +
      (samples.length / SR).toFixed(1) + ' s, ' + AUDITION[k].emotions.join(' / '));
  }
  process.exit(0);
}

if (peekAt >= 0) {
  const name = process.argv[peekAt + 1];
  if (!ALL[name]) { console.error('unknown clip "' + name + '"'); process.exit(1); }
  const outDir = P.previewDir();
  fs.mkdirSync(outDir, { recursive: true });
  fs.writeFileSync(path.join(outDir, name + '.wav'), wav(ALL[name]()));
  console.log('preview -> ' + path.join(outDir, name + '.wav'));
  process.exit(0);
}

const table = [];
let bytesTotal = 0;
for (const name of Object.keys(ALL)) {
  const samples = ALL[name]();
  const bytes = wav(samples);
  bytesTotal += bytes.length;
  const bus = folderFor(name);
  table.push([name, bus, (samples.length / SR * 1000).toFixed(0) + ' ms', (bytes.length / 1024).toFixed(1) + ' KB']);
  if (dry) continue;
  const dir = path.join(UNITY, bus);
  fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, name + '.wav'), bytes);
}
console.log((dry ? 'DRY RUN, nothing written\n' : 'written into ' + UNITY + '\n'));
for (const row of table) console.log('  ' + row[0].padEnd(28) + row[1].padEnd(8) + row[2].padStart(8) + '   ' + row[3].padStart(9));
console.log('\nклипов: ' + table.length + ' (UI ' + Object.keys(UI).filter(k => !k.startsWith('vo_')).length +
  ', ноты ' + Object.keys(BANK).length + '), вес ' + (bytesTotal / 1024 / 1024).toFixed(2) + ' МБ');
}
