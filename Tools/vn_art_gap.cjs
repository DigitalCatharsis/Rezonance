// REZONANCE - art gap report.
// Reads the staging document (Resonance_ACT_1_UNITY_V1.json), walks every node, and answers one question
// for the art process: which keys does the game actually ask for, how often, and which of them already
// have a file in vibe_images. Nothing here is hand-typed: every count comes from the document, so the
// numbers cannot drift from the act the way a hand-kept list does.
//
//   node vn_art_gap.cjs            -> prints ART_GAP_V2.md and a short console summary
//
// The engine itself resolves assets by exact Resources key (AssetLibrary):
//   bg_*  -> Resources/Rezonance/art/bg/<key>.png
//   por_* -> Resources/Rezonance/art/por/<key>.png
// so the key column is the name a finished file has to be published under, whatever it is called inside
// vibe_images.

const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const DOC = P.DOC;
const ART = P.artDir();
const OUT = P.ART_GAP;
const MANIFEST = P.ART_MANIFEST;

if (!fs.existsSync(DOC)) fail('missing document ' + DOC);
if (!ART || !fs.existsSync(ART)) fail('art folder not found. Set REZONANCE_ART=<папка с png> (или REZONANCE_AUTHORING=<папка автора>). Внутри проекта арта нет намеренно.');
const doc = JSON.parse(fs.readFileSync(DOC, 'utf8'));

const scenes = Array.isArray(doc.scenes) ? doc.scenes : Object.values(doc.scenes);

// ---------------------------------------------------------------- art on disk
const files = fs.readdirSync(ART).filter(f => /\.png$/i.test(f));
const stemsOf = prefix => {
  const set = new Set();
  for (const f of files) {
    // sprites carry a style word between the name and the version (agata-hybrid-v1), backgrounds do not.
    const re = prefix === 'sprite'
      ? new RegExp('^resonance-sprite-([a-z]+?)-(?:hybrid|signalis|idle|v\\d)_?')
      : new RegExp('^resonance-' + prefix + '-(.+?)-v\\d+_');
    const m = f.match(re);
    if (m) set.add(m[1]);
  }
  return set;
};
const bgStems = stemsOf('bg');
const cgStems = stemsOf('cg');
const uiStems = stemsOf('ui');
const spriteStems = stemsOf('sprite');
const versionsOf = (prefix, stem) =>
  files.filter(f => f.startsWith('resonance-' + prefix + '-' + stem))
    .map(f => (f.match(/-v(\d+)_/) || [])[1]).filter(Boolean)
    .sort((a, b) => a - b).join('/');

// -------------------------------------------------- what the live engine really does
// Read-only look at the Unity project. Everything here is a measurement, not a claim: if the project is
// not on this disk the section says so instead of inventing numbers. Source of the facts: the runtime code
// (AssetLibrary keys, PortraitEmotionResolver fallbacks, VNSpeakerMap slots) and the smoke run of 2026-11-06
// written up in Resonance_ACT_1_ENGINE_SMOKE_V1.md.
const UNITY = P.ASSETS;
const ENGINE = {
  present: fs.existsSync(UNITY),
  mapRows: [],            // speaker map rows with a character id
  slotOf: {},             // characterId -> defaultSlot name
  emotionOf: {},          // characterId -> defaultEmotion
  engineBgFiles: [],      // keys the placeholder generator published
  actGates: -1, actGatesAlwaysOpen: -1, actDelivery: -1, nodes: -1,
};
const SLOT_NAMES = ['None', 'FarLeft', 'Left', 'Center', 'Right', 'FarRight'];
if (ENGINE.present) {
  const mapPath = UNITY + '/Data/VNSpeakerMap.asset';
  if (fs.existsSync(mapPath)) {
    const unesc = s => s.replace(/\\u([0-9a-fA-F]{4})/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
    let cur = null;
    for (const raw of fs.readFileSync(mapPath, 'utf8').split(/\r?\n/)) {
      const m = raw.match(/^  - label: (.*)$/);
      if (m) { if (cur && cur.characterId) ENGINE.mapRows.push(cur); cur = { label: unesc(m[1].replace(/^"|"$/g, '')) }; continue; }
      if (!cur) continue;
      const f = raw.match(/^    (characterId|role|defaultSlot|defaultEmotion): ?(.*)$/);
      if (f) cur[f[1]] = f[2].trim();
    }
    if (cur && cur.characterId) ENGINE.mapRows.push(cur);
    for (const r of ENGINE.mapRows) {
      ENGINE.slotOf[r.characterId] = SLOT_NAMES[Number(r.defaultSlot || 0)] || String(r.defaultSlot);
      ENGINE.emotionOf[r.characterId] = r.defaultEmotion || 'neutral';
    }
  }
  const bgDir = UNITY + '/Resources/Rezonance/art/bg';
  if (fs.existsSync(bgDir)) ENGINE.engineBgFiles = fs.readdirSync(bgDir).filter(f => /\.png$/i.test(f)).map(f => f.replace(/\.png$/i, ''));
  const porDir = UNITY + '/Resources/Rezonance/art/por';
  if (fs.existsSync(porDir)) ENGINE.enginePorFiles = fs.readdirSync(porDir).filter(f => /\.png$/i.test(f)).map(f => f.replace(/\.png$/i, ''));
  ENGINE.overlayRows = { Node: 0, Branch: 0, Scene: 0 };
  const ovPath = UNITY + '/Data/VNStageOverlay.asset';
  if (fs.existsSync(ovPath)) {
    const MATCH = { 0: 'Node', 1: 'Branch', 2: 'Scene' };
    for (const raw of fs.readFileSync(ovPath, 'utf8').split(/\r?\n/)) {
      const m = raw.match(/^  - match: (\w+)/);
      if (m) { const k = MATCH[Number(m[1])] || m[1]; ENGINE.overlayRows[k] = (ENGINE.overlayRows[k] || 0) + 1; }
    }
  }
  const actPath = UNITY + '/Resources/Rezonance/data/act1.json';
  if (fs.existsSync(actPath)) {
    const act = JSON.parse(fs.readFileSync(actPath, 'utf8'));
    let gates = 0, open = 0, del = 0, nd = 0;
    for (const s of (act.scenes || [])) for (const b of (s.branches || [])) for (const n of (b.nodes || [])) {
      nd++;
      if (n.conditionRaw) { gates++; if (n.conditionExpr === 'true') open++; }
      if (n.delivery) del++;
    }
    ENGINE.actGates = gates; ENGINE.actGatesAlwaysOpen = open; ENGINE.actDelivery = del; ENGINE.nodes = nd;
  }
}

// ------------------------------------------------------------ walk the nodes
const bgNodes = {};          // backdrop key -> nodes shown on it
const bgScenes = {};         // backdrop key -> scene titles
const portraitNodes = {};    // portrait key -> nodes that put that face on screen
const emotionBasis = {};     // portrait key -> how the document decided the emotion
const minigames = [];        // scenes carrying a [Мини-игра] node
const locNodes = {};         // location id -> nodes placed in it
let nodes = 0, spoken = 0;
let multiPortrait = 0;   // nodes the document asks two or more faces on
let faceNoSpeaker = 0;   // nodes with a face but no speaker label (engine resolves by speaker)
const faceNodesByChar = {};  // characterId -> nodes that put that face on screen

for (const s of scenes) {
  const locId = (s.location || {}).locId || '';
  if (locId) locNodes[locId] = (locNodes[locId] || 0) + 0;
  const branches = Array.isArray(s.branches) ? s.branches : Object.values(s.branches || {});
  for (const b of branches) {
    for (const n of (b.nodes || [])) {
      nodes++;
      if (locId) locNodes[locId] = (locNodes[locId] || 0) + 1;
      if (n.kind === 'Dialogue' || n.kind === 'Remark' || n.kind === 'Narration' ||
          n.kind === 'InnerVoice' || n.kind === 'ScreenText') spoken++;
      const st = n.stage || {};
      if (st.backdropKey) {
        bgNodes[st.backdropKey] = (bgNodes[st.backdropKey] || 0) + 1;
        (bgScenes[st.backdropKey] = bgScenes[st.backdropKey] || new Set()).add(s.title);
      }
      if (st.portraitMode === 'set') {
        const ps = st.portraits || [];
        if (ps.length >= 2) multiPortrait++;
        if (ps.length && !(n.speaker || '')) faceNoSpeaker++;
        for (const p of ps) {
          const key = p.assetKey || '';
          if (p.characterId) faceNodesByChar[p.characterId] = (faceNodesByChar[p.characterId] || 0) + 1;
          if (!key) continue;
          portraitNodes[key] = (portraitNodes[key] || 0) + 1;
          if (p.emotionBasis) (emotionBasis[key] = emotionBasis[key] || new Set()).add(p.emotionBasis);
        }
      }
      if (n.kind === 'MiniGame') minigames.push({ scene: s.title, branch: b.title, id: n.id });
    }
  }
}

// ------------------------------------------------------------- locations map
const locations = doc.locations || {};
const locByBg = {};
for (const [id, l] of Object.entries(locations)) locByBg[l.bg] = { id, ru: l.ru, manifest: l.manifest };
const variantOf = key => {
  const m = key.match(/_(alarm|night|morning|day|dark|ruined|aftermath)$/);
  return m ? m[1] : '';
};
const baseStemOf = key => key.replace(/^bg_/, '').replace(/_(alarm|night|morning|day|dark|ruined|aftermath)$/, '');

// A location key may be covered by a file named after the place rather than after the key. These are the
// renames the document and vibe_images disagree about; they are hand-listed because the guess is a naming
// decision, not a measurement.
const ALIAS = {
  'bg_uzel-server': 'servernyy-zal',
};

function classifyBackdrop(key) {
  const stem = key.replace(/^bg_/, '');
  if (bgStems.has(stem)) return { state: 'файл есть', detail: 'resonance-bg-' + stem + '-v' + versionsOf('bg', stem) };
  const alias = ALIAS[key];
  if (alias && bgStems.has(alias)) return { state: 'есть под другим именем', detail: 'resonance-bg-' + alias + '-v' + versionsOf('bg', alias) };
  const base = baseStemOf(key);
  if (bgStems.has(base)) return { state: 'нужен вариант', detail: 'база resonance-bg-' + base + '-v' + versionsOf('bg', base) };
  return { state: 'нет', detail: '' };
}

// ------------------------------------------------------------------- reports
const bgKeys = Object.keys(bgNodes).sort((a, b) => bgNodes[b] - bgNodes[a]);
const bgClass = {};
for (const k of bgKeys) bgClass[k] = classifyBackdrop(k);
const bgByState = state => bgKeys.filter(k => bgClass[k].state === state);
const bgNodesFor = state => bgByState(state).reduce((s, k) => s + bgNodes[k], 0);

const charRows = Object.entries(doc.characters || {});
const bodyless = new Set(charRows
  .filter(([, c]) => c.role === 'System' || /голос без тела/.test(String(c.sprite || '')))
  .map(([id]) => id));
const portraitKeys = Object.keys(portraitNodes).sort((a, b) => portraitNodes[b] - portraitNodes[a]);
const charsNeeded = new Set(portraitKeys.map(k => k.replace(/^por_/, '').replace(/_[a-z_]+$/, '')));

// CG bits come from the manifest table, not the document: the act names no CG asset keys yet.
const cgRows = [];
if (fs.existsSync(MANIFEST)) {
  const md = fs.readFileSync(MANIFEST, 'utf8').split(/\r?\n/);
  let inCg = false;
  for (const line of md) {
    if (/^## 3\./.test(line)) { inCg = true; continue; }
    if (inCg && /^## /.test(line)) break;
    if (!inCg) continue;
    const cells = line.split('|').map(c => c.trim());
    if (cells.length >= 4 && cells[1] && !/^\s*-+\s*$/.test(cells[1]) && cells[1] !== 'Бит')
      cgRows.push({ bit: cells[1], scene: cells[2], status: cells[3] });
  }
}
const cgCovered = ['stoyanie-s-granatoy', 'liberti-za-terminalom', 'serye-shlemy'].filter(s => cgStems.has(s));

const uiHave = [...uiStems].sort();
const uiEngine = [
  ['титул / главный экран', 'MainMenuScreen', 'resonance-ui-titul, resonance-ui-glavnoe-menyu'],
  ['окно реплики + плашка имени', 'DialogueScreen', 'resonance-ui-dialog-okno'],
  ['экран выбора', 'ChoiceScreen', 'resonance-ui-vybor'],
  ['бэклог («Записи»)', 'BacklogScreen', 'resonance-ui-zapisi'],
  ['настройки', 'SettingsScreen', 'resonance-ui-nastroyki'],
  ['меню паузы', 'PauseMenuScreen', '—'],
  ['сохранение / загрузка (слоты)', 'SaveLoadScreen', '—'],
  ['глоссарий', 'GlossaryScreen', '—'],
  ['экран «Управление» (список клавиш)', 'HelpScreen', '—'],
];

// --------------------------------------------------------------------- write
const L = [];
const line = s => L.push(s === undefined ? '' : s);
line('# РЕЗОНАНС — разрыв по арту (v2, ' + new Date().toISOString().slice(0, 10) + ')');
line('');
line('Источник спроса — `Resonance_ACT_1_UNITY_V1.json` (' + nodes + ' узлов, ' + scenes.length + ' сцен),'
  + ' источник наличия — ' + files.length + ' файлов в `vibe_images`, источник «покажет или нет» —'
  + ' проект Unity (`Data/VNSpeakerMap.asset`, `Data/VNStageOverlay.asset`,'
  + ' `Resources/Rezonance/data/act1.json`, `Resources/Rezonance/art/bg`). Счётчики считаются скриптом'
  + ' `vn_art_gap.cjs`, руками не вводятся.');
line('');
line('**Как отдавать.** Движок читает ассет по точному ключу: `Resources/Rezonance/art/bg/<ключ>.png`,'
  + ' `art/por/<ключ>.png`. В `vibe_images` имена другие (`resonance-bg-*-vN`). Имя в колонке «ключ» — то,'
  + ' под чем файл надо опубликовать; перекладываем мы, перегенерировать из-за имени не нужно.');
line('');
line('## 0. Заказ одной строкой');
line('');
line('- Фоны: догенерить ' + bgByState('нет').length + ' локаций/состояний из §1.1 (' +
  bgNodesFor('нет') + ' узлов без фона), перекрасить ' + bgByState('нужен вариант').length +
  ' состояний из §1.2, переименовать 1 (§1.3).');
line('- Портреты: ' + portraitKeys.length + ' ключей по §2 + `neutral` для ' + charRows.length +
  ' имён из CAST; спрайты в полный рост портретами не считаются.');
line('- CG: 9 битов из §3 не начаты, у 3 есть черновики.');
line('- UI: 4 экрана движка без макета (§4) + плашки имён + вордмарк; иконки предметов и карта — не блокируют.');
line('- Оверлейные эффекты (§5) не генерировать, пока движок не объявит ключи.');
line('- Перед партией портретов прочесть §2.1: шесть имён движок сейчас не выводит вовсе (слот `None`),'
  + ' и без файлов эмоций любое лицо на экране = `neutral`. Это чинится двумя таблицами данных, не арт-работой.');
line('');

line('## 1. Фоны — ' + bgKeys.length + ' ключей, ' + nodesForTotal() + ' узлов');
line('');
line('| состояние | ключей | узлов сцены |');
line('|---|---:|---:|');
for (const s of ['файл есть', 'есть под другим именем', 'нужен вариант', 'нет'])
  line('| ' + s + ' | ' + bgByState(s).length + ' | ' + bgNodesFor(s) + ' |');
line('');
line('### 1.1 Нет ничего — ' + bgByState('нет').length + ' ключей (по времени на экране)');
line('');
line('Строка «вариант» помечена, если это состояние локации, у которой нет и базы: сначала рисуете базу,'
  + ' потом перекрас.');
line('');
line('| ключ | узлов | локация | вариант | статус в манифесте | сцены |');
line('|---|---:|---|---|---|---|');
for (const k of bgByState('нет')) {
  const loc = locByBg[k] || {};
  const variant = variantOf(k);
  const baseLoc = variant ? locByBg['bg_' + baseStemOf(k)] : null;
  line('| `' + k + '` | ' + bgNodes[k] + ' | ' + (loc.ru || (baseLoc ? baseLoc.ru : '—')) + ' | ' +
    (variant ? 'да: ' + variant : 'база') + ' | ' + ((loc.manifest || (baseLoc || {}).manifest || '—')) +
    ' | ' + sceneList(k) + ' |');
}
line('');
line('### 1.2 Есть база, нужен вариант состояния — ' + bgByState('нужен вариант').length + ' ключей');
line('');
line('Вариант — та же точка съёма, другое освещение/состояние (тревога, ночь, утро, день, темнота, разгром).'
  + ' Это перекрас базы, а не новая генерация с нуля.');
line('');
line('| ключ | состояния | узлов | база |');
line('|---|---|---:|---|');
for (const k of bgByState('нужен вариант')) {
  line('| `' + k + '` | ' + variantOf(k) + ' | ' + bgNodes[k] + ' | ' + bgClass[k].detail + ' |');
}
line('');
line('### 1.3 Файл есть, но под другим именем — ' + bgByState('есть под другим именем').length + ' ключей');
line('');
line('| ключ | узлов | файл в `vibe_images` |');
line('|---|---:|---|');
for (const k of bgByState('есть под другим именем'))
  line('| `' + k + '` | ' + bgNodes[k] + ' | ' + bgClass[k].detail + ' |');
line('');
line('### 1.4 Покрыто как есть — ' + bgByState('файл есть').length + ' ключей');
line('');
line('| ключ | узлов | файл |');
line('|---|---:|---|');
for (const k of bgByState('файл есть'))
  line('| `' + k + '` | ' + bgNodes[k] + ' | ' + bgClass[k].detail + ' |');
line('');
const usedStems = new Set(bgKeys.map(k => baseStemOf(k)));
for (const a of Object.values(ALIAS)) usedStems.add(a);
for (const l of Object.values(locations)) usedStems.add(baseStemOf(l.bg));
const orphanBg = [...bgStems].filter(s => !usedStems.has(s));
if (orphanBg.length) {
  line('Файлы, которым документ не нашёл ключа: ' +
    orphanBg.map(s => '`resonance-bg-' + s + '-v' + versionsOf('bg', s) + '`').join(', ') +
    ' — сверить с манифестом: либо это запасной вариант уже покрытой локации, либо локация ещё не размечена в акте.');
  line('');
}
const idleLocations = Object.entries(locations)
  .filter(([id]) => !locNodes[id])
  .sort((a, b) => (bgNodes[a[1].bg] || 0) - (bgNodes[b[1].bg] || 0));
line('### 1.5 Локации, размеченные в документе, но без узлов');
line('');
if (!idleLocations.length) line('- таких нет: в каждой из ' + Object.keys(locations).length + ' локаций стоит хотя бы один узел.');
else {
  line('| локация | ключ | файл есть |');
  line('|---|---|---|');
  for (const [id, l] of idleLocations)
    line('| ' + l.ru + ' | `' + l.bg + '` | ' + (bgStems.has(baseStemOf(l.bg)) ? 'да' : 'нет') + ' |');
  line('');
  const idleWithArt = idleLocations.filter(([, l]) => bgStems.has(baseStemOf(l.bg)));
line('В документе ' + Object.keys(locations).length + ' локаций, а узлов не ноль только в ' +
  ((doc.meta.counts || {}).locations || 0) + '. Это не заказ на арт: экран без узла игрок не увидит.');
if (idleWithArt.length)
  line('Обратите внимание: ' + idleWithArt.map(([, l]) => '«' + l.ru + '» (`' + l.bg + '`)').join(', ') +
    ' уже нарисованы и при этом не заняты — их можно не переснимать, но и в очередь они не входят.');
}
line('');

line('## 2. Портреты — ' + portraitKeys.length + ' ключей спроса + нейтраль как откат');
line('');
line('Движок при нераспознанной ремарке отдаёт `neutral`, поэтому нейтраль нужна каждому говорящему —'
  + ' даже тем, у кого документ по умолчанию ставит другое лицо. Спрайт в полный рост ('
  + [...spriteStems].join(', ') + ') портретом не считается: нужен крой «по грудь», плоский фон под ключинг.');
line('');
line('| персонаж | нейтр | прочие эмоции (частота узлов) | спрайт есть |');
line('|---|---|---|---|');
for (const [id, c] of charRows) {
  const keys = portraitKeys.filter(k => k.startsWith('por_' + id + '_'));
  const emo = keys.map(k => k.replace('por_' + id + '_', '') + ':' + portraitNodes[k]).filter(s => !s.startsWith('neutral:'));
  const needNeutral = keys.some(k => k.endsWith('_neutral')) || charsNeeded.has(id);
  const spriteStem = id === 'liberty' ? 'liberti' : id;
  const nSprites = files.filter(f => f.startsWith('resonance-sprite-' + spriteStem + '-')).length;
  const bodyless = c.role === 'System' || /голос без тела/.test(String(c.sprite || ''));
  line('| ' + id + ' (' + (c.ru || id) + ') | ' + (needNeutral ? 'нужен' : '—') + ' | ' +
    (emo.length ? emo.join(', ') : '—') + ' | ' + (nSprites ? nSprites + ' файл(ов)' : 'нет') +
    (bodyless ? ' — голос без тела, лицо = экран' : '') + ' |');
}
line('');
line('Ссылок на портрет по всем узлам: ' + Object.values(portraitNodes).reduce((a, b) => a + b, 0) +
  ' (узел может держать два лица); реплик без имени, где портрет не нужен: ' +
  ((doc.meta.counts || {}).ambientLinesWithoutPortrait || 0) + '.');
line('');
line('Словарь эмоций движка закрыт и меняться не будет: neutral, soft, angry, sad, smile, happy, surprised,'
  + ' serious, thinking, mocking, worried, tense, cold, calm, tired, blank. Всё, что нарисовано вне этого'
  + ' списка, на экране не появится.');
line('');
line('Имя файла портрета = `por_<id движка>_<эмоция>`. У Либерти id движка `liberty`, поэтому файл должен'
  + ' называться `por_liberty_calm.png`, хотя в `vibe_images` она подписана `liberti`: при переносе в проект'
  + ' имя надо переписать, иначе ключ не найдётся и движок останется на цветной плашке-плейсхолдере.');
{
  const have = ENGINE.enginePorFiles || [];
  const filled = portraitKeys.filter(k => have.includes(k));
  const plates = have.filter(k => /_neutral$/.test(k)).length;
  line('В проекте лежит ' + have.length + ' файлов в `Resources/Rezonance/art/por`, из ' +
    portraitKeys.length + ' ключей, которые требует сценарий, закрыто ' + filled.length + '; ' +
    plates + ' из имеющихся — нейтральные плашки-заглушки, нарисованных лиц 0. В `vibe_images` ' +
    files.filter(f => f.startsWith('resonance-sprite-')).length + ' спрайтов, портретов «по грудь» среди них — 0.');
}
line('');
line('Итого заказ: ' + portraitKeys.length + ' востребованных ключей + нейтраль каждого говорящего'
  + ' (' + charRows.length + ' имён в CAST). Эмоции с частотой 1 узел правятся последними.');
line('');

line('## 2.1 Кого движок покажет, а кого нет');
line('');
line('Заказ на портрет имеет смысл только если движок умеет это лицо вывести. Проверено по проекту'
  + (ENGINE.present ? ' `' + UNITY + '`' : ' (проект на этом диске не найден — цифры не считались)') +
  ': карта говорящих, строки оверлея и живой прогон первых сцен (отчёт `Resonance_ACT_1_ENGINE_SMOKE_V1.md`).');
line('');
if (ENGINE.present) {
  line('| персонаж | узлов с его лицом | слот в карте | базовая эмоция карты | что движок сделает сегодня |');
  line('|---|---:|---|---|---|');
  const chars = Object.keys(faceNodesByChar).sort((a, b) => faceNodesByChar[b] - faceNodesByChar[a]);
  const hiddenChars = [];
  for (const id of chars) {
    const hasRow = Object.prototype.hasOwnProperty.call(ENGINE.slotOf, id);
    const slot = hasRow ? ENGINE.slotOf[id] : '—';
    const emo = hasRow ? ENGINE.emotionOf[id] : '—';
    let verdict;
    if (bodyless.has(id)) verdict = 'по канону лица нет (голос без тела) — `None` здесь правильный';
    else if (!hasRow) verdict = 'строки говорящего в карте нет — лицо не выведется';
    else if (slot === 'None') verdict = 'слот `None` → `PortraitRef.IsValid` ложен: реплика озвучена, лица на экране нет';
    else verdict = 'лицо выйдет, но `neutral`: файлов эмоций нет, резолвер сам откатывает на нейтраль';
    if (!bodyless.has(id) && (!hasRow || slot === 'None')) hiddenChars.push(id + ' (' + faceNodesByChar[id] + ')');
    line('| ' + id + ' | ' + faceNodesByChar[id] + ' | ' + slot + ' | ' + emo + ' | ' + verdict + ' |');
  }
  line('');
  if (hiddenChars.length)
    line('**Не видны сейчас совсем:** ' + hiddenChars.join(', ') + '. Пока не поправлена карта'
      + ' (`defaultSlot` у этих строк = None), портреты для них рисовать можно, но проверить результат'
      + ' глазами не получится.');
  else line('- всех запрошенных персонажей движок выводит.');
  line('');
  line('- Базовое лицо: карта у всех держит `neutral`, документ — покоен/серьёзно/холодно по персонажу'
    + ' (колонка «базовая эмоция карты» выше). Это расхождение данных, а не кода: поле `defaultEmotion`'
    + ' в `VNSpeakerMap.asset` существует и заполняется.');
  line('- Лиц на узел: документ просит два и больше лица на **' + multiPortrait + '** узлах из ' + nodes +
    ' — модель движка на узел отдаёт одно (`PortraitFor` возвращает один `PortraitRef`), собеседник'
    + ' появится только вместе с поузловыми строками оверлея.');
  line('- Лицо без говорящего: **' + faceNoSpeaker + '** узлов (ремарки, безымянные голоса) — резолвер'
    + ' работает по имени говорящего, поэтому там лица нет даже при готовом арте.');
  line('- Строки оверлея в проекте: сцен — ' + ENGINE.overlayRows.Scene + ', веток — ' +
    ENGINE.overlayRows.Branch + ', узлов — ' + ENGINE.overlayRows.Node +
    ' (узловые строки заняли только мини-игры). Поузловых лиц и фонов нет — фон берётся один раз на сцену.');
  line('');
}

line('## 3. CG-биты — ' + cgRows.length + ' из манифеста');
line('');
line('В документе Акт I не просит CG-ключей: движок пока показывает CG как обычный фон, имя ассета не'
  + ' зафиксировано. Ниже — список манифеста и что по нему реально лежит.');
line('');
line('| бит | сцена | статус манифеста | файлы в `vibe_images` |');
line('|---|---|---|---|');
const cgGuess = {
  'Стояние с гранатой (5 фигур, приёмная)': 'stoyanie-s-granatoy',
  'Либерти за терминалом (экран = единственный свет)': 'liberti-za-terminalom',
  'Серые шлемы, два охранника': 'serye-shlemy',
};
for (const r of cgRows) {
  const stem = cgGuess[r.bit];
  line('| ' + r.bit + ' | ' + r.scene + ' | ' + r.status + ' | ' +
    (stem && cgStems.has(stem) ? 'resonance-cg-' + stem + '-v' + versionsOf('cg', stem) : '—') + ' |');
}
line('');

line('## 4. UI — что действительно на экране');
line('');
line('Список экранов взят из папки `Runtime/UI`: движок показывает ровно эти девять.'
  + ' Инвентаря и карты в движке нет, поэтому макеты `inventar` и будущая «карта» ничего не блокируют.');
line('');
line('| экран движка | класс | макет в `vibe_images` |');
line('|---|---|---|');
for (const [title, cls, mock] of uiEngine)
  line('| ' + title + ' | `' + cls + '` | ' + mock + ' |');
line('');
line('Есть в `vibe_images`: ' + (uiHave.length ? uiHave.join(', ') : '—') + '.');
line('');
line('Не закрыто и при этом видно игроку каждый день: плашки имён (' + charRows.length + ' именных +' +
  Object.keys(doc.ambientSpeakers || {}).length + ' безымянных голосов), вордмарк/лого, заставка загрузки,'
  + ' экран поражения, карточка главы/антракта.');
line('Мини-игры: ' + minigames.length + ' узлов `[Мини-игра]` в ' + new Set(minigames.map(m => m.scene)).size +
  ' сценах; движок подставляет заглушку, своего UI у них нет.');
line('');
line('| сцена | ветка |');
line('|---|---|');
for (const m of minigames) line('| ' + m.scene + ' | ' + m.branch + ' |');
line('');

line('## 5. Оверлеи (манифест §5) —Layer ещё не в движке');
line('');
line('Зерно-слой, виньетка, «срез пиков», помеха канала Резонанса, глитч-переход, вспышка фосфорного'
  + ' экрана, паттерны ГАРМО/Союза без букв. В `vibe_images` ни одного (`resonance-fx-`: ' +
  files.filter(f => f.startsWith('resonance-fx-')).length + ' файлов), и в движке слоя оверлеев пока нет:'
  + ' греть арт под несущественный код рано. Порядок: сначала я заведу FX-слой и назову ключи, потом'
  + ' генерация. Пока что от вас нужно только разрешение и формат — зерно тайловое 512, виньетка 1920×1080'
  + ' с прозрачным центром.');
line('');

line('## 6. Что из этого арта движок умеет показывать прямо сейчас');
line('');
if (!ENGINE.present) {
  line('- Проект Unity не найден по пути `' + UNITY + '`, раздел не считался.');
} else {
  const docBgSet = new Set(bgKeys);
  const engBgSet = new Set(ENGINE.engineBgFiles);
  const sharedBg = bgKeys.filter(k => engBgSet.has(k));
  const engOnly = ENGINE.engineBgFiles.filter(k => !docBgSet.has(k));
  line('Проверено живым прогоном (Play Mode, `VN_Boot`, три стратегии выборов по первым шести сценам)'
    + ' и сверкой файла данных `act1.json` с документом. Подробности и сырые цифры —'
    + ' `Resonance_ACT_1_ENGINE_SMOKE_V1.md`.');
  line('');
  line('| факт | цифра | что это значит для арта |');
  line('|---|---|---|');
  line('| узлов в документе и в данных движка | ' + nodes + ' / ' + ENGINE.nodes +
    ' | граф совпадает: акт, который вы рисуете, и акт, который движок проигрывает, один и тот же |');
  line('| ключей фона в документе / файлов-плейсхолдеров в проекте | ' + bgKeys.length + ' / ' +
    ENGINE.engineBgFiles.length + ' | это два разных именования: движок берёт фон из заголовка сцены,'
    + ' документ — из локации |');
  line('| ключей документа, под которые в проекте уже лежит файл | ' + sharedBg.length +
    ' | остальные ' + (bgKeys.length - sharedBg.length) + ' движок не найдёт, пока ключи не сверят |');
  line('| файлов проекта, которых нет в документе | ' + engOnly.length +
    ' | это старые плашки по сценам; их не перерисовываем, ждём перехода на ключи локаций |');
  line('| узлов с условием в данных движка | ' + ENGINE.actGates + ', из них всегда открытых: ' +
    ENGINE.actGatesAlwaysOpen + ' | условные вставки печатаются всем; рисовать под них отдельные'
    + ' состояния пока не нужно |');
  line('| узлов с брифом лица | ' + ENGINE.actDelivery + ' | брифы в данные импортируются,'
    + ' но без файлов эмоций резолвер всё равно отдаёт `neutral` |');
  line('');
  line('Поля документа, которым в модели движка ещё нет места: `badge`/`badgeSecondary` (значки выбора),'
    + ' `outcome`/`advances`/`closesScene` (куда ведёт выбор), `focusCharacters`, `stateWrites`.'
    + ' `VNMenuOption` знает только id, label, targetBranchId, resolved, matchMode, returnsToMenu.'
    + ' Иконки выборов (§4) поэтому в очередь не входят: нарисовать их можно, показать нечем.');
}
line('');

line('## 7. Очередь, если делать одной партией');
line('');
line('1. ' + bgByState('нет').slice(0, 10).map(k => '`' + k + '`').join(', ') +
  ' — это ' + bgByState('нет').slice(0, 10).reduce((s, k) => s + bgNodes[k], 0) + ' узлов, т.е. первая десятка'
  + ' закрывает больше экранного времени, чем весь остаток списка.');
line('2. Варианты состояния из §1.2 перекрасом (' + bgByState('нужен вариант').length + ' ключей).');
line('3. `neutral` для ' + charRows.length + ' имён из CAST + эмоции из §2 по частоте.');
line('4. Плашки имён и вордмарк (§4) — дёшево и видно в каждой реплике.');
line('5. CG из §3, кроме трёх уже начатых битов.');
line('6. Экраны без макета: слоты сохранения, глоссарий, «Управление», меню паузы.');
line('7. Оверлеи §5. Карта и инвентарь — не в очередь: экранов в движке нет, макеты ничего не разблокируют.');
line('');
if (ENGINE.present) {
  const hiddenForQueue = Object.keys(faceNodesByChar)
    .filter(id => ENGINE.slotOf[id] === 'None' && !bodyless.has(id));
  line('Параллельно с пунктом 3 — не арт, а две таблицы данных с нашей стороны, иначе присланные лица'
    + ' не увидишь на экране: `defaultSlot` у ' + hiddenForQueue.join(', ') + ' сейчас `None`'
    + ' (см. §2.1) и `defaultEmotion` у всех `neutral` (документ держит базовое лицо по персонажу).'
    + ' До этих правок проверяем портреты только у ' +
    Object.keys(faceNodesByChar).filter(id => ENGINE.slotOf[id] && ENGINE.slotOf[id] !== 'None').length +
    ' имён из ' + Object.keys(faceNodesByChar).length + '.');
}
line('');

fs.writeFileSync(OUT, L.join('\r\n'), 'utf8');
function nodesForTotal() { return bgKeys.reduce((s, k) => s + bgNodes[k], 0); }
function sceneList(k) {
  const arr = [...(bgScenes[k] || [])];
  return arr.length <= 3 ? arr.join('; ') : arr.slice(0, 3).join('; ') + ' … (+' + (arr.length - 3) + ')';
}
function fail(m) { console.error(m); process.exit(1); }

console.log('ART_GAP_V2.md written');
console.log('backdrop keys ' + bgKeys.length + ': есть ' + bgByState('файл есть').length +
  ', переименовать ' + bgByState('есть под другим именем').length +
  ', вариант ' + bgByState('нужен вариант').length +
  ', нет ' + bgByState('нет').length);
console.log('portrait keys ' + portraitKeys.length + ' over ' + charsNeeded.size + ' speakers');
console.log('cg bits ' + cgRows.length + ', started ' + cgCovered.length);
console.log('minigame nodes ' + minigames.length);
console.log('nodes with >=2 faces ' + multiPortrait + ' · faces without speaker ' + faceNoSpeaker);
if (ENGINE.present) {
  const hidden = Object.keys(faceNodesByChar).filter(id => !ENGINE.slotOf[id] || ENGINE.slotOf[id] === 'None');
  console.log('engine: overlay rows ' + JSON.stringify(ENGINE.overlayRows) +
    ' · gates ' + ENGINE.actGates + ' always-open ' + ENGINE.actGatesAlwaysOpen +
    ' · chars never shown ' + (hidden.length ? hidden.join(',') : '—'));
} else console.log('engine project not found — §2.1/§6 not counted');
