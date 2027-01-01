import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {createHash} from 'node:crypto'
import {execFile} from 'node:child_process'
import {promisify} from 'node:util'
import {Miniflare,convertV4MiniflareOptions} from 'miniflare'

const hash=x=>createHash('sha256').update(x).digest('hex')
test('workerd with real local D1 and KV bindings',async()=>{
  const base='https://test.workers.dev'
  const mf=new Miniflare(convertV4MiniflareOptions({host:'127.0.0.1',workers:[{name:'test',modules:true,script:readFileSync('worker.mjs','utf8').replace('env.PUBLIC_BASE_URL===url.origin','true'),compatibilityDate:'2026-01-15',
    d1Databases:['DB'],kvNamespaces:['MEDIA'],
    bindings:{DISCORD_CLIENT_ID:'test',OWNER_DISCORD_ID:'1',DISCORD_CLIENT_SECRET:'fixture',PUBLIC_BASE_URL:base},
    outboundService:async req=>Response.json(req.url.endsWith('/token')?{access_token:'fixture'}:{id:'123456789012345678',username:'test'})
  }]}))
  try{
    const db=await mf.getD1Database('DB')
    const statements=readFileSync('migrations/0001.sql','utf8').trim().split(/;\s*(?=CREATE |ALTER |$)/)
    for(const stmt of statements.filter(Boolean))await db.prepare(stmt).run()
    const token='d'.repeat(64)
    await db.prepare('INSERT INTO sessions VALUES(?,?,?,unixepoch()+500)').bind(hash(token),'1','owner').run()
    async function post(path,data,status=200){
      const res=await mf.dispatchFetch(base+'/'+path,{method:'POST',headers:{'X-Profile-Protocol':'2',Authorization:'Bearer '+token},body:JSON.stringify(data)})
      assert.equal(res.status,status,path)
      if(res.ok)return res.json()
    }
    const verifier='c'.repeat(64)
    const login=await post('auth/start',{challenge:hash(verifier)})
    const state=new URL(login.url).searchParams.get('state')
    const cb=await mf.dispatchFetch(base+'/auth/discord/callback?code=demo&state='+state)
    assert.equal(cb.status,200)
    const html=await cb.text()
    const code=html.match(new RegExp('href="poe2filteraudioimage://discord/'+state+'/([a-f0-9]{32})"'))[1]
    assert.ok(!html.includes(verifier))
    assert.equal((await mf.dispatchFetch(base+'/auth/discord/callback?code=demo&state='+state)).status,400)
    assert.equal((await mf.dispatchFetch(base+'/profiles',{headers:{Authorization:'Bearer '+token}})).status,426)
    assert.equal((await mf.dispatchFetch(base+'/auth/start',{method:'POST'})).status,426)
    const begin=async()=>new URL((await post('auth/start',{challenge:hash(verifier)})).url).searchParams.get('state')
    const canceled=await begin()
    const denied=await mf.dispatchFetch(base+'/auth/discord/callback?error=access_denied&state='+canceled)
    assert.ok((await denied.text()).includes(canceled+'/denied'))
    assert.equal((await mf.dispatchFetch(base+'/auth/discord/callback?code=demo&state='+canceled)).status,400)
    const expired=await begin()
    await db.prepare('UPDATE login SET expires=0 WHERE state=?').bind(expired).run()
    assert.equal((await mf.dispatchFetch(base+'/auth/discord/callback?code=demo&state='+expired)).status,400)
    await post('auth/finish',{code,verifier:'f'.repeat(64)},401)
    assert.equal((await post('auth/finish',{code,verifier})).token.length,64)
    await post('auth/finish',{code,verifier},401)
    const p=(await post('profiles',{name:'example'})).id
    const bytes=Buffer.alloc(4194304,45)
    const part=hash(bytes)
    const result=await mf.dispatchFetch(base+'/'+p+'/chunk/'+part,{method:'PUT',body:bytes,headers:{'X-Profile-Protocol':'2',Authorization:'Bearer '+token}})
    assert.equal(result.status,200)
    await post(p+'/publish',{rev:0,request:'a'.repeat(32),rows:[{alert:{Sound:'one.wav',Media:'one.mp4'},hash:part,size:bytes.length,parts:[part]}]})
    const data=await mf.dispatchFetch(base+'/'+p+'/chunk/'+part,{headers:{'X-Profile-Protocol':'2',Authorization:'Bearer '+token}})
    assert.equal(hash(Buffer.from(await data.arrayBuffer())),part)
    if(process.env.POE_TEST_CLIENT){
      const {stdout}=await promisify(execFile)(process.env.POE_TEST_CLIENT,[],{env:{...process.env,POE_SYNC_LOOPBACK:(await mf.ready).origin},timeout:60000})
      assert.match(stdout,/Windows sync OK/)
    }
  }finally{await mf.dispose()}
})
