#!/usr/bin/env node
// РЕЗОНАНС — один источник словаря выборов: чем пункт является для игрока и чем он для потока.
// Здесь живут три вещи, которые раньше были разбросаны: маркеры автора в скобках, намерения (intent)
// и значки (badge). Отсюда их читают vn_unity_doc.cjs (планировка), vn_act_build.cjs (сборка v2) и
// сгенерированный из этого файла Assets/Rezonance/Runtime/Core/VNChoiceSemantics.cs (движок, импортёр,
// UI). Правки только здесь; --emit-cs перепечатывает C#, vn_doc_conformance.cjs сторожит паритет.
'use strict';

// ─────────────────────────────────────────────────────────────
// 1. Оси: поток (что делает с сюжетом) и тон (что игрок считает до чтения метки).
// ─────────────────────────────────────────────────────────────

// Поток замкнут и их ровно четыре. advance — шаг вперёд, return — ответ отдаёт это же меню обратно,
// submenu — то же самое, но внутри есть другой список (значок в углу другой), back — закрывает этот
// список и возвращает в тот, из которого сюда пришли.
const FLOWS = {
  advance: { corner: '', gloss: 'продвигает сцену' },
  return: { corner: 'return', gloss: 'отдаёт это же меню обратно' },
  submenu: { corner: 'submenu', gloss: 'открывает другой список и вернётся сюда' },
  back: { corner: 'back', gloss: 'закрывает этот список, возвращает в родительский' }
};

// Маркер — авторская скобка после реплики выбора. id машинные, слова русские: их пишет сценарист.
// «опционально» это return по потоку: побочный выбор, после которого меню остаётся в силе.
const MARKERS = [
  ['advance', ['продолжить'], 'шаг вперёд, даже если метка выглядит как вопрос'],
  ['return', ['вопрос', 'опционально'], 'ответ отдаёт меню обратно (вопрос или пропускаемый выбор)'],
  ['submenu', ['подменю'], 'откроет другой список и вернётся в этот'],
  ['back', ['назад'], 'закроет этот список и вернёт в родительский']
];

// Тон. Ключ = имя глифа; Gloss = что значит для игрока (в отчётах и в окне Menu Binder).
const INTENT_RULES = [
  ['povtor', /ещ[ёе] ?раз|повтор|вновь|снова спросит/i, 'переспросить то же'],
  ['vopros', /[?]|спросить|уточнить|выяснить|попросить объяс|что значит|почему|зачем|как ты|как вы|поговорить с/i, 'вопрос / завязать разговор'],
  ['otvet', /^(не знаю|знаю|потому что|правда|ложь|могу|можу|не стоит|ничего|показалось|да |нет |конечно|разумеется)|ответить|сказать, что/i, 'ответ, а не вопрос'],
  ['flirt', /шутк|пошут|подмиг|улыбн|комплимент|ласк|приблиз|задерж(ать|у) взгляд|наклон|снять перчатки|сердц/i, 'флирт / сближение'],
  ['primirenie', /извин|сглаж|налад|призна[юй]|вернуть разговор|предложить мир|снять напряжение|не злись|забудь/i, 'починить контакт'],
  ['podderzhka', /поддерж|помощ|помочь|помогу|остаться[^.]{0,24}рядом|рядом с |проводить|поделиться|уступ|придерж(ать|у)|подать руку|защит|дать ей|позволить|пространств/i, 'забота / поддержка'],
  ['davlenie', /требовать|требую|давить|давлен|напомнить о долге|напомню, кто|пригроз|угроз|заставить|заставляй|поторопить|отрез(ать|аю)|нажать|за воротник|не отсвечивай|тащи/i, 'давление'],
  ['priznanie', /рассказ(ать|ю) о себе|признат|сказать правду|правда:|не скрывать|назвать своё|назвать сальватора|своё имя|имя вслух|произнести имя|прислал тебя|нам прислал/i, 'раскрыть себя / назвать'],
  ['sokrytie', /соврать|солгать|не отвечать|не отвечу|проигнорировать|увести разговор|переве(сти|ду) тему|скрыть|не твоё дело|отмахн|без ответа/i, 'скрыть / увести'],
  ['omolchanie', /промолчат|молчать|молча |молчание|ничего не отвеч|не спорить|не спрашивать больше|не просить объяснять|в покое/i, 'молчание'],
  ['deystvie', /(встать|сесть|отойти|подойти|придержать|подать|забрать|открыть|закрыть|держать|положить|убрать|достать|отступить|оттолкнуть|рвануть|занять|поднять|опустить|починить|активировать|спустить|занести|разобрать|положить обратно|вернуть (лист|папку|чип|руку|предмет)|дойти|дождаться|переждать|уснуть|тренировк|замах|добить|оставить руку|отпустить|приложить|подхватить|переодеть|одеть|позвать|позови)/i, 'физическое действие'],
  ['popytka', /попытакт|попробу|попытк|наугад|вслепую/i, 'попытка: исход не гарантирован'],
  ['soglasie', /согласиться|согласен|принять|принимаю|кивнуть|как скаж|выполнить|идём|пошли|давай/i, 'согласиться / двинуть дальше'],
  ['otkaz', /отказ|не соглас|не пойду|не буду|не трогать|не втягивать|не сейчас|сейчас не время|не стоит/i, 'отказаться / отложить'],
  ['risk', /риск|сыграть на|поставить на|бросить жребий|ставка|проверить на себе|сыграем|даже если нас посчитают/i, 'риск'],
  ['resurs', /потрат|тратить|не трать|ни щелчка|отдать|разменя|использовать|заплат|жетон|у меня есть вещь|ценнее денег/i, 'потратить ресурс'],
  ['torg', /сделк|обмен|условие|на одну ночь|взамен|оплат|ключ за|двести|ценой|предложить[^.]{0,40}(взамен|ночь|ключ|цен|услов|двести|долг)/i, 'сделка / условия'],
  ['marshrut', /(проспект|рынок|дворы|лаз|проход|выход|обход|путь|свернуть|подняться|спуститься|выйти|вернуться|обойти|продолжить побег|продолж|водоотвод|подъёмник|техдвор|аннекс|сектор|узл|тамбур|жёлоб|коридор|лестниц|крыльц|депон|шатёр|прилавок|кабина|будк|перрон)/i, 'маршрут / куда идём'],
  ['skrytnost', /раствор|толп|отвлечь|не замет|спрят|увести|без свидетелей|медленно, зато/i, 'скрытность / отвлечение'],
  ['prikaz', /(покажи|скажи|дай |иди |встань|не ходи|садись|молчи|повтори|принеси|показывай)/i, 'приказ другому'],
  ['za-drugogo', /^(ирена|глория|агата|либерти|рута|ника|терен|минерва)[: ]/i, 'решение за персонажа'],
  ['eticheskiy', /добить|убить|доползти|оставить его и|не спасать|рискуя собой|жизн/i, 'вопрос жизни и цены'],
  ['proverka', /осмотреть|проверить|пересчитать|сверить|прочитать|сравнить|взвесить|пощупать|запросить|журнал|данные|отметк|поищи|разыск|по лицу|по имени/i, 'проверка / осмотр'],
  ['pokaz', /показать|протян|дать посмотреть|продемонстрир|посветить/i, 'показать / протянуть'],
  ['uhod', /уйти|уходим|закончить разговор|отпустить|прощай|покинуть|повернуть|вернёмся позже|разойтись|оставить вопрос/i, 'закончить сцену / уйти'],
  ['sila', /пробиться|угрож|физически|допросить|выживш|граната|резак|шашк|прикрыть техника|вывести техников|заслон|не отсвечивай|напролом/i, 'сила / силовой приём'],
  ['taktika', /отключить питание|щиток|подъёмник|под камеру|проём|мебель как укрытие|служебный вход|служебн|техдвор|без свидетелей|пластин в зазоре|оставить пластину/i, 'тактический обход'],
  ['tayming', /когда сама|когда скажу|пока не|до эскалации|немедленно|отложить|подождать|ждать, пока|ждать пока|сначала техдвор|позже|раньше|раньш/i, 'выбор момента действия'],
  ['pozitsiya', /несогласие|не даёт права|не обвинять|не вмешиваться|не разрешать|^нам нуж|сначала выясним|ты могла|понять, что означает|дать ему понять|не давать ему понять|не готов отвечать|передать сведения наружу|даже если не сможем|не платить|смысла нет/i, 'заявить принцип / позицию'],
  ['ultimatum', new RegExp('— и мы|и тогда|бери меня|отпусти(?![\\u0400-\\u04FF])|веди к архиву|чип твой', 'i'), 'ультиматум: условие в лоб'],
  ['ubezhit', /убедить|уговорить|переговор|отговор/i, 'переубеждение'],
  ['propusk', /пароль|пропуск|назвать код|предупредить посетител/i, 'проход через контроль / предупреждение'],
  ['imushchestvo', /взять|забрать|оставить листы|оставить шашку|порвать|сохранить копию|передать копию|передать сведения|отдать|две банки/i, 'распоряжение предметом или копией'],
  ['dvizhenie', /^(идти|пойти|продолжить|отстать|обернуться|пройти|не идти|двигаться)/i, 'сменить положение: куда/как идём']
];

// Ключ = глиф, второй элемент = намерения в порядке приоритета (правило то же, что в планировке).
const BADGES = [
  ['heart', ['flirt', 'primirenie', 'podderzhka', 'ubezhit'], 'сближение / починить контакт'],
  ['door', ['uhod'], 'закрыть разговор / уйти'],
  ['go', ['soglasie'], 'согласиться: действие / идём дальше'],
  ['halt', ['otkaz'], 'отказаться: не делать / отложить'],
  ['fist', ['sila', 'davlenie', 'ultimatum', 'prikaz'], 'давление или сила'],
  ['mask', ['omolchanie', 'sokrytie'], 'молчание / увод темы'],
  ['eye', ['skrytnost', 'taktika'], 'скрытность / обход'],
  ['walk', ['dvizhenie', 'marshrut'], 'куда идём'],
  ['clock', ['tayming'], 'выбор момента'],
  ['scale', ['eticheskiy', 'pozitsiya', 'risk'], 'принцип, цена, риск'],
  ['hand', ['deystvie', 'imushchestvo', 'proverka', 'pokaz', 'popytka'], 'руками: сделать / проверить'],
  ['coin', ['resurs', 'torg', 'propusk'], 'заплатить / обменять / пройти'],
  ['user', ['za-drugogo', 'priznanie'], 'за другого / о себе'],
  ['speech', ['vopros', 'povtor', 'otvet'], 'слово: спросить / ответить']
];
const FALLBACK_BADGE = 'dot';

// Вопросительная форма — способ подать приказ, а не приглашение поговорить: здесь тон важнее правила.
const QUESTION_EXEMPT = ['sila', 'davlenie', 'ultimatum', 'prikaz'];

// ─────────────────────────────────────────────────────────────
// 2. Классификатор тона.
// ─────────────────────────────────────────────────────────────

function intentsFor(label) {
  const out = [];
  for (const [intent, re] of INTENT_RULES) if (re.test(label || '')) out.push(intent);
  if (!out.length) out.push('otochenie');
  return out;
}
function badgeFor(intents) {
  for (const [b, list] of BADGES) for (const it of intents) if (list.indexOf(it) >= 0) return b;
  return FALLBACK_BADGE;
}
function badgeForOption(intents, label) {
  const isQuestion = /[?]\s*$/.test((label || '').trim());
  if (isQuestion && !intents.some((i) => QUESTION_EXEMPT.indexOf(i) >= 0)) return 'speech';
  return badgeFor(intents);
}
function badgeSecondary(intents, primary) {
  for (const [b, list] of BADGES) if (b !== primary && list.some((it) => intents.indexOf(it) >= 0)) return b;
  return '';
}
// Один вызов — весь тон. secondary пустой, если второй слой не читается.
function classifyTone(label) {
  const intents = intentsFor(label);
  const badge = badgeForOption(intents, label);
  return { badge, secondary: badgeSecondary(intents, badge), intents };
}

// ─────────────────────────────────────────────────────────────
// 3. Маркер автора: хвостовая скобка после реплики выбора.
// ─────────────────────────────────────────────────────────────

// Строка пункта после разбора импорта: «Забрать сканер. (Опционально)». Скобка — служебная, игрок
// её не видит, поэтому метка срезается здесь же.
// Скобка в конце строки — кандидат только когда внутри одно слово 2..24 без пробелов и знаков.
// «(если Глория жива)» — это ремарка автора в метке, она остаётся на экране: вырезать её было бы
// хуже, чем не вырезать. Одно слово вне словаря — unknown: его видно в отчёте, но оно НЕ срезается,
// ни одна авторская строка не должна исчезнуть молча.
const MARKER_TAIL_RE = /\(([^()]*)\)\s*$/;
const MARKER_WORD_RE = /^[А-Яа-яЁёA-Za-z-]{2,24}$/;
function markerIdOfWord(word) {
  const w = String(word || '').trim().toLowerCase().replace(/ё/g, 'е');
  for (const [id, words] of MARKERS) if (words.indexOf(w) >= 0) return id;
  return '';
}
function splitMarker(raw) {
  const text = String(raw == null ? '' : raw);
  const m = MARKER_TAIL_RE.exec(text);
  if (!m) return { label: text, marker: '', markerWord: '', unknown: '' };
  const inner = m[1].trim();
  if (!MARKER_WORD_RE.test(inner)) return { label: text, marker: '', markerWord: '', unknown: '' };
  const id = markerIdOfWord(inner);
  if (!id) return { label: text, marker: '', markerWord: '', unknown: inner };
  return { label: text.slice(0, m.index).replace(/\s+$/, ''), marker: id, markerWord: inner, unknown: '' };
}
function flowOfMarker(markerId) {
  for (const [id, words, ] of MARKERS) if (id === markerId) return id;
  return '';
}
// Правило Редактора: вопрос по умолчанию возвращает меню, кроме случаев, размеченных вручную.
// Слово вопроса совпадает с QuestionWords импортёра, чтобы движок и планировка не разошлись.
const QUESTION_WORDS = ['спросить', 'переспросить', 'уточнить'];
function looksLikeQuestion(label) {
  const text = String(label == null ? '' : label).trim();
  if (!text.length) return false;
  if (text[text.length - 1] === '?') return true;
  const norm = text.toLowerCase().replace(/[^а-яёa-z0-9 ]/g, ' ').replace(/\s+/g, ' ').trim();
  return QUESTION_WORDS.some((w) => norm.indexOf(w) === 0);
}
// Итоговый поток пункта: маркер сильнее правила, правило сильнее молчания.
function resolveFlowWith(markerId, label, legacyReturns, questionRule) {
  if (markerId) { const f = flowOfMarker(markerId); if (f) return f; }
  if (legacyReturns) return 'return';
  if (questionRule === false) return 'advance';
  return looksLikeQuestion(label) ? 'return' : 'advance';
}
function resolveFlow(markerId, label) {
  return resolveFlowWith(markerId, label, false, true);
}
// Поток уже записанного пункта: пустой flow = акт импортирован до маркеров, тогда спрашивает legacy-буль.
function flowOrDefault(flow, returnsToMenu) {
  if (flow) return flow;
  return returnsToMenu ? 'return' : 'advance';
}
function cornerOf(flow, returnsToMenu) {
  const f = flowOrDefault(flow, returnsToMenu);
  return (FLOWS[f] || FLOWS.advance).corner;
}

// ─────────────────────────────────────────────────────────────
// 4. Всё, что знает словарь (для проверок и для C#).
// ─────────────────────────────────────────────────────────────

const TONE_KEYS = BADGES.map((b) => b[0]).concat([FALLBACK_BADGE]);
const CORNER_KEYS = Object.keys(FLOWS).map((k) => FLOWS[k].corner).filter(Boolean);
function vocabulary() {
  return {
    toneKeys: TONE_KEYS.slice(), cornerKeys: CORNER_KEYS.slice(),
    flowKeys: Object.keys(FLOWS), markerKeys: MARKERS.map((m) => m[0]),
    fallbackBadge: FALLBACK_BADGE,
    markerWords: MARKERS.map((m) => ({ id: m[0], words: m[1].slice() })),
    intents: Object.fromEntries(INTENT_RULES.map((r) => [r[0], r[2]])),
    badges: Object.fromEntries(BADGES.map((b) => [b[0], b[2]])),
    flows: Object.fromEntries(Object.keys(FLOWS).map((k) => [k, FLOWS[k].gloss])),
    questionWords: QUESTION_WORDS.slice()
  };
}

// ─────────────────────────────────────────────────────────────
// 5. Генератор C#: тот же словарь в движке, ASCII-ом, Cyrillic через \u.
// ─────────────────────────────────────────────────────────────

// Roslyn читает литерал как JS, поэтому кириллицу в строках печатаем escape'ами, а backslash
// удваиваем: \u0400 внутри паттерна должен дойти до Regex именно как текст паттерна.
function escCs(s) {
  let out = '';
  for (const ch of String(s)) {
    const code = ch.codePointAt(0);
    if (ch === '\\') out += '\\\\';
    else if (ch === '"') out += '\\"';
    else if (code > 127) {
      for (const unit of ch) out += '\\u' + unit.charCodeAt(0).toString(16).padStart(4, '0');
    } else out += ch;
  }
  return out;
}
function csArray(items, indent) {
  const pad = ' '.repeat(indent);
  const lines = [];
  let line = pad + '{ ';
  items.forEach((it, i) => {
    const piece = (typeof it === 'string' ? '"' + escCs(it) + '"' : String(it)) + (i + 1 < items.length ? ', ' : '');
    if (line.length + piece.length > 116 && line.trim() !== '{') { lines.push(line.replace(/\s+$/, '')); line = pad + '  '; }
    line += piece;
  });
  lines.push(line.replace(/\s+$/, '') + ' }');
  return lines.join('\n');
}
function emitCs() {
  // CS0623: inside new T[][] the row cannot be a bare { } - Roslyn wants an explicit new.
  const rules = INTENT_RULES.map((r) => '      new string[] { ' + csString(r[0]) + ', ' + csString(r[1].source) + ' },')
    .join('\n');
  const badges = BADGES.map((b) => '      new string[] { ' + csString(b[0]) + ', ' + b[1].map(csString).join(', ') + ' },')
    .join('\n');
  const markers = MARKERS.map((m) => '      new string[] { ' + csString(m[0]) + ', ' + m[1].map(csString).join(', ') + ' },').join('\n');
  // Everything an author is allowed to write in brackets, spelled out for the importer's error message
  // and the Menu Binder tooltip. A list nobody can read is a list nobody follows.
  const markerWords = MARKERS.reduce((acc, m) => acc.concat(m[1]), []);
  const markerHint = csString(markerWords.join(' / '));
  const flowLines = Object.keys(FLOWS).map((k) => '            map[' + csString(k) + '] = ' + csString(FLOWS[k].corner) + ';').join('\n');
  return `// REZONANCE VN ENGINE - choice semantics (data module).
// GENERATED by Tools/vn_choice_semantics.cjs --emit-cs. Do not edit by hand: the vocabulary lives in
// that script, vn_unity_doc.cjs plans with it, and vn_doc_conformance.cjs compares the act files with
// this table. Cyrillic is printed as \\u escapes on purpose - the source stays pure ASCII.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Rezonance.VN.Core
{
    /// <summary>What a menu option is: the author's bracket marker, the flow it implies and the tone badge.</summary>
    public static class VNChoiceSemantics
    {
        /// <summary>Badge used when nothing in the label is recognisable - honest, not clever.</summary>
        public const string FallbackBadge = "${FALLBACK_BADGE}";

        /// <summary>Every bracket word an author may write, for messages and tooltips. The vocabulary is closed.</summary>
        public const string MarkerWordsHint = ${markerHint};

        /// <summary>All tone badge keys the icons and the validator accept, in priority order, "dot" last.</summary>
        public static readonly string[] ToneBadges = ${csArray(TONE_KEYS, 8).trim()};

        /// <summary>Corner marks: the three flows that are not a plain step forward.</summary>
        public static readonly string[] CornerMarks = ${csArray(CORNER_KEYS, 8).trim()};

        /// <summary>Rows of [badge key, intent, intent, ...] in drawing priority order.</summary>
        static readonly string[][] IntentToBadge = new string[][]
        {
${badges}
        };

        /// <summary>The same rows without the key: which intents paint which badge.</summary>
        static readonly string[][] BadgeIntents = TrimFirst(IntentToBadge);

        static readonly string[][] IntentRules = new string[][]
        {
${rules}
        };

        static readonly string[][] MarkerWords = new string[][]
        {
${markers}
        };

        static readonly string[] QuestionExempt = ${csArray(QUESTION_EXEMPT, 8).trim()};
        static readonly string[] QuestionWords = ${csArray(QUESTION_WORDS, 8).trim()};

        static readonly Dictionary<string, string> FlowByMarker = BuildFlowByMarker();
        static readonly Dictionary<string, string> CornerByFlow = BuildCornerByFlow();

        /// <summary>
        /// Regex cache: the table is fixed, so building each pattern once is the whole cost. Compiled is
        /// deliberately not requested - the option is not honoured on every AOT target this project ships to.
        /// </summary>
        static readonly Dictionary<string, Regex> Patterns = new Dictionary<string, Regex>(StringComparer.Ordinal);

        static Dictionary<string, string> BuildFlowByMarker()
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < MarkerWords.Length; i++) map[MarkerWords[i][0]] = MarkerWords[i][0];
            return map;
        }

        static Dictionary<string, string> BuildCornerByFlow()
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
${flowLines}
            return map;
        }

        /// <summary>True when the key is a badge this build can draw.</summary>
        public static bool IsToneBadge(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            for (var i = 0; i < ToneBadges.Length; i++) if (ToneBadges[i] == key) return true;
            return false;
        }

        /// <summary>True for the three corner marks plus the empty one.</summary>
        public static bool IsCornerMark(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            for (var i = 0; i < CornerMarks.Length; i++) if (CornerMarks[i] == key) return true;
            return false;
        }

        static Regex PatternFor(string source)
        {
            Regex re;
            if (Patterns.TryGetValue(source, out re)) return re;
            re = new Regex(source, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            Patterns[source] = re;
            return re;
        }

        /// <summary>Intents read out of the label, in table order. Empty list when nothing matches.</summary>
        public static List<string> IntentsFor(string label)
        {
            var outList = new List<string>();
            var text = label ?? string.Empty;
            for (var i = 0; i < IntentRules.Length; i++)
                if (PatternFor(IntentRules[i][1]).IsMatch(text)) outList.Add(IntentRules[i][0]);
            return outList;
        }

        /// <summary>Badge + secondary badge for one option label, exactly the rule the planning layer uses.</summary>
        public static void Classify(string label, out string badge, out string secondary)
        {
            var intents = IntentsFor(label);
            badge = BadgeFor(intents, label);
            secondary = string.Empty;
            for (var i = 0; i < IntentToBadge.Length; i++)
            {
                if (IntentToBadge[i][0] == badge) continue;
                if (AnyIntent(intents, BadgeIntents[i])) { secondary = IntentToBadge[i][0]; break; }
            }
        }

        static string BadgeFor(List<string> intents, string label)
        {
            var text = (label ?? string.Empty).Trim();
            var question = text.Length > 0 && text[text.Length - 1] == '?';
            if (question && !AnyIntent(intents, QuestionExempt)) return "speech";
            for (var i = 0; i < IntentToBadge.Length; i++)
                if (AnyIntent(intents, BadgeIntents[i])) return IntentToBadge[i][0];
            return FallbackBadge;
        }

        /// <summary>The importer's question rule, shared so the report and the engine agree.</summary>
        public static bool LooksLikeQuestion(string label)
        {
            var text = label == null ? string.Empty : label.Trim();
            if (text.Length == 0) return false;
            if (text[text.Length - 1] == '?') return true;
            var normalized = NormalizePhrase(text);
            for (var i = 0; i < QuestionWords.Length; i++)
                if (normalized.StartsWith(QuestionWords[i], StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// Same fold as the planning layer: lowercase, yo to ye, everything that is not a cyrillic
        /// letter, a latin letter, a digit or a space becomes a separator. Repeated separators collapse.
        /// </summary>
        static string NormalizePhrase(string text)
        {
            var sb = new System.Text.StringBuilder(text.Length);
            var lastSpace = false;
            foreach (var raw in text.ToLowerInvariant())
            {
                var c = raw == '\\u0451' ? '\\u0435' : raw;
                var keep = (c >= '\\u0430' && c <= '\\u044f') || (c >= 'a' && c <= 'z')
                           || (c >= '0' && c <= '9') || c == ' ';
                if (!keep) c = ' ';
                if (c == ' ')
                {
                    if (lastSpace) continue;
                    lastSpace = true;
                }
                else lastSpace = false;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        static bool AnyIntent(List<string> intents, string[] wanted)
        {
            for (var i = 0; i < wanted.Length; i++) if (intents.IndexOf(wanted[i]) >= 0) return true;
            return false;
        }

        static string[][] TrimFirst(string[][] rows)
        {
            var outRows = new string[rows.Length][];
            for (var i = 0; i < rows.Length; i++)
            {
                var tail = new string[rows[i].Length - 1];
                for (var j = 1; j < rows[i].Length; j++) tail[j - 1] = rows[i][j];
                outRows[i] = tail;
            }
            return outRows;
        }

        /// <summary>Marker candidate: one word, 2..24 letters or hyphen, nothing else inside the bracket.</summary>
        public static bool IsMarkerWord(string word)
        {
            if (word == null) return false;
            var n = word.Length;
            if (n < 2 || n > 24) return false;
            for (var i = 0; i < n; i++)
            {
                var c = word[i];
                var letter = (c >= '\\u0410' && c <= '\\u044F') || c == '\\u0401' || c == '\\u0451'
                             || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '-';
                if (!letter) return false;
            }
            return true;
        }

        /// <summary>
        /// Cuts the author's trailing bracket off an option line. A bracket is a marker candidate only when
        /// its content is one word: a bracket holding a whole phrase - a condition, a note to the reader -
        /// stays on screen untouched. Returns false and leaves
        /// the text alone when the word is not in the vocabulary - an unknown note must never be swallowed,
        /// it comes back through unknownWord so the importer can report it.
        /// </summary>
        public static bool TrySplitMarker(string raw, out string label, out string markerId)
        {
            string ignored;
            return TrySplitMarker(raw, out label, out markerId, out ignored);
        }

        /// <summary>Same cut, plus the unrecognised word the author wrote inside the bracket.</summary>
        public static bool TrySplitMarker(string raw, out string label, out string markerId, out string unknownWord)
        {
            label = raw ?? string.Empty;
            markerId = string.Empty;
            unknownWord = string.Empty;
            var text = label.TrimEnd();
            if (text.Length == 0 || text[text.Length - 1] != ')') return false;
            var open = text.LastIndexOf('(');
            if (open < 0 || open >= text.Length - 1) return false;
            var inner = text.Substring(open + 1, text.Length - open - 2).Trim();
            if (!IsMarkerWord(inner)) return false;
            var key = inner.ToLowerInvariant().Replace('\\u0451', '\\u0435');
            for (var i = 0; i < MarkerWords.Length; i++)
            {
                for (var j = 1; j < MarkerWords[i].Length; j++)
                {
                    if (MarkerWords[i][j] != key) continue;
                    markerId = MarkerWords[i][0];
                    label = text.Substring(0, open).TrimEnd();
                    return true;
                }
            }
            unknownWord = inner;
            return false;
        }

        /// <summary>Marker id for a Russian word the author typed, empty when it is not ours.</summary>
        public static string MarkerIdForWord(string word)
        {
            var w = (word ?? string.Empty).Trim().ToLowerInvariant().Replace('\\u0451', '\\u0435');
            for (var i = 0; i < MarkerWords.Length; i++)
                for (var j = 1; j < MarkerWords[i].Length; j++)
                    if (MarkerWords[i][j] == w) return MarkerWords[i][0];
            return string.Empty;
        }

        /// <summary>Flow of a marker id, empty when the marker is unknown.</summary>
        public static string FlowOfMarker(string markerId)
        {
            string flow;
            return markerId != null && FlowByMarker.TryGetValue(markerId, out flow) ? flow : string.Empty;
        }

        /// <summary>Corner mark for a flow key, empty string for a plain step forward.</summary>
        public static string CornerFor(string flowKey)
        {
            string corner;
            return flowKey != null && CornerByFlow.TryGetValue(flowKey, out corner) ? corner ?? string.Empty : string.Empty;
        }

        /// <summary>
        /// Flow of an option whose stored flow may be empty: an act imported before the marks existed answers
        /// through the legacy bool, so the UI never has to guess twice.
        /// </summary>
        public static string FlowOrDefault(string flow, bool returnsToMenu)
        {
            if (!string.IsNullOrEmpty(flow)) return flow;
            return returnsToMenu ? "return" : "advance";
        }

        /// <summary>Corner mark of an option, legacy bool included.</summary>
        public static string CornerOf(string flow, bool returnsToMenu)
        {
            return CornerFor(FlowOrDefault(flow, returnsToMenu));
        }

        /// <summary>
        /// The whole decision in one call: what the author marked wins, then the question rule, then
        /// silence. Returns the flow key and whether the mark came from the author or from the rule.
        /// </summary>
        public static string ResolveFlow(string markerId, string label, out bool byAuthor)
        {
            return ResolveFlowWith(markerId, label, false, true, out byAuthor);
        }

        /// <summary>
        /// The same law with the two tiers a caller can own: a recorded flag from the Menu Binder sits
        /// between the mark and the rule, and the rule itself can be switched off for one import.
        /// byAuthor is true only for a mark, so a flag or a rule never claims an author's decision.
        /// </summary>
        public static string ResolveFlowWith(string markerId, string label, bool legacyReturns,
                                             bool questionRule, out bool byAuthor)
        {
            var fromMarker = FlowOfMarker(markerId);
            byAuthor = fromMarker.Length > 0;
            if (byAuthor) return fromMarker;
            if (legacyReturns) return "return";
            if (!questionRule) return "advance";
            return LooksLikeQuestion(label) ? "return" : "advance";
        }
    }
}
`;
}
function csString(s) { return '"' + escCs(s) + '"'; }

// ─────────────────────────────────────────────────────────────
// 6. CLI.
// ─────────────────────────────────────────────────────────────

if (require.main === module) {
  const fs = require('fs');
  const path = require('path');
  const args = process.argv.slice(2);
  const flag = (n) => args.indexOf('--' + n) >= 0;
  const val = (n, d) => { const i = args.indexOf('--' + n); return i >= 0 && args[i + 1] && !args[i + 1].startsWith('--') ? args[i + 1] : d; };

  if (flag('emit-cs')) {
    const out = val('out', path.join(__dirname, '..', 'Assets', 'Rezonance', 'Runtime', 'Core', 'VNChoiceSemantics.cs'));
    const text = emitCs();
    if (flag('stdout')) process.stdout.write(text);
    else { fs.writeFileSync(out, text, 'utf8'); console.log('записано: ' + out + ' (' + text.split('\n').length + ' строк)'); }
    process.exit(0);
  }

  if (flag('check-cs')) {
    const out = val('out', path.join(__dirname, '..', 'Assets', 'Rezonance', 'Runtime', 'Core', 'VNChoiceSemantics.cs'));
    const want = emitCs();
    let have = '';
    try { have = fs.readFileSync(out, 'utf8'); } catch (e) { have = ''; }
    if (have === want) { console.log('VNChoiceSemantics.cs совпадает со словарём скрипта.'); process.exit(0); }
    console.log('РАСХОЖДЕНИЕ: ' + out + ' старше словаря - перегенерируй --emit-cs');
    if (have.length === 0) console.log('  файла нет на диске');
    else console.log('  строк на диске ' + have.split('\n').length + ', генератор печатает ' + want.split('\n').length);
    process.exit(1);
  }

  if (flag('selftest')) {
    const checks = [
      ['маркер (продолжить) срезан', splitMarker('Идти в восточный сектор. (продолжить)').label === 'Идти в восточный сектор.'],
      ['вопрос = return', resolveFlow('return', 'Что вы мне ввели?') === 'return'],
      ['опционально = return', resolveFlow('return', 'Забрать сканер.') === 'return'],
      ['продолжить сильнее вопроса', resolveFlow('advance', 'Victis. Это что-то тебе говорит?') === 'advance'],
      ['правило без маркера', resolveFlow('', 'Что вы мне ввели?') === 'return' && resolveFlow('', 'Идти дальше.') === 'advance'],
      // четыре ступени закона: скобка автора > флаг v1 > правило вопроса > молчание (advance)
      ['флаг v1 сильнее правила', resolveFlowWith('', 'Идти дальше.', true, true) === 'return'],
      ['скобка сильнее флага v1', resolveFlowWith('advance', 'Уйти?', true, true) === 'advance'],
      ['правило выключено - вопрос шагает', resolveFlowWith('', 'Кто вы?', false, false) === 'advance'],
      ['выключенное правило не плодит возврат', resolveFlowWith('', '', false, false) === 'advance'],
      ['неизвестное слово вне словаря не срезается', splitMarker('Сесть. (подождать)').label === 'Сесть. (подождать)' && splitMarker('Сесть. (подождать)').unknown === 'подождать'],
      ['скобка- remarka не кандидат', splitMarker('Сесть рядом (если Глория жива)').unknown === '' && splitMarker('Сесть рядом (если Глория жива)').label === 'Сесть рядом (если Глория жива)'],
      ['тон вопроса = speech', classifyTone('Почему у тебя кровь?').badge === 'speech'],
      ['приказ-вопрос не speech', classifyTone('Молчи, я сказал?').badge === 'fist'],
      ['руки = hand', classifyTone('Забрать сканер.').badge === 'hand'],
      ['сердце = heart', classifyTone('Подать руку.').badge === 'heart'],
      ['dot для того, что не читается', classifyTone('Лесенка у стены').badge === 'dot'],
      ['пустой flow = legacy-буль', cornerOf('', true) === 'return' && cornerOf('back', false) === 'back' && cornerOf('', false) === ''],
      ['генерируемый C# — чистый ASCII', (() => {
        const cs = emitCs();
        for (const ch of cs) if (ch.codePointAt(0) > 126) return 'символ ' + ch.codePointAt(0).toString(16);
        return true;
      })() === true],
      ['C# повторяет срез маркера', (() => {
        const cs = emitCs();
        return cs.includes('public static bool IsMarkerWord(string word)') && cs.includes('unknownWord = inner;');
      })()],
      ['C# несёт словарь маркеров для сообщений', emitCs().includes('public const string MarkerWordsHint = ')],
      ['C# несёт закон приоритета целиком', (() => {
        const cs = emitCs();
        return cs.includes('public static string ResolveFlowWith(string markerId, string label, bool legacyReturns,') &&
               cs.includes('if (legacyReturns) return "return";') &&
               cs.includes('if (!questionRule) return "advance";');
      })()],
      ['C# несёт все строки таблиц', (() => {
        const cs = emitCs();
        return (cs.match(/new string\[\] \{/g) || []).length === INTENT_RULES.length + BADGES.length + MARKERS.length;
      })()],
      // отрицательная половина: то, на чём разметка ломается чаще всего
      ['(назад) читается и ведёт в back', (() => {
        const c = splitMarker('Назад (назад)');
        return c.marker === 'back' && c.label === 'Назад' && flowOfMarker('back') === 'back' && cornerOf('back', false) === 'back';
      })()],
      ['шаг вперёд не носит угла', cornerOf('advance', false) === '' && cornerOf('advance', true) === ''],
      ['записанный flow сильнее legacy-флага', flowOrDefault('submenu', true) === 'submenu' && flowOrDefault('advance', true) === 'advance'],
      ['регистр и пробелы скобку не прячут', splitMarker('Сесть. (Продолжить)').marker === 'advance' &&
        splitMarker('Что это? ( ВОПРОС )').marker === 'return'],
      ['слово не из словаря не становится потоком', markerIdOfWord('подождать') === '' && flowOfMarker('') === '' &&
        resolveFlow('', 'Подождать у стены.') === 'advance'],
      ['пустая метка не вопрос', looksLikeQuestion('') === false && looksLikeQuestion('   ') === false &&
        resolveFlow('', '').length > 0],
      ['словарь замкнут: каждый маркер имеет поток и угол', (() => {
        for (const [id] of MARKERS) if (!FLOWS[id] || cornerOf(id, false) !== FLOWS[id].corner) return false;
        return MARKERS.length === Object.keys(FLOWS).length;
      })()],
      ['значков ровно на один больше, чем намерений (dot - запасной)', TONE_KEYS.length === BADGES.length + 1 &&
        TONE_KEYS[TONE_KEYS.length - 1] === FALLBACK_BADGE && CORNER_KEYS.length === 3],
      ['C# несёт оба рисуемых словаря', (() => {
        const cs = emitCs();
        return cs.includes('ToneBadges') && cs.includes('CornerMarks') &&
          TONE_KEYS.every((k) => cs.includes('"' + k + '"')) && CORNER_KEYS.every((k) => cs.includes('"' + k + '"'));
      })()]
    ];
    let bad = 0;
    for (const [name, ok] of checks) { if (!ok) { console.log('ПРОВАЛ: ' + name); bad++; } }
    console.log('vn_choice_semantics: проверок ' + checks.length + ', провалов ' + bad);
    process.exit(bad ? 1 : 0);
  }

  console.log('употребление: node Tools/vn_choice_semantics.cjs --emit-cs [--out f|--stdout] | --selftest | --vocab | (без флага - словарь)');
  console.log(JSON.stringify(vocabulary(), null, 1));
}

module.exports = {
  INTENT_RULES, BADGES, MARKERS, FLOWS, QUESTION_EXEMPT, QUESTION_WORDS, FALLBACK_BADGE,
  TONE_KEYS, CORNER_KEYS,
  intentsFor, badgeFor, badgeForOption, badgeSecondary, classifyTone,
  splitMarker, markerIdOfWord, flowOfMarker, looksLikeQuestion, resolveFlow, resolveFlowWith,
  flowOrDefault, cornerOf,
  vocabulary, emitCs
};
