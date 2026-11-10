// Одноразовая сверка: сколько условных плавок в собранном акте и сколько из них с expr.
const fs = require('fs');
const d = 'e:/Study/Unity/Rezonance/Assets/Rezonance/Resources/Rezonance/data/acts/act1';
const files = fs.readdirSync(d).filter((f) => f.startsWith('scene-') && f.endsWith('.json'));
const raw = new Map();
let nodes = 0, emptyExpr = 0, emptyRaw = 0;
for (const f of files) {
  const j = JSON.parse(fs.readFileSync(d + '/' + f, 'utf8'));
  for (const b of j.branches || []) {
    for (const n of b.nodes || []) {
      if (!n.condition) continue;
      nodes++;
      const r = String(n.condition.raw || n.text || '').trim();
      if (!r) emptyRaw++; else raw.set(r, (raw.get(r) || 0) + 1);
      if (!String(n.condition.expr || '').trim()) emptyExpr++;
    }
  }
}
console.log('плавок всего:', nodes, '| без expr:', emptyExpr, '| уникальных текстов:', raw.size, '| без текста:', emptyRaw);
for (const [k, v] of [...raw.entries()].sort((a, b) => b[1] - a[1]).slice(0, 5)) {
  console.log(v + '× ' + k.slice(0, 70));
}
