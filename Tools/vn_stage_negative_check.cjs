// Отрицательная проверка сайдкара: заведомо битый файл обязан поднять каждый обещанный код.
// Это дешёвая замена фикстуре «Акт 0.5» (ей нужен отдельный акт и запись в индексе), зато она
// сторожит ровно то, за что мы держим валидатор: что E-* не спят.
//   node Tools/vn_stage_negative_check.cjs [--act act1]
// Выход 0 — все коды поднялись и честный сайдкар по-прежнему проходит без ошибок.
//
// Два прогона, потому что словарь выборов проверяется в двух местах: сайдкар (клетки choices[]) и
// сам файл акта (поля marker/flow/badge опции). Первый ловит ошибку режиссуры, второй — ошибку
// конвертера, который пишет act.json.
const fs = require('fs');
const path = require('path');
const { spawnSync } = require('child_process');

const P = require('./paths.cjs');
const argv = process.argv.slice(2);
const opt = (name, dflt) => {
  const i = argv.indexOf('--' + name);
  return i >= 0 && argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[i + 1] : dflt;
};
const ACT_ID = opt('act', 'act1');
const VALIDATOR = path.join(P.TOOLS, 'vn_act_validate.cjs');
const BAD_FILE = path.join(P.ROOT, 'Tmp', 'stage_negative.stage.json');
const ACT_COPY = path.join(P.ROOT, 'Tmp', 'act_negative');

// Один файл, много нарушений. id взяты из настоящего собранного акта: проверка должна падать на
// содержимое клеток, а не на то, что адреса несуществующей сцены не найдены.
const BAD = {
  format: 'rezonance.stage/1',
  act: ACT_ID,
  skeleton: '0'.repeat(64),
  states: [{ id: 'world.hand.torn', kind: 'bool', default: false }],
  effects: [{ id: 'fx.test-only', kind: 'dim', intensity: 0.3 }],
  lines: [
    { id: ACT_ID + '.belaya-komnata.intro.n001', face: { emotion: 'furious' } },
    { id: ACT_ID + '.belaya-komnata.intro.n999', backdrop: 'loc.nowhere' },
    { id: ACT_ID + '.belaya-komnata.intro.r001', sfx: [{ at: 'start', cue: 'sfx_does_not_exist' }] },
    { id: ACT_ID + '.belaya-komnata.intro.r002', stateWrites: ['rep.gloria += 1', 'seen.' + ACT_ID + '.no.such.node'] },
    { id: ACT_ID + '.belaya-komnata.intro.r003', backdrop: 'Assets/Art/bg.png' },
    { id: ACT_ID + '.belaya-komnata.intro.r004', chebro: 'нет такого поля' },
    { id: ACT_ID + '.belaya-komnata.intro.r005', fx: ['fx.test-only'] },
    // Два диапазона с настоящими id из собранного акта: один лезет за край ветки, другой идёт назад.
    { from: ACT_ID + '.belaya-komnata.intro.r001', to: ACT_ID + '.belaya-komnata.chto-vy-mne-vveli.d001' },
    { from: ACT_ID + '.belaya-komnata.intro.r005', to: ACT_ID + '.belaya-komnata.intro.r002' },
    { from: ACT_ID + '.belaya-komnata.intro.r999', to: ACT_ID + '.belaya-komnata.intro.r001' }
  ],
  conditions: [
    { id: ACT_ID + '.belaya-komnata.intro.n001', expr: 'flag("world.nabor.derevo") and visit("' + ACT_ID + '.x.b1")' },
    { id: ACT_ID + '.belaya-komnata.intro.n001', expr: 'seen("' + ACT_ID + '.belaya-komnata.intro.n001") && ((' }
  ],
  // Клетка выбора заодно ломает словарь выборов: поток и значок вне закрытого списка (§2 спеки).
  choices: [{ id: ACT_ID + '.kvitantsiya-za-vozdukh.ochered-za-supom.m001-o2', writes: ['rep.gloria += 1'],
    outcome: 'проверка', flow: 'vsegda', badge: 'serdtse' }]
};

// Каждый код обязан подняться хотя бы раз. Если валидатор стал добрее — это провал, а не «улучшение».
const EXPECTED = ['E-STAGE-FORMAT', 'E-SIDECAR-NO-SUCH-ID', 'E-STAGE-SCOPE', 'E-STAGE-STALE',
  'E-EMOTION-UNKNOWN', 'E-LOCATION-NOSUCH', 'E-CUE-NOSUCH', 'E-RESOURCE-PATH', 'E-FLAG-UNDECLARED',
  'E-STATE-DUP', 'E-COND-PARSE', 'W-STAGE-UNSUPPORTED', 'E-CHOICE-BADGE', 'E-CHOICE-FLOW'];
// Только для третьего прогона: в файле акта, куда их мог положить конвертер.
const EXPECTED_IN_ACT = ['E-CHOICE-MARKER', 'E-CHOICE-FLOW'];

fs.mkdirSync(path.dirname(BAD_FILE), { recursive: true });
fs.writeFileSync(BAD_FILE, JSON.stringify(BAD, null, 2) + '\n', { encoding: 'utf8' });

function run(args) {
  const r = spawnSync(process.execPath, [VALIDATOR].concat(args), { encoding: 'utf8', cwd: P.ROOT });
  const hist = new Map();
  for (const line of String(r.stdout || '').split(/\r?\n/)) {
    const m = /^\s+([EWI]-[A-Z0-9-]+): (\d+)$/.exec(line);
    if (m) hist.set(m[1], Number(m[2]));
  }
  const tail = String(r.stdout || '').split(/\r?\n/).filter((l) => /^  (errors|отчёт)/.test(l));
  return { code: r.status, hist, tail, err: String(r.stderr || '') };
}

const bad = run(['--act', ACT_ID, '--stage', path.relative(P.ROOT, BAD_FILE).replace(/\\/g, '/'), '--no-report']);
const good = run(['--act', ACT_ID, '--no-report']);

// Третий прогон: копия собранного акта, где одной опции выдумали скобку и поток. Сайдкар-файлом это
// не проверить (там нет поля marker), а править настоящие Resources — значит оставить проект битым
// при малейшем сбое. Поэтому копия в Tmp, правка одной опции, прогон против копии, удаление копии.
let act = { code: 2, hist: new Map(), tail: ['не запускался'] };
const SRC_ACTS = path.join(P.UNITY_DATA, 'data/acts');
const SRC_ACT = path.join(SRC_ACTS, ACT_ID);
try {
  if (!fs.existsSync(SRC_ACT)) throw new Error('нет собранного акта ' + SRC_ACT + ' — сначала vn_act_build.cjs');
  fs.rmSync(ACT_COPY, { recursive: true, force: true });
  fs.mkdirSync(ACT_COPY, { recursive: true });
  fs.cpSync(SRC_ACT, path.join(ACT_COPY, ACT_ID), { recursive: true });
  // index.json рядом обязателен: без него валидатор выходит «читать нечего» и до опций не доходит.
  if (fs.existsSync(path.join(SRC_ACTS, 'index.json')))
    fs.copyFileSync(path.join(SRC_ACTS, 'index.json'), path.join(ACT_COPY, 'index.json'));
  const dir = path.join(ACT_COPY, ACT_ID);
  const firstOption = (function find() {
    for (const f of fs.readdirSync(dir).filter((x) => /^scene-.*\.json$/.test(x))) {
      const sc = JSON.parse(fs.readFileSync(path.join(dir, f), 'utf8'));
      for (const br of sc.branches || []) for (const nd of br.nodes || []) for (const o of nd.options || [])
        return { file: path.join(dir, f), sc, o };
    }
    return null;
  })();
  if (!firstOption) throw new Error('в скопированном акте нет ни одной опции — правку применить некуда');
  firstOption.o.marker = 'хотим';        // слова вне пяти - E-CHOICE-MARKER
  firstOption.o.flow = 'vsegda';         // потока вне четырёх дорог - E-CHOICE-FLOW
  fs.writeFileSync(firstOption.file, JSON.stringify(firstOption.sc, null, 2), { encoding: 'utf8' });
  // Сайкар здесь нарочно не подсовываем: этот прогон проверяет файл акта, а не режиссуру.
  act = run(['--act', ACT_ID, '--out', path.relative(P.ROOT, ACT_COPY).replace(/\\/g, '/'),
    '--stage', path.relative(P.ROOT, path.join(ACT_COPY, 'none.stage.json')).replace(/\\/g, '/'), '--no-report']);
} catch (e) {
  console.log('  ПРОВАЛ: прогон против копии акта не состоялся — ' + e.message);
} finally {
  fs.rmSync(ACT_COPY, { recursive: true, force: true });
  fs.unlinkSync(BAD_FILE);
}

let fail = 0;
console.log('vn_stage_negative_check: ' + ACT_ID);
for (const code of EXPECTED) {
  const n = bad.hist.get(code) || 0;
  if (!n) { console.log('  ПРОВАЛ: битый сайдкар не поднял ' + code); fail++; }
}
if (bad.code === 0) { console.log('  ПРОВАЛ: с битым сайдкаром валидатор вышел 0 (ожидаем 1)'); fail++; }
console.log('  битый сайдкар: кодов поднято ' + bad.hist.size + ' из ' + EXPECTED.length + ' обязательных · ' + bad.tail[0]);
for (const code of EXPECTED_IN_ACT) {
  if (!(act.hist.get(code) || 0)) { console.log('  ПРОВАЛ: битый файл акта не поднял ' + code); fail++; }
}
if (act.code === 0) { console.log('  ПРОВАЛ: акт с выдуманной скобкой прошёл валидатор (ожидаем 1)'); fail++; }
if (act.tail[0] !== undefined) console.log('  битый файл акта: кодов поднято ' + act.hist.size +
  ' из ' + EXPECTED_IN_ACT.length + ' обязательных · ' + act.tail[0]);

const goodErrors = /errors (\d+)/.exec(good.tail[0] || '');
if (!goodErrors || Number(goodErrors[1]) !== 0) {
  console.log('  ПРОВАЛ: честный сайдкар перестаёт проходить чисто — ' + (good.tail[0] || good.err.slice(0, 200)));
  fail++;
} else console.log('  честный сайдкар: ' + good.tail[0]);

console.log(fail ? '  ИТОГ: нарушений ' + fail : '  ИТОГ: нарушений нет');
process.exit(fail ? 1 : 0);
