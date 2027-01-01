import {test} from 'node:test'
import assert from 'node:assert/strict'
import {DatabaseSync} from 'node:sqlite'
import {createHash} from 'node:crypto'
import {readFileSync} from 'node:fs'
import worker from '../worker.mjs'
const hash=x=>createHash('sha256').update(x).digest('hex')
const db=new DatabaseSync(':memory:')
db.exec(readFileSync('migrations/0001.sql','utf8'))
const values=new Map(),base='https://test.workers.dev'
const env={OWNER_DISCORD_ID:'1',DISCORD_CLIENT_ID:'test',DISCORD_CLIENT_SECRET:'test',PUBLIC_BASE_URL:base,
 MEDIA:{get:k=>values.get(k),put:(k,v)=>values.set(k,v),delete:k=>values.delete(k)},
 DB:{prepare(sql){
  const q=db.prepare(sql)
  let args=[]
  return {bind(...a){args=a;return this},all(){return {results:q.all(...args)}},first(k){const r=q.get(...args);return k?r?.[k]:r},run(){return q.run(...args)}}
 },batch:arr=>arr.map(x=>x.run())}}
for(const uid of ['1','2','3','4'])db.prepare('insert into sessions values(?,?,?,unixepoch()+500)').run(hash(uid.repeat(64)),uid,'user'+uid)
async function api(u,path,data,status=200){
 const raw=Buffer.isBuffer(data), body=raw?data:JSON.stringify(data)
 const headers={'X-Profile-Protocol':'2',Authorization:'Bearer '+String(u).repeat(64)}
 if(body)headers['content-length']=Buffer.byteLength(body)
 const response=await worker.fetch(new Request(base+'/'+path,{headers,method:raw?'PUT':body?'POST':'GET',body}),env)
 assert.equal(response.status,status,path)
 if(status===200)return path.includes('/chunk/')?Buffer.from(await response.arrayBuffer()):response.json()
}
test('permissions, atomic invites, CAS, 80 MiB resume, deletion and revocation',async()=>{
 await api(2,'profiles',{name:'example'},403)
 const p=(await api(1,'profiles',{name:'example'})).id+'/'
 const link=role=>api(1,p+'invite',{uses:1,hours:1,role})
 const invite=await link('editor')
 await api(2,'join',invite);await api(2,'join',invite)
 await api(3,'join',invite,403)
 const read=await link('subscriber')
 await Promise.all([3,4].map(async u=>api(u,'join',read,u===3?200:403)))
 await api(3,p+'publish',{},403)
 const revoked=await link('editor')
 await api(1,p+'revoke',{token:hash(revoked.code)})
 await api(4,'join',revoked,403)
 const parts=[],h=createHash('sha256'),size=4194304
 for(let i=0;i<20;i++){
   const data=Buffer.alloc(size,i);h.update(data)
   const key=hash(data);parts.push(key)
   if(i===10)await api(2,p+'chunk/'+key,Buffer.from('bad'),400)
   await api(2,p+'chunk/'+key,data)
   if(i===9)await api(2,p+'chunk/'+key,data)
 }
 assert.equal(values.size,20)
 const row={alert:{Sound:'a.wav',Media:'a.mp4'},hash:h.digest('hex'),parts,size:20*size}
 const publish={rev:0,request:'a'.repeat(32),rows:[row]}
 await api(2,p+'publish',publish)
 await api(2,p+'publish',publish)
 await api(1,p+'publish',{...publish,request:'b'.repeat(32)},409)
 assert.equal((await api(3,p+'snapshot')).rev,1)
 const out=createHash('sha256')
 for(const part of parts)out.update(await api(3,p+'chunk/'+part))
 assert.equal(out.digest('hex'),row.hash)
 await api(1,p+'member',{uid:'2',role:'remove'})
 await api(2,p+'snapshot',undefined,403)
 await api(1,p+'publish',{request:'c'.repeat(32),rev:1,rows:[]})
 db.exec('update chunks set touched=0')
 await worker.scheduled({},env)
 assert.equal(values.size,0)
})
