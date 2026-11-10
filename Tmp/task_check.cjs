// Сверка: словари из реестра против того, что написано в задании, и чужие символы в документах.
const fs = require('fs');
const act = JSON.parse(fs.readFileSync('Assets/Rezonance/Resources/Rezonance/data/acts/act1/act.json', 'utf8'));
const task = fs.readFileSync('Docs/ЗАДАЧА_SIDECAR_ACT1_V1.md', 'utf8');
const spec = fs.readFileSync('Docs/ACT_FORMAT_V2.md', 'utf8');
const groups = { loc: [], amb: [], mus: [], sfx: [] };
for (const l of act.locations) groups.loc.push(l.id);
for (const c of act.audioCues) (c.id.startsWith('amb_') ? groups.amb : c.id.startsWith('mus_') ? groups.mus : groups.sfx).push(c.id);
console.log('локаций', groups.loc.length, '| amb', groups.amb.length, '| mus', groups.mus.length, '| sfx', groups.sfx.length, '| всего куэ', groups.amb.length + groups.mus.length + groups.sfx.length, '| персонажей', act.characters.length);

// каждый ключ реестра обязан упоминаться в задании
const miss = [...groups.loc, ...groups.amb, ...groups.mus, ...groups.sfx, ...act.characters.map((c) => c.id)]
  .filter((k) => !task.includes(k));
console.log('ключей не в задании:', miss.length, miss.slice(0, 8).join(', '));

// скелет: то, что в сайдкаре, и то, что в задании
const stage = JSON.parse(fs.readFileSync('Assets/Rezonance/Data/act1.stage.json', 'utf8'));
console.log('skeleton из сайдкара в задании:', task.includes(stage.skeleton));

// чужие письменности + подозрительные символы
const OK = new Set(['«', '»', '—', '–', '…', '·', '→', '←', '↔', '∈', '−', '×', '№']);
for (const [name, s] of [['задание', task], ['спека', spec]]) {
  const bad = [...new Set([...s].filter((c) => c.charCodeAt(0) > 127 && !OK.has(c) && !(c >= 'Ѐ' && c <= 'ӿ') && c !== '\n'))];
  console.log(name + ': подозрительные символы:', bad.length ? bad.join('|') : 'нет');
}
