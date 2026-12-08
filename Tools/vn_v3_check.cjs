// RESONANCE — read-only validation of the canonical ScenarioConverter V3 contract.
// Run: node Tools/vn_v3_check.cjs
'use strict';

const fs = require('fs');
const P = require('./paths.cjs');

const errors = [];
const warnings = [];
const scenarioPath = P.VN_SCENARIO_JSON;
const registryPath = P.VN_REGISTRY_JSON;

function fail(message) { errors.push(message); }
function warn(message) { warnings.push(message); }
function readJson(file, label) {
  if (!fs.existsSync(file)) { fail(label + ' не найден: ' + file); return null; }
  try { return JSON.parse(fs.readFileSync(file, 'utf8')); }
  catch (error) { fail(label + ' содержит некорректный JSON: ' + error.message); return null; }
}
function hasOwn(object, key) { return object && Object.prototype.hasOwnProperty.call(object, key); }

const scenario = readJson(scenarioPath, 'V3 scenario');
const registry = readJson(registryPath, 'V3 resource registry');

if (scenario) {
  if (scenario.schema_version !== '1.2.0') fail('ожидался V3 schema_version 1.2.0, получено: ' + scenario.schema_version);
  if (scenario.converter_version !== '1.2.0') warn('converter_version отличается от 1.2.0: ' + scenario.converter_version);
  for (const key of ['source', 'profile', 'statistics', 'audio_events', 'content']) {
    if (!hasOwn(scenario, key)) fail('в V3 scenario отсутствует обязательное поле: ' + key);
  }
  if (!scenario.source || !scenario.source.file_name || !/ACT1_Demo_V3/i.test(scenario.source.file_name))
    warn('source.file_name не похож на ACT1_Demo_V3.md: ' + (scenario.source && scenario.source.file_name));
  if (!scenario.source || !/^[a-f0-9]{64}$/i.test(scenario.source.sha256 || ''))
    fail('source.sha256 отсутствует или имеет неверный формат');
  if (!Array.isArray(scenario.content)) fail('V3 content должен быть массивом');
  if (!Array.isArray(scenario.audio_events)) fail('V3 audio_events должен быть массивом');
  if (scenario.statistics && scenario.statistics.top_level_nodes !== scenario.content.length)
    fail('statistics.top_level_nodes не совпадает с content.length');
}

const nodeTypes = new Map();
const referencedResources = new Set();
function walk(value, location) {
  if (Array.isArray(value)) { value.forEach((item, index) => walk(item, location + '[' + index + ']')); return; }
  if (!value || typeof value !== 'object') return;
  if (typeof value.type === 'string') nodeTypes.set(value.type, (nodeTypes.get(value.type) || 0) + 1);
  for (const [key, child] of Object.entries(value)) {
    if (typeof child === 'string' && /resource.?id$/i.test(key)) referencedResources.add(child);
    if (child && typeof child === 'object') walk(child, location + '.' + key);
  }
}
if (scenario && Array.isArray(scenario.content)) walk(scenario.content, 'content');

if (registry) {
  if (registry.registry_version !== '1.2.0') warn('registry_version отличается от 1.2.0: ' + registry.registry_version);
  for (const key of ['source_file', 'source_sha256', 'resources', 'orphaned_resources'])
    if (!hasOwn(registry, key)) fail('в V3 registry отсутствует обязательное поле: ' + key);
  if (scenario && registry.source_sha256 !== scenario.source.sha256)
    fail('source_sha256 scenario и registry не совпадают');
  if (!Array.isArray(registry.resources)) fail('registry.resources должен быть массивом');
  else {
    const ids = new Set();
    for (const [index, resource] of registry.resources.entries()) {
      if (!resource || typeof resource.resource_id !== 'string' || !resource.resource_id)
        fail('registry.resources[' + index + '] не имеет resource_id');
      else if (ids.has(resource.resource_id)) fail('дублирующийся resource_id: ' + resource.resource_id);
      else ids.add(resource.resource_id);
    }
    for (const id of referencedResources) if (!ids.has(id)) fail('ресурс из V3 scenario отсутствует в registry: ' + id);
  }
}

const nodeCount = [...nodeTypes.values()].reduce((sum, value) => sum + value, 0);
if (scenario && scenario.statistics && scenario.statistics.nodes !== nodeCount)
  warn('statistics.nodes=' + scenario.statistics.nodes + '; typed nodes in JSON=' + nodeCount +
    ' (nested V3 metadata objects are intentionally not counted by the converter statistic)');

console.log('V3 scenario: ' + scenarioPath);
console.log('V3 registry: ' + registryPath);
console.log('schema: ' + (scenario && scenario.schema_version));
console.log('top-level nodes: ' + (scenario && scenario.content ? scenario.content.length : 0));
console.log('recursive nodes: ' + nodeCount);
console.log('resource references: ' + referencedResources.size);
console.log('node types: ' + [...nodeTypes.entries()].map(([key, value]) => key + '=' + value).join(', '));
for (const warning of warnings) console.log('WARNING: ' + warning);
for (const error of errors) console.log('ERROR: ' + error);
console.log(errors.length ? 'V3 CHECK FAIL' : 'V3 CHECK PASS' + (warnings.length ? ' WITH WARNINGS' : ''));
process.exitCode = errors.length ? 1 : 0;
