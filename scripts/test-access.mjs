import assert from 'node:assert/strict';
const base=process.env.ACCESS_TEST_BASE_URL||'http://localhost:3214';
const runs=[];const tag='demo.staff.'+Date.now().toString(36);
function client(){const cookies=new Map();return async(path,method='GET',body,headers={})=>{const response=await fetch(base+path,{method,headers:{...headers,...(body===undefined?{}:{'Content-Type':'application/json'}),Cookie:[...cookies].map(([k,v])=>k+'='+v).join('; ')},body:body===undefined?undefined:JSON.stringify(body),redirect:'manual'});for(const cookie of response.headers.getSetCookie()){const pair=cookie.split(';')[0],i=pair.indexOf('=');cookies.set(pair.slice(0,i),pair.slice(i+1))}return response}}
const root=client();let options,current;
async function json(response){const text=await response.text();assert.ok(response.ok,`HTTP ${response.status}: ${text}`);return text?JSON.parse(text):null}
async function write(send,path,data){const headers={};if(options.id==='finance')headers['X-Finance-Client']='web';if(options.csrfPath){const token=await json(await send(options.csrfPath));headers['X-CSRF-TOKEN']=token.requestToken??token.csrfToken??token.token}else headers['X-Nexus-Request']='1';return send(path,'POST',data,headers)}
try{
 options=await json(await root('/api/access/options'));
 const password=process.env.ACCESS_ADMIN_PASSWORD||options.demoPassword;
 assert.ok(password,'Set ACCESS_ADMIN_PASSWORD for a non-demo environment.');
 await json(await write(root,options.loginPath,{[options.loginField]:process.env.ACCESS_ADMIN_USER||'admin',password}));
 const admin=await json(await root('/api/access/session'));assert.equal(admin.isAdmin,true);
 const primary=options.screens.find(s=>s.id!=='overview')??options.screens[0];
 const role=options.roles.find(x=>!x.toLowerCase().includes('viewer'))??options.roles[0];
 current={username:tag,displayName:'DEMO access smoke',role,enabled:true,expectedVersion:0,view:[primary.id],edit:[],password:'LocalChild!2026',scope:Object.fromEntries(Object.entries(admin.scope).map(([k,v])=>[k,[v[0]]])),approvalLimit:0,reason:'DEMO smoke: create scoped individual account'};
 let account=await json(await write(root,'/api/access/accounts',current));assert.equal(account.version,1);assert.equal('passwordHash' in account,false);runs.push('create account with selected scope; hash not exposed');
 const child=client();await json(await write(child,options.loginPath,{[options.loginField]:tag,password:'LocalChild!2026'}));const me=await json(await child('/api/access/session'));assert.deepEqual(me.view,[primary.id]);assert.deepEqual(me.edit,[]);assert.deepEqual(me.scope,current.scope);assert.equal((await child('/api/access/accounts')).status,403);runs.push('child has exact view and cannot inspect account directory');
 assert.equal((await write(child,'/api/access/accounts',current)).status,403);runs.push('child cannot create or escalate accounts');
 const writeProbe={procurement:'/api/procurement/requests',pim:'/api/pim/products',oms:'/api/orders/_probe/action',wms:'/api/wms/work-orders',growth:'/api/growth/report',finance:'/api/finance/reports/management'}[options.id];
 assert.equal((await write(child,writeProbe,{})).status,403);runs.push('read-only member cannot mutate business endpoint');
 if((admin.scope.shop?.length??0)>1&&['finance','oms'].includes(options.id)){const foreign=admin.scope.shop[1];const path=options.id==='oms'?'/api/workspace?shopId='+encodeURIComponent(foreign):'/api/finance/reports/management?shopCode='+encodeURIComponent(foreign)+'&currency=VND&year=2026';assert.equal((await child(path)).status,403);runs.push('business endpoint rejects another shop outside assigned scope')}
 const evil={...current,username:tag+'.foreign',scope:{...current.scope,shop:['OUTSIDE-ADMIN-SCOPE']}};assert.equal((await write(root,'/api/access/accounts',evil)).status,400);runs.push('scope outside administrator rejected');
 account=await json(await write(root,'/api/access/accounts',{...current,password:'ChangedChild!2026',expectedVersion:1,edit:[primary.id],reason:'DEMO smoke: grant edit and reset password'}));assert.equal(account.version,2);assert.equal((await child('/api/access/session')).status,401);runs.push('permission/password update invalidates old cookie');
 const old=client();assert.equal((await write(old,options.loginPath,{[options.loginField]:tag,password:'LocalChild!2026'})).status,401);
 const fresh=client();await json(await write(fresh,options.loginPath,{[options.loginField]:tag,password:'ChangedChild!2026'}));const renewed=await json(await fresh('/api/access/session'));assert.deepEqual(renewed.edit,[primary.id]);runs.push('old password denied; new login gets updated rights');
 const stale=await write(root,'/api/access/accounts',{...current,expectedVersion:1,password:null,reason:'DEMO stale update'});assert.equal(stale.status,409);runs.push('stale account version rejected');
 await json(await write(root,'/api/access/accounts',{...current,expectedVersion:2,password:null,enabled:false,reason:'DEMO smoke cleanup: lock account'}));assert.equal((await fresh('/api/access/session')).status,401);runs.push('locking immediately revokes current cookie');
 console.log(JSON.stringify({module:options.id,checks:runs,errors:[]},null,2));
}catch(error){console.error(JSON.stringify({module:options?.id,checks:runs,error:error.message},null,2));process.exitCode=1;
}finally{
 if(current&&options){try{const list=await json(await root('/api/access/accounts'));const row=list.find(x=>x.username===tag);if(row?.enabled)await write(root,'/api/access/accounts',{...current,expectedVersion:row.version,password:null,enabled:false,reason:'DEMO cleanup after smoke failure'})}catch{}}
}
