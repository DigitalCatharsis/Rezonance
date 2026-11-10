// Отрицательная проверка сайдкара: заведомо битый файл обязан поднять каждый обещанный код.
// Это дешёвая замена фикстуре «Акт 0.5» (ей нужен отдельный акт и запись в индексе), зато она
// сторожит ровно то, за что мы держим валидатор: что E-* не спят.
//   node Tools/vn_stage_negative_check.cjs [--act act1]
// Выход 0 — все коды поднялись и честный сайдкар по-прежнему проходит без ошибок.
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
  choices: [{ id: ACT_ID + '.kvitantsiya-za-vozdukh.ochered-za-supom.m001-o2', writes: ['rep.gloria += 1'], outcome: 'проверка' }]
};

// Каждый код обязан подняться хотя бы раз. Если валидатор стал добрее — это провал, а не «улучшение».
const EXPECTED = ['E-STAGE-FORMAT', 'E-SIDECAR-NO-SUCH-ID', 'E-STAGE-SCOPE', 'E-STAGE-STALE',
  'E-EMOTION-UNKNOWN', 'E-LOCATION-NOSUCH', 'E-CUE-NOSUCH', 'E-RESOURCE-PATH', 'E-FLAG-UNDECLARED',
  'E-STATE-DUP', 'E-COND-PARSE', 'W-STAGE-UNSUPPORTED'];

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
fs.unlinkSync(BAD_FILE);

let fail = 0;
console.log('vn_stage_negative_check: ' + ACT_ID);
for (const code of EXPECTED) {
  const n = bad.hist.get(code) || 0;
  if (!n) { console.log('  ПРОВАЛ: битый сайдкар не поднял ' + code); fail++; }
}
if (bad.code === 0) { console.log('  ПРОВАЛ: с битым сайдкаром валидатор вышел 0 (ожидаем 1)'); fail++; }
console.log('  битый сайдкар: кодов поднято ' + bad.hist.size + ' из ' + EXPECTED.length + ' обязательных · ' + bad.tail[0]);

const goodErrors = /errors (\d+)/.exec(good.tail[0] || '');
if (!goodErrors || Number(goodErrors[1]) !== 0) {
  console.log('  ПРОВАЛ: честный сайдкар перестаёт проходить чисто — ' + (good.tail[0] || good.err.slice(0, 200)));
  fail++;
} else console.log('  честный сайдкар: ' + good.tail[0]);

console.log(fail ? '  ИТОГ: нарушений ' + fail : '  ИТОГ: нарушений нет');
process.exit(fail ? 1 : 0);
