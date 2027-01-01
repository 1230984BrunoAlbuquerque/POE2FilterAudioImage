import {createInterface} from 'node:readline/promises'
import {stdin,stdout} from 'node:process'
import {existsSync,readFileSync,writeFileSync} from 'node:fs'

const rl=createInterface({input:stdin,output:stdout})
async function field(label,pattern){
  const value=(await rl.question(label+' > ')).trim()
  if(!pattern.test(value))throw Error('Valor inválido: '+label)
  return value
}
try {
  if(existsSync('wrangler.jsonc')&&!process.argv.includes('--replace'))throw Error('Configuração existente. Para alterar, use npm run setup -- --replace')
  const name=await field('Nome do Worker',/^[a-z0-9][a-z0-9-]{0,60}$/)
  const domain=await field('Subdomínio da conta (sem .workers.dev)',/^[a-z0-9][a-z0-9-]{0,60}$/)
  const database_id=await field('ID do banco D1 poe2-profiles',/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i)
  const id=await field('ID do namespace KV MEDIA',/^[0-9a-f]{32}$/i)
  const OWNER_DISCORD_ID=await field('ID de usuário do proprietário',/^[1-9]\d{14,21}$/)
  const DISCORD_CLIENT_ID=await field('Client ID da aplicação Discord',/^[1-9]\d{14,21}$/)
  if(OWNER_DISCORD_ID===DISCORD_CLIENT_ID)throw Error('Os IDs do Discord devem ser diferentes.')
  const PUBLIC_BASE_URL='https://'+name+'.'+domain+'.workers.dev'
  const config={name,main:'worker.mjs',compatibility_date:'2026-01-15',workers_dev:true,preview_urls:false,
    vars:{OWNER_DISCORD_ID,DISCORD_CLIENT_ID,PUBLIC_BASE_URL},
    d1_databases:[{binding:'DB',database_name:'poe2-profiles',database_id}],
    kv_namespaces:[{binding:'MEDIA',id}],triggers:{crons:['17 * * * *']},
    observability:{enabled:false}}
  const file='../src/Shared/ProfileEndpoint.cs'
  const source=readFileSync(file,'utf8')
  if(!source.includes('string Url='))throw Error('ProfileEndpoint.cs')
  writeFileSync('wrangler.jsonc',JSON.stringify(config,null,2))
  writeFileSync(file,source.replace(/string Url="[^"]*"/,'string Url="'+PUBLIC_BASE_URL+'"'))
  console.log('Redirect OAuth2:',PUBLIC_BASE_URL+'/auth/discord/callback')
  console.log('Confira os bindings com npx wrangler deploy --dry-run. Nenhuma operação remota foi realizada.')
} finally {rl.close()}
