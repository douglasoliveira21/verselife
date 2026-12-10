# O que falta na migração para o Unity (passagem de serviço)

Estado em 27/11/2026. A última rodada (defeitos que só aparecem no PostgreSQL, privacidade e sessões, teste longo, avisos de licença, prévia dos anexos e encaixe de janelas) e a troca para o servidor novo vêm nos commits depois do `8516450`. Este é o documento para quem continuar o trabalho, seja pessoa ou IA. Ele junta tudo o que está aberto. Cada item diz onde fica no Godot, onde entraria no Unity, qual API usa e como saber que acabou.

Os outros documentos desta pasta contam a história do trabalho. Alguns estão **desatualizados** (ver a seção 10); quando um deles disser "falta" e este não disser, vale este.

---

## 0. Antes de começar

### Onde está cada coisa
- **O Godot saiu do repositório em 27/11/2026** (`client/`, `island-server/` e as ferramentas que dependiam dele). O comportamento antigo se consulta no histórico: `git show 177c0c1:client/...`. Onde este documento ou os outros citam um desses caminhos, é no histórico que ele está.
- Arquivos que vão no jogo: `assets/` (corpo, sons, ícone, licenças); os desenhos de referência da interface estão em `docs/design/`.
- Cliente Unity: `unity/UnityClient/Assets/LifeVerse/`, com as pastas:
  - `UI`: janelas e HUD em UI Toolkit, construídas por código. O visual é o **Varanda** e fica em `Resources/LifeVerse/UI/Theme.uss` (as cores são variáveis no começo do arquivo, uma lista para o dia e outra para a noite); os ícones da barra são `VarandaIcons.cs`; só cinco texturas pequenas saem de `python unity/tools/ui-skin/generate.py`;
  - `World`: terreno, mar, objetos, ambiente;
  - `Avatar`: corpo, câmera, jogador;
  - `Audio`;
  - `Server`: o servidor de ilha Unity, os autotestes e a verificação ao vivo;
  - `Tests/EditMode`.
- Código compartilhado pelo cliente, pelo servidor de ilha e pela API: `shared/` (compilado como `LifeVerse.Shared.dll`) e `scripting/` (Lua, MoonSharp).
- Servidor de ilha Unity, sem a Unity: `unity/UnityIslandServer` (`Core`, com os scripts Lua em `Core/Scripting`; `Host`; `LoadTest`). O protocolo é o LifeVerse Wire 13, em `unity/UnityWire`, descrito em `WIRE_PROTOCOL.md`.
- API: `backend/` (ASP.NET, Postgres). Testes: `tests/`.
- Motor da ilha: `world.islands.engine`. Só as `unity` têm servidor; quem não manda `X-LifeVerse-Engine: unity` recebe 409 `engine_mismatch`. O guia de implantação é `DEPLOY_UNITY_ISLANDS.md`.

### Comandos (Windows, PowerShell ou Git Bash)
O executável da Unity é `C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Unity.exe`. O modo batch só funciona com a licença válida; se der o código 198, reative a licença no Unity Hub.

- **Testes EditMode:**
  ```
  Unity.exe -batchmode -nographics -projectPath unity/UnityClient -runTests -testPlatform EditMode -testResults <arquivo.xml>
  ```
- **Gerar o cliente:**
  ```
  Unity.exe -batchmode -nographics -quit -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.BuildClient.BuildWindows
  ```
  O resultado sai em `unity/UnityClient/Builds/Windows/LifeVerse.exe`.
- **Autoteste do mundo** (servidor de verdade e 3 jogadores num processo):
  ```
  LifeVerse.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -lifeverse-world-selfcheck
  ```
  Espera-se `event=world_sync_check result=passed checks=374`.
  - A cena inicial (`Bootstrap.unity`) **não tem luz própria**: o sol e a lua são do `IslandEnvironment`. A luz padrão da Unity que estava lá iluminava todas as ilhas, inclusive de noite. O teste de sentar ou o de pulo podem falhar por tempo: rode de novo.
- **Verificação contra a API real, local:**
  1. Suba a API: `dotnet run --project tools/ApiLiveHost -c Release --no-build -- 5099`.
  2. Rode `LifeVerse.exe -lifeverse-live-api http://127.0.0.1:5099`. Espera-se `steps=32 failed=0`.
  3. Mate só o PID que escuta a porta 5099. O banco é em memória e dura enquanto o processo viver: reinicie-o antes de repetir. Com `LIFEVERSE_LIVE_PG` (a conexão de administrador de um PostgreSQL **desta máquina**) a mesma API sobe sobre um banco de verdade, criado e migrado na hora; apague depois os bancos `lifeverse_live_*`. **Prefira assim:** só no PostgreSQL aparecem os erros de tipo, e a renovação da sessão só é testada nele.
- **As mesmas verificações dentro do editor** (quando o `.exe` não pode ser executado): o resultado sai no arquivo dado em `-lifeverse-editor-run`, e o editor se fecha com o código da verificação (0 passou, 2 o autoteste quebrou, 3 passou de 20 minutos).
  ```
  Unity.exe -batchmode -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -logFile editor.log -lifeverse-editor-run <saida.log> -lifeverse-live-api http://127.0.0.1:5099
  Unity.exe -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -logFile editor.log -lifeverse-editor-run <saida.log> -lifeverse-world-selfcheck
  ```
- **Fotos do mundo e física, no editor** (`-lifeverse-world-preview <prefixo>` com `-batchmode`; `-lifeverse-physics-report` com `-batchmode -nographics`), pelo mesmo `EditorChecks.Play`.

  O autoteste precisa da **janela** do editor (sem `-batchmode`): sem ela o fim do quadro nunca chega e ele trava. O erro `ArgumentOutOfRangeException` em `UnityEditor.Search`, logo no começo, é do editor.
- **Outros modos de foto e teste:**
  - `-lifeverse-ui-shots <prefixo>`: fotos das telas (no editor, sem `-batchmode`, pelo `EditorChecks.Play`); com `-lifeverse-editor-size 1920x1080` o editor desenha nesse tamanho e a escala automática da interface é a que se vê;
  - `-lifeverse-doc-shots <pasta>`, junto do autoteste: as fotos `ui-*.png` das janelas com dados;
  - `-lifeverse-world-preview <prefixo>`: as 9 vistas do mundo;
  - `-lifeverse-e2e <api> <usuário> <senha>`: ponta a ponta, contra uma API e um supervisor de verdade.
- **API:** `dotnet test tests/LifeVerse.Api.Tests`. A última rodada, com `LIFEVERSE_TEST_PG`, deu 2.614 aprovados, 0 falhas e nenhum pulado. Os testes de carga e do depurador Lua já falharam uma vez cada quando rodaram junto com os outros, e passaram sozinhos.
- **Protocolo e servidor de ilha:** `dotnet test tests/LifeVerse.Wire.Tests` (33) e `dotnet test tests/LifeVerse.IslandServer.Tests` (64, com os 64 jogadores em rede ruim, as entradas hostis e a volta longa). Para sessões longas: `LIFEVERSE_SOAK_SECONDS` (gente entrando e saindo; memória e passos), `LIFEVERSE_FUZZ_SECONDS` (fuzz do leitor), `LIFEVERSE_FUZZ_SEED` e `LIFEVERSE_FUZZ_MESSAGES` (mensagens absurdas ao servidor) e `LIFEVERSE_LAG_SECONDS`.
- **Imagens WebP de referência:** em `tests/fixtures/webp`, geradas com o Godot antes de ele sair; não há mais gerador no repositório.
- **Pilha completa em WSL** (Postgres, API, supervisor Unity e servidor Linux): foi montada com scripts `e2e/up.sh` e `e2e/down.sh` na pasta temporária da sessão. Esses scripts não estão no repositório; o roteiro está no fim de `DEPLOY_UNITY_ISLANDS.md`.

### Duas travas desta máquina (descobertas em 26/11/2026)
- **O Controle Inteligente de Aplicativos do Windows bloqueia o `LifeVerse.exe` gerado** ("uma política de Controle de Aplicativo bloqueou este arquivo"; eventos 3077 e 3118 em `Microsoft-Windows-CodeIntegrity/Operational`). Enquanto isso, nada que dependa do `.exe` roda nesta máquina. Os testes EditMode e o build funcionam, e o autoteste e a verificação ao vivo rodam **dentro do editor** (ver os comandos acima). É uma proteção do Windows: só o dono decide o que fazer com ela. Vale também para os jogadores: um `.exe` sem assinatura pode ser bloqueado no computador deles (ver a seção 6).
- **O `build-plugins.ps1` não roda sem liberar a política de execução do PowerShell.** Para um só projeto, dá para compilar com `dotnet build` (os alvos estão no próprio script) e copiar a DLL.

- **O mesmo controle já bloqueou DLLs recém-compiladas** dos testes e da API de teste (26/11/2026). Não há o que contornar: avise o dono.

### Regras combinadas com o dono do projeto
- **Fale em português** com ele.
- **Commit e push só quando ele pedir.** O normal é commitar no `main`.
- **Nunca use credenciais reais contra a produção** (`app.lifeverse.euporiagames.com`; antes, `api.nerdplus.com.br`).
- **Peça autorização antes** de qualquer mudança de produção, de banco ou irreversível: migração aplicada em produção, troca do motor de uma ilha, deploy.
- **Nunca mate processos pelo nome;** só o PID que você mesmo iniciou.
- **Faça cada item inteiro** sem perguntar se deve continuar.
- **Atualize sempre a documentação:** depois de cada rodada, `GODOT_PARITY_AUDIT.md` (uma seção "Feito…" com o que foi verificado) e este arquivo.
- **Verifique cada rodada** com os testes EditMode, o autoteste, a verificação ao vivo e, se for visual, fotos com GPU.

### Armadilhas conhecidas
- **Botões:** um `Button` com elementos filhos para de medir o próprio texto. Ícones são desenhados pelo `UiKit.WithIcon`, com `generateVisualContent`.
- **Desenho sem GPU:** o `generateVisualContent` não roda com `-nographics`. Contagens de desenho só podem ser conferidas com GPU.
- **Nome cortado apaga a dica:** quando um `Button` com `text-overflow: ellipsis` volta a caber, a Unity zera o `tooltip` dele. Use `displayTooltipWhenElided = false` em quem tem dica própria.
- **Altura em listas roláveis:** o tema padrão está vazio; sem `overflow: hidden` e `min-height: 0` o conteúdo passa por cima do que está em volta.
- **Autoteste:**
  - no `WorldSyncSelfCheck`, `_shots` é nulo dentro de `Entering`; o `Snap` já se protege;
  - toggles de abas escondidas não disparam eventos de mudança;
  - para dar exemplo de opção indisponível, use uma que o Godot também não tenha (`graphics.vegetation`), nunca uma que o Unity possa ganhar depois;
  - os testes de sentar antigo e de pulo às vezes falham: rode de novo;
  - o clique no menu do chão usa um mouse simulado e falha de vez em quando ("«Sobre este terreno» abrir uma janela"), ao que parece quando a janela do editor perde o foco ou o mouse de verdade se mexe (a causa não foi confirmada): rode de novo sem mexer no computador.
- **Banco:** uma coluna `jsonb` volta reescrita pelo PostgreSQL (`{"a": 1}`, com espaço) e não aceita operações de texto. Para ler um valor, interprete o JSON; para filtrar numa consulta, use `JsonColumn.Text(coluna)`. Os testes em memória não pegam nenhum dos dois erros.
- **Heredoc:** um heredoc no Bash estraga barras invertidas. Use `chr(92)` em Python ou a ferramenta de edição.
- **WSL:** servidores esquecidos no WSL prendem as portas 17777 e 17070 do Windows.
- **IL2CPP:** não há como gerar com IL2CPP nesta máquina (falta o Visual Studio C++). Os builds são Mono.

---

## 1. Produção (precisa de autorização)

### Servidor novo (27/11/2026)

O jogo passou para outro servidor, com banco de dados novo e vazio.

- **API:** `https://app.lifeverse.euporiagames.com`. **Host:** `38.4.141.223` (é o `LIFEVERSE_HOSTNAME` das ilhas).
- **Clientes:** o endereço padrão do jogo foi trocado no código. Um jogo gerado antes ainda procura o endereço antigo; `LIFEVERSE_API_URL` troca sem gerar de novo.
- **Banco vazio:** as três ilhas oficiais nascem no primeiro cadastro. Os IDs de ilha antigos não valem mais.
- **Conferido de fora às 12:44 UTC:** `/health` responde `Healthy` (versão 0.6.0); as três ilhas oficiais foram criadas pelo primeiro cadastro; a "LifeVerse Plaza" está `running`, com sinal de vida recente, e a porta **UDP 7800** responde ao início da conexão. Nesse momento as ilhas ainda eram Godot (ver 1.1).
- **Supervisor conferido (13:10 UTC):** a "Sandbox Island", desligada, ligou sozinha depois de um pedido de entrada feito com a conta do dono (`starting` → `running`), a porta 7800 respondeu e a API entregou o host `38.4.141.223`. A "Plaza" tinha desligado às 12:53:49, cerca de 10 minutos depois de ligar, como no desligamento por inatividade.
- **Não conferido:** o log do serviço de ilhas, andar e conversar dentro da ilha, a "Tropical Island" e duas ilhas ao mesmo tempo (portas 7801 e 7802). O log de um contêiner com a imagem antiga (uma ilha só) repetia 404 às 12:49: falta pará-lo no Easypanel.

### 1.0 Correções da API (implantadas em 27/11/2026)

Achadas ao rodar a API inteira sobre um PostgreSQL local. Foram enviadas (`4a5259f`) e implantadas no servidor novo. Conferido de fora às 12:48 UTC: `/health` `Healthy` e as três rotas novas respondem 401 sem sessão (antes, 404); a "LifeVerse Plaza" seguiu `running` e a porta UDP 7800 respondendo. **Falta conferir lá, com uma conta**, que cada defeito sumiu:

- **Privacidade ignorada:** perfil marcado como privado mostrava biografia e foto e entrava na busca; presença privada aparecia; "mensagens só de amigos" e "de ninguém" não barravam ninguém.
- **Erro 500:** busca e sugestões quando o resultado tinha pessoas; abas Física e Desempenho da ilha; pagamento feito por script; conferência do inventário.
- **Datas com fuso:** um horário enviado com `-03:00` (por exemplo, ao criar um evento) era recusado.
- **JSON inválido** na privacidade do perfil ou nas provas de uma denúncia dava erro 500 em vez de 400.

As rotas novas de privacidade, bloqueados e sessões foram no mesmo deploy.

**Envio de arquivos (resolvido em 27/11/2026):** a API apontava para nomes que não existem (`Name does not resolve`). Funcionou com `ObjectStorage__Endpoint=http://verselife_minio_minio:9000` (o nome interno do serviço; a 9001 é a do painel web) e a correção de `S3ObjectStore.cs` do commit `3f13a5e` (o MinIO recusa `_` no `Host`, segundo relatos); o dono confirmou depois de ajustar. Se voltar a falhar, `getent hosts <nome>` no console do app da API diz se o nome existe.

### 1.0.1 Arquivo repetido entre contas e infraestrutura de envio (implantados em 28/11/2026)

Enviar (ou descompactar) um arquivo igual ao de outra conta dava um item do asset **dela**, com todos os direitos. Corrigido (`backend/Modules/Assets/AssetReuse.cs`): só o arquivo da própria pessoa, da mesma categoria e na versão atual, é reaproveitado. **O dono implantou a API em 28/11/2026**, junto com a Fase 3 de envio; conferido de fora às 19:50 UTC: `/health` `Healthy`, as rotas novas de envio respondem 401 sem sessão e a lista de ilhas Unity responde.

- **Falta conferir lá:** um envio de foto pelo jogo, com uma conta.
- **Falta rodar** `scripts/diagnostics/items-from-shared-uploads.sql` no banco de produção (só leitura) para ver se alguém recebeu item assim. O que fazer com as linhas encontradas é decisão do dono; nada é apagado sozinho.

### 1.1 Ilhas Unity (no ar desde 27/11/2026)

- Pacote do servidor Linux publicado como pré-lançamento na tag `unity-server-20261127` (SHA-256 `9a08579be897fbaef5740d065b8fca044156e40620ea57200022c92ffd74a72b`). Um pacote novo só é preciso quando o código do servidor de ilha mudar (`powershell -File scripts/package-unity-server.ps1`).
- O dono trocou o serviço no Easypanel e passou as ilhas para `unity` no banco. O serviço antigo precisou ser apagado e recriado (o contêiner Godot nunca era substituído). A "LifeVerse Plaza" ficou `running`, a porta UDP 7800 aceitou o protocolo Unity e **o dono entrou pelo jogo (no editor da Unity) e confirmou que funcionou**, e depois jogou nela.
- Passo a passo: `DEPLOY_UNITY_ISLANDS.md`. Segredos colados no chat durante a implantação ainda precisam ser trocados.

**Nunca provado:**
- conversa, voz, outra ilha ou duas ilhas ao mesmo tempo (portas 7801 e 7802) na produção;
- horas seguidas de uso (memória, vazamento);
- a renovação do token de 15 minutos durante uma sessão longa contra a API real.

## 2. Aposentar o Godot (feito no repositório em 27/11/2026)

Feito: os scripts Lua foram para `unity/UnityIslandServer/Core/Scripting`; os arquivos que o jogo usa foram para `assets/`; `client/`, `island-server/`, o modo Godot do supervisor, o CI e as ferramentas do Godot saíram; a versão mínima do cliente passou a `0.7.0` em `backend/appsettings.json`.

**API reimplantada (27/11/2026, 17:23 UTC, conferido de fora):** `/health` `Healthy`, `/client/release` pede `0.7.0`, as três ilhas oficiais são `unity` e nenhuma `godot`. Estavam `suspended`; às 18:01 UTC, durante o teste do dono, a "LifeVerse Plaza" estava `running` com sinal de vida recente, então **o supervisor segue ligando ilhas depois do commit `dc35fe5`** (de fora não se sabe se o serviço dele foi reconstruído).

O que falta:
- **Apagar o app antigo `island`** no Easypanel, se ainda existir: o Dockerfile dele (`island-server/Dockerfile`) não existe mais, e um novo deploy falharia.
- **Publicar o instalador Unity** como o oficial (seção 6).
- As sobras locais das pastas `client/` e `island-server/` (caches do Godot, `export_presets.cfg`, `LifeVerse.Client.sln`, nunca estiveram no git) foram apagadas nesta máquina a pedido do dono. Em outra máquina elas podem continuar lá; o `.gitignore` as esconde.
- A API ainda aceita o motor `godot` e ele é o padrão da coluna no banco. Tirar isso pede uma migração em produção; não há ganho agora.

## 3. Funcionalidades do Godot que ainda faltam no cliente Unity

Os itens 3.1 (avisos imobiliários), 3.2 (comprar dentro da busca), 3.3 (ícones das conquistas), 3.4 (reencaixe de roupa com esqueleto), 3.8 (voz desligada pelo terreno) e 3.9 (sincronizar as configurações) foram feitos; o detalhe está em `GODOT_PARITY_AUDIT.md`. A numeração dos que ficaram foi mantida.

**Comparação de 27/11/2026:** três rotas que o Godot usava não tinham uso no Unity (`/inventory/items/{id}/contents`, `/huds` e `/worlds/welcome`) e faltavam alguns recursos. No mesmo dia foram feitos o **3.12** (pré-visualizar item), o **3.13** (conteúdo de construção), o **3.14** (andar com duplo clique no chão), o **3.15** (hora e clima só neste computador), o **3.16** ("Primeiros passos"), o **3.17** (redefinir a câmera, R) e o **3.19** (Ilha de Boas-vindas pelo menu). A comparação foi por busca no código (`git show 177c0c1:client/Scripts/...`) e não cobriu cada tela em detalhe.

- **Menu do chão (botão direito):** refeito em 27/11/2026 (ver `GODOT_PARITY_AUDIT.md`). **Os menus do botão direito sobre pessoas, objetos, o próprio avatar e itens não foram comparados com os do Godot** (`ContextInteraction.cs`); ainda faltam no chão comprar ou alugar direto do menu, "selecionar terreno" arrastando e "criar objeto aqui".
- **Fotos (27/11/2026):** perfil, grupo e ilha têm botão para enviar uma imagem do computador ou escolher do inventário, e a busca mostra as três. Imagens que são endereços de outros sites continuam não aparecendo na busca, por escolha de privacidade. A capa de grupo (campo `coverUrl`, endereço https) segue só como endereço.
- **3.18 Editor visual de HUD** (montar, guardar e equipar um HUD; `HudEditor.cs` no Godot, `/api/v1/huds` na API): **não foi feito**; é pouco usado, combinar com o dono antes.
- **O dono testou os recursos novos no editor (27/11/2026) e confirmou que funcionaram.** Não foi detalhado quais prévias ele viu com arquivos do inventário (nos testes automáticos foram arquivos de teste). O instalador de 28/11 já traz estes recursos; falta o dono vê-los na versão instalada.

- **Controles de andar (decidido em 27/11/2026: ficam como estão no Unity):** A/D andam de lado em relação à câmera e S vira o corpo e volta andando; Q abre o menu radial. No Godot, A/D giram, Q/Z dão o passo de lado e S anda de costas. A diferença é de propósito; não mudar sem o dono pedir.
- **Corrida na diagonal (27/11/2026):** corria travada; corrigido no cliente (desenho entre os passos de movimento e correções mais suaves da ilha) e o dono confirmou no editor que ficou boa. Não precisa de deploy do servidor.
- **3.3, uma ressalva:** o pedido citava também ícones nas conquistas do **grupo**, mas nem o servidor nem o Godot têm conquistas de grupo. Não há o que desenhar.

- **3.5 (rosto):** conferido no Godot: os sliders do rosto agem **só no corpo simples**, não num corpo GLB próprio (lá só há os do corpo). O que faltava no Unity era o rosto do corpo simples (nariz, boca, queixo, sobrancelhas, largura da cabeça), e foi feito.
- **3.7 (primeira pessoa):** feito como no Godot (o corpo inteiro é desenhado, menos a cabeça e o que está nela; o corpo vira para onde se olha). Os dedos só foram vistos num corpo sintético: falta um corpo de pessoa com ossos de dedo.
- **3.10 (WebP):** feito, em C# puro (`World/Webp`), com e sem perdas e com transparência, conferido pixel a pixel contra o Godot em 56 imagens. De uma animação só o primeiro quadro é lido.

### 3.6 Guarda-roupa do homem que vem com o jogo
- **O problema:** os arquivos das peças do corpo padrão do homem não estão no repositório. O Godot as lê de `BuiltInWearables` e de um catálogo.
- **O que fazer:** conseguir os arquivos com o dono do projeto e então ligá-los em `Avatar/BuiltInBodies.cs` e `AvatarWardrobe`.

### 3.11 Convites de teleporte como opção
- O Unity **tem** convites de teleporte (`UI/LiveEvents.cs`).
- A opção `world.teleport_invites` do catálogo veio do Godot marcada "o jogo ainda não tem convites".
- **O que fazer:** decidir com o dono o que a opção controla (por exemplo, aceitar convites só de amigos) e ligá-la.

## 4. As 19 opções do catálogo que o cliente Unity ainda não cumpre

Elas aparecem desligadas, com o motivo do Godot. A lista sai de `UI/SettingsCatalog.Generated.cs` (os que têm `Unavailable`). Quase todas dependem de **servidor** ou de **decisão de produto**, não só do cliente:

- **Precisam de serviço novo:**
  - `chat.translate`: tradução;
  - `advanced.error_report`: relatórios de erro;
  - `general.language` e `general.date_format`: internacionalização.
- **Precisa de decisão:** `notifications.sound`. O Unity já toca um som em todo aviso (quando "Sons da interface" está ligado), e a opção do catálogo começa **desligada**. Decidir se ela passa a mandar no som dos avisos (e os avisos ficam mudos por padrão) ou se soma ao que existe.
- **Precisam de trabalho no cliente ou de decisão** (as de limite de download, uso de CPU e GPU, verificação dos arquivos e legendas já funcionam; as legendas dizem quem fala e que sons tocam, sem transcrever a fala):
  - `accessibility.screen_reader` (o motor não fala com leitores de tela; precisaria da voz do Windows por um plugin nativo);
  - `perf.preload_assets`: a descrição fala em baixar antes os arquivos das ilhas **favoritas**. O Unity só pré-carrega a ilha de destino (`AssetPreloader`). Ligar a opção a isso mudaria o sentido dela e, como começa desligada, desligaria o pré-carregamento de hoje;
- **Sem sentido hoje** (ficam como estão, a menos que o produto mude):
  - `general.start_place`;
  - `privacy.script_permissions` e `scripts.revoke`;
  - `world.restricted_warnings`;
  - `scripts.theme`;
  - `accessibility.text_scale`;
  - `accessibility.flashes`;
  - `graphics.vegetation`;
  - `avatars.texture_quality`;
  - `perf.shader_cache`;
  - `voice.noise_suppression`: só se houver um filtro de ruído.

Mais duas que só o Unity não cumpre, com o motivo na tela: `audio.output_device` (o motor sai sempre pelo dispositivo padrão do Windows) e `interface.side_bar` (o cliente Unity não tem barra lateral).

**Privacidade e sessões (feitas):** quem vê a presença, quem manda mensagens, quem convida para grupos, quem pede amizade, a lista de bloqueados e as sessões abertas ficam em **Configurações → Privacidade e sessões** (`UI/AccountPrivacyWindow.cs`; no servidor, `Modules/Users/PrivacyChoices.cs` e `Modules/Identity/AccountSessions.cs`). Ficam de fora:
- uma sessão encerrada perde o acesso no pedido seguinte; não foi verificado se uma ilha ou o canal de avisos já abertos por ela são derrubados.

## 5. Aparência: diferenças que ainda se veem

Céu, nuvens, pôr do sol, chuva, tempestade, noite, mar, chão e a vista debaixo d'água seguem o Godot (céu próprio em `World/Resources/LifeVerse/IslandSky.shader`, neblina do tempo em `IslandFog.shader`). As fotos lado a lado, das nove vistas, estão em `img/compare/`. O que ainda difere ou não foi visto:

- **Nuvens:** o desenho do ruído é outro (o Unity não tem o mesmo gerador), então as manchas não coincidem uma a uma.
- **Chão visto rente:** na vista da praia saía um pouco mais claro que no Godot; não foi medido de novo.
- **Desempenho:** o mar, o chão, o céu e a neblina não foram medidos (o `-lifeverse-benchmark` precisa do player). Também não houve comparação lado a lado com o Godot, e só uma placa de vídeo foi usada (RTX 2060 SUPER).
- **No player gerado:** as fotos foram tiradas no editor.

## 5.1. Interface: o que ainda falta em relação ao Second Life

**Direção de arte (27/11/2026):** o dono escolheu a **Varanda** entre três protótipos (`docs/ui-directions/README.md`) e ela **está no jogo**: HUD, conversa, mini-mapa, avisos, nomes, menu radial, janelas, entrada e carregamento, com papel claro de dia e escuro à noite (**Configurações → Interface → Aparência da interface**). **Falta:**

- **o dono usar de verdade**, com mouse e teclado, e dizer o que ajustar;
- as janelas ganharam as cores e as letras, mas **a organização por dentro é a antiga** (formulários, o inventário em lista); redesenhá-las é a próxima etapa;
- os ícones de dentro das janelas: os 19 que têm o mesmo desenho na Varanda (configurações, pessoas, ajuda, enviar, fechar, moeda, mapa, câmera, foto, informação, chat, microfone, inventário, busca, construir, avisos, voltar, mover) já saem nesse estilo; os outros cerca de 90 continuam de linha (1/12/2026);
- o medalhão agora mostra a foto do perfil (a inicial só quando não há foto) e a busca de novo ao trocar a foto;
- os nomes longos da barra encolhem de 13 até 10 para caber, em vez de terminar em «…» (a dica continua com o nome inteiro);
- ver em 1440p, 4K e 32:9, no player gerado, e as animações em movimento.

A organização continua a de um mundo como o Second Life, com tamanho das janelas guardado, barra de ferramentas embaixo ou numa borda, conversas particulares e de grupo em abas e o inventário também como árvore. Ainda faltaria:

- **Janelas:** não há "destacar" abas. O encaixe entre janelas e nas bordas existe (Shift arrasta sem encaixar), mas só foi testado pela regra, não com o mouse.
- **Barra de ferramentas:** é uma só (o Second Life permite várias, cada uma com os seus botões).
- **Conversas:** o histórico é o que a API guarda; o nome de quem escreve num grupo depende de a notificação ao vivo trazê-lo.
- **Verificado só no editor** (1280×720, 1366×768, 1920×1080 e 2560×1080).

## 5.2. Importação de modelos (conferida em 28/11/2026)

Entrada no jogo: **Construir (B) → modo Criar (o cubo) → Importar modelo** (ou o menu **⋯**) (GLB, glTF com arquivos ao lado e DAE); a animação de um modelo colocado fica em **Construir → Recursos**. Corrigidos em 28/11/2026: texturas de DAE (procura por nome, TGA e BMP), controle de animação e a janela de importar. Falta: A janela foi trocada pela da Fase 4 de upload (item 5.5).

- **Arquivos reais:** testar exportações do Blender, do SketchUp e de outros programas; os testes usam modelos pequenos feitos para eles.
- **Um modelo animado numa ilha de produção**, para ver que o servidor grava o começo da animação e todos veem o mesmo ponto.
- Roupas, corpo e animações de avatar aceitam só `.glb`.
- Um modelo recém-colocado fica parado até a pessoa ligar a animação.

## 5.3. Scripts, anexos, HUD e animações do avatar (conferido no código em 28/11/2026)

Existem: scripts Lua em objetos da ilha (**Construir → aba Conteúdo → Scripts**, ou botão direito no objeto → Scripts); **Anexos do corpo** (60 pontos, 8 deles na tela); painéis de script (`hud.*`); **Avatar → Animações próprias**.

Corrigidos em 28/11/2026: os outros veem na hora a roupa, o corpo, a animação e o anexo trocados numa ilha; as animações próprias tocam em todos os estados que a janela oferece (sentar, sentar no chão, levantar, aterrissar e os gestos); **Vestir um objeto** lê o inventário inteiro e tem busca. Falta:

- **Animação própria em corpo `human_a`/`human_b`:** nenhum arquivo toca; só nos corpos com esqueleto (`lifeverse_man` ou próprio).
- **Aterrissar e levantar** só tocam quando a pessoa fica parada em seguida (andar logo depois corta a animação), e só quem tem a versão nova do jogo as vê.
- **Ver em produção** a troca de roupa e de anexo com duas pessoas numa ilha.
- ~~**HUD de anexo é só figura**~~ (resolvido em 8/12/2026, ver [docs/hud/HUD.md](../hud/HUD.md)): a HUD é o objeto 3D de verdade numa câmera ortográfica própria, recebe cliques por peça, roda os scripts do objeto e tem editor, menu e recuperação. **Falta:** implantar a API e a ilha, publicar o pacote e testar com mouse numa sessão real.
- **Scripts não trocam as animações do jogo:** `avatar.playAnimation` só aceita `wave` e `dance`, com a pessoa parada.
- **Editor de HUD** (3.18): a API tem `/api/v1/huds`, o cliente Unity não usa.

## 5.4. Construção como no Second Life (Fases 1 a 3 feitas em 28/11/2026)

Pesquisa e auditoria: [mapa de coordenadas](../design/build-editor-coordinate-map.md) (489 componentes, com [JSON](../design/build-editor-coordinate-map.json)) e [matriz de fidelidade](../design/build-editor-feature-parity.md) (118 funcionalidades). [Protótipos aprovados](../design/build-editor/README.md). As cinco propostas da matriz e as três decisões dos protótipos foram aceitas pelo dono.

A janela do jogo já é a nova (`UI/BuildTool/`): cinco modos, cinco abas, o terreno dentro dela (`B` e `T` abrem a mesma janela) e as janelas de grade, cor, textura, mídia, luz, grupo, alinhar, guardar e limites. O que era das abas antigas e não existe no original está no menu **⋯**, à direita dos cinco modos, ou ao lado do que completa. O que ainda não existe aparece apagado, com o motivo ao passar o mouse.

Falta:

- **Fase 4 (editor 3D):** selecionar e mover o conjunto vinculado (o último escolhido é a raiz) e **Editar partes**; arrastar o próprio objeto (modo Mover); alças, planos e anéis; esticar de um lado só; Shift para copiar e criar copiando a seleção; atalhos do Second Life na frente dos gestos; copiar e colar propriedades; grade desenhada; destaque de faces e várias faces; pipetas.
- **Fase 5:** objetos flexíveis; rotação, mapeamento planar e alinhamento de textura; materiais PBR como itens; notas no conteúdo; executar a ação ao clicar; desenhar os donos no chão.
- **Criar clicando (feito em 28/11)** vale para as formas. **Importar modelo** e **Do inventário** ainda aparecem à frente da pessoa. Clicar na água cria no chão do fundo.
- **Mostrar o último dono:** a API já guarda e envia (`LastOwnerUserId`); a janela não mostra.
- **Um componente do mapa de construção está no lugar errado:** `Parcel_Exp_Color` (aba de segurança da mídia) é preso à borda direita no original (x 313, não 31). O gerador foi corrigido; o mapa da construção não foi regenerado.
- **Pede autorização (banco, API ou protocolo):** "Exibir na busca"; aplicar o terreno a uma área; tetraedro, semicilindro e semicone; formato do oco; gravidade e densidade.
- **Na janela de hoje:** cobre o cartão da ilha e a área do chat (o chat fica recolhido enquanto ela está aberta); em telas baixas a parte das abas rola; o quadro do tutorial fica ao lado e passa sobre a barra do alto.
- **Conferir com mouse e teclado de verdade:** o clique que cria (e o contorno amarelo seguindo o cursor), as barras de rolagem arrastadas, o clique no nome da ilha, arrastar a câmera no modo Foco, arrastar no seletor de cor, rolagem, duplo clique numa textura, dicas dos itens apagados; e ver no jogo gerado.
- **Capturas do visualizador atual em tamanho real**, para conferir as posições.
- **Fases 6 e 7** (multiplayer e persistência; validação final com o relatório pedido).

## 5.5. Importação e upload de assets como no Second Life (Fases 1 a 3 e a primeira rodada da 4, em 28/11/2026)

Pesquisa e auditoria, sem mudar o jogo: [mapa de coordenadas](../design/asset-upload-coordinate-map.md) (360 componentes em 9 janelas, com [JSON](../design/asset-upload-coordinate-map.json)) e [matriz de fidelidade](../design/asset-upload-feature-parity.md) (144 funcionalidades, achados, bibliotecas candidatas e as decisões D1–D10).

- **Arquivo repetido entre contas:** reproduzido, corrigido e implantado em 28/11/2026 (item 1.0.1).
- O envio não tem limite de frequência, e nada preenche as miniaturas.
- **Fase 2 aprovada em 28/11/2026:** [22 capturas, comparativos e outras resoluções](../design/asset-upload/README.md): organização, menu, as nove extensões e telas baixas. As janelas de produção não mudaram; entram com cada tipo. Faltam capturas do visualizador em tamanho real para os comparativos.
- **Fase 3 feita (P1–P6 aprovados) e implantada:** [projeto e o que foi feito](../design/asset-upload-infrastructure.md). Tabela nova, cotação, cobrança, histórico e limite no servidor; no cliente, o fluxo com cotação e progresso e o fim do limite de 30 segundos para arquivos. Todos os preços em zero.
- **Falta da Fase 3:** limites de arquivo configuráveis, leitura do arquivo para disco, tela de preços, rótulo da cobrança na carteira, limpeza de órfãos. `GET /api/v1/inventory/items` ignora `assetId`.
- **Envios gratuitos por enquanto (decisão do dono em 28/11/2026):** os preços são zero no código e nenhum arquivo de configuração define outro valor; em produção só mudariam com variáveis `Economy__Uploads__*` no app da API, e o dono confirmou em 28/11/2026 que não há nenhuma. Antes de cobrar: só a janela de modelo nova sabe confirmar um valor; as demais teriam os envios recusados.
- **Fase 4 (enviada ao GitHub e com a API implantada pelo dono em 28/11/2026; falta gerar o instalador com o jogo novo):** [a janela de modelo nova e as fotos](../design/asset-upload/fase-4/README.md) e os [níveis de detalhe guardados](../design/asset-upload-lod-format.md) (opção B aprovada: banco, API, envio e uso no mundo). Conferido de fora às 23:27 UTC: `/health` `Healthy`; a descrição pública da API (`/openapi/v1.json`) já traz os níveis na cotação, ou seja, é a versão nova, que só atende depois de aplicar a migração; as rotas de envio, download e manifesto respondem 401 sem sessão. **Falta conferir lá, com uma conta:** enviar um modelo com níveis e vê-los de longe numa ilha.
- **Falta da Fase 4, esperando decisão:** simplificador para gerar níveis (o meshoptimizer aprovado não pôde ser montado: sem compilador C++ e com o Controle de Aplicativo Inteligente ligado); biblioteca de cascos (CoACD ou V-HACD, teste isolado); fórmula dos pesos; posições de juntas.
- **Níveis, o que não foi feito:** o arquivo do Alto é sempre baixado; níveis carregados ficam na memória com o objeto; pacotes e versões novas não levam níveis.
- **Colisão de modelo importado não funciona como o nome diz:** com "Malha exata" (o padrão) o jogo não colide com o modelo e as pessoas o atravessam; com "Convexa" a ilha usa a caixa. O Godot criava a colisão exata no cliente; o Unity não cria (`shared/Networking/ObstacleField.cs`). A dica da opção "Colisão de modelos importados" nas Configurações ainda promete entrar em casas.
- **Depois:** o resto da Fase 4, animações, imagens e materiais, sons, multiplayer e validação.
- Preços, limites, bibliotecas e mudanças de API, banco e armazenamento dependem de aprovação.

## 5.6. Perfil, foto da ilha e busca de lugares (aplicado em 28/11/2026)

Aprovado pelo dono e aplicado no Perfil, em **Gerenciamento da ilha · Geral** e em **Busca · Lugares**, com a foto quadrada grande; sem mudança de API ([o que mudou, com fotos](../design/perfil-ilha-busca/README.md)).

**Falta:**
- gerar o instalador com o jogo novo;
- usar à mão (mouse, teclado, texto grande, contraste alto) e com fotos reais;
- as fotos são carregadas no tamanho enviado (até 8 MB cada): uma grade com muitas fotos grandes gasta bastante memória de vídeo; reduzir ao receber resolveria;
- terrenos (lotes) sem foto na busca: pede mudança na API (`SearchIndexer.ApplyParcelsAsync`) e deploy, fora do pedido.

## 5.7. Atualização automática do jogo (feita em 28/11/2026, API implantada; falta publicar uma versão)

Pedido do dono: publicar uma versão só enviando o `.exe`, com tela obrigatória para quem já tem o jogo. Feito no código: aba **Versão do jogo** no `/admin`, API que guarda e entrega o instalador (sem migração), tela de atualização que baixa, confere, instala e reabre, e `build-unity-client.ps1 -Version`. [Passo a passo](../UPDATES.md).

**Falta:**
- gerar a `0.7.1` e publicá-la (a API está implantada; `ClientRelease__PublicBaseUrl` só se confere com uma versão publicada, e o envio ao MinIO nunca rodou em produção);
- **nunca foi feita uma atualização de verdade** (instalador executado sobre um jogo instalado, com a permissão do Windows): testar num computador antes de publicar como obrigatória;
- assinar o instalador (Controle de Aplicativo Inteligente);
- entrar no painel `/admin` ainda pede o token de acesso colado à mão;
- apagar instaladores antigos do armazenamento; a API não recusa o login de versões antigas.

## 5.8. Painel separado (feito e publicado em 28/11/2026)

Pedido do dono: tirar o painel da API, serviço de frontend próprio, login normal e telas conforme a conta. Feito em `web/panel` (visual do jogo; código MFA só para administrador; usuário comum com conta, carteira, ilhas, social, inventário e download). [Passo a passo](../PANEL.md).

**Falta:**
- enviar capa e foto pelo navegador, cadastro e "esqueci a senha", se o dono quiser;
- o administrador usa o mesmo código fixo do servidor; um aplicativo autenticador por pessoa seria mais seguro.

## 5.9. Visão em primeira pessoa (corrigida em 28/11/2026; no pacote 0.7.2, ainda não publicado)

A câmera segue a cabeça animada em todos os movimentos, só a cabeça some do corpo, quem nada fica com a cabeça fora da água e o mar deixa de pintar de branco quem está dentro dele. Fotos: [chão antes](../design/primeira-pessoa/antes-chao.jpg) e [depois](../design/primeira-pessoa/depois-chao.jpg); [ar e água antes](../design/primeira-pessoa/antes-ar-e-agua.jpg) e [depois](../design/primeira-pessoa/depois-ar-e-agua.jpg).

**Falta:**
- jogar com o teclado e o mouse e dizer o que ainda incomoda (as fotos são de poses tiradas pelo programa);
- **nadando ou voando para a frente os braços quase não aparecem:** a animação os mantém junto ao corpo (nadando, 7 a 20 cm abaixo da água). Mostrá-los pede animações próprias de primeira pessoa;
- visto de fora, sentar no chão deixa o personagem **flutuando** cerca de meio metro (já era assim);
- o corpo do jogo continua sem roupas.

## 5.10. Atualização automática (corrigida, vista funcionando e publicada em 29/11/2026)

**Causa do laço:** o jogo baixava o instalador para `persistentDataPath` (`AppData\LocalLow`), que o Windows marca com integridade **baixa**; o instalador rodava assim e encerrava sem fazer nada. Os instaladores ficam agora em `%LOCALAPPDATA%\LifeVerse\updates`. A mudança de pedir a permissão com `runas` (de uma explicação errada) impedia o início do instalador e foi retirada.

**Visto neste computador:** um jogo 0.7.4, ligado a um servidor de teste local, baixou a 0.7.5, instalou e o jogo instalado abriu sozinho.

**Falta:**
- 0.7.5 publicada como obrigatória (29/11/2026); **quem está na 0.7.3 ou antes instala uma vez à mão**, baixando pelo navegador;
- ver a primeira atualização vinda da produção (a próxima versão depois da 0.7.5);
- o instalador não é assinado: com o Controle de Aplicativo Inteligente ligado, o Windows o bloqueia (visto nesta máquina em 28/11/2026).

## 5.11. Locomoção dos avatares e atmosfera (Fase 1, auditoria, feita em 29/11/2026)

Pedido em 8 fases. Estado atual, problemas, os 55 estados, recursos gratuitos e decisões em [AUDITORIA.md](../locomocao-atmosfera/AUDITORIA.md).

**Decidido em 29/11/2026:** fases aprovadas, download do Universal Animation Library, assets gratuitos, protocolo novo com versão e validação quando preciso; nada pago, sem trocar o sistema de avatares.

**Fase 2 (andar, correr, direções, giros, pés, sentar no chão) feita, só no jogo, não publicada:** [relatório, vídeo e medições](../locomocao-atmosfera/FASE-2.md).

**Fase 3 (pulos, quedas, aterrissagens, som, poeira, câmera opcional) feita, só no jogo, não publicada:** [relatório e vídeo](../locomocao-atmosfera/FASE-3.md).

**Fase 4 (agachar com teste de teto, assentos decididos pela ilha e definidos pelo construtor, direção do corpo, protocolo 13) feita, não publicada:** [relatório e vídeo](../locomocao-atmosfera/FASE-4.md). **Publicar jogo e servidor de ilha juntos**, com o jogo novo como versão mínima; a API e o banco não mudam.

**Fase 5 (voo: decolagem, direções, voo rápido a 14 m/s, curvas, freio, queda e pouso) feita, não publicada:** [relatório e vídeo](../locomocao-atmosfera/FASE-5.md). O voo rápido é física compartilhada: publicar o servidor de ilha junto.

**0.8.0 preparada em 29/11/2026; jogo publicado, no `main` e enviada ao GitHub:** instalador e pacote do servidor Linux em `artifacts/unity-0.8.0/`; [passo a passo](../locomocao-atmosfera/PUBLICAR-0.8.0.md). O dono decidiu publicar sem medir o FPS (29/11/2026). **Falta:** medir o FPS com os outros programas fechados (a medição saiu com outro jogo usando a placa de vídeo).

**URGENTE, 30/11/2026 ~18:45 UTC:** o servidor de ilha em produção não respondeu nas portas UDP 7800 a 7802 (duas tentativas); ninguém entra em ilha assim, em nenhuma versão. Ver o serviço das ilhas no Easypanel.

**29/11/2026 18:09 UTC:** o jogo 0.8.0 foi publicado, mas o servidor de ilha em produção ainda era o antigo (protocolo 12). Atualizar o serviço das ilhas ([passo 3](../locomocao-atmosfera/PUBLICAR-0.8.0.md)) e conferir de novo.

**Janela de arquivos do Windows nos envios (29/11/2026; verificada no jogo montado em 30/11/2026, em janela e em tela cheia exclusiva):** no `main` (6f595bc) e enviada ao GitHub em 30/11/2026. **Instalador 0.8.1 pronto, não publicado:** [passo a passo](../locomocao-atmosfera/PUBLICAR-0.8.1.md); falta o dono enviá-lo no painel e uma pessoa experimentar com o mouse. Falta também: escolher vários arquivos de uma vez e um botão para colocar na ilha um modelo que já está no inventário.

**Instabilidades de testes vistas (existem sem as mudanças ou fora delas):** `SixtyFourPlayersPlayThroughABadNetwork` falha às vezes (um jogador sem a mensagem de chat; igual no código anterior); o autoteste do mundo falha com `-lifeverse-world-shots` no menu do botão direito (a câmera das fotos deixa um objeto na frente) (o passo da música da ilha, que falhou duas vezes, foi corrigido na Fase 5).

**Falta:**
- Ouvir o baque e sentir a câmera numa sessão real; som por tipo de chão; respingo na água.
- Animações que melhorariam: corrida de costas, passos laterais, giros no lugar, partida e parada (lista do Mixamo no relatório).
- Deslizamento nas trocas bruscas (andar para correr, de costas para o lado, giro de 180°).
- Benchmark de FPS com corpos completos no jogo montado.
- Animação de agachado de costas e de lado; abaixar e levantar do chão; mostrar os assentos no mundo na janela do construtor.
- Som de vento e rastro no voo rápido; animações próprias de voo.
- Fases 6 em diante: horário da ilha igual para todos, céu, sol, lua, desempenho, o que resta de rede e validação.

## 5.12. Sentar, levantar e HUDs de objeto (8/12/2026; publicado na 0.9.14 em 9/12/2026)

- **Depois da 0.9.14 (9/12/2026, sem commit):**
  - **Inventário compacto:** botões, abas, campos e linhas menores, só nessa janela (classe `lv-inventory` em `Theme.uss`). Pastas e itens da árvore têm a mesma altura (até 32 px), e o campo de busca não empurra mais os botões do alto para fora da janela.
  - **Escolha do ponto da HUD:** agora é um desenho da tela com os oito pontos no lugar real, mostrando quantas HUDs já há em cada um (`UI/HudPointPicker.cs`).
  - **Verificações novas no autoteste:** os oito pontos dentro do desenho, sem um cobrir o outro e cada um no seu lugar; o clique escolhe o ponto; as linhas do inventário com a mesma altura; botões de até 30 px; nenhum texto transbordando; os botões do alto e de baixo inteiros.
  - **Resultado:** autoteste com GPU aprovado com 484 verificações, e EditMode com 497 de 499 (os 2 de sempre pulados). Fotos: [escolher o ponto](../hud/hud-escolher-ponto.png) e [inventário compacto](../hud/inventario-compacto.png). Falta gerar um pacote novo (0.9.15) para chegar aos jogadores.


- **Sentar e levantar** ([docs/sentar/SENTAR.md](../sentar/SENTAR.md)):
  - o botão Levantar;
  - a câmera com W A S D sentado;
  - `avatar.sit`, `avatar.stand` e `avatar.seatedOn`;
  - os modos de controle do assento (`seat.*`, `on_seat_input`).
- **HUDs de objeto** ([docs/hud/HUD.md](../hud/HUD.md)):
  - a camada ortográfica 3D;
  - o editor com alças e propriedades;
  - o menu do botão direito;
  - "Anexar à HUD" no mundo e no inventário;
  - a API Lua `attachment.*` com os eventos `on_hud_*`;
  - os scripts da HUD rodando na ilha.
- **Precisa de autorização:**
  - implantar a API, que tem as rotas novas `PATCH /api/v1/users/me/avatar/attachments/{id}/hud` e `GET /api/v1/platform/avatars/{id}/hud-scripts`;
  - implantar o servidor da ilha;
  - publicar um pacote novo do jogo.
- **Verificado em 9/12/2026:**
  - autoteste com GPU: 482 verificações aprovadas, com fotos;
  - suítes inteiras da ilha (103) e da API (2929), Wire (33) e EditMode (496 de 498).
- **Corrigido nesta rodada:**
  - as HUDs não apareciam na imagem: faltavam o culling próprio, o teste de profundidade e o desenho sem luz;
  - as imagens das peças de construções usadas como anexo não carregavam;
  - o duplo clique no chão tinha deixado de andar (erro da rodada anterior).
- **Falta:**
  - teste com mouse e teclado numa sessão real;
  - o caminho "Pegar → Anexar à HUD" com a ilha e a API de verdade;
  - passageiros de veículo.

## 6. Build, distribuição e CI

- o passo do autoteste que clica no chão ("Sobre este terreno") falhava com a **janela do jogo atrás de outra** (o Unity não entrega o clique à interface); corrigido em 29/11/2026: nesse caso o teste entrega o clique ao próprio menu. Ainda: quando o autoteste falha, o jogo montado fica aberto em vez de encerrar;
- **IL2CPP nunca verificado:** falta o Visual Studio C++ nesta máquina.
  - `BuildClient.BuildWindowsIl2cpp` já confere os pré-requisitos, e há um `link.xml`;
  - riscos: MoonSharp (reflexão), Concentus e `System.Text.Json` sendo cortados no build.
- **Instalador:**
  - **29/11/2026:** pacote **0.7.3** em `artifacts/unity-0.7.3/` (primeira pessoa e correção da atualização), gerado antes do commit. Jogo extraído: verificação sem janela e autoteste do mundo (406); EditMode 297. Publicado como **obrigatório** em 29/11/2026. **Falta** instalar à mão e depois ver a atualização automática para uma versão seguinte;
  - **29/11/2026:** pacote **0.7.2** em `artifacts/unity-0.7.2/` (primeira pessoa corrigida), gerado antes do commit das mudanças. Jogo extraído: verificação sem janela, autoteste do mundo (404) e fotos de primeira pessoa; EditMode 297. **Falta** testar jogando e publicar;
  - **28/11/2026:** pacote **0.7.1** em `artifacts/unity-0.7.1/` (a primeira versão com a tela de atualização), do commit `5917524` mais o número da versão. Jogo extraído: verificação sem janela e autoteste do mundo (404); EditMode 293. Publicado pelo painel como **obrigatório** (28/11/2026). **Falta** instalar e ver um jogo 0.7.0 atualizar;
  - **27/11/2026:** pacote 0.7.0 gerado em `artifacts/unity-0.7.0-20261127/` (zip, instalador, `SHA256SUMS.txt`, `release.json`; a pasta `artifacts/unity-0.7.0` é de 20/11 e aponta para a API antiga). O zip extraído foi conferido contra a lista do jogo (230 arquivos) e o `LifeVerse.exe` dele passou na autoverificação sem janela nesta máquina;
  - **28/11/2026:** pacote 0.7.0 novo em `artifacts/unity-0.7.0-20261128/`, do commit `a2adc4e` (Varanda, importação de modelos e correções do avatar). Os 230 arquivos do zip conferem com a lista do jogo, e o jogo extraído passou na autoverificação sem janela e no autoteste do mundo com janela (374). A versão continua 0.7.0, a mesma do pacote de 27/11: o aviso de atualização não distingue os dois;
  - `installer/LifeVerse.iss` com `/DEdition` gera o instalador Unity, que **nunca foi instalado** (pede administrador e regras de firewall);
  - falta testar instalar, jogar pela versão instalada e atualizar por cima;
  - `scripts/build-unity-client.ps1 -Installer`. Nesta máquina a política de execução do PowerShell bloqueia scripts: o pacote de 27/11 foi montado com os mesmos passos, um comando por vez.
- **Launcher:** adaptar o launcher (`launcher/`) e o manifesto ao formato do build Unity (risco R17).
- **CI** (visto no GitHub em 27/11/2026, commit `dc35fe5`):
  - passam: protocolo e servidor de ilha, a construção do estágio do supervisor da imagem e a compilação dos plugins no Linux;
  - falha o `ci.yml` em `dotnet build LifeVerse.slnx`: ele não roda antes o `build-plugins.ps1` (a parte `netstandard2.1` não acha `LifeVerse.Shared`), então os testes da API nem rodam. Já falhava antes de o Godot sair;
  - os testes e o build da Unity são pulados sem os segredos `UNITY_LICENSE` e afins (licença Unity em CI), e por isso o trabalho de pacote falha ao baixar um build que não existe;
  - os testes do servidor de ilha falharam no CI do commit anterior (`177c0c1`) e passaram neste: podem ser instáveis lá;
  - o build do servidor Linux não está no CI.
- **Avisos de licença:** o build copia `Assets/LifeVerse/Legal/THIRD-PARTY-NOTICES.txt` para junto do jogo, e um teste exige que toda DLL nova esteja nele. O instalador de 28/11 o leva (aparece na compilação); falta ver o arquivo numa instalação.
- **Assinatura do executável:** o `.exe` não é assinado, e o Controle Inteligente de Aplicativos do Windows 11 pode bloqueá-lo (aconteceu na máquina de desenvolvimento). Avaliar um certificado de assinatura de código antes de distribuir.
- **Versão:** o cliente Unity é a 0.7.0 (`bundleVersion`), e `release.json` e `SHA256SUMS` são gerados pelo script. Falta publicar uma versão de verdade no endereço que `UpdateCheck` lê.

## 7. Riscos e medições não fechados (`MIGRATION_RISKS.md`)

- **Rede (S2):** testados 64 jogadores atrás de uma internet ruim de mentira: com 60–90 ms de atraso por sentido e 5% de perda, o comando volta confirmado em 233 ms (mediana; 281 ms no 99º percentil) e cada um recebe 15 snapshots por segundo; com 120–180 ms e 10%, 385 ms (460 ms) e 14. O teste achou um defeito (os snapshots de uma ilha cheia chegavam pela metade), corrigido. **Falta a internet de verdade** e outra máquina.
- **Sessão longa do servidor Unity:** 20 minutos com gente entrando e saindo sem parar acharam um defeito de concorrência nos scripts, corrigido (o pacote do servidor Linux precisa ser gerado de um commit com essa correção). Falta medir **horas**, com física, veículos e voz, e a memória do processo inteiro: o teste mede só a parte gerenciada, que foi de 3,2 para 4,8 MB sem a origem separada.
- **Segurança (R12):** há limite de envio por jogador e uma sessão de fuzz de 15 minutos no leitor (1,4 bilhão de leituras, nenhuma exceção); mensagens válidas com valores absurdos não derrubam o servidor (um defeito achado e corrigido nas respostas de script, que vale também para o servidor Godot). Falta rever o limite com jogadores de verdade.
- **Física dos objetos (S4):** comparada em 32 cenários (`unity/PhysicsComparison` e `-lifeverse-physics-report`); a tabela está em `MIGRATION_ISLAND_SERVER.md`. Diferenças que ficaram:
  - bola solta numa rampa de 10°: no Godot ela fica parada, no Unity rola 4 m;
  - quique entre dois corpos elásticos: o Godot soma os dois, o Unity fica com o maior (1,95 contra 2,45 m no cenário medido);
  - 200 corpos: depois de 8 s dormem 100 no Unity e 186 no Godot (as bolas seguem rolando); o custo por passo é bem menor no Unity (0,2 ms contra 4 ms);
  - girar e tombar: o giro no chão e o rolar de uma caixa que cai torta diferem em até 2 vezes;
  - corpos de malha importada e juntas não existem nos dois servidores.
- **Licenças (R16):** as bibliotecas, a fonte, os ícones e as tabelas da libwebp estão nos avisos (seção 6). **Falta o dono confirmar** a licença comercial da Unity para o modelo de negócio e a origem e o direito de distribuição dos arquivos que vão no jogo e não têm licença registrada no repositório: o corpo `lifeverse_man.bin` (Character Creator), as animações (Mixamo e um pacote de captura de movimento), os três sons (`footsteps_concrete`, `keyboard_typing`, `login_theme`) e o fundo da tela de entrada. Roupas do MakeHuman com licença CC-BY, se forem distribuídas, pedem crédito.
- **Requisitos de hardware (R7):** definir e publicar a especificação mínima (HDRP pede GPU moderna).
- **Testes do código compartilhado:** a suíte inteira de `shared` ainda não roda no Test Runner da Unity (Fase 4); só partes rodam.

## 8. Testes que faltam ou que nunca rodaram de verdade

- **Microfone real** e como a voz soa: os testes usam amostras sintéticas.
- **No player gerado:** a última rodada foi verificada só dentro do editor (32/32 na API local, em memória e em PostgreSQL, e 342 verificações no autoteste). Falta repetir com o `.exe`, e as fotos com GPU, quando for possível executá-lo.
- **Teclado e mouse de verdade:** os testes usam entrada por script. Falta jogar uma sessão real, com estes pontos em especial:
  - ALT + V;
  - duplo clique;
  - arrastar botões da barra;
  - arrastar itens do inventário;
  - setas na busca.
- **Corpo próprio:** os sliders foram fotografados num corpo GLB de teste (o boneco do jogo); falta um corpo de pessoa de verdade, e as variações de animação.
- **Mapas:** há fotos do mini-mapa girando e dos terrenos e marcos no mapa-múndi; falta ver os contornos de construções numa ilha construída.
- **Testes de banco:** os testes de PostgreSQL só rodam com `LIFEVERSE_TEST_PG` (sem ela são pulados, e a maioria dos testes usa o banco em memória, que não pega erros de tipo). Rode-os sempre que mexer em consulta. Nunca use a produção.
- **Animações de modelos:** a troca de LOD de malha nunca foi vista num objeto pesado do mundo, e malhas com esqueleto não entram no LOD.
- **Anexos:**
  - pontos de tela (HUD) não são desenhados no corpo;
  - a prévia ao vivo (posição, giro, escala e balanço enquanto se digita) foi verificada no autoteste com um chapéu de teste, não com o mouse.

- **Scripts Lua no jogo de verdade (conferido em 6/12/2026):** passam os 415 testes de Lua e de scripts da API, os 13 da ilha e as verificações de script do autoteste no pacote 0.9.10, e cada mensagem que um script manda (`text`, `sound`, `sound_stop`, `media`, `effect`, `script_dialog`, `script_hud`, `script_debug`) tem quem a mostre no cliente Unity. Mas o autoteste entrega essas mensagens ao cliente sem um servidor de ilha de verdade, e ninguém pôs um script num objeto dentro do jogo. Falta: pôr um script com texto, som, partículas, diálogo e HUD num objeto e ver com uma segunda conta por perto.

- **Reencaixe de roupa:** tem teste EditMode com dois esqueletos de proporções diferentes, mas não foi visto com uma roupa de verdade e GPU.

## 9. Pequenas pendências de comportamento

- **Voo: segurar Ctrl para descer e depois W parava no ar (corrigido em 5/12/2026, sem commit):** o Ctrl esquerdo também desce e Ctrl+W é "Fechar a janela da frente"; o atalho valia, e até soltar o Ctrl ele não descia mais e o W não andava. Agora, com o Ctrl já valendo como descer (segurado sozinho por 0,18 s), as teclas de andar (WASD, setas, espaço) andam em vez de serem atalho; um Ctrl+W rápido continua fechando a janela. Verificação nova no autoteste.
- **Andar "congelado" (5/12/2026, sem commit):** o seu corpo virava para a direção nova de uma vez; agora gira em cerca de um quarto de segundo (`LocalPlayer.BodyTurnRate`), como os dos outros já giravam. **Tentado e desfeito:** atrasar a entrada e a saída da passada fez o pé escorregar no chão nas medições do filme de locomoção (parado→andar 0,000→2,375; andando 0,002→0,455; parando 0,028→0,776), então ficou como estava. **Aceleração da física (aprovada pelo dono em 5/12/2026, sem commit, servidor da ilha ainda não implantado):** `AuthoritativeMovement.Acceleration` 40→14 e `Deceleration` 60→16 m/s²: andar começa em ~0,23 s e para em ~0,2 s (correr: ~0,46 s e ~0,4 s), em vez de 0,08 s e 0,05 s. A passada ganhou um ajuste para isso: andando devagar, o pé que pousa fica onde tocou o chão e o que fica para trás dá um passinho levantado (`SkeletalBody.Locomotion`). Filme de locomoção, escorregar do pé na mudança (física antiga → nova): parando 0,028→0,004; correndo 2,245→1,615; de costas 0,601→0,512; andando 0,002→0,007; de lado 2,081→2,300; giro de 90° 0,108→0,563 (o filme vira o corpo de uma vez enquanto ele ainda freia; no jogo o corpo vira em ~¼ s). A pose de frear no voo (`Flight.BrakeFrom/BrakeFull` 6/25→4/13) acompanha a frenagem nova. **0.9.8 montada em 5/12/2026** a partir de `83ee2c7`, com o servidor da ilha `LifeVerseServer-linux-0.9.8.tar.gz` ([passo a passo](../performance/PUBLICAR-0.9.8.md)); autoteste no pacote 442. **Falta:** publicar e implantar o servidor da ilha junto com o cliente novo (com cliente e servidor diferentes, o servidor corrige a posição prevista e o avatar dá pequenos trancos); ver no jogo de verdade.
- **Sons de movimento (feito em 5/12/2026, sem commit):** o loop único de passos no concreto deu lugar a uma pisada por passo, no momento em que o pé firma no chão (`AvatarSounds`; um corpo sem pés, ou longe, segue o ritmo da velocidade), com a gravação do que está sob o pé: grama/terra/areia/neve/grama seca (macio), rocha (duro), cascalho, lama, qualquer coisa construída (piso) e respingo em água rasa (`PlayerViews.SurfaceUnder`, pela pintura do terreno). Correndo é mais pesado, agachado mais leve, e a mesma gravação nunca se repete em seguida. Pular faz farfalhar a roupa e o impulso; cair soma ao baque as duas pisadas. Voando (e caindo rápido) o ar passa, mais alto e agudo com a velocidade; nadando, braçadas para todos os avatares (antes só a própria, sem 3D). 32 gravações CC0 em `assets/audio/steps` (968 KB; Fantozzi e TinyWorlds no OpenGameArt, Kenney RPG Audio), licenças em `assets/licenses/Steps-CC0.txt`; vento e braçada são feitos pelo jogo. **0.9.9 montada em 5/12/2026** a partir de `9ab3a29` ([passo a passo](../performance/PUBLICAR-0.9.9.md)); autoteste no pacote 443; ainda não publicada. **Falta:** ouvir no jogo de verdade e ajustar volumes; gravações profissionais (pacote GDC da Sonniss, vários GB) se o dono quiser mais qualidade.
- **Seu nome sumindo da cabeça (corrigido em 5/12/2026, ainda não publicado):** a causa real (vista no vídeo do dono, com a câmera a 4–5 m) é a câmera "Main Camera" da cena `Bootstrap.unity`, que ficava ligada durante a partida: o `Camera.main` era ela e não a câmera do jogo, então os nomes mediam a distância daquele ponto fixo e o seu sumia a 45 m dele (os textos sobre objetos, `ObjectTexts`, também). Ela ainda desenhava a ilha uma segunda vez e tinha um segundo ouvido de áudio. Agora o jogo desliga as câmeras da cena enquanto a ilha está aberta (e religa ao sair) e os nomes medem da câmera do jogo (`AvatarView.Viewer`). A primeira correção (`73dbe8d`: o seu nome não some com a câmera perto) continua. Testes: `NameTagTests`, EditMode 443 de 445 (2 puladas), autoteste 442 (2 novos: câmera principal e ouvido únicos; nome com a câmera girando em volta). Commit `4699fb4`. **0.9.7 montada de novo em 5/12/2026** a partir de `4699fb4`, em `artifacts/unity-0.9.7/` ([passo a passo](../performance/PUBLICAR-0.9.7.md)); autoteste no pacote 442; ainda não publicada. Falta ver no jogo de verdade.
- **Tutorial grande na primeira entrada (feito em 5/12/2026, sem commit):** "Primeiros passos" agora cobre a tela. Tem 10 capítulos ilustrados (andar, câmera, voar e nadar, conversar, gestos, comprar, construir, inventário, explorar), com as teclas desenhadas e uma fileira para pular de capítulo (`UI/WelcomeWindow.cs`). Os detalhes estão em `GODOT_PARITY_AUDIT.md`. **Falta:** jogar com ele aberto no jogo de verdade e gerar uma versão nova para publicar. Fazer o tutorial conduzido no mundo (estações na Ilha de Boas-vindas) depende da decisão sobre como montar a ilha (`docs/lancamento/PRIMEIROS-5-MINUTOS.md`).
- **Esqueci a senha:** só diz que a recuperação por e-mail não existe. O servidor também não tem essa recuperação (vale para os dois clientes).
- **Pivô dos objetos:** não usado de propósito, porque o Godot também só guarda o dado.
- **Busca:** as miniaturas não carregam imagens de outros sites, por escolha de privacidade. Se o produto quiser, faça respeitando `privacy.external_media`.

## 10. Documentos antigos

`MIGRATION_CHECKLIST.md`, `MIGRATION_SMOKE_MAP.md`, `REMAINING_WORK_2026-11-20.md` e `MIGRATION_PROGRESS.md` foram marcados no topo como **históricos**; a primeira parte de `GODOT_PARITY_AUDIT.md` está marcada como o levantamento original. O conteúdo deles não foi reescrito.

`docs/LUA_SCRIPTING.md` foi atualizado em 6/12/2026: física e colisões pelo PhysX do servidor Unity da ilha, partículas e luzes pelo `ParticleSystem` e pela luz do HDRP, e os testes atuais no lugar dos antigos em Godot.

---

## Ordem sugerida

1. **Seção 2:** apagar o app antigo no Easypanel (a API já foi reimplantada).
2. **Seção 6:** gerar e instalar o cliente de verdade, assinatura do executável, IL2CPP e CI. É o que falta para outras pessoas jogarem.
3. **Repetir as verificações no player gerado** quando houver como executá-lo (seção 0).
4. **Seção 8:** uma sessão real com teclado, mouse e microfone.
5. **Seção 7:** internet de verdade e licenças.
6. **Item 3.6** (depende dos arquivos) e um corpo com dedos.
7. **Seções 5 e 5.1:** acabamento visual.
8. **Seção 4 e 3.11:** dependem de servidor ou de decisão de produto; combinar com o dono.

**Sistema social completo (pedido de 1/12/2026, em fases; voz adiada por decisão do dono):** Fase 1 (auditoria) em [docs/social/AUDITORIA.md](../social/AUDITORIA.md); Fase 2 (amizades com favoritos, listas e sete permissões por amigo, cancelar pedido, bloqueios nos pedidos e convites) em [docs/social/FASE-2.md](../social/FASE-2.md): **migração `Phase108SocialFriendSettings` (só cria `social.friend_settings`) a autorizar e aplicar** ([SQL](../social/migracao-Phase108.sql)). **Falta:** fases 3 a 10 (grupos, mensagens privadas, chat de grupo, voz, notificações, perfis, testes com dois clientes). Fase 3 (grupos: regras, fundador, favoritos, busca de membros; [FASE-3.md](../social/FASE-3.md)) feita e não commitada, com a migração `Phase109` (só soma 3 colunas, depois da `Phase108`) a autorizar. Fase 4 (mensagens privadas: janela de conversas, responder, editar, excluir para mim, arquivar, fixar, silenciar, buscar, entrega e leitura; [FASE-4.md](../social/FASE-4.md)) feita e não commitada, com a migração `Phase110` (três colunas e duas tabelas, depois da `Phase109`) a autorizar. Fase 5 (chat dos grupos: quem pode escrever, fixadas, online, bloqueios no chat; [FASE-5.md](../social/FASE-5.md)) feita e não commitada, com a migração `Phase111` (soma 3 colunas, depois da `Phase110`) a autorizar. Fase 8 (notificações com amigos e mensagens, excluir, denúncias validadas, bloqueio no casamento; [FASE-8.md](../social/FASE-8.md)) feita e não commitada, com a migração `Phase112` (tabela `social.notices` e 2 colunas em `reports`, depois da `Phase111`) a autorizar. Fase 9 (menu do avatar e janela da pessoa seguem a amizade; ir até o amigo, favoritar, ajustes; o mapa de amigos respeita as permissões; [FASE-9.md](../social/FASE-9.md)) feita e não commitada, sem migração. **Antes de montar uma versão: rodar `unity\UnityPlugins\build-plugins.ps1`.** Fase 10 (testes no PostgreSQL real, consultas em lote, limite de frequência, revisão de segurança; relatório final em [RELATORIO-FINAL.md](../social/RELATORIO-FINAL.md)) feita; **as migrações 108 a 112 aplicam num PostgreSQL vazio** mas seguem sem aplicar em produção. **Falta (sistema social):** voz (Fases 6 e 7, adiada), duas pessoas jogando de verdade, ver as telas com mouse e teclado. O autoteste do mundo agora para no menu radial em páginas, que não é desta fase.

**Inventário como no Second Life (30/11/2026, no `main` em 92a6a8e; instalador 0.8.3 pronto e não publicado, [passo a passo](../locomocao-atmosfera/PUBLICAR-0.8.3.md); implantar a API e publicar a 0.8.3 no lugar da 0.8.2):** arrastar do inventário para o chão, para um objeto e para a aba Conteúdo; nota e script novos no inventário; nota nova dentro do objeto ([INVENTORY.md, fase 7](../INVENTORY.md)). API 494 + 12 pulados no filtro relacionado, EditMode 326 + 1 pulado, autoteste do mundo 431. **Falta:** implantar a API (rotas `text-items`, `text-assets`, `scripts/from-inventory`; sem migração) antes de publicar um jogo com isso; uma pessoa arrastar com o mouse; as diferenças do Second Life listadas na fase 7 (textura numa face só, script fechado, tamanho do modelo solto).

**Menu ⋮ com a organização do Second Life (30/11/2026, no `main` em d46179f; instalador 0.8.2 pronto e não publicado, [passo a passo](../locomocao-atmosfera/PUBLICAR-0.8.2.md); publicar a 0.8.2 no lugar da 0.8.1):** Fases 1 a 5 feitas; [tabela de paridade e testes](../design/lifeverse-menu-parity.md) (EditMode 322 + 1 pulado, autoteste do mundo 424 no jogo montado). **Falta:** uma pessoa usar com o mouse e o teclado (setas, Enter, Esc na folha), dois clientes para os itens que os outros veem, e os itens pendentes da tabela (altura do corpo, casa, limites de terreno, filtros de seleção, focar na seleção, envio de som, scripts reiniciar/ligar/desligar, foto 360, anúncios direto, comprar terreno pelo menu, canal para relatar problema, sites de ajuda).

## LIRSS — renderização e carregamento inteligente (pedido de 4/12/2026)

**Fase 1 (auditoria) feita:** [LIRSS_AUDIT.md](../performance/LIRSS_AUDIT.md). Com 10.000 objetos simples o jogo cai para 28 FPS por excesso de chamadas de desenho (97 mil por quadro, 30 mil materiais); modelos importados não são compartilhados entre objetos; imagens travam até 200 ms na linha principal e nunca são liberadas; entrar cria todos os objetos de uma vez.

**Fases 2 a 12 feitas (5/12/2026), sem commit:** [LIRSS_RESULTADOS.md](../performance/LIRSS_RESULTADOS.md). 10.000 objetos: 27,7 → 53,4 FPS (59,5 com o GPU Resident Drawer); 5.000: 44,3 → 73,6; chamadas de desenho cortadas pela metade; objetos entram aos poucos, os de perto primeiro, sem travar. EditMode 442/444 (0 falhas), autoteste 440 verificações.

**Falta:**
- **0.9.6 montada (5/12/2026)** a partir de `18b82cb`, em `artifacts/unity-0.9.6/` ([passo a passo](../performance/PUBLICAR-0.9.6.md)); autoteste no pacote 440; GPU Resident Drawer ligado e **aprovado pelo dono**. Só o jogo muda (API e ilha seguem as da 0.9.5). **Publicada em 5/12/2026:** a API responde `latest` e `minimum` 0.9.6 (atualização obrigatória) com o SHA-256 e o tamanho do instalador iguais aos do pacote; o texto de "o que mudou" ficou vazio.
- Transição suave entre níveis de detalhe (hoje troca instantânea, com folga contra piscar).
- Oclusão (o que está atrás de paredes): possível agora com o GPU Resident Drawer; medir antes de ligar.
- Ilhas muito grandes levam mais tempo para ficar completas (10.000 objetos: 28 s, antes 8 s com o jogo travado).
- Conferir o hash do arquivo em disco uma vez por sessão (G7 da auditoria).
- Medir com números: girar a câmera rápido, correr, teleportar, câmera livre.

## Aparência no estilo Second Life: forma, pele e compatibilidade (pedido de 5/12/2026)

**Feito em 5/12/2026, sem commit:** [relatório](../aparencia/RELATORIO.md).
- 65 controles nos 10 grupos do Edit Shape, agindo de verdade no corpo e nas roupas.
- Pele com cor, brilho e imagem e relevo por região (PNG, JPG e TGA).
- Forma e pele como itens do inventário.
- O editor "Aparência", com espelho, desfazer e Salvar como.
- A página "Compatibilidade do corpo" e os adaptadores de corpo importado (blend shapes por nome).
- Testes: EditMode 461/463 (2 ignorados), .NET 2897/2951 (54 ignorados, PostgreSQL), autoteste do mundo no jogo compilado 443.

**Falta:**
- **Com autorização do dono:** aplicar a migração `20261206001953_Phase115AvatarSkin` e implantar a API. Até lá, a produção recusa as chaves novas da forma e o `skinSettingsJson`.
- **Verificação ao vivo com duas contas:** salvar, reconectar, ver no outro cliente (testes A, B, C, H e I).
- **Testar um GLB humanoide de terceiros de verdade** (testes D e E). Hoje só há o teste simulado.
- **Normais:** não são recalculadas com a forma. Em extremos, a luz fica um pouco errada.
- **Ajuste fino dos extremos combinados**, pelas fotos (`docs/aparencia/forma-folha.png`).
- **Fora deste trabalho:** a verificação de interface a 1280×720 (`-lifeverse-ui-shots`) falha na página 0 do tutorial (o conteúdo não cabe no cartão). A 1920×1080 passa.

## Câmera livre com ALT, no estilo Second Life (pedido de 6/12/2026, commit `f9ff79b`, pacote 0.9.11)

Detalhes em [`docs/camera/CAMERA-ALT.md`](../camera/CAMERA-ALT.md).

**O que faz:**
- Segurar Alt mostra a lupa e acha o ponto sob ela: pessoa (um osso do corpo), objeto (a peça atingida) ou chão.
- Alt + botão esquerdo segurado gira em volta do ponto nos dois sentidos, sem CTRL. Soltar o botão para o giro e a lupa continua. A roda aproxima e afasta.
- Pedido do dono depois da 0.9.11: mover o mouse só com Alt não gira mais. Feito; autoteste 455 e EditMode 473/475. Pacote 0.9.12 gerado; o autoteste nele passou com 455 verificações ([`docs/camera/PUBLICAR-0.9.12.md`](../camera/PUBLICAR-0.9.12.md)). Falta o dono publicar a 0.9.12, que substitui a 0.9.11.
- A câmera segue o que se mexe e não atravessa paredes.
- Soltar Alt deixa a câmera onde está.
- Há 8 configurações em Câmera livre › Câmera ALT.

**Verificado:**
- .NET: 35 testes de câmera, 11 novos.
- EditMode: 471 de 473, 10 testes novos.
- Autoteste no jogo compilado: 453 verificações, 10 novas.
- Uma foto com GPU.

**Falta:**
- Uma pessoa usar com mouse e teclado de verdade.
- Ver o tamanho da lupa no Windows.
- Medir o custo numa ilha cheia de objetos.
- (Substituída pela 0.9.12.) Publicar a 0.9.11 no painel (feito pelo dono). O pacote está pronto em `artifacts/unity-0.9.11/` e passou no autoteste, com 453 verificações. Passos em [`docs/camera/PUBLICAR-0.9.11.md`](../camera/PUBLICAR-0.9.11.md).

## Tempo das ilhas: chuva, chão molhado, poças, tempo fixo ou aleatório (pedido de 6/12/2026, sem commit)

Detalhes em [`docs/clima/CLIMA.md`](../clima/CLIMA.md).

**O que faz:**
- **Tempo da ilha:** o dono escolhe um tempo fixo ou "Aleatório", que muda a cada 20 min, igual para todos (`WeatherCycle`).
- **Chuva:** gotas com forma e luz do céu, vento na tempestade, anéis onde caem e raios com trovão.
- **Chão molhado:** o chão de qualquer ilha molha e seca. As poças aparecem em chão plano.
- **Vento:** some no tempo limpo e é só uma brisa no nublado e na neblina.

**Verificado:**
- .NET: 2915 testes.
- EditMode: 481 de 483.
- Autoteste: 461 verificações.
- Fotos com GPU: `docs/clima/`.

**Falta:**
- **Com autorização do dono:** implantar a API. Até lá a produção recusa o clima "Aleatório".
- **Pacote:** a 0.9.13 já foi gerada e passou no autoteste, com 461 verificações. Falta você publicá-la no painel, seguindo [`docs/clima/PUBLICAR-0.9.13.md`](../clima/PUBLICAR-0.9.13.md).
- **Jogar numa ilha com chuva:** com duas pessoas, e medir o custo em quadros por segundo.
- **Dentro de casas:** chove como antes, e os anéis aparecem no chão debaixo delas.
- **Objetos e avatares:** não ficam molhados.


## Inventário completo como o do Second Life (pedido de 9/12/2026, sem commit)
O plano está na [auditoria 2](../inventory-sl/AUDITORIA-2.md) e tem 7 fases.

**Fase 1, estrutura no servidor (feita, [relatório](../inventory-sl/COMPLETO-FASE-1.md)):**
- 7 pastas de sistema novas;
- "Itens recebidos", com remetente e data;
- dar uma pasta inteira em lote;
- cartão de contato, material, configuração e foto como tipos de item;
- busca por criador e os filtros "recebidos" e "usados";
- auditoria das operações de organizar.

**Verificado:** API 2.997/2.997 com PostgreSQL real, EditMode 498/500 e autoteste com GPU com 484 verificações.

**Fase 2, links e aparências (feita, [relatório](../inventory-sl/COMPLETO-FASE-2.md)):**
- links de verdade numa tabela própria, que nunca contam como ter o item;
- aparências em "Aparências": salvar, vestir, adicionar, atualizar, renomear e apagar, ligadas aos visuais salvos;
- aviso antes de excluir um item com links;
- correção: restaurar e mudar de pasta usam a trava por pessoa.

**Verificado na fase 2:** API 3.008/3.009 com PostgreSQL real (o teste de carga da busca passou sozinho), EditMode 502/504 e autoteste com GPU com 485 verificações.

**Fase 3, tipos de roupa e camadas da pele (feita, [relatório](../inventory-sl/COMPLETO-FASE-3.md)):**
- camiseta de baixo, roupa íntima, meias e saia como lugares novos; vestido é a parte de cima que cobre a de baixo;
- 13 subpastas de sistema em "Roupas", cada uma só com o seu tipo;
- tatuagem, máscara alfa e camada universal: itens do inventário, vestidos em ordem, pintados sobre a pele no corpo do jogo e nos importados, com editor.

**Verificado na fase 3:** API 3.018/3.019 com PostgreSQL real (a busca de carga passou sozinha), EditMode 506/508 e autoteste com GPU com 493 verificações e fotos do corpo.

**Fase 4, menus (feita, [relatório](../inventory-sl/COMPLETO-FASE-4.md)):**
- pastas: copiar a pasta inteira, expandir e recolher tudo, ordenar por nome ou data, propriedades, dar a pasta;
- itens: dar a alguém, anexar em um ponto, marco no mapa, textura como tatuagem, exportar imagem, ativar e desativar gesto, aplicar material, usar e gravar configuração de céu;
- animações: tocar no mundo, uma vez ou sem parar, e quem está perto vê (protocolo 14, rota nova na API);
- copiar e recortar vários de uma vez; aceitar ou recusar uma pasta dada inteira.

**Verificado na fase 4:** API 3.028/3.030 com PostgreSQL real (as duas que falharam passaram sozinhas), EditMode 510/512 e autoteste com GPU com 494 verificações e fotos. Depois, com a animação no mundo: protocolo 33/33, ilha 103/104 (a de rede ruim com 64 jogadores falha igual no último commit), API 2.974 em memória, EditMode 510/512 e autoteste com 499 verificações e fotos. A rota nova não foi testada no PostgreSQL.

**Fase 5, arrastar e janelas (feita, [relatório](../inventory-sl/COMPLETO-FASE-5.md)):**
- soltar um item no próprio avatar veste, substitui ou anexa, como o menu;
- soltar uma imagem num objeto muda só a face sob o cursor (com Shift, o objeto inteiro);
- até três janelas do inventário; arrastar de uma para uma pasta da outra move, e as outras mostram a mudança na hora;
- cada linha diz "vestido" e os direitos que faltam; o rodapé diz o estado da sincronização; propriedades ao lado da árvore.

**Verificado na fase 5:** EditMode 515/517 e autoteste com GPU com 505 verificações e fotos. Só muda o jogo (nenhuma rota, migração ou mudança no protocolo), então a API e a ilha não foram testadas de novo.

**Fase 6, desempenho (feita, [relatório](../inventory-sl/COMPLETO-FASE-6.md)):**
- a árvore é uma lista virtualizada: só as linhas da tela viram elementos, reaproveitados ao rolar;
- páginas de 100, a próxima chega sozinha no fim da lista;
- uma mudança do servidor relê a árvore ao lado e troca de uma vez, com as páginas abertas, a rolagem e a seleção;
- miniatura de textura e foto nas propriedades ao lado, guardada num cache.

**Verificado na fase 6:** API 3.033/3.034 com PostgreSQL real (a de carga da busca passou sozinha; o teste novo com 5.000 itens passou), ilha 104/104, EditMode 522/524 e autoteste com GPU com 507 verificações e fotos (pasta de 2.500 itens com 12 elementos de linha).

**Fase 7, biblioteca e testes finais (feita, [relatório](../inventory-sl/COMPLETO-FASE-7.md), [relatório final](../inventory-sl/RELATORIO-FINAL-COMPLETO.md)):**
- biblioteca pública, só leitura, que começa vazia; o administrador a enche pelo painel com os próprios assets; «Copiar» no pé da árvore do jogo; migração Phase120;
- os 20 testes do pedido mapeados, e novos testes no PostgreSQL com dois clientes ao mesmo tempo e o relogar.

**Verificado na fase 7:**
- API 3.044/3.045 com PostgreSQL real (a de carga da busca passou sozinha);
- ilha 103/104 (falha a de rede ruim com 64 jogadores, já anotada);
- EditMode 522/524;
- autoteste com GPU com 508 verificações e fotos.

**Falta:**
- **Ver numa tela, com mouse:** soltar sobre o avatar e arrastar entre duas janelas numa sessão real.
- **Com autorização do dono:** aplicar as migrações Phase116, Phase117, Phase118, Phase119 e Phase120, implantar a API e o painel e, seguindo [PUBLICAR-0.9.16.md](../inventory-sl/PUBLICAR-0.9.16.md) (pacotes do jogo e da ilha 0.9.16 prontos em 10/12/2026), **juntos**, implantar a ilha e publicar um cliente obrigatório (protocolo 14: um jogo 13 não entra numa ilha 14).
- **A investigar (anterior a esta fase):** o teste da ilha com 64 jogadores numa rede ruim às vezes perde a mensagem de chat de 1 a 3 jogadores (falha também no commit 484fc90).
- **Não há como fazer agora:** editar textura (o jogo não tem editor de imagens).
- **Ver numa tela, com mouse:** as camadas com uma imagem de verdade feita no molde do corpo, e dois jogadores vendo as camadas um do outro.
- **A investigar:** no modo com fotos do mundo, o autoteste parou no botão direito sobre o próprio avatar (a rodada normal passa).
- **Ver numa tela, com mouse:** links e aparências numa sessão real.
- **Ver numa tela:** as pastas novas.
- **Ver numa tela, com mouse, e com duas pessoas:** os menus novos, dar e aceitar uma pasta.
- **Ver numa tela, com mouse:** rolar uma pasta de milhares de itens numa sessão real e a miniatura de uma textura de verdade.
- **Ver numa tela, com mouse:** a Biblioteca numa sessão real; depois de implantar, encher a biblioteca pelo painel (começa vazia).
- **Não feito:** arrastar da Biblioteca para uma pasta (copia-se com «Copiar» ou duplo clique).
