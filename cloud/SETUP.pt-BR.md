# Perfis compartilhados do POE2FilterAudioImage

Guia para o proprietário da instalação. Só você precisa configurar a Cloudflare e o Discord. Os amigos usam o aplicativo já compilado, uma conta Discord e o código de convite.

## 0. Comece aqui se nunca usou o terminal

Neste PC já encontrei Node.js, npm e as ferramentas de compilação. Não reinstale nada. Reserve o navegador para Cloudflare e Discord, uma janela do PowerShell para os comandos e o Bloco de Notas para anotar os seis valores abaixo. Não anote senhas ou segredos.

1. Abra o Explorador de Arquivos com **Windows + E**. Clique na barra de endereço, cole `E:\Documentos\Projetos\POE2FilterAudioImage` e aperte Enter. Confira se vê a pasta cloud e o arquivo build.ps1.
2. Clique novamente na barra de endereço, digite `pwsh` e aperte Enter. Se não abrir, procure **PowerShell** no menu Iniciar e execute o comando abaixo. Não precisa abrir como administrador.

```powershell
Set-Location 'E:\Documentos\Projetos\POE2FilterAudioImage'
```

3. Cole **uma linha de cada vez** com Ctrl+V e pressione Enter. Aguarde voltar a linha que começa com PS. Se aparecer uma pergunta no terminal, responda antes de continuar. Não cole as crases nem a palavra powershell. Se aparecer erro, pare nessa linha.
4. Se fechar a janela, volte à pasta acima. Para retomar os passos 2 a 5, entre em `cloud` com `Set-Location cloud` uma única vez. Confira onde está com `Get-Location`.

| Anote nesta ordem | Onde conseguir |
|---|---|
| Nome do Worker | Escolha `poe2-profiles` se estiver livre |
| Subdomínio | Passo 1, apenas a parte da sua conta |
| ID do D1 | Passo 3, com hífens |
| ID do KV | Passo 3, sem hífens |
| Seu ID pessoal | Passo 4, Discord normal |
| Client ID | Passo 4, portal de desenvolvedores |

## 1. Confira a conta gratuita

Entre no [painel da Cloudflare](https://dash.cloudflare.com/). Confira em **Billing → Subscriptions** se a conta que usará está no **Workers Free**. Se ela usa Workers Paid, use uma conta gratuita separada. Não contrate R2, planos pagos, domínios ou complementos. Não prossiga se a tela pedir adesão paga. O app não altera sua assinatura.

Se ainda não tiver conta, clique em **Sign up**, cadastre seu e-mail e confirme pelo link recebido. Entre e selecione a conta. Se aparecer uma oferta para adicionar um site, volte ao painel da conta. Não precisa transferir domínio. Na busca do painel, procure **Workers & Pages**, geralmente em **Compute & AI**. Procure **Your subdomain** ou **workers.dev** na visão geral da conta ou em suas configurações de Workers. Se já houver endereço, reutilize-o. Se pedir registro, escolha um nome curto, em minúsculas, sem espaços, e confirme. Não crie um Worker de exemplo.

Use **Workers & Pages** para registrar ou conferir o [subdomínio workers.dev](https://developers.cloudflare.com/workers/configuration/routing/workers-dev/). Por exemplo, para `poe2-profiles.meugrupo.workers.dev`, o nome do Worker é `poe2-profiles` e o subdomínio é `meugrupo`.

| Produto | Limites gratuitos de referência, compartilhados pela conta |
| --- | --- |
| [Workers Free](https://developers.cloudflare.com/workers/platform/limits/) | 100 mil requisições/dia e 10 ms de CPU por chamada |
| [D1 Free](https://developers.cloudflare.com/d1/platform/pricing/) | 5 milhões de linhas lidas/dia, 100 mil gravadas/dia e 5 GB somados |
| [KV Free](https://developers.cloudflare.com/kv/platform/pricing/) | 1 GB, 100 mil leituras e mil gravações/dia, mil exclusões/dia |

Confira os limites nos links antes de implantar. Nas cotas gratuitas as operações podem falhar. O programa preserva a última configuração local e tenta novamente em uma verificação futura. O limite interno de 800 MB considera as partes reservadas pelo serviço, inclusive as incompletas. Ele não mede dados de outros projetos, custos de produtos pagos ou mudanças de plano. Alertas de consumo não são bloqueios de cobrança.

## 2. Prepare o ambiente e valide o código

Use Windows x64, PowerShell, [Node.js LTS e npm](https://developers.cloudflare.com/workers/wrangler/install-and-update/) e os pré-requisitos de compilação do README. Abra o PowerShell na raiz do repositório. Para os comandos remotos, prefira uma conta com apenas os recursos deste projeto.

```powershell
Set-Location cloud
npm ci
npm test
npx wrangler login
npx wrangler whoami
```

O primeiro comando entra na pasta do servidor. O segundo instala as ferramentas do projeto. O terceiro deve mostrar os testes aprovados. Se o Windows bloquear npm.ps1 ou npx.ps1, use `npm.cmd` e `npx.cmd` no lugar de npm e npx. O quarto comando abre o navegador. Confira que está autorizando o Wrangler da Cloudflare, clique em **Allow** e volte ao terminal. O último comando mostra a conta conectada. Esse login é seu, não dos seus amigos.

O login abre o navegador. Confira a conta e, se necessário, selecione a correta com `$env:CLOUDFLARE_ACCOUNT_ID = 'ID_DA_CONTA'`. Os testes trabalham com dados locais e Discord simulado. Não é necessário instalar Wrangler globalmente.

## 3. Crie os recursos uma única vez

```powershell
npx wrangler d1 create poe2-profiles
npx wrangler kv namespace create MEDIA
```

Leia a saída de cada comando antes do próximo. Se perguntar se quer alterar automaticamente o arquivo de configuração, responda **N**. O assistente fará isso depois. Se aparecer “already exists”, procure no painel da conta por **D1 SQL Database** e abra **poe2-profiles** para copiar o Database ID. Para o outro, procure **Workers KV**, localize o namespace criado e copie o Namespace ID. Não use o Account ID nesses campos.

Guarde o **database_id** do [D1](https://developers.cloudflare.com/workers/wrangler/commands/d1/) e o **id** do [namespace KV](https://developers.cloudflare.com/workers/wrangler/commands/kv/). O primeiro é um UUID com hífens e o segundo tem 32 caracteres hexadecimais. Se os recursos já existem, use os IDs existentes. Não crie outro banco ao atualizar a aplicação.

## 4. Configure o Discord

Abra duas janelas. No Discord normal para computador, clique na engrenagem ao lado do seu nome → **Avançado** → ative **Modo desenvolvedor**. Volte a um servidor e clique com o botão direito sobre seu próprio avatar na lista de membros → **Copiar ID do usuário**. Cole no quinto campo das suas anotações.

No navegador, entre no [Discord Developer Portal](https://discord.com/developers/applications) com a mesma conta. Em **New Application**, digite POE2FilterAudioImage, leia e aceite os termos se concordar e clique em **Create**. Na coluna esquerda, localize **OAuth2**. Em **Client Information**, copie **Client ID** para o sexto campo. Não clique em Bot.

Com os seis valores anotados, volte ao PowerShell na pasta cloud e execute:

```powershell
npm run setup
```

Preencha nome do Worker, subdomínio, ID do D1, ID do KV, seu ID pessoal e Client ID, nessa ordem. O assistente não solicita segredos. Ele cria `cloud/wrangler.jsonc` ignorado pelo Git, com os vínculos DB e MEDIA, e atualiza **somente a URL pública** em `src/Shared/ProfileEndpoint.cs`. Para corrigir as respostas, use `npm run setup -- --replace`.

Quando aparecer cada pergunta no PowerShell, cole apenas o valor, sem aspas, e aperte Enter. Copie a linha que começa com https impressa após **Redirect OAuth2**, sem incluir esse rótulo. Volte ao portal do Discord → sua aplicação → **OAuth2** → **Redirects** → **Add Redirect**. Cole o endereço e clique em **Save Changes**.

Exemplo fictício de como o endereço deve ficar. Use o seu próprio endereço.

```text
https://poe2-profiles.meugrupo.workers.dev/auth/discord/callback
```

O domínio, a origem HTTPS e o caminho precisam coincidir. Não acrescente barra ao final. O **Client Secret** será usado apenas no prompt do Wrangler.

## 5. Implante o servidor

```powershell
npx wrangler deploy --dry-run
```

Confira os nomes do Worker, de DB e MEDIA e os IDs. O dry-run valida o pacote e sua configuração local, sem consultar se os IDs existem de fato. Se tudo estiver correto, aplique as migrações e publique.

```powershell
npx wrangler d1 migrations apply DB --remote
npx wrangler deploy
npx wrangler secret put DISCORD_CLIENT_SECRET
```

Durante a migração, confira se o destino é o banco novo poe2-profiles e confirme com **Y** se solicitado. Depois do deploy, confira se o endereço impresso é o mesmo do passo 4 antes de /auth. Quando o último comando pedir o segredo, volte ao portal Discord → **OAuth2** → **Client Secret**. Use **Copy** se disponível. Se for sua aplicação nova e o valor estiver oculto, use **Reset Secret**, confirme sua identidade e copie o novo valor. Redefinir invalida o segredo antigo. Volte ao PowerShell, cole e aperte Enter mesmo que os caracteres não apareçam. Copie outro texto depois para limpar a área de transferência.

Cole o **Client Secret** do Discord somente quando o Wrangler pedir o valor. [Secrets da Cloudflare](https://developers.cloudflare.com/workers/configuration/secrets/) mantém esse dado no servidor. Nunca compartilhe por chat, Git, código do app, capturas de tela ou argumentos de comando. Até cadastrar o segredo, o serviço retornará 503.

Teste na mesma pasta:

```powershell
$config = Get-Content wrangler.jsonc -Raw | ConvertFrom-Json
Invoke-RestMethod "$($config.vars.PUBLIC_BASE_URL)/health"
```

O resultado esperado é `ready = True`. Isso confirma configuração básica e a tabela de perfis. Ainda é necessário testar o login, o KV e as permissões na conta real.

## 6. Compile para Windows

No canto inferior direito do Windows, clique na seta **^** perto do relógio. Clique com o botão direito no ícone do POE2FilterAudioImage e escolha **Sair / Exit**. Minimizar não libera o executável. Se estiver em dúvida, abra o Gerenciador de Tarefas com Ctrl+Shift+Esc e confira se ainda aparece POE2FilterAudioImage. Salve seu trabalho antes de encerrar.

Encerre as duas versões pelo ícone da bandeja antes de recompilar. Volte à raiz do projeto.

```powershell
Set-Location ..
.\build.ps1
$env:POE_TEST_CLIENT = (Resolve-Path .\bin\Tests.exe).Path
Push-Location cloud
try { npm test } finally { Pop-Location; Remove-Item Env:POE_TEST_CLIENT }
.\package.ps1
```

Se faltar ffmpeg.exe, rode `.\setup-media.ps1` na raiz e repita o passo 6 a partir de `.\build.ps1`. Se já estiver na raiz, pule `Set-Location ..`. Se aparecer CS0016, confira o ícone da bandeja novamente.

O teste opcional com POE_TEST_CLIENT executa o cliente de teste do Windows contra o simulador local. O ZIP de desenvolvimento fica em `bin/POE2FilterAudioImage-Windows.zip`. Teste primeiro com uma pessoa. Para o atualizador oficial, use o processo assinado do README e uma versão inédita. Não substitua uma release já publicada.

O endereço público é compilado nos dois executáveis. Conserve o arquivo ProfileEndpoint.cs com a URL pública correta em builds futuras. Se alterar o domínio, registre o retorno novo no Discord e redistribua os executáveis. Com URL vazia, o app funciona localmente e indica que o serviço está sem configuração.

## 7. Crie e valide um perfil

Abra `E:\Documentos\Projetos\POE2FilterAudioImage\bin\POE2FilterAudioImage.exe`. Não abra a cópia antiga de Downloads ou de shared-test. Se aparecer “sem servidor”, confira se executou o assistente antes de compilar. Para o amigo, mande só o ZIP novo e o convite por mensagem privada. Ele deve clicar com o botão direito no ZIP → **Extrair Tudo** → abrir a pasta extraída → executar POE2FilterAudioImage.exe. Não enviar a pasta cloud.

1. No principal, abra **Perfis → Perfis compartilhados**. No Legacy, clique em **Perfis compartilhados**. Use **Entrar com Discord**. Clique em Autorizar e permita que o navegador abra POE2FilterAudioImage. Se não voltar automaticamente, clique em Abrir aplicativo na página. Confira seu nome no app. A tentativa expira em cinco minutos. O aplicativo registra o protocolo poe2filteraudioimage para o usuário atual do Windows. Mantenha o Redirect HTTPS existente do Discord. As duas versões do editor precisam ser atualizadas.
2. Como proprietário, crie um perfil e marque apenas os alertas que deseja publicar. Criar e publicar não troca o perfil ativo. Clique em **Ativar**. O Local Profile original fica salvo à parte.
3. Abra **Gerenciar**. Escolha 1 a 720 horas e 1 a 100 usos. Clique em convidar assinante ou editor e copie o código exibido uma vez. O convite concede acesso a quem o resgatar. Compartilhe em particular.
4. Com a segunda conta, entre pelo Discord e use **Participar**. Confirme que assinantes não podem publicar nem criar perfis. Promova a editor, publique uma alteração selecionada e confirme o recebimento no outro PC em **Sincronizar**.
5. Troque a opacidade no outro PC e publique um GIF novo para o mesmo alerta. A confirmação deve permitir manter o alerta inteiro ou substituí-lo. Exclusões de alertas personalizados exigem confirmação individual. Se dois editores publicarem na mesma versão, o segundo precisa sincronizar antes de tentar novamente.
6. Verifique a notificação com o app minimizado, o retorno ao Local Profile e a continuidade sem rede. Para testar uma mídia grande, use um vídeo válido de 80 MiB e confira o consumo de CPU e operações no painel da Cloudflare. O simulador não comprova o limite real de CPU do plano gratuito.

## Operação e recuperação

- Verificação ao abrir e a cada 15 minutos para a assinatura ativa. As demais baixam ao ativar. A qualidade, o método de detecção, o idioma e as preferências locais não são publicados. Os sons e o .filter continuam em cada PC. Avisos de áudio ausente pedem que o usuário confira o filtro local e atualize a lista.
- Até 256 MiB de mídias por perfil. O pedido de publicação com alertas e referências deve caber em 1 MiB. Cada parte tem até 4 MiB. Partes em uso são reutilizadas. A limpeza horária remove até 25 partes por vez fora de uso por pelo menos 24 horas. O armazenamento livre pode demorar a subir. A importação ZIP manual continua limitada a 64 MiB por mídia.
- A [propagação do KV](https://developers.cloudflare.com/kv/concepts/how-kv-works/) pode demorar mais de um minuto. Se o download falhar, aguarde e tente novamente. Em erros de cota, aguarde a renovação ou libere espaço. Não ative o plano pago para contornar um erro.
- Em caso de atualização indesejada, use **Restaurar alertas anteriores** se o último backup corresponder à assinatura ativa. A restauração é local e não publica mudanças. Há um ponto de recuperação local para a sincronização mais recente. Os dados ficam em `%LOCALAPPDATA%\POE2FilterAudioImage`. Preserve a pasta Images ao trocar de instalação.
- O app guarda a sessão protegida pelo Windows. Ela expira em 30 dias. Sair offline limpa a sessão local, mas não consegue revogar a sessão no servidor. Remover um membro impede novas consultas, sem apagar cópias já recebidas. Em caso de vazamento do segredo, redefina-o no Discord e repita o comando de cadastro do segredo. Para invalidar todas as sessões da sua instalação, um administrador pode excluir as linhas de sessions no console D1.
- Se o cadastro falhar, confira a origem workers.dev, os dois IDs Discord e o redirecionamento. Para atualizar o Worker sem perder dados, reutilize os bindings e execute apenas as migrações pendentes antes do deploy.



## 8. Confirme que terminou

- [ ] O teste de saúde retornou True.
- [ ] Você entrou com Discord e vê a opção de criar perfil.
- [ ] Seu amigo entrou usando o próprio Discord e resgatou o convite.
- [ ] Os dois ativaram o mesmo perfil e têm os mesmos sons locais.
- [ ] Como editor, seu amigo mudou a opacidade de um alerta, clicou em Publicar mudanças, marcou só esse alerta e confirmou.
- [ ] Você clicou em Sincronizar e viu a mudança na aba Alertas. Se o alerta já estava personalizado, apareceu a escolha de manter ou substituir.
- [ ] Você voltou ao Local Profile e conferiu que seus alertas anteriores continuam lá.

Se travar, anote o número do passo e a mensagem de erro. Nunca envie códigos de login, convites, tokens ou o Client Secret.
