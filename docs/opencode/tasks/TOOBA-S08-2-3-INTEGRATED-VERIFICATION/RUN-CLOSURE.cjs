'use strict';
// Existing DEV only. No source changes, migration apply, service restart or new infrastructure.
const fs=require('node:fs'), path=require('node:path'), os=require('node:os'), crypto=require('node:crypto'), cp=require('node:child_process');
const frozen='6c4796618f4b95ac2c39b329245b7b000a5e9629';
const root=cp.execFileSync('git',['rev-parse','--show-toplevel'],{encoding:'utf8'}).trim(); process.chdir(root);
const dir='docs/opencode/tasks/TOOBA-S08-2-3-INTEGRATED-VERIFICATION/';
const head=cp.execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim();
const git=(...a)=>cp.execFileSync('git',a);
const sha=b=>crypto.createHash('sha256').update(b).digest('hex');
function hashFile(file){
 const hash=crypto.createHash('sha256'),fd=fs.openSync(file,'r'),buffer=Buffer.allocUnsafe(1024*1024);
 try{let n;while((n=fs.readSync(fd,buffer,0,buffer.length,null))>0)hash.update(buffer.subarray(0,n));return hash.digest('hex');}
 finally{fs.closeSync(fd);}
}
function requireThat(v,m){if(!v)throw Error(m);}
requireThat(process.argv[2]===head&&[3,4].includes(process.argv.length)&&(!process.argv[3]||process.argv[3]==='--focused'),'Expected exact issued HEAD and optional --focused');
const focused=process.argv[3]==='--focused';
requireThat(git('branch','--show-current').toString().trim()==='opencode/iso-agents-002','Wrong branch');
requireThat(!git('status','--porcelain','--untracked-files=no').toString().trim(),'Tracked changes exist');
git('merge-base','--is-ancestor',frozen,head);
const manifest=git('show',frozen+':'+dir+'INPUTS.sha256');
for(const line of manifest.toString().trim().split(/\r?\n/)){
 const [hash,file]=line.split(/\s+/); const original=git('show',frozen+':'+dir+file);
 requireThat(sha(original)===hash && sha(git('show',head+':'+dir+file))===hash,'Immutable Git input mismatch: '+file);
 requireThat(sha(Buffer.from(fs.readFileSync(dir+file,'utf8').replace(/\r\n/g,'\n')))===hash,'Working input mismatch: '+file);
}
requireThat(git('show',head+':'+dir+'INPUTS.sha256').equals(manifest),'Manifest changed');
const evidence=path.resolve(dir,'closure-runs',head);
requireThat(!fs.existsSync(evidence),'Evidence for this exact HEAD already exists; preserve it, no retry loop');
fs.mkdirSync(evidence,{recursive:true});
const run={head,frozen,mode:focused?'focused':'full',priorEvidence:'4dbe76f178f8b89507e3dfeeff85f1e4a974a641',started:new Date().toISOString(),commands:[],preflight:[],backups:[]};
const results=new Map();
const write=(f,v)=>fs.writeFileSync(path.join(evidence,f),JSON.stringify(v,null,2)+'\n');
const save=()=>write('RUN-SUMMARY.json',run);
function step(name,exe,args,env={},cwd=root,expected=0){
 const log=path.join(evidence,name+'.log'); const fd=fs.openSync(log,'w'); const start=Date.now();
 let r;
 try {r=cp.spawnSync(exe,args,{cwd,env:{...process.env,...env},stdio:['ignore',fd,fd],windowsHide:true,timeout:25*60*1000});}
 finally{fs.closeSync(fd);}
 const row={name,exit:r.status,signal:r.signal,error:r.error?.code??null,expected,ms:Date.now()-start,log:path.basename(log),ok:r.status===expected&&!r.error};
 run.commands.push(row);results.set(name,row.ok);save();console.log(name+': '+(row.ok?'OK':'FAILED')+' ('+row.ms+'ms)');return row.ok;
}
const readJson=p=>JSON.parse(fs.readFileSync(p,'utf8').replace(/^\uFEFF/,''));
const cfg=readJson('docs/opencode/test-infra/DEV-TEST-ENV.json');
const dev=readJson('src/backend/Host/Tooba.Host/appsettings.Development.json').Tooba;
const tenant=dev.SingleStore.Tenants.find(t=>t.TenantId==='store-alpha');
const dbs=[{name:cfg.db.database,ref:tenant.ConnectionReference,edition:'SingleStore',tenant:tenant.TenantId,prefix:'ALPHA'},{name:'tooba_marketplace',ref:dev.Marketplace.ConnectionReference,edition:'Marketplace',prefix:'MARKETPLACE'}];
const common={ASPNETCORE_ENVIRONMENT:'Development',TOOBA_SKIP_DEVELOPMENT_BOOTSTRAP:'1',TOOBA_DUAL_EDITION_SWITCH:'0',TOOBA_CUSTOMER_PROVIDER_OPT_IN:'',TOOBA_S08_HTTP_OPT_IN:''};
function pg(db,sql){return cp.execFileSync('docker',['exec',cfg.db.container,'psql','-X','-v','ON_ERROR_STOP=1','-U',cfg.db.user,'-d',db,'-At','-c',sql],{encoding:'utf8',timeout:30000}).replace(/\r\n/g,'\n').trim();}
function connection(db){
 const raw=process.env['TOOBA_S06_AUTH_'+db.prefix+'_CONNECTION']||process.env['Tooba__PostgreSQL__ConnectionReferences__'+db.ref]||dev.PostgreSQL.ConnectionReferences[db.ref];
 requireThat(typeof raw==='string'&&raw.length>0,'Missing existing connection reference '+db.ref);
 const read=k=>new RegExp('(?:^|;)\\s*'+k+'\\s*=\\s*([^;]+)','i').exec(raw)?.[1].trim();
 const host=read('(?:Host|Server)'),port=read('Port')||String(cfg.db.port),name=read('(?:Database|Initial Catalog)');
 requireThat(['localhost','127.0.0.1','::1'].includes(host)&&port===String(cfg.db.port)&&name===db.name,'Connection target mismatch '+db.name);
 return {raw,host,port};
}
const projects={audience:'src/backend/Modules/CustomerAudience/Tooba.CustomerAudience.Tests/Tooba.CustomerAudience.Tests.csproj',host:'src/backend/Host/Tooba.Host.Tests/Tooba.Host.Tests.csproj',runner:'src/backend/Host/Tooba.MigrationRunner/Tooba.MigrationRunner.csproj',order:'src/backend/Modules/Order/Tooba.Order.Tests/Tooba.Order.Tests.csproj',promotion:'src/backend/Modules/Promotion/Tooba.Promotion.Tests/Tooba.Promotion.Tests.csproj',blocks:'src/backend/BuildingBlocks/Tooba.BuildingBlocks.Tests/Tooba.BuildingBlocks.Tests.csproj'};
function test(name,project,filter,env={}){
 if(!results.get('build-'+project))return false;
 const ok=step(name,'dotnet',['test',projects[project],'--no-build','--no-restore','--logger','trx;LogFileName='+name+'.trx','--results-directory',evidence,...(filter?['--filter',filter]:[])],{...common,...env});
 const file=path.join(evidence,name+'.trx');
 const xml=fs.existsSync(file)?fs.readFileSync(file,'utf8'):'';
 const rows=[...xml.matchAll(/<UnitTestResult\b[^>]*>/g)].map(m=>m[0]);
 const passed=rows.filter(x=>/outcome="Passed"/.test(x)).length;
 const failed=rows.filter(x=>/outcome="Failed"/.test(x)).length;
 // Opted-in provider and private HTTP suites must not silently skip cases.
 const strict=name.startsWith('provider-')||name==='private-http';
 const verified=ok&&passed>0&&failed===0&&(!strict||rows.length===passed);
 run.commands[run.commands.length-1].testResults={passed,failed,other:rows.length-passed-failed,verified};
 results.set(name,verified);save();return verified;
}
async function publicInventory(phase){
 const probes=[];
 for(const [base,url,method,expect] of [[cfg.backend.base,cfg.backend.health,'GET',200],[cfg.frontend.base,cfg.frontend.readyPath,'GET',200],[cfg.backend.base,'/v1/admin/customer-audience/references/CustomerGroup','GET',404],[cfg.backend.base,'/v1/seller/customer-audience/references/CustomerGroup','GET',404],[cfg.backend.base,'/v1/admin/customer-audience/assignments/bulk/preview','POST',404]]){
  const started=Date.now();
  try{const r=await fetch(base+url,{method,redirect:'manual',signal:AbortSignal.timeout(10000),headers:{'Connection':'close',...(method==='POST'?{'Content-Type':'application/json'}:{})},...(method==='POST'?{body:'{}'}:{})});const status=r.status;await r.arrayBuffer();probes.push({url,method,status,expect,ok:status===expect,ms:Date.now()-started});}
  catch(e){probes.push({url,method,expect,ok:false,error:e.name,message:e.message,causeCode:e.cause?.code??null,ms:Date.now()-started});}
 }
 write('PUBLIC-'+phase.toUpperCase()+'.json',probes);const ok=probes.every(x=>x.ok);results.set('public-'+phase,ok);
 results.set('public',results.get('public-before')===true&&results.get('public-after')===true);return ok;
}
// The CLI plan can exit 0 even with pending migrations. Require the structured
// per-module records, the exact target, and zero pending for both read-only commands.
function migrationProof(name,d,command){
 const rows=fs.readFileSync(path.join(evidence,name+'.log'),'utf8').split(/\r?\n/).flatMap(line=>{try{const x=JSON.parse(line.replace(/^\uFEFF/,''));return x.State?.Module&&x.State?.Command===command?[x.State]:[];}catch{return [];}});
 const modules=new Set(rows.map(x=>x.Module));
 const ok=rows.length===34&&modules.size===34&&rows.every(x=>x.Database===d.name&&x.Edition===d.edition&&x.ConnectionReference===d.ref&&(x.TenantId??'')===(d.tenant??'')&&x.PendingCount===0&&x.Result==='ok')&&rows.some(x=>x.Module==='CustomerAudience'&&x.Schema==='customer_audience'&&x.CurrentMigration==='20261208080101_AddAudienceBulkOperations');
 run.preflight.push({db:d.name,command,moduleCount:rows.length,pendingModules:rows.filter(x=>x.PendingCount!==0).map(x=>x.Module),verified:ok});
 results.set(name,results.get(name)===true&&ok);save();return results.get(name);
}
async function main(){
 let safe=await publicInventory('before');let id;
 try{
  requireThat(cfg.db.database==='tooba_alpha'&&tenant.TenantId==='store-alpha','Unexpected existing DEV tenant');
  for(const d of dbs){try{d.connection=connection(d);const actual=pg(d.name,'SELECT current_database() || chr(124) || system_identifier::text FROM pg_control_system()');
   requireThat(actual===d.name+'|7644592530349551654','DEV system identity changed: '+d.name);id=actual.split('|')[1];
   const inventory=pg(d.name,"SELECT table_name FROM information_schema.tables WHERE table_schema='customer_audience' AND table_type='BASE TABLE' AND table_name<>'__ef_migrations_history' ORDER BY table_name");
   const expected=['audience_assignment_periods','audience_bulk_operations','audience_bulk_rows','audience_customer_states','audience_master_labels','audience_masters'];
   requireThat(inventory.split('\n').join('|')===expected.join('|'),'Unexpected owned table catalog '+d.name);
   const historyColumns=pg(d.name,"SELECT column_name FROM information_schema.columns WHERE table_schema='customer_audience' AND table_name='__ef_migrations_history' ORDER BY column_name");
   requireThat(historyColumns==='migration_id\nproduct_version','Unexpected migration history columns '+d.name+': '+historyColumns);
   const history=pg(d.name,'SELECT migration_id FROM customer_audience.__ef_migrations_history ORDER BY migration_id');
   requireThat(history.split('\n').join('|')==='20261208070532_InitialCustomerAudience|20261208080101_AddAudienceBulkOperations','Unexpected migration history '+d.name);
   const privilege=pg(d.name,"SELECT has_database_privilege(current_user,current_database(),'TEMP')");
   requireThat(privilege==='t','Temporary workspace privilege missing '+d.name);
   // Permanent worker is disabled; refuse any unrelated prepared/expired staged work before tests.
   const due=pg(d.name,"SELECT count(*) FROM customer_audience.audience_bulk_operations o WHERE (o.status=1 AND o.expires_at<=timestamptz '2026-12-08 02:00:00+00') OR (o.status=4 AND EXISTS (SELECT 1 FROM customer_audience.audience_bulk_rows r WHERE r.operation_id=o.operation_id))");
   requireThat(due==='0','Unrelated due/residual operations exist; provider writes refused '+d.name);
   fs.writeFileSync(path.join(evidence,d.name+'-catalog.txt'),inventory+'\n'+history+'\n');
   run.preflight.push({db:d.name,systemId:id,host:d.connection.host,port:d.connection.port,catalog:inventory.split('\n'),history:history.split('\n'),historyColumns:historyColumns.split('\n'),temporaryWorkspaceAllowed:true,unrelatedDue:0});
  }catch(e){safe=false;run.preflight.push({db:d.name,blocked:e.message});}}
  requireThat(run.preflight.filter(x=>x.history?.length===2).length===dbs.length,'Both DEV database catalog/history checks must pass');
 }catch(e){safe=false;run.preflight.push({blocked:e.message});}save();
 for(const [key,p] of Object.entries(projects))if(!focused||['audience','host','runner','order','blocks'].includes(key))step('build-'+key,'dotnet',['build',p,'--nologo'],common);
 test('audience-offline','audience','Evidence!=CustomerAudiencePostgres');
 // Fresh focused Order and BuildingBlocks evidence was missing or incomplete. No broad Order suite.
 test('order-focused','order','FullyQualifiedName~AdminCustomerMatchingQueryPolicyTests|FullyQualifiedName~AdminCustomerSelectionScopeTests|FullyQualifiedName~AdminCustomerSelectionSourceGuardTests');
 test('buildingblocks','blocks',null);
 if(!focused)test('promotion','promotion',null);
 test('host-guards','host','FullyQualifiedName~HostCompositionAmcGuardTests|FullyQualifiedName~HostRootFinalCertGuardTests|FullyQualifiedName~HostFolderStructureTests|FullyQualifiedName~HostAuthorizationEvacuationGuardTests|FullyQualifiedName~HostRootGlobalBoundariesGuardTests|FullyQualifiedName~ErrorCatalogUniqueCodeGuardTests|FullyQualifiedName~HostLocalizationAmcGuardTests|FullyQualifiedName~HostModuleEndpointOwnershipTests');
 const npm=process.platform==='win32'?'cmd.exe':'npm';
 for(const s of (focused?['test:i18n']:['test:customer-targeting','test:customer-selection-s07','test:grid','test:i18n','test:architecture','typecheck'])){
  step('fe-'+s.replace(':','-'),npm,process.platform==='win32'?['/d','/s','/c','npm run '+s]:['run',s],{},path.join(root,'src/frontend'));
 }
 step('acceptance-self-test',process.execPath,['docs/opencode/test-infra/acceptance-gate.cjs','--self-test']);
 step('architect-self-test',process.execPath,['docs/opencode/test-infra/architect-review-gate.cjs','--self-test']);
 fs.writeFileSync(path.join(evidence,'ORDER-BASELINE-DIFF.txt'),git('diff','--name-only',frozen,head,'--','src/backend/Modules/Order','src/backend/BuildingBlocks').toString());
 safe=safe&&['build-audience','build-host','build-runner','audience-offline','host-guards'].every(n=>results.get(n)===true);
 if(safe){
  for(const d of dbs){
   const env={...common,Tooba__Edition:d.edition,TOOBA_DUAL_EDITION_SWITCH:'1',TOOBA_DUAL_EDITION_PG_SYSTEM_ID:id,['Tooba__PostgreSQL__ConnectionReferences__'+d.ref]:d.connection.raw};
   const args=d.tenant?['--tenant',d.tenant]:[];
   const status=step('status-'+d.name,'dotnet',['run','--project',projects.runner,'--no-build','--','status',...args],env);
   const plan=step('plan-'+d.name,'dotnet',['run','--project',projects.runner,'--no-build','--','plan',...args],env);
   const statusProof=migrationProof('status-'+d.name,d,'Status');
   const planProof=migrationProof('plan-'+d.name,d,'Plan');
   safe=safe&&status&&plan&&statusProof&&planProof;
   if(d.tenant){const refused=step('unknown-tenant-refusal','dotnet',['run','--project',projects.runner,'--no-build','--','status','--tenant','s08-unknown-refusal'],env,root,3);const refusalProof=refused&&fs.readFileSync(path.join(evidence,'unknown-tenant-refusal.log'),'utf8').includes("Unknown tenant 's08-unknown-refusal'.");results.set('unknown-tenant-refusal',refusalProof);safe=safe&&refusalProof;}
  }
 }else safe=false;
 if(safe){
  // Use existing container and local temporary files only. Never restore or apply a migration.
  for(const d of dbs){
   const remote='/tmp/tooba-s08-'+head.slice(0,12)+'-'+d.name+'.dump';
   const local=path.join(os.tmpdir(),'tooba-s08-'+head.slice(0,12)+'-'+d.name+'.dump');
   const dump=step('backup-'+d.name,'docker',['exec',cfg.db.container,'pg_dump','-U',cfg.db.user,'-Fc','-f',remote,d.name]);
   const check=dump&&step('backup-list-'+d.name,'docker',['exec',cfg.db.container,'pg_restore','-l',remote]);
   const copy=check&&step('backup-copy-'+d.name,'docker',['cp',cfg.db.container+':'+remote,local]);
   if(copy){run.backups.push({db:d.name,local,sha256:hashFile(local),bytes:fs.statSync(local).size});step('backup-temp-clean-'+d.name,'docker',['exec',cfg.db.container,'rm','-f',remote]);}
   safe=safe&&!!copy;save();
  }
 }
 if(safe){
  for(const d of dbs)test('provider-'+d.name,'audience','Evidence=CustomerAudiencePostgres',{TOOBA_CUSTOMER_PROVIDER_OPT_IN:'CONFIRMED_DEV',TOOBA_CUSTOMER_PROVIDER_CONNECTION:d.connection.raw,TOOBA_CUSTOMER_PROVIDER_DB:d.name,TOOBA_CUSTOMER_PROVIDER_HOST:d.connection.host,TOOBA_CUSTOMER_PROVIDER_PORT:d.connection.port,TOOBA_S08_PG_SYSTEM_ID:id});
  test('private-http','host','FullyQualifiedName~CustomerAudiencePrivateHttpTests',{TOOBA_S08_HTTP_OPT_IN:'CONFIRMED_DEV',TOOBA_S06_AUTH_ALPHA_CONNECTION:dbs[0].connection.raw,TOOBA_S06_AUTH_MARKETPLACE_CONNECTION:dbs[1].connection.raw,TOOBA_S06_AUTH_PG_PORT:String(cfg.db.port),TOOBA_S06_AUTH_PG_SYSTEM_ID:id,TOOBA_S08_HTTP_MARKET:tenant.DefaultMarketReference});
 }else run.preflight.push({blocked:'Provider/HTTP writes refused: existing DEV identity, public inventory, migration status/plan or backup failed.'});
 run.writePreflightPassed=safe;save();
}
function trx(file,method,min=1){
 const p=path.join(evidence,file+'.trx');if(!fs.existsSync(p))return 'NOT_RUN';
 const xml=fs.readFileSync(p,'utf8');const rows=[...xml.matchAll(/<UnitTestResult\b[^>]*>/g)].map(m=>m[0]).filter(s=>s.includes(method));
 if(rows.some(s=>/outcome="Failed"/.test(s)))return 'FAIL';
 return rows.length>=min&&rows.every(s=>/outcome="Passed"/.test(s))?'PASS':'NOT_RUN';
}
const methods={scale15k:['Stage_confirm_and_replay_15000'],scale500k:['Stage_confirm_and_replay_500000'],uuid:['Stage_confirm_and_replay_15000','Stage_confirm_and_replay_500000'], 'stage-rollback':['Prepare_rolls_back_header_and_first_batch_on_population_divergence_or_cancellation'],equivalence:['Four_actions_match_explicit_domain_path_and_preserve_history'],stale:['Stale_last_revision_rejects_entire_confirmation_and_preserves_stage'],population:['Commit_rejects_equal_count_population_replacement_and_changed_target'],target:['Commit_rejects_equal_count_population_replacement_and_changed_target'],interruption:['Cancellation_after_first_real_write_rolls_back_entire_confirmation','Deadline_crossing_after_first_write_races_expiry_without_partial_commit'],retry:['Stage_confirm_and_replay_15000','Cancel_replay_and_expiry_cleanup_preserve_other_scope_and_receipt','Same_key_changed_intent_or_actor_cannot_replay_terminal_receipt'],'changed-intent':['Same_key_changed_intent_or_actor_cannot_replay_terminal_receipt'],races:['Concurrent_confirmation_and_cancellation_have_one_terminal_outcome','Same_key_confirm_race_replays_one_receipt_and_one_history'],'different-key':['Different_keys_cannot_repeat_membership_mutation_and_fresh_preview_is_noop'],expiry:['Cancel_replay_and_expiry_cleanup_preserve_other_scope_and_receipt'],'expiry-race':['Deadline_crossing_after_first_write_races_expiry_without_partial_commit'],worker:['Actual_scoped_worker_cleans_15000_rows','Actual_scoped_worker_cleans_500000_rows','Worker_drains_only_owned_tenant_in_bounded_passes'],'scale-cleanup':['Actual_scoped_worker_cleans_15000_rows','Actual_scoped_worker_cleans_500000_rows','Scale_cleanup_drains_15000_and_500000_with_measured_rounds']};
function combine(a){return a.includes('FAIL')?'FAIL':a.length&&a.every(x=>x==='PASS')?'PASS':'NOT_RUN';}
function cmds(names){return combine(names.map(n=>results.has(n)?results.get(n)?'PASS':'FAIL':'NOT_RUN'));}
function finish(){
 const ledger=readJson(dir+'ACCEPTANCE-MATRIX.json').map(row=>{
  const id=row.testId.replace('S083-T-','');let status='NOT_RUN',notes='Architect must independently validate all original assertions; this is a mechanical execution ledger.';
  if(methods[id])status=combine(dbs.flatMap(d=>methods[id].map(m=>trx('provider-'+d.name,m))));
  else if(['authority','denial','member-read','member-read-denied'].includes(id))status=trx('private-http','Real_module_routes_enforce_owner_grants_and_read_exact_members',2);
  else if(id==='build')status=cmds(['build-audience','build-host','build-runner','audience-offline','host-guards']);
  else if(id==='migration'){status=combine([cmds(dbs.flatMap(d=>['status-'+d.name,'plan-'+d.name,'backup-copy-'+d.name])),...['Initial_migration_is_discoverable_and_frozen_snapshot_matches_actual_design_model','Bulk_migration_is_additive_private_and_preserves_terminal_identity','Initial_idempotent_script_has_module_local_history_and_migration_identity'].map(m=>trx('audience-offline',m))]);if(status==='PASS'){notes='Exact six-table catalog and both applied histories verified in preflight; prior apply evidence retained; no migration reapplied.';if(run.preflight.filter(x=>x.history?.length===2).length!==2)status='NOT_RUN';}}
  else if(id==='migration-refusal')status=cmds(['unknown-tenant-refusal']);
  else if(id==='disabled')status=cmds(['public']);
  else if(id==='regression'&&focused){const fresh=cmds(['order-focused','buildingblocks','fe-test-i18n']);status=fresh==='FAIL'?'FAIL':'NOT_RUN';notes='Focused Order, BuildingBlocks and locale rerun; prior unchanged Promotion/grid/customer-targeting and architecture debt evidence requires independent reconciliation.';}
  else if(id==='regression')status=cmds(['order-focused','promotion','buildingblocks','fe-test-customer-targeting','fe-test-customer-selection-s07','fe-test-grid','fe-test-architecture','fe-typecheck']);
  else if(id==='worker-disabled')status=combine([trx('audience-offline','Maintenance_registration_is_explicit_and_disabled_by_default'),trx('audience-offline','Worker_scope_is_bound_to_active_tenant_and_connection'),trx('audience-offline','Marketplace_requires_no_tenant_and_a_resolved_connection'),...dbs.map(d=>trx('provider-'+d.name,'Actual_scoped_worker_cleans_15000_rows'))]);
  else if(id==='fairness'){status=combine(dbs.flatMap(d=>['Actual_scoped_worker_cleans_15000_rows','Actual_scoped_worker_cleans_500000_rows','Worker_fairness_idle_delay_and_failure_isolation'].map(m=>trx('provider-'+d.name,m))));notes='Real worker tests assert measured saturated vs idle cycle delays, isolation and exact bounded progress.';}
  else if(id==='locale'){status=combine([trx('private-http','Real_module_routes_enforce_owner_grants_and_read_exact_members',2),trx('audience-offline','Every_owned_error_has_resources_and_neutral_fallback'),cmds(['fe-test-i18n',...(focused?[]:['fe-test-grid'])])]);notes='Registry cultures and fallback title asserted by private actual Host; central resource and frontend i18n tests executed.';}
  else if(id==='closure')notes='Pending independent architect review and evidence push; never self-approve.';
  return {testId:row.testId,status,notes};
 });
 write('CASE-LEDGER.json',ledger);run.finished=new Date().toISOString();run.counts=Object.fromEntries(['PASS','FAIL','NOT_RUN'].map(s=>[s,ledger.filter(r=>r.status===s).length]));save();
 const files=fs.readdirSync(evidence).filter(f=>f!=='EVIDENCE.sha256'&&fs.statSync(path.join(evidence,f)).isFile()).sort();
 fs.writeFileSync(path.join(evidence,'EVIDENCE.sha256'),files.map(f=>hashFile(path.join(evidence,f))+'  '+f).join('\n')+'\n');
 console.log(JSON.stringify(run.counts));console.log('STOP_FOR_ARCHITECT: evidence only, never acceptance.');
 const targeted=['build-audience','build-host','build-runner','audience-offline','host-guards','order-focused','buildingblocks','fe-test-i18n','acceptance-self-test','architect-self-test','unknown-tenant-refusal','public','private-http',...dbs.map(d=>'provider-'+d.name)];
 const providerMethods=Object.keys(methods);
 const required=[...providerMethods,'authority','denial','member-read','member-read-denied','worker-disabled','disabled','build','migration','migration-refusal','fairness','locale'];
 const requiredRows=ledger.filter(r=>required.includes(r.testId.replace('S083-T-','')));
 const matrixComplete=ledger.length===30&&new Set(ledger.map(r=>r.testId)).size===30&&required.every(id=>requiredRows.some(r=>r.testId==='S083-T-'+id));
 run.targetedExecutionSucceeded=focused&&matrixComplete&&run.writePreflightPassed===true&&run.finalPublicInventoryPassed===true&&cmds(targeted)==='PASS'&&requiredRows.every(r=>r.status==='PASS');
 save();
 // Rehash the final summary, including the execution-only verdict.
 fs.writeFileSync(path.join(evidence,'EVIDENCE.sha256'),files.map(f=>hashFile(path.join(evidence,f))+'  '+f).join('\n')+'\n');
 process.exitCode=focused?(run.targetedExecutionSucceeded?0:1):(ledger.some(r=>r.status!=='PASS')?1:0);
}
main().catch(e=>{run.preflight.push({blocked:String(e.message)});run.writePreflightPassed=false;}).finally(async()=>{
 try{run.finalPublicInventoryPassed=await publicInventory('after');}catch(e){run.finalPublicInventoryPassed=false;run.preflight.push({blocked:'Final public inventory: '+String(e.message)});}
 finish();
});
