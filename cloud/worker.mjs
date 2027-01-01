const block=4194304, hex=/^[a-f0-9]{64}$/, id=/^[a-f0-9]{32}$/, encoder=new TextEncoder()
const random=()=>crypto.randomUUID().replaceAll('-','')
const now=()=>Math.floor(Date.now()/1000)
const hash=async data=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',typeof data==='string'?encoder.encode(data):data)),b=>b.toString(16).padStart(2,'0')).join('')
function check(ok,status=400){if(!ok) throw new Response(null,{status})}
const json=value=>Response.json(value,{headers:{'Cache-Control':'no-store'}})
function query(env,sql,...params){
  const stmt=env.DB.prepare(sql)
  return params.length?stmt.bind(...params):stmt
}
async function body(req,limit=8192,raw=false){
  const n=Number(req.headers.get('content-length'))
  check(n>0 && n<=limit,413)
  const data=await req.arrayBuffer()
  check(data.byteLength===n)
  if(raw)return data
  try {const value=JSON.parse(new TextDecoder().decode(data));check(value && typeof value==='object');return value}
  catch {check(false)}
}
function validate(rows){
  check(Array.isArray(rows)&&rows.length<=2000)
  const seen=new Set(), files=new Map()
  let total=0
  for(const row of rows){
    const a=row?.alert
    check(typeof a?.Sound==='string' && /\.(mp3|wav)$/i.test(a.Sound) && !/[:\0]|(^|[\\/])\.\.?([\\/]|$)/.test(a.Sound))
    const key=a.Sound.replaceAll('/','\\').toLowerCase()
    check(!seen.has(key)); seen.add(key)
    check(typeof a.Media==='string' && !/[\\/:]/.test(a.Media) && /\.(gif|png|jpe?g|bmp|webp|mp4|mov|webm|mkv)$/i.test(a.Media))
    check(hex.test(row.hash)&&Number.isSafeInteger(row.size)&&row.size>0&&Array.isArray(row.parts)&&row.parts.length===Math.ceil(row.size/block)&&row.parts.every(p=>typeof p==='string'&&hex.test(p)))
    const name=a.Media.toLowerCase()
    if(files.has(name))check(files.get(name)===row.hash)
    else {files.set(name,row.hash); total+=row.size}
    check(total<=256*1024*1024,413)
  }
}
// The browser hands only a one-use proof to the local app. The verifier
// never leaves the initiating process until it is sent over HTTPS to finish.
function returnToApp(state,proof){
  const href='poe2filteraudioimage://discord/'+state+'/'+proof
  const nonce=random()
  const title=proof==='denied'?'Authorization canceled / Autorização cancelada':'Discord authorized / Discord autorizado'
  const html='<!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">'+
    '<title>POE2FilterAudioImage</title><style nonce="'+nonce+'">body{background:#161310;color:#ecdcb5;font:18px Georgia;max-width:38em;margin:12vh auto;padding:24px;line-height:1.55}a{color:#ffd785}</style>'+
    '<main><p>POE2FilterAudioImage</p><h1>'+title+'</h1><p>Volte ao aplicativo para confirmar o resultado. Depois, feche esta aba.</p>'+
    '<p>Return to the app to check the result, then close this tab.</p>'+
    '<a href="'+href+'">Abrir aplicativo / Open app</a></main>'+
    '<script nonce="'+nonce+'">location.href=document.querySelector("a").href</script>'
  return new Response(html,{headers:{'Content-Type':'text/html; charset=utf-8','Cache-Control':'no-store','Referrer-Policy':'no-referrer',
    'Content-Security-Policy':"default-src 'none'; script-src 'nonce-"+nonce+"'; style-src 'nonce-"+nonce+"'; frame-ancestors 'none'; base-uri 'none'"}})
}
async function oauth(req,url,env){
  const sql=(...a)=>query(env,...a)
  const redirect_uri=env.PUBLIC_BASE_URL+'/auth/discord/callback'
  if(url.pathname==='/auth/start' && req.method==='POST'){
    const {challenge}=await body(req)
    check(hex.test(challenge))
    const state=random()
    // Bound outstanding, unauthenticated login attempts. Expired entries are swept hourly.
    check(await sql('INSERT INTO login(state,challenge,expires) SELECT ?,?,? WHERE (SELECT COUNT(*) FROM login)<1000 RETURNING state',state,challenge,now()+300).first(),429)
    return json({url:'https://discord.com/oauth2/authorize?'+new URLSearchParams({
      client_id:env.DISCORD_CLIENT_ID,response_type:'code',scope:'identify',redirect_uri,state
    })})
  }
  if(url.pathname==='/auth/discord/callback' && req.method==='GET'){
    const state=url.searchParams.get('state'), code=url.searchParams.get('code')
    check(id.test(state))
    if(url.searchParams.has('error')){
      check(await sql('DELETE FROM login WHERE state=? AND code IS NULL AND expires>unixepoch() RETURNING state',state).first())
      return returnToApp(state,'denied')
    }
    check(code&&await sql("UPDATE login SET code=? WHERE state=? AND expires>unixepoch() AND code IS NULL RETURNING state",random(),state).first())
    const res=await fetch('https://discord.com/api/oauth2/token',{method:'POST',body:new URLSearchParams({
      client_id:env.DISCORD_CLIENT_ID,client_secret:env.DISCORD_CLIENT_SECRET,grant_type:'authorization_code',code,redirect_uri
    })})
    check(res.ok,401)
    const user=await fetch('https://discord.com/api/users/@me',{headers:{Authorization:'Bearer '+(await res.json()).access_token}})
    check(user.ok,401)
    const u=await user.json(), proof=random()
    check(/^\d{15,22}$/.test(u.id))
    await sql('UPDATE login SET uid=?,name=?,code=? WHERE state=?',u.id,u.username,await hash(proof),state).run()
    return returnToApp(state,proof)
  }
  check(url.pathname==='/auth/finish'&&req.method==='POST',404)
  const {code,verifier}=await body(req)
  check(id.test(code)&&hex.test(verifier))
  const user=await sql('DELETE FROM login WHERE code=? AND challenge=? AND expires>unixepoch() RETURNING uid,name',await hash(code),await hash(verifier)).first()
  check(user?.uid,401)
  const token=random()+random()
  await sql('INSERT INTO sessions VALUES(?,?,?,?)',await hash(token),user.uid,user.name,now()+2592000).run()
  return json({token})
}
async function route(req,env){
  const url=new URL(req.url), sql=(...args)=>query(env,...args)
  const ready=env.DB&&env.MEDIA&&env.DISCORD_CLIENT_SECRET&&env.DISCORD_CLIENT_ID&&env.OWNER_DISCORD_ID&&env.PUBLIC_BASE_URL===url.origin
  check(ready,503)
  const path=url.pathname, post=req.method==='POST', get=req.method==='GET'
  if(path==='/health'){await sql('SELECT id FROM profiles LIMIT 1').first();return json({ready:true,loginProtocol:2})}
  if(path!=='/auth/discord/callback' && req.headers.get('X-Profile-Protocol')!=='2')
    return Response.json({error:'Update POE2FilterAudioImage to use shared profiles.'},{status:426})
  if(path.startsWith('/auth/'))return oauth(req,url,env)
  const token=req.headers.get('Authorization')?.match(/^Bearer ([a-f0-9]{64})$/)?.[1]
  check(token,401)
  const digest=await hash(token)
  const user=await sql('SELECT uid,name FROM sessions WHERE token=? AND expires>unixepoch()',digest).first()
  check(user,401)
  const uid=user.uid, owner=uid===env.OWNER_DISCORD_ID
  if(path==='/logout'&&post){await sql('DELETE FROM sessions WHERE token=?',digest).run();return json({})}
  if(path==='/profiles'&&get){
    const profiles=owner?await sql("SELECT id,name,rev,'owner' role FROM profiles ORDER BY name").all():
      await sql('SELECT id,p.name,rev,role FROM members m JOIN profiles p ON m.profile=p.id WHERE uid=? ORDER BY p.name',uid).all()
    const used=owner?await sql('SELECT coalesce(sum(size),0) used FROM chunks').first('used'):0
    return json({owner,used,name:user.name,profiles:profiles.results})
  }
  if(path==='/profiles'&&post){
    check(owner,403)
    const {name}=await body(req)
    check(typeof name==='string' && name.trim() && name.length<=64 && !/[\x00-\x1f]/.test(name))
    const pid=random()
    await sql('INSERT INTO profiles(id,name) VALUES(?,?)',pid,name.trim()).run()
    return json({id:pid})
  }
  if(path==='/join'&&post){
    const {code}=await body(req)
    check(id.test(code)&&!owner)
    const key=await hash(code)
    const inv=await sql('SELECT profile FROM invites WHERE token=?',key).first()
    check(inv,403)
    if(!await sql('SELECT uid FROM members WHERE profile=? AND uid=?',inv.profile,uid).first()){
      try {await sql('INSERT INTO claims VALUES(?,?,?)',key,uid,user.name).run()} catch {check(false,403)}
    }
    return json({id:inv.profile})
  }
  const [,pid,action,part,...extra]=path.split('/')
  check(id.test(pid)&&!extra.length,404)
  const profile=await sql('SELECT rev FROM profiles WHERE id=?',pid).first()
  const role=owner?'owner':await sql('SELECT role FROM members WHERE profile=? AND uid=?',pid,uid).first('role')
  check(profile&&role,403)
  if(action==='snapshot'&&get){
    const row=await sql('SELECT rev,body FROM profiles WHERE id=?',pid).first()
    return new Response('{"rev":'+row.rev+',"rows":'+row.body+'}',{headers:{'Content-Type':'application/json','Cache-Control':'no-store'}})
  }
  if(action==='chunk'&&hex.test(part)&&get){
    check(await sql("SELECT hash FROM chunks WHERE profile=? AND hash=? AND status='live'",pid,part).first(),404)
    const stream=await env.MEDIA.get(pid+'/'+part,'stream')
    check(stream,503)
    return new Response(stream,{headers:{'Cache-Control':'private, no-store','Content-Type':'application/octet-stream'}})
  }
  check(role!=='subscriber',403)
  if(action==='chunk'&&hex.test(part)&&req.method==='PUT'){
    const data=await body(req,block,true)
    check(await hash(data)===part)
    const existing=await sql('SELECT status,touched FROM chunks WHERE profile=? AND hash=?',pid,part).first()
    if(existing?.status==='live'||existing?.status==='ready')return json({})
    if(existing){
      check(existing.status==='upload'&&existing.touched<now()-60,409)
      check(await sql("UPDATE chunks SET touched=unixepoch() WHERE profile=? AND hash=? AND status='upload' AND touched=? RETURNING hash",pid,part,existing.touched).first(),409)
    }else{
      await sql("INSERT INTO chunks VALUES(?,?,?,'upload',unixepoch())",pid,part,data.byteLength).run()
    }
    await env.MEDIA.put(pid+'/'+part,data)
    await sql("UPDATE chunks SET status='ready' WHERE profile=? AND hash=? AND status='upload'",pid,part).run()
    return json({})
  }
  if(action==='available'&&post){
    const {parts}=await body(req,131072)
    check(Array.isArray(parts)&&parts.length<=1500&&parts.every(x=>typeof x==='string'&&hex.test(x)))
    const known=await sql("SELECT hash FROM chunks WHERE profile=? AND status IN ('live','ready') AND hash IN (SELECT value FROM json_each(?))",pid,JSON.stringify(parts)).all()
    return json(known.results.map(x=>x.hash))
  }
  if(action==='publish'&&post){
    const {rev,rows,request}=await body(req,1048576)
    check(id.test(request)&&Number.isSafeInteger(rev))
    const prior=await sql('SELECT rev FROM history WHERE profile=? AND uid=? AND request=?',pid,uid,request).first()
    if(prior)return json(prior)
    check(rev===profile.rev,409)
    validate(rows)
    const done=await sql("UPDATE profiles SET body=?,rev=rev+1,author=?,updated=unixepoch(),request=? WHERE id=? AND rev=? AND (?=1 OR EXISTS(SELECT 1 FROM members WHERE profile=? AND uid=? AND role='editor')) RETURNING rev",
      JSON.stringify(rows),uid,request,pid,rev,owner?1:0,pid,uid).first()
    check(done,409)
    return json(done)
  }
  check(owner,403)
  if(action==='manage'&&get){
    const members=await sql('SELECT uid,name,role FROM members WHERE profile=?',pid).all()
    const invites=await sql('SELECT token,role,expires,uses FROM invites WHERE profile=? AND expires>unixepoch() AND uses>0',pid).all()
    return json({members:members.results,invites:invites.results})
  }
  check(post,404)
  const b=await body(req)
  if(action==='invite'){
    check(['editor','subscriber'].includes(b.role)&&Number.isInteger(b.hours)&&b.hours>=1&&b.hours<=720&&Number.isInteger(b.uses)&&b.uses>=1&&b.uses<=100)
    const code=random()
    await sql('INSERT INTO invites VALUES(?,?,?,?,?)',await hash(code),pid,b.role,now()+b.hours*3600,b.uses).run()
    return json({code})
  }
  if(action==='revoke')await sql('UPDATE invites SET uses=0 WHERE profile=? AND token=?',pid,b.token).run()
  else if(action==='member'){
    if(b.role==='remove')await sql('DELETE FROM members WHERE profile=? AND uid=?',pid,b.uid).run()
    else {check(['editor','subscriber'].includes(b.role));await sql('UPDATE members SET role=? WHERE profile=? AND uid=?',b.role,pid,b.uid).run()}
  }else check(false,404)
  return json({})
}
export default {
  async fetch(req,env){
    try{return await route(req,env)}
    catch(e){
      if(e instanceof Response)return e
      if(String(e).includes('capacity'))return new Response(null,{status:507})
      if(String(e).includes('missing chunk'))return new Response(null,{status:409})
      return new Response(null,{status:503})
    }
  },
  async scheduled(event,env){
    const sql=(...args)=>query(env,...args)
    await env.DB.batch(['sessions','login'].map(t=>sql('DELETE FROM '+t+' WHERE expires<unixepoch()')))
    const expired=await sql("UPDATE chunks SET status='deleting' WHERE rowid IN (SELECT rowid FROM chunks WHERE status!='live' AND touched<unixepoch()-86400 LIMIT 25) RETURNING profile,hash").all()
    for(const c of expired.results){
      await env.MEDIA.delete(c.profile+'/'+c.hash)
      await sql("DELETE FROM chunks WHERE profile=? AND hash=? AND status='deleting'",c.profile,c.hash).run()
    }
  }
}
