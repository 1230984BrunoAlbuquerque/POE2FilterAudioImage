# POE2FilterAudioImage

Aplicativo WPF para associar sons personalizados do filtro do Path of Exile 2 a imagens e GIFs. A captura usa o processo do jogo e seus filhos no Windows com suporte a WASAPI Process Loopback. Não há captura geral como alternativa.

## Teste em jogo

1. Mantenha NAudio.dll junto de bin/POE2FilterAudioImage.exe. Coloque os GIFs, PNG ou JPEG em Images antes de abrir o aplicativo.
2. Escolha o mesmo filtro local que está ativo no jogo. O seletor combina a categoria principal numerada e o arquivo de áudio. Confira os itens e selecione a imagem.
3. Use **Testar overlay** para verificar a mídia. Depois clique em **Adicionar ou atualizar alerta** para registrar o som. A prévia não ativa o detector.
4. Abra o PoE 2 em janela sem bordas no monitor principal. Confira **Monitorando** e o PID. O botão de pausa interrompe a captura até a retomada manual. Ao reiniciar o jogo, a reconexão é automática se o monitoramento estiver ativo.
5. Faça o jogo tocar um alerta cadastrado. A lista registra horário, som e similaridade com a referência. Aumente a sensibilidade se faltarem disparos e diminua se houver falsos positivos. Aplique a mudança adicionando ou atualizando o alerta novamente.

## Limites do teste

O detector compara um trecho de até 180 ms no início audível dos primeiros dois segundos de cada referência com o sinal do jogo. A comparação por correlação normalizada tolera mudanças de volume. Efeitos que encobrem o som, alteração de velocidade ou timbre e referências parecidas podem causar erros. O intervalo contra duplicatas pode suprimir repetições próximas do mesmo arquivo.

Cada som tem uma única mídia mesmo que apareça em várias categorias. A leitura cobre blocos Show com BaseType entre aspas antes de CustomAlertSound ou CustomAlertSoundOptional. GIFs usam um ciclo, com 100 ms por quadro sem tempo positivo e fades proporcionais quando necessário. Os alertas ocupam o centro do monitor principal e posições laterais quando há espaço.

O aplicativo salva automaticamente os alertas, o filtro, a seleção atual, os controles e a pausa em %LOCALAPPDATA%\POE2FilterAudioImage\settings.json. A versão anterior fica em settings.json.bak. Para aplicar alterações ao alerta ativo, clique em Adicionar ou atualizar alerta. Ao reabrir, alertas com arquivos ausentes ficam suspensos até restaurar os arquivos e clicar em Atualizar áudios e imagens. O arquivo .poeprofile exportado inclui JSON e mídias visuais. Os filtros e sons ficam fora do pacote.

## Importar perfil

Selecione o filtro local, clique em **Importar perfil…** e abra o arquivo .poeprofile diretamente. As regras novas são adicionadas às atuais. Se houver sons em comum, confirme a substituição ou cancele a importação inteira. Imagens idênticas com o mesmo nome são reutilizadas. Imagens diferentes recebem um sufixo numérico.

O app procura os áudios na pasta do filtro selecionado e na pasta padrão do PoE 2. Quando faltar um áudio, restaure o arquivo no caminho indicado e clique em **Atualizar áudios e imagens**. Os demais alertas continuam disponíveis.

O importador aceita até 2.000 regras, 1 MiB de JSON, 64 MiB por mídia e 256 MiB de mídias descompactadas no total.

## Desenvolvimento

Execute ./build.ps1 no Windows com .NET Framework 4.x de 64 bits. O script compila, copia o NAudio 1.10.0 e sua licença e executa os testes básicos. O projeto SDK .NET 10 é uma alternativa não validada nesta máquina.

Execute ./probe.ps1 para testar isolamento por processo. O teste reproduz dois sinais breves de baixo volume em processos diferentes. bin/Tests.exe aceita caminhos de MP3 e WAV para testar detecção individual com ruído sintético e caminhos de GIF para exibir uma prévia.

O protótipo em legacy é independente e captura o áudio geral.


## Chance por alerta

Selecione um alerta salvo, ajuste **Chance de exibição (%)** e clique em **Adicionar ou atualizar alerta**. A cada detecção, o app faz um sorteio independente para aquela regra. Com 0% a imagem nunca aparece automaticamente e com 100% sempre aparece. A prévia ignora o sorteio. O som do jogo e a sensibilidade permanecem iguais.
