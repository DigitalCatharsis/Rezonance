#!/usr/bin/env node
// РЕЗОНАНС — seed-генератор VNMenuBindings.json
// Берёт список неразрешённых пунктов из АУДИТ_V9/структура_меню_V9.json и для каждого пишет
// строку авторского биндинга по формулировке (optionLabel -> targetTitle), без генерируемых id:
// импортёр сам подставит id на первом же прогоне (VNMenuBinder.Promote).
// Решения о цели принимает редактор руками в таблице DECISIONS ниже.
'use strict';
const fs = require('fs');
const path = require('path');

const P = require('./paths.cjs');
const AUDIT = process.argv[2] || path.join(P.AUDIT, 'структура_меню_V9.json');
const OUT = process.argv[3] || path.join(P.DATA, 'VNMenuBindings.json');

// строка пункта -> строка заголовка ветки-цели ( обе в Resonance_ACT_1_Readable_V9.md )
const DECISIONS = {
  4588: 4703, // Что с нами делали? -> «Что именно с нами делали?»
  6796: 6823, // Что здесь называют нестабильными? -> «Нестабильные»
  6799: 6861, // Ты можешь скрыть наши сигналы? -> Может ли скрыть сигналы
  6801: 6871, // Кто здесь работает со старыми форматами записей? -> Кто работает со старыми форматами
  7138: 7142, // Помочь мальчику связаться с опекуном, которого он назвал. -> Связаться с выбранным опекуном
  7139: 7176, // Попросить сотрудника дать мальчику поговорить с обоими... -> Попросить поговорить с обоими
  9150: 9173, // Что будет, если ты найдёшь её, а она не захочет возвращаться? -> Если она не захочет возвращаться
  9189: 9192, // Иногда человека надо остановить, даже если он не согласен. -> Иногда надо остановить
  9600: 9604, // Я передумал. Быстро сдать назад... -> Сказать, что передумал
  9601: 9634, // Надавить на логику выживания и остудить её пыл -> Остудить логикой
  9602: 9640, // Ирена, не надо. Защитить Либерти... -> Попросить не трогать Либерти
  9795: 9798, // Разрешить Глории бросить банку в проход. -> Разрешить бросить
  9971: 9998, // Убедить его отложить отправку на десять минут. -> Убедить отложить отправку
  10092: 10097, // Ты считаешь, что я должен был помочь? -> Должен ли был помочь
  10093: 10107, // Если сестра не захочет возвращаться, ты оставишь её? -> Оставишь ли её
  10094: 10115, // Ты всегда говоришь так, будто споришь сама с собой? -> Всегда споришь сама с собой
  10198: 10213, // Почему ты думаешь, что она не может сама выйти? -> Почему не может сама выйти
  10201: 10237, // Ты хочешь спасти её или вернуть прежнюю? -> Спасти или вернуть прежнюю
  10369: 10375, // Он злится, потому что мы ошиблись или план сорвался? -> Злится на нас или на план
  10590: 10597, // Почему вы помогаете Агате, если не доверяете ей? -> Почему помогаете Агате
  10592: 10615, // Почему вы не отключите импланты всем, кто просит? -> Почему не отключите импланты всем
  10727: 10733, // Почему ты сохранила этот снимок? -> Почему сохранила
  10731: 10765, // Помочь Глории убрать фотографии в сухой конверт. -> Помочь убрать фотографии
  11563: 11567, // Спросить, что именно она знала о ручных правках. -> Спросить про ручные правки
  11564: 11583, // Сказать, что её молчание тоже имело последствия. -> Сказать про молчание
  11565: 11601, // Не обвинять её до появления исходника. -> Не обвинять до исходника
  11684: 11700, // Подняться на технологическую лестницу и пройти над ними. -> По технологической лестнице
  11686: 11720, // Отправить Ирену вперёд, чтобы она прорвала проход одна. -> Отправить Ирену одну
  11866: 11871, // Ты использовал нас как приманку? -> Использовал ли он группу
  11867: 11875, // Ты знаешь, что произошло в К-9? -> Знает ли он, что произошло
  11903: 11943, // Передать только технические метаданные, не сам документ. -> Передать только метаданные
};

// Спорные совпадения лесенки (раздел 9 аудита): пункт разрешается, но цель надо закрепить, чтобы
// перестановка заголовков в markdown не переадресовала выбор молча. строка пункта -> строка нужной ветки.
const OVERRIDE_DECISIONS = {
  6800: 6883, // Ты знаешь мастерские...? -> Мастерские, где чинят приёмники и утюги (лесенка брала «Приёмники и утюги»)
};

// ------------------------------------------------------------------ нормализация, как в VNMarkdownParser
const ROMAN = { x: 'кс', z: 'з', i: 'и', y: 'й', c: 'ц', j: 'й', w: 'у', q: 'к', '_': '-' };
const MAP = {
  а: 'a', б: 'b', в: 'v', г: 'g', д: 'd', е: 'e', ё: 'e', ж: 'zh', з: 'z', и: 'i', й: 'y', к: 'k', л: 'l',
  м: 'm', н: 'n', о: 'o', п: 'p', р: 'r', с: 's', т: 't', у: 'u', ф: 'f', х: 'h', ц: 'c', ч: 'ch',
  ш: 'sh', щ: 'sch', ъ: '', ы: 'y', ь: '', э: 'e', ю: 'yu', я: 'ya',
};
function stripChevrons(s) {
  let t = String(s == null ? '' : s).trim();
  if (t.length > 1 && (t[0] === '«' || t[0] === '"') && (t[t.length - 1] === '»' || t[t.length - 1] === '"'))
    t = t.slice(1, -1).trim();
  return t;
}
function normPhrase(s) {
  let out = '';
  const low = String(s == null ? '' : s).toLowerCase();
  for (const ch of low) {
    if (ch >= 'a' && ch <= 'z') out += ch;
    else if (ch >= '0' && ch <= '9') out += ch;
    else if (MAP[ch] !== undefined) out += MAP[ch];
    else if (ch === ' ') out += ' ';
  }
  return out.replace(/\s+/g, ' ').trim();
}

// ------------------------------------------------------------------ исходник: заголовки веток по строкам
function readSource(file) {
  const text = fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
  return text.split(/\r?\n/);
}

function branchTitles(lines) {
  const byLine = new Map();
  for (let i = 0; i < lines.length; i++) {
    const s = lines[i].trim();
    if (s.startsWith('### ') && !s.startsWith('#### ')) byLine.set(i + 1, s.slice(4).trim());
  }
  return byLine;
}

function main() {
  const audit = JSON.parse(fs.readFileSync(AUDIT, 'utf8'));
  const lines = readSource(audit.src);
  const titles = branchTitles(lines);

  const missing = audit.unresolved.map(u => u.optionLine).filter(l => DECISIONS[l] === undefined);
  const extra = Object.keys(DECISIONS).map(Number).filter(l => !audit.unresolved.some(u => u.optionLine === l));
  if (missing.length) console.error('нет решения для строк: ' + missing.join(', '));
  if (extra.length) console.error('решение для уже разрешённого пункта: ' + extra.join(', '));
  if (missing.length || extra.length) process.exit(1);

  const bindings = [];
  for (const u of audit.unresolved) {
    const targetLine = DECISIONS[u.optionLine];
    const targetTitle = titles.get(targetLine);
    if (!targetTitle) { console.error('L' + targetLine + ' — не заголовок ветки'); process.exit(1); }
    const sameScene = u.scene === sceneOf(lines, targetLine);
    bindings.push({
      optionId: '',
      optionLabel: u.option,
      targetBranchId: '',
      targetTitle: stripChevrons(targetTitle),
      mode: sameScene ? 0 : 1,
      note: 'строка ' + u.optionLine + ' -> ветка L' + targetLine + ' сцены «' + u.scene + '»' +
            (sameScene ? '' : ' (ДРУГАЯ СЦЕНА)') + '; импортёр подставит id сам',
    });
  }

  for (const w of (audit.weakChoices || [])) {
    const targetLine = OVERRIDE_DECISIONS[w.line];
    if (targetLine === undefined) { console.error('нет решения для спорного пункта L' + w.line + ' («' + w.option + '»)'); process.exit(1); }
    const weakTitle = titles.get(targetLine);
    if (!weakTitle) { console.error('L' + targetLine + ' — не заголовок ветки'); process.exit(1); }
    bindings.push({
      optionId: '',
      optionLabel: w.option,
      targetBranchId: '',
      targetTitle: stripChevrons(weakTitle),
      mode: w.scene === sceneOf(lines, targetLine) ? 0 : 1,
      overrideLadder: true,
      note: 'лесенка ведёт в «' + w.chosen + '» L' + w.chosenLine + ' (' + w.mode + '), адрес закреплён автором; ветка L' + targetLine,
    });
  }

  // коллизии: один и тот же пункт в двух местах получил бы одну цель
  const seen = new Map();
  for (const b of bindings) {
    const key = normPhrase(b.optionLabel);
    if (seen.has(key)) console.error('ДВОЙНОЙ пункт «' + b.optionLabel + '» и «' + seen.get(key) + '» — одна цель на двоих');
    else seen.set(key, b.optionLabel);
  }

  bindings.sort((a, b) => (a.optionLabel < b.optionLabel ? -1 : a.optionLabel > b.optionLabel ? 1 : 0));
  const out = { formatVersion: 1, actId: 'act1', bindings };
  fs.mkdirSync(path.dirname(OUT), { recursive: true });
  fs.writeFileSync(OUT, JSON.stringify(out, null, 2) + '\n', 'utf8');
  console.log('строк биндингов: ' + bindings.length + ' -> ' + OUT);
}

function sceneOf(lines, line) {
  let cur = null;
  for (let i = 0; i < line - 1; i++) {
    const s = lines[i].trim();
    if (s.startsWith('## ') && !s.startsWith('### ')) cur = s.slice(3).trim();
  }
  return cur;
}

main();
