// REZONANCE - staging document vs the live Unity engine, read-only cross-check.
//   node vn_engine_xcheck.cjs            -> parity report: UNITY_V1.json vs act1.json + ru.csv
//   node vn_engine_xcheck.cjs --expect   -> writes _smoke_emotion_expect.tsv (input for the in-editor probe)
// Nothing here writes into the Unity project. The engine side of the same check (Play Mode walk over the
// first six scenes) is described in Resonance_ACT_1_ENGINE_SMOKE_V1.md §6.
const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const DOC = P.DOC;
const ACT = P.ACT_JSON;
const RU = P.RU_CSV;
const EXPECT = P.EXPECT;

// Scenes the smoke run walks; the sixth one is the first real hub (9 menus, 1 mini game).
const SMOKE_SCENES = [
  'act1.belaya-komnata', 'act1.oshibka-pokhozhaya-na-shans', 'act1.imya-kotorogo-net',
  'act1.koridor-ne-zhdet', 'act1.signal', 'act1.kamera-s-narisovannoy-dveryu',
];

if (!fs.existsSync(DOC)) fail('missing document ' + DOC);
if (!fs.existsSync(ACT)) fail('missing engine data ' + ACT + ' (Unity project not on this disk?)');
const doc = JSON.parse(fs.readFileSync(DOC, 'utf8'));
const eng = JSON.parse(fs.readFileSync(ACT, 'utf8'));

const docScenes = Array.isArray(doc.scenes) ? doc.scenes : Object.values(doc.scenes);
const engScenes = Array.isArray(eng.scenes) ? eng.scenes : Object.values(eng.scenes);
const engNodeById = new Map();
const engBranchIds = new Set();
for (const s of engScenes) for (const b of (s.branches || [])) {
  engBranchIds.add(b.id);
  for (const n of (b.nodes || [])) engNodeById.set(n.id, n);
}

if (process.argv.indexOf('--expect') >= 0) {
  const rows = [];
  for (const s of docScenes) {
    if (SMOKE_SCENES.indexOf(s.id) < 0) continue;
    for (const b of (s.branches || [])) for (const n of (b.nodes || [])) {
      const ps = (n.stage || {}).portraits || [];
      if (!ps.length) continue;
      rows.push([n.id, n.speaker || '', ps.map(p => p.characterId + ':' + p.emotionId + ':' + p.slot).join(';'),
        (n.stage || {}).portraitMode || ''].join('\t'));
    }
  }
  fs.writeFileSync(EXPECT, rows.join('\n') + '\n', 'utf8');
  console.log('wrote ' + rows.length + ' expectation rows -> ' + EXPECT);
  console.log('run in Unity (Play Mode, VN_Boot): see Resonance_ACT_1_ENGINE_SMOKE_V1.md §0 step 3');
  process.exit(0);
}

// ---------------------------------------------------------------- localization keys
const ruKeys = new Set();
if (fs.existsSync(RU)) {
  for (const line of fs.readFileSync(RU, 'utf8').split(/\r?\n/)) {
    const m = line.match(/^"?([^",\n]+)"?,/);
    if (m) ruKeys.add(m[1]);
  }
} else console.log('no ru.csv at ' + RU + ' - l10n check skipped');

const out = [];
const docIds = new Set();
let menus = 0, options = 0, targetMismatch = 0, labelMismatch = 0, resumeMismatch = 0, noL10n = 0, dangling = 0;
const notes = [];
let engNodeCount = engNodeById.size;

for (const s of docScenes) {
  for (const b of (s.branches || [])) for (const n of (b.nodes || [])) {
    docIds.add(n.id);
    if (ruKeys.size && !ruKeys.has(n.id)) noL10n++;
    const en = engNodeById.get(n.id);
    if (!en) { if (notes.length < 8) notes.push('node absent in engine data: ' + n.id); continue; }
    if (!n.menu) continue;
    menus++;
    for (const o of (n.menu.options || [])) {
      options++;
      if (o.targetBranchId && !engBranchIds.has(o.targetBranchId)) {
        dangling++;
        if (notes.length < 12) notes.push('dangling target ' + o.id + ' -> ' + o.targetBranchId);
      }
      const eo = (en.options || []).find(x => x.id === o.id) || (en.options || []).find(x => x.label === o.label);
      if (!eo) { targetMismatch++; if (notes.length < 12) notes.push('option absent in engine: ' + o.id); continue; }
      if ((eo.targetBranchId || '') !== (o.targetBranchId || '')) {
        targetMismatch++;
        if (notes.length < 12) notes.push('TARGET ' + o.id + ' doc="' + o.targetBranchId + '" eng="' + eo.targetBranchId + '"');
      }
      if ((eo.label || '').trim() !== (o.label || '').trim()) {
        labelMismatch++;
        if (notes.length < 12) notes.push('LABEL ' + o.id);
      }
      if (!!eo.returnsToMenu !== !!o.returnsToMenu) {
        resumeMismatch++;
        if (notes.length < 12) notes.push('returnsToMenu ' + o.id + ' doc=' + !!o.returnsToMenu + ' eng=' + !!eo.returnsToMenu);
      }
    }
  }
}
const engOnly = [];
for (const id of engNodeById.keys()) if (!docIds.has(id)) engOnly.push(id);

let gates = 0, gatesAlwaysOpen = 0, delivery = 0;
for (const n of engNodeById.values()) {
  if (n.conditionRaw) { gates++; if (n.conditionExpr === 'true') gatesAlwaysOpen++; }
  if (n.delivery) delivery++;
}
let docDelivery = 0;
for (const s of docScenes) for (const b of (s.branches || [])) for (const n of (b.nodes || [])) if (n.delivery) docDelivery++;

out.push('узлы: документ ' + docIds.size + ' · движок ' + engNodeCount +
  ' · только в документе ' + (docIds.size - (engNodeCount - engOnly.length)) + ' · только в движке ' + engOnly.length);
out.push('меню ' + menus + ' · опций ' + options + ' · целей мимо веток ' + dangling +
  ' · расхождений цели ' + targetMismatch + ' · подписей ' + labelMismatch + ' · returnsToMenu ' + resumeMismatch);
out.push('ключей локализации отсутствует: ' + noL10n + (ruKeys.size ? ' (в ru.csv ' + ruKeys.size + ' ключей)' : ''));
out.push('брифов лица: документ ' + docDelivery + ' · движок ' + delivery);
out.push('условий: ' + gates + ', из них всегда открытых: ' + gatesAlwaysOpen);
out.push('сцены смоук-прогона: ' + SMOKE_SCENES.join(', '));
for (const n of notes) out.push('  · ' + n);
console.log(out.join('\n'));

function fail(m) { console.error(m); process.exit(1); }
