// РЕЗОНАНС — единственная точка, где офлайн-контур узнаёт, где лежит проект.
//
// Правило, которое здесь защищается: Unity-проект не зависит от папки автора. Всё, что нужно
// сборке, живёт внутри проекта — исходный markdown в Source/, артефакты постановки в Docs/,
// сам контур в Tools/. Поэтому корень проекта вычисляется от __dirname, а не берётся из строки:
// копию проекта можно положить куда угодно и контур поедет дальше без правок.
//
// Наружу смотрят только два входа, и оба — по явным артефактам, которых в проекте сознательно нет:
//   REZONANCE_AUTHORING  папка автора (сэмпл-пак Sounds/, референсы style_refs/, черновая арт-папка)
//   REZONANCE_ART        конкретная папка с png-артами (vibe_images)
// Ни один прогон движка или импорта от них не зависит: если внешних папок не видно — это норма, а не ошибка.
'use strict';
const fs = require('fs');
const path = require('path');

/** Корень Unity-проекта: Tools/ лежит в нём. */
const ROOT = path.resolve(__dirname, '..').replace(/\\/g, '/');

/** Папка автора, если машина дала её через окружение. Пустая строка — «авторской папки не видно». */
const AUTHORING = process.env.REZONANCE_AUTHORING
  ? process.env.REZONANCE_AUTHORING.replace(/\\/g, '/')
  : '';

const join = (...parts) => parts.join('/').replace(/\/{2,}/g, '/');

const P = {
  ROOT,
  ASSETS: join(ROOT, 'Assets/Rezonance'),
  UNITY_DATA: join(ROOT, 'Assets/Rezonance/Resources/Rezonance'),
  DATA: join(ROOT, 'Assets/Rezonance/Data'),
  REPORTS: join(ROOT, 'Assets/Rezonance/Reports'),
  TEMP: join(ROOT, 'Temp'),
  SOURCE: join(ROOT, 'Source'),
  DOCS: join(ROOT, 'Docs'),
  AUDIT: join(ROOT, 'Docs/Audit'),
  TOOLS: join(ROOT, 'Tools'),

  // Единственный текст-источник, с которого собирается акт.
  SOURCE_MD: join(ROOT, 'Source/Resonance_ACT_1_Readable_V9.md'),
  // Документ постановки, с которым сверяется cross-check.
  DOC: join(ROOT, 'Docs/Resonance_ACT_1_UNITY_V1.json'),
  EXPECT: join(ROOT, 'Docs/_smoke_emotion_expect.tsv'),
  // Канонический VN-контракт V3, который читает Runtime/Scenario/ScenarioBootstrap.
  VN_SCENARIO_DIR: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/scenario'),
  VN_SCENARIO_JSON: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/scenario/ACT1_Demo_V3.json'),
  VN_REGISTRY_JSON: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/scenario/ACT1_Demo_V3_RESOURCE_REGISTRY.json'),
  VN_VALIDATION_JSON: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/scenario/ACT1_Demo_V3_VALIDATION.json'),
  ART_GAP: join(ROOT, 'Docs/ART_GAP_V2.md'),
  ART_MANIFEST: join(ROOT, 'Docs/ART_MANIFEST_V1.md'),
  ACT_JSON: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/data/act1.json'),
  RU_CSV: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/l10n/ru.csv'),
  AUDIO: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/audio'),
  VOICE_BANK: join(ROOT, 'Assets/Rezonance/Resources/Rezonance/audio/voice'),

  AUTHORING,

  /** Куда писать одноразовые прослушки (Temp Unity пересоздаёт, в git он не нужен). */
  previewDir: () => join(ROOT, 'Temp/vn_audio_preview'),

  /**
   * Папка с арт-файлами для сметы. Её в проекте нет намеренно (сотни мегабайт png, которые движок
   * всё равно читает из Resources), поэтому она либо приходит из окружения, либо из папки автора.
   * Возвращает пустую строку, когда арта не видно — вызывающий обязан сказать об этом прямо.
   */
  artDir: () => {
    if (process.env.REZONANCE_ART) return process.env.REZONANCE_ART.replace(/\\/g, '/');
    if (AUTHORING && fs.existsSync(join(AUTHORING, 'vibe_images'))) return join(AUTHORING, 'vibe_images');
    if (fs.existsSync(join(ROOT, 'vibe_images'))) return join(ROOT, 'vibe_images');
    return '';
  },

  /**
   * Папка живых семплов (Sounds/) — единственное, для чего наружу ходит запекание реального банка.
   * Её в проекте нет намеренно: сотни мегабайт mp3, которые движок читает только как уже
   * запечённые vr_*.wav в Resources. Если папки не видно — значит банк уже запечён и перепекать
   * нечего; вызывающий обязан сказать это прямым текстом, а не подставлять чужой путь.
   */
  samplePack: () => {
    if (process.env.REZONANCE_SOUNDS) return process.env.REZONANCE_SOUNDS.replace(/\\/g, '/');
    if (AUTHORING && fs.existsSync(join(AUTHORING, 'Sounds'))) return join(AUTHORING, 'Sounds');
    if (fs.existsSync(join(ROOT, 'Sounds'))) return join(ROOT, 'Sounds');
    return '';
  },

  /** Проверка, что проект на месте, с человеческим текстом вместо ENOENT. */
  requireFile(file, what) {
    if (!fs.existsSync(file)) {
      throw new Error(what + ' не найден: ' + file +
        '\n  Контур ищет его внутри проекта (' + ROOT + '). Если проект переехал — запустите скрипт из его папки Tools/.');
    }
    return file;
  },
};

module.exports = P;
