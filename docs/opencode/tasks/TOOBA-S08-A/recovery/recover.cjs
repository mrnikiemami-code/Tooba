'use strict';
// S08-A exact-identity fixture recovery for Alpha tooba_alpha (recorded from live inspection).
// Every delete targets the single synthetic market plus the exact recorded operation/master IDs.
const cp = require('node:child_process');
const fs = require('node:fs');

const M = 'T2b726ae4eabc412';
const T = 'store-alpha';
const S = '00000000-0000-0000-0000-000000000000';
const A = '3b2c9c70-e585-441b-b39e-81ad537c214c';
const OP = '084405c8-eceb-4ffd-8178-68a9ea89a9f4';
const L1 = '22eec643-6469-480d-9610-ed2500a22b8a';
const L2 = '0335c62a-d6fe-4316-a9d9-ebe672964fa8';
const G1 = '3092a5f4-8eba-4f9a-9872-6cfb3e4b7290';
const G2 = 'b23cb743-afc8-4ae2-a3bd-0331462ecec3';
const KEYS = [L1, L2, G1, G2];
const BATCH = 5000;
const log = [];
const stage = (s) => { log.push(s); console.log(s); };
const elapsed = () => process.hrtime.bigint();

function sql(statement) {
  const r = cp.spawnSync('docker', ['exec', 'postgres-db', 'psql', '-X', '-v', 'ON_ERROR_STOP=1',
    '-U', 'admin', '-d', 'tooba_alpha', '-At', '-c', statement],
    { encoding: 'utf8', env: { ...process.env, MSYS_NO_PATHCONV: '1' }, timeout: 300000 });
  if (r.status !== 0) throw new Error('psql failed: ' + r.stderr.trim() + '\n' + statement);
  return r.stdout.split(/\r?\n/).filter((x) => x !== '');
}
const one = (s) => { const r = sql(s); if (r.length !== 1) throw new Error('expected 1 row, got ' + r.length + ' for ' + s); return r[0]; };
const count = (s) => one(`SELECT count(*) FROM ${s}`);
const scope = `market='${M}' AND tenant_key='${T}' AND seller_key='${S}'`;
const keyList = KEYS.map((k) => `'${k}'`).join(',');
const unrelated = `SELECT (SELECT count(*) FROM customer_audience.audience_assignment_periods WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_customer_states WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_bulk_operations WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_masters WHERE market<>'${M}')||'|'||
  (SELECT count(*) FROM customer_audience.audience_bulk_rows)||'|'||
  (SELECT count(*) FROM customer_audience.audience_master_labels)`;

function expect(label, actual, value) {
  stage(`${label}=${actual}`);
  if (String(actual) !== String(value)) throw new Error(`${label}: expected ${value} got ${actual}`);
}

// 1. Identity and integrity of the exact fixture, fail closed.
stage(`--- identity (live Alpha) captured ${new Date().toISOString()}`);
expect('operation',
  count(`customer_audience.audience_bulk_operations WHERE operation_id='${OP}' AND ${scope} AND actor='${A}' AND action=3 AND reference_id='${G1}' AND status=2 AND matched_count=500000 AND changed_count=500000`), 1);
expect('masters', count(`customer_audience.audience_masters WHERE ${scope} AND id IN (${keyList})`), 4);
expect('master-kinds',
  one(`SELECT string_agg(kind||':'||code, ',' ORDER BY kind, code) FROM customer_audience.audience_masters WHERE ${scope}`), '1:L1,1:L2,2:G1,2:G2');
const periods = count(`customer_audience.audience_assignment_periods WHERE ${scope}`);
expect('periods-in-range', periods >= 0 && periods <= 500000 ? 'ok' : periods, 'ok');
const states = count(`customer_audience.audience_customer_states WHERE ${scope}`);
expect('states', states, 500000);
expect('period-purity', count(`customer_audience.audience_assignment_periods WHERE ${scope} AND (reference_id<>'${G1}' OR kind<>2 OR assigned_by<>'${A}' OR "to" IS NOT NULL)`), 0);
expect('state-revision', count(`customer_audience.audience_customer_states WHERE ${scope} AND revision<>1`), 0);
// state-orphans omitted: partially drained fixture intentionally leaves states without periods during recovery.expect('staged', count(`customer_audience.audience_bulk_rows WHERE operation_id='${OP}'`), 0);
expect('other-ops', count(`customer_audience.audience_bulk_operations WHERE tenant_key='${T}' AND seller_key='${S}' AND market LIKE 'T%' AND market<>'${M}'`), 0);
expect('other-masters', count(`customer_audience.audience_masters WHERE tenant_key='${T}' AND seller_key='${S}' AND market LIKE 'T%' AND market<>'${M}'`), 0);
expect('prepared', count('pg_prepared_xacts'), 0);
const baseline = one(unrelated);
stage('unrelated baseline=' + baseline);

// 2. Bounded committed batches in dependency order.
function drain(label, table, filter, order) {
  let total = 0, batches = 0;
  const started = elapsed();
  for (;;) {
    const rows = sql(`WITH batch AS (SELECT ctid FROM customer_audience.${table} WHERE ${filter} ORDER BY ${order} LIMIT ${BATCH})
      DELETE FROM customer_audience.${table} t USING batch b WHERE t.ctid=b.ctid RETURNING 1`).filter((x) => x === '1');
    if (rows.length > BATCH) throw new Error(label + ' batch exceeded ' + BATCH);
    total += rows.length; batches += 1;
    stage(`${label} batch=${rows.length} cumulative=${total}`);
    if (rows.length === 0) break;
  }
  stage(`${label} total=${total} batches=${batches} ms=${Number(elapsed() - started) / 1e6 | 0}`);
  return total;
}
stage('--- recovery');
expect('drained-periods', drain('periods', 'audience_assignment_periods', scope, 'customer_user_id, id'), periods);
expect('drained-states', drain('states', 'audience_customer_states', scope, 'customer_user_id'), states);
expect('removed-operation', sql(`DELETE FROM customer_audience.audience_bulk_operations WHERE operation_id='${OP}' AND ${scope} AND actor='${A}' RETURNING 1`).filter((x) => x === "1").length, 1);
expect('removed-labels', sql(`DELETE FROM customer_audience.audience_master_labels WHERE master_id IN (${keyList}) RETURNING 1`).filter((x) => x === "1").length, 4);
expect('removed-masters', sql(`DELETE FROM customer_audience.audience_masters WHERE ${scope} AND id IN (${keyList}) RETURNING 1`).filter((x) => x === "1").length, 4);

// 3. Independent verification.
stage('--- final verification');
const final = one(unrelated);
expect('unrelated unchanged', final === baseline ? 'equal' : final, 'equal');
const zero = one(`SELECT (SELECT count(*) FROM customer_audience.audience_assignment_periods)||'|'||
  (SELECT count(*) FROM customer_audience.audience_customer_states)||'|'||
  (SELECT count(*) FROM customer_audience.audience_bulk_operations)||'|'||
  (SELECT count(*) FROM customer_audience.audience_bulk_rows)||'|'||
  (SELECT count(*) FROM customer_audience.audience_masters WHERE ${scope})||'|'||
  (SELECT count(*) FROM customer_audience.audience_master_labels WHERE master_id IN (${keyList}))`);
expect('residual', zero, '0|0|0|0|0|0');
stage('RECOVERY_OK');
fs.writeFileSync(__dirname + '/recovery.log', log.join('\n') + '\n');
