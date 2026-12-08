'use strict';
// Verification-only pass after exact-identity recovery. Deletes are removed; every statement is read-only.
const cp = require('node:child_process');
const fs = require('node:fs');
const M = 'T2b726ae4eabc412', T = 'store-alpha', S = '00000000-0000-0000-0000-000000000000';
const A = '3b2c9c70-e585-441b-b39e-81ad537c214c', OP = '084405c8-eceb-4ffd-8178-68a9ea89a9f4';
const L1 = '22eec643-6469-480d-9610-ed2500a22b8a', L2 = '0335c62a-d6fe-4316-a9d9-ebe672964fa8';
const G1 = '3092a5f4-8eba-4f9a-9872-6cfb3e4b7290', G2 = 'b23cb743-afc8-4ae2-a3bd-0331462ecec3';
const KEYS = [L1, L2, G1, G2], scope = `market='${M}' AND tenant_key='${T}' AND seller_key='${S}'`;
const keyList = KEYS.map((k) => `'${k}'`).join(',');
const log = [];
const stage = (s) => { log.push(s); console.log(s); };
function sql(statement) {
  const r = cp.spawnSync('docker', ['exec', 'postgres-db', 'psql', '-X', '-v', 'ON_ERROR_STOP=1',
    '-U', 'admin', '-d', 'tooba_alpha', '-At', '-c', statement],
    { encoding: 'utf8', env: { ...process.env, MSYS_NO_PATHCONV: '1' }, timeout: 120000 });
  if (r.status !== 0) throw new Error('psql failed: ' + r.stderr.trim() + '\n' + statement);
  return r.stdout.split(/\r?\n/).filter((x) => x !== '');
}
const one = (s) => { const r = sql(s); if (r.length !== 1) throw new Error('expected 1 row, got ' + r.length + ' for ' + s); return r[0]; };
const count = (s) => one(`SELECT count(*) FROM ${s}`);
function expect(label, actual, value) {
  stage(`${label}=${actual}`);
  if (String(actual) !== String(value)) throw new Error(`${label}: expected ${value} got ${actual}`);
}
stage(`--- post-recovery verification (read-only) ${new Date().toISOString()}`);
for (const [k, id] of [['L1', L1], ['L2', L2], ['G1', G1], ['G2', G2]])
  expect(`master-${k}`, count(`customer_audience.audience_masters WHERE ${scope} AND id='${id}'`), 0);
expect('operation', count(`customer_audience.audience_bulk_operations WHERE operation_id='${OP}'`), 0);
expect('staged-rows', count(`customer_audience.audience_bulk_rows WHERE operation_id='${OP}'`), 0);
expect('market-periods', count(`customer_audience.audience_assignment_periods WHERE ${scope}`), 0);
expect('market-states', count(`customer_audience.audience_customer_states WHERE ${scope}`), 0);
expect('market-ops', count(`customer_audience.audience_bulk_operations WHERE ${scope}`), 0);
expect('market-masters', count(`customer_audience.audience_masters WHERE ${scope}`), 0);
expect('market-labels', count(`customer_audience.audience_master_labels WHERE master_id IN (${keyList})`), 0);
expect('other-market-prefix-ops', count(`customer_audience.audience_bulk_operations WHERE tenant_key='${T}' AND seller_key='${S}' AND market LIKE 'T%' AND market<>'${M}'`), 0);
expect('other-market-prefix-masters', count(`customer_audience.audience_masters WHERE tenant_key='${T}' AND seller_key='${S}' AND market LIKE 'T%' AND market<>'${M}'`), 0);
expect('prepared-transactions', count('pg_prepared_xacts'), 0);
// Unrelated preservation: everything outside the exact fixture identity must still exist as recorded before recovery.
const unrelated = one(`SELECT (SELECT count(*) FROM customer_audience.audience_assignment_periods WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_customer_states WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_bulk_operations WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_masters WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_bulk_rows)||'|'||
  (SELECT count(*) FROM customer_audience.audience_master_labels WHERE master_id NOT IN (${keyList}))`);
stage('unrelated current=' + unrelated);
stage('unrelated recorded-baseline=0|0|0|0|0|0 (baseline excluded the 4 fixture labels)');
expect('unrelated-preserved', unrelated, '0|0|0|0|0|0');
stage('RECOVERY_OK');
fs.writeFileSync(__dirname + '/verify.log', log.join('\n') + '\n');
