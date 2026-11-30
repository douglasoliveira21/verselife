# Mapeamento: Second Life 26.4 → LifeVerse

Fase 1 (30/11/2026). Cada item dos menus do Second Life 26.4 ([referência](second-life-menu-reference.md)) cruzado com o que o LifeVerse tem ([auditoria](lifeverse-menu-audit.md)). **Nada foi testado em execução**: a situação vem da leitura do código e das rotas da API, e cada linha tem o teste que a confirma na Fase 5.

## Situações

| Sigla | Situação | Significado |
|---|---|---|
| **EF** | EXISTENTE E FUNCIONAL | já está no menu ⋮ hoje; só muda de lugar ou de nome |
| **NI** | EXISTENTE, MAS NÃO INTEGRADO | o jogo já faz, mas por outro botão, tecla ou janela; entra no ⋮ chamando o que existe |
| **PA** | EXISTENTE PARCIALMENTE | existe uma parte; completar só o que falta |
| **PI** | PRECISA IMPLEMENTAR | não existe; fazer na arquitetura atual |
| **DE** | DEPENDÊNCIA EXTERNA | precisa de API, protocolo ou serviço que não existe; **não aparece no menu** até existir |
| **NA** | NÃO APLICÁVEL | não faz sentido no LifeVerse (motivo na linha) |

Validação: **A** = abre a janela real certa (e não abre duas); **E** = estado da marca igual ao do jogo; **M** = dois clientes veem o mesmo resultado; **P** = conta sem permissão vê o item cinza e a API recusa se forçado.

## Me (Eu)

| Second Life | Atalho SL | Comportamento | Sit. | LifeVerse | O que fazer | Dependência | Validação |
|---|---|---|---|---|---|---|---|
| Profile… | | abre o próprio perfil | EF | Eu › Meu perfil → `ProfileHubWindow` | mover | | A |
| Inventory… | Ctrl+I | abre/fecha o inventário (marca) | EF | Eu › Inventário → `InventoryManagerWindow` | marca de aberto, atalho | | A, E |
| New Inventory Window | Ctrl+Shift+I | oculto no 26.4 | NA | | o SL também esconde | | |
| Places… | Ctrl+L | marcos guardados | NI | `MapMarksWindow` (pelo mapa) | item no ⋮ | resolver os dois sistemas de marcos | A |
| Visited places… | Ctrl+Shift+L | lugares visitados | PI | só "pessoas recentes" existe | lista local dos lugares visitados (como `RecentPeople`) | | A, mostra a última ilha |
| Picks… | | destaques do perfil | PA | `ProfileHubWindow` tem favoritos | abrir o perfil na aba certa | | A |
| Experiences… | | permissões de experiências de script | NA | os scripts Lua não têm "experiências" | | | |
| Camera Controls… | Ctrl+K | controles da câmera | EF | Eu › Controles da câmera → `CameraWindow` | mover | | A |
| Notifications… | Alt+Shift+N | avisos | EF | Comunicar › Avisos → `NotificationCenterWindow` | mover | | A |
| ☐ Away | | marca ausente | NI | estado no topo (`Hud.Presence` "away") | item com marca usando o mesmo valor | | E, M (o outro vê "Ausente") |
| ☐ Do Not Disturb | | não perturbe | NI | estado "busy" (Ocupado) | idem | silenciar avisos é da API? conferir | E, M |
| Buy L$… | | comprar moeda | NI | `WalletHubWindow` seção "Comprar VerseCoin" | abrir na seção | pagamento só se a API diz `paymentsEnabled` | A, nenhum valor movido pela interface |
| Marketplace listings… | | meus anúncios | NI | `MarketWindow` | abrir nos meus anúncios | | A |
| Account dashboard… | | site da conta | NI | `AccountPrivacyWindow` (conta e privacidade) | item | | A |
| Membership | | assinatura | NA | não há planos | | | |
| Preferences… | Ctrl+P | preferências | EF | Eu › Configurações → `SettingsWindow` | atalho | | A |
| Toolbar buttons… | | botões da barra | EF | Eu › Barra de ferramentas → `ToolbarWindow` | levar também "Sua varanda" da folha | | A |
| Hide all controls | Ctrl+Shift+U | esconde a interface | NI | modo imersivo + F10 (`Hud.ModeAsked`) | item | | interface some e volta |
| ☐ Show HUD Attachments | Alt+Shift+H | mostra anexos de tela | PI | `HudAttachments` não tem liga/desliga | esconder/mostrar só na tela local | | E |
| Exit | Ctrl+Q | fecha o programa | PA | "Sair da ilha" volta à entrada; `account.quit` fecha o jogo | dois itens: sair da ilha e fechar o jogo | | o jogo fecha |

## Avatar

| Second Life | Atalho SL | Comportamento | Sit. | LifeVerse | O que fazer | Dependência | Validação |
|---|---|---|---|---|---|---|---|
| Now wearing… | Ctrl+O | o que está vestido | NI | `AvatarStudioWindow` (roupas, "Tirar"/"Vestir") | abrir na aba de roupas | | A |
| My outfits… | | visuais salvos | EF | Eu › Avatar: visuais… | mover | | A |
| Hover height… | Alt+Ctrl+H | altura do corpo | DE | não existe | ajuste salvo e enviado aos outros | protocolo do servidor de ilha e API do avatar | M |
| Edit shape… | | editar forma | EF | Eu › Meu personagem → `CharacterWindow` | mover | | A, M |
| Edit outfit parts… | | editar peças | EF | `AvatarStudioWindow` | mover | | A |
| Take off ▸ Clothes ▸ (peças) | | tira uma peça | NI | "Tirar <peça>" no estúdio | submenu feito das peças vestidas (as do LifeVerse: camiseta, casaco, calça, sapatos, chapéu…) | | M (o outro vê sem a peça) |
| Take off ▸ All Clothes | | tira tudo | PI | não há "tirar tudo" | uma chamada por peça, cada uma validada pela API | | M |
| Take off ▸ HUD / Detach ▸ (anexos) | | tira um anexo | NI | `AttachmentsWindow` "Tirar" | submenu dos anexos vestidos | | M |
| Detach All | | tira todos os anexos | PI | não existe | uma chamada `DELETE` por anexo | | M |
| Remove selected attachments | Alt+Shift+R | tira o anexo escolhido | PA | `AttachmentEditor` escolhe um anexo | item ativo só com um escolhido | | M |
| Avatar Welcome Pack… | | pacote inicial do SL | NA | o personagem inicial já vem pronto | | | |
| Sit / stand | Alt+Shift+S | senta ou levanta | NI | tecla X (`GameAction.Sit`) | item chamando a mesma ação | servidor decide o assento | M |
| Fly / land | Home | voa ou pousa | NI | tecla F (`GameAction.Fly`) | idem; cinza onde a ilha proíbe | | M |
| Stop animations | Alt+Shift+A | para animações | PI | gestos param sozinhos; não há "parar" | parar o gesto atual e avisar a ilha | mensagem no protocolo? conferir | M |
| ☐ Walk / run / fly… | | painel de movimento | EF | Eu › Controles de movimento → `MoveWindow` | mover, marca de aberto | | A, E |
| ☐ Always run | Ctrl+R | sempre correr | NI | configuração "sempre correr" | item com marca usando a mesma configuração | | E |
| ☐ Gestures… | Ctrl+G | gestos | EF | Comunicar › Gestos (radial) | mover | | A |
| Reset skeleton (and animations) | | refaz o corpo | PA | `RefreshOwnAvatar` lê e redesenha o avatar | item chamando-o | | corpo volta ao normal |
| Attachment scripts… | | scripts dos anexos | DE | anexos rodam scripts? não encontrado | só se o servidor de ilha rodar scripts em anexos | servidor de ilha | |
| Help with avatars… | | página de ajuda | PA | `Hud.HelpWindow` | abrir na parte do avatar | | A |

## Communicate (Comunicar)

| Second Life | Atalho SL | Comportamento | Sit. | LifeVerse | O que fazer | Dependência | Validação |
|---|---|---|---|---|---|---|---|
| ☐ Conversations… | Ctrl+T | conversas | EF | Mensagens e amigos → `SocialWindow` | atalho, marca | | A, M |
| ☐ Nearby Chat… | Ctrl+H | chat local | EF | Conversa local (foco no chat) | atalho | | M |
| ☐ Speak | | liga o microfone | NI | botão Voz (trava a fala) | item com marca e os mesmos avisos (voz desligada, bloqueada no terreno) | voz real (já existe) | E, M |
| ☐ Conversation Log… | | histórico | PA | mensagens privadas têm histórico; o chat local não | só abrir o histórico que existe | guardar o chat local é decisão de privacidade | A |
| ☐ Gestures… | Ctrl+G | gestos | EF | mesma ação do Avatar | | | A |
| ☐ Friends | Ctrl+Shift+F | amigos | NI | `SocialWindow` | abrir na aba de amigos | | A |
| ☐ Groups | Ctrl+Shift+G | grupos | EF | Grupos → `GroupsHubWindow` | atalho | | A |
| ☐ Nearby people | Ctrl+Shift+A | pessoas perto | EF | Pessoas → `PeopleHubWindow` | atalho | | A |
| ☐ Block List | | bloqueados | NI | `AccountPrivacyWindow` lista de bloqueados | abrir nessa parte | | A |
| ☐ Do Not Disturb | | não perturbe | NI | mesmo item de Me | | | E |

## World (Mundo)

| Second Life | Atalho SL | Comportamento | Sit. | LifeVerse | O que fazer | Dependência | Validação |
|---|---|---|---|---|---|---|---|
| Landmark This Place | | cria um marco aqui | PA | `POST /discovery/landmarks` e `/map/landmarks` | um item que cria o marco num só sistema | decidir qual dos dois | marco aparece no mapa |
| Destinations… | | lugares sugeridos | EF | Eventos, marcos e fotos → `DiscoveryWindow` | mover | | A |
| ☐ World map | Ctrl+M | mapa | EF | Mapa do mundo → `WorldMapWindow` | atalho, marca | | A |
| ☐ Mini-map | Ctrl+Shift+M | mini-mapa | EF | Mini-mapa | atalho, marca | | E |
| Events | Ctrl+E | eventos | EF | `DiscoveryWindow` (eventos) | abrir na aba de eventos | | A |
| ☐ Search… | Ctrl+F | busca | EF | Buscar no LifeVerse → `GlobalSearchWindow` | atalho (o Ctrl+F das Configurações continua só lá dentro) | | A |
| Legacy Search… | | busca antiga do SL | NA | | | | |
| Teleport home | Ctrl+Shift+H | volta para casa | DE | não há "casa"; existe "Ir para a Ilha de Boas-vindas" | mostrar "Ilha de Boas-vindas" no lugar | "casa" precisa de API | teleporte real |
| Set home to here | | define a casa | DE | | | API | |
| Snapshot | Ctrl+Shift+S | foto | EF | Tirar foto (F12) | atalho | | foto salva |
| 360 snapshot | | foto 360° | PI | | baixa prioridade | | arquivo 360 |
| Zoom level ▸ Zoom out / Default / Zoom in | Ctrl+8 / 9 / 0 | zoom da câmera | PA | `FollowCamera` tem distância e roda do mouse; R recentra | três comandos chamando a mesma câmera | | distância muda |
| Place profile | | perfil do lugar | EF | Sobre a ilha → `IslandInfoWindow` | mover | | A |
| About land | | sobre o terreno | EF | Sobre este terreno → `ParcelInfoWindow` | mover | | A |
| Region / Estate | | gestão da região | EF | Gerenciar esta ilha → `IslandManagementWindow` | cinza para quem não gerencia | API decide | P |
| My Linden Home… | | casa grátis do SL | NA | | | | |
| My land holdings… | | meus terrenos | EF | Minhas propriedades → `MyPropertiesWindow` | mover | | A |
| Buy this land | | comprar o terreno | PA | `RealEstateMarketWindow`, `ParcelInfoWindow` | item ativo só se o terreno daqui está à venda | API valida e cobra | P, saldo pela API |
| Show ▸ Ban Lines (3 opções) | | linhas de proibição | PI | terrenos com acesso restrito existem | desenhar o limite proibido | | E |
| ☐ Beacons | Ctrl+Alt+Shift+N | faróis de objetos | PI | | baixa prioridade | | |
| ☐ Property Lines | Ctrl+Alt+Shift+P | limites dos terrenos | PI | `LandManagementWindow` sabe os terrenos | desenhar os limites no chão | | E |
| ☐ Land Owners | | cor por dono no mapa | PI | | baixa prioridade | | |
| ☐ Coordinates / Parcel Properties | | coordenadas e ícones na placa | PA | a placa mostra ilha e terreno | marcas para mostrar ou esconder | | E |
| ☐ Advanced Menu | | mostra o Advanced | PI | | ligar o menu Desenvolver (ver abaixo) | | E |
| ☐ Improve graphics speed… | | desempenho | NI | F3 e qualidade nas Configurações | abrir o painel de desempenho | | A |
| Environment ▸ Sunrise / Midday / Sunset / Midnight | Ctrl+Shift+O/Y/N/Z | hora só para você | PA | `LocalSkyWindow` (hora e clima só para você) | quatro itens com marca, mesmo ajuste | | E, só local |
| Environment ▸ Midday (Legacy) | Ctrl+Shift+T | céu antigo do SL | NA | | | | |
| Environment ▸ Use Shared Environment | Ctrl+Shift+X | volta ao céu da ilha | PA | o mesmo `LocalSkyWindow` | item que limpa o ajuste local | | E |
| Environment ▸ Switch to Shared after teleport | | volta ao céu da ilha ao viajar | PI | | configuração local | | E |
| Environment ▸ My Environments… / Personal Lighting… | | céus salvos / ajuste | PA | `LocalSkyWindow`; céu da ilha só para o dono | abrir a janela | | A |
| Environment ▸ Pause Clouds | | para as nuvens | PI | nuvens em `IslandEnvironment` | parar só na tela local | | E |
| ☐ Mute/unmute sound | Ctrl+Alt+Shift+M | silencia tudo | PA | volume geral nas Configurações | marca que zera e restaura | | E |

## Build (Construir)

| Second Life | Atalho SL | Comportamento | Sit. | LifeVerse | O que fazer | Dependência | Validação |
|---|---|---|---|---|---|---|---|
| ☐ Build | Ctrl+B | abre a construção | EF | Construir (B) | marca; manter B | servidor decide quem constrói | A, P |
| Select Build Tool ▸ Focus / Move / Edit / Create / Land | Ctrl+1…5 | escolhe a ferramenta | NI | `BuildWindow` (zoom/órbita/panorâmica, mover/erguer/girar, criar) e Editar terreno (T) | submenu chamando o mesmo botão da janela | | ferramenta muda na janela |
| Link / Unlink | Ctrl+L / Ctrl+Shift+L | agrupa / desagrupa | NI | `BuildGroupWindow` | itens ativos só com seleção | | M |
| ☐ Edit Linked Parts | | edita peças do grupo | PA | conferir no `BuildEditor` | | | M |
| Select Elements ▸ next / previous / include | Ctrl+. / Ctrl+, | percorre peças | PI | | baixa prioridade | | |
| Region Objects | | objetos da região (pathfinding) | NA | sem pathfinding; a lista de objetos da ilha fica em Gerenciar esta ilha | | | |
| Focus on Selection / Zoom to Selection | H / Shift+H | câmera na seleção | PA | `FollowCamera.ZoomTarget` (clique duplo) | itens; **sem H sozinho** (é gesto) | | câmera vai à seleção |
| Object ▸ Buy | | compra o objeto | NI | `PurchaseWindow` | visível só em objeto à venda | API cobra | P |
| Object ▸ Take | | leva ao inventário | NI | "Guardar construção…" | | API | M (some da ilha) |
| Object ▸ Take Copy | | cópia ao inventário | PA | conferir permissão de cópia | | API | P |
| Object ▸ Save Back to Object Contents | | devolve ao conteúdo | NA | objetos não têm conteúdo próprio | | | |
| Object ▸ Return Object | | devolve ao dono | NI | "Devolver ao dono" | | API | P, M |
| Object ▸ Duplicate | Ctrl+D | duplica | NI | Copiar a seleção (Ctrl+D) | item | | M |
| Scripts ▸ Script warnings/errors… | | erros dos scripts | PA | `LuaEditorWindow`, `ScriptHistoryWindow` | abrir o histórico | | A |
| Scripts ▸ Recompile (Mono / LSL / Lua) | | recompila | NA | LifeVerse só tem Lua, compilado no servidor | | | |
| Scripts ▸ Reset / Running / Not Running | | reinicia, liga, desliga | PA | API tem `/{scriptId}/stop` | itens para os scripts dos objetos escolhidos | API e servidor de ilha | M |
| Scripts ▸ Script Editor Server | | editor externo | NA | | | | |
| Pathfinding ▸ (4 itens) | | navegação de personagens | NA | não há pathfinding | | | |
| Options ▸ Show Advanced Permissions | | detalhes de permissão | PA | `ItemWindows` mostra permissões | | | |
| Options ▸ Select Only My / Movable / Invisible / Reflection Probes / By Surrounding | | filtros de seleção | PI | | filtros locais no `BuildEditor` | | só seleciona o que deve |
| Options ▸ Show Selection Outlines / Hidden / Light Radius / Probe Volumes / Beam | | ajuda visual | PA | contorno de seleção existe | marcas locais | | E |
| Options ▸ Highlight Transparent (e Probes) | Ctrl+Alt+T | realça transparentes | PI | | baixa prioridade | | |
| Options ▸ No Post-processing / Selection LOD | | render | NA | renderização é da qualidade gráfica | | | |
| Options ▸ Snap to Grid / Snap XY / Use Selection for Grid / Grid Options… | G / Shift+X / Shift+G / Ctrl+Shift+B | grade | NI | `BuildGridWindow` | itens; G só na construção | | E |
| Options ▸ Set Default Permissions… | | permissões padrão dos envios | PI | | | API guardar o padrão | P |
| Upload ▸ Image… | Ctrl+U | envia imagem | NI | envio de imagem pelo inventário (`FileChooser`) | item | | arquivo no inventário |
| Upload ▸ Sound… | | envia som | DE | a API aceita "sound"; o cliente não envia | envio de som no cliente | conferir formato aceito pela API | arquivo no inventário |
| Upload ▸ Animation… | | envia animação | PA | animações no estúdio do avatar | item que abre o envio | | arquivo no inventário |
| Upload ▸ Model… | Alt+Ctrl+U | envia modelo | NI | `ModelUploadWindow` | item | | arquivo no inventário |
| Upload ▸ Material… | | envia material | PA | `ModelMaterialsWindow` só dentro do modelo | | API de material avulso? | |
| Upload ▸ Bulk… | | vários arquivos | PA | importação .zip no inventário; a janela do Windows escolhe um arquivo por vez | | | |
| Undo / Redo | Ctrl+Z / Ctrl+Y | desfaz / refaz | NI | construção e terreno | itens ativos só na construção | | M |

Os preços do Second Life ("L$[COST]") **não entram**: os envios são grátis por decisão do dono (28/11/2026).

## Help (Ajuda)

| Second Life | Comportamento | Sit. | LifeVerse | O que fazer | Dependência | Validação |
|---|---|---|---|---|---|---|
| Knowledge Base / Wiki / Forums / Support portal / Blogs | abrem sites | DE | não há sites públicos de ajuda do LifeVerse | ficam fora até existirem | endereços oficiais | |
| (do LifeVerse) Primeiros passos · Atalhos e controles · Manual dos scripts | | EF | `WelcomeWindow`, `Hud.HelpWindow`, `ScriptDocsWindow` | manter | | A |
| Report Abuse | denúncia | PA | denúncia de pessoa e de resultado de busca | item que denuncia a ilha ou o terreno daqui | API aceita `report/{kind}` | denúncia chega |
| Report Bug | relatar erro | PA | "Exportar diagnóstico" grava um arquivo | item; envio ao suporte depende de um canal | canal de suporte | arquivo gerado |
| Bumps, Pushes & Hits | quem te empurrou | NA | não há empurrões nem dano | | | |
| About | versão e sistema | PI | versão aparece na entrada | janela "Sobre o LifeVerse": versão, GPU, servidor | | dados corretos |

## Advanced, Develop e Admin (ocultos)

| Second Life | Sit. | LifeVerse | Decisão |
|---|---|---|---|
| Advanced ▸ Set UI Size to Default / Window Size | PA | escala da interface nas Configurações | item que volta a escala padrão |
| Advanced ▸ Performance Tools ▸ Lag Meter / Statistics Bar / Scene Load | NI | painel de desempenho (F3) | item |
| Advanced ▸ Highlighting / Rendering Types / Rendering Features | NA | o HDRP não liga e desliga tipos assim; só ferramentas de diagnóstico | fora |
| Advanced ▸ Shortcuts ▸ Close Window Ctrl+W / Close All | PI | não há fechar janela por tecla | fechar a janela da frente / todas |
| Advanced ▸ Shortcuts ▸ Mouselook (M) | NI | primeira pessoa (V) | item; mantém V |
| Advanced ▸ Shortcuts ▸ Reset View (Esc) | NI | recentrar a câmera (R) | item; mantém R |
| Advanced ▸ Show Debug Settings | PA | Configurações com busca (`SettingsCatalogWindow`) | item |
| Advanced ▸ Show Develop Menu (Ctrl+Alt+Q) | PI | Desenvolver aparece sempre | liga/desliga local |
| Develop ▸ Consoles / Show Info | PA | desempenho (F3), exportar diagnóstico | itens que já existem; nada que mude dados do servidor |
| Develop ▸ Force an Error / Simulate a Memory Leak | NA | perigoso para jogadores | **nunca** |
| Develop ▸ Render Metadata / Rendering / Network / Cache / Terrain / XUI / Avatar / Logging | PI ou NA | | escolher poucos e úteis depois (por exemplo, caixas de colisão, rede) |
| Develop ▸ Request Admin Status / Show Admin Menu · Admin ▸ (tudo) | DE | a administração é o painel web `/admin` com MFA | **não entra no jogo** |

## Proposta para a Fase 2 (estrutura do menu ⋮)

Seguindo o SL 26.4, com nomes em português:

1. **Eu**: Perfil · Inventário · Marcos · Lugares visitados · Controles da câmera · Avisos ── ☐ Ausente · ☐ Não perturbe ── Comprar VerseCoin · Meus anúncios · Conta e privacidade ── Configurações · Barra de ferramentas · Esconder a interface · ☐ Mostrar anexos de tela ── Sair da ilha · Fechar o LifeVerse.
2. **Avatar**: O que estou vestindo · Meus visuais · Editar forma · Editar peças · Tirar ▸ (Roupas ▸ peças vestidas, Tirar todas · Anexos ▸ anexos vestidos) · Tirar todos os anexos ── Sentar/levantar · Voar/pousar · Parar animações · ☐ Movimento… · ☐ Sempre correr ── ☐ Gestos ── Refazer o corpo ── Ajuda com o avatar.
3. **Comunicar**: ☐ Conversas · ☐ Conversa local · ☐ Falar · Histórico ── ☐ Gestos ── ☐ Amigos · ☐ Grupos · ☐ Pessoas perto · ☐ Bloqueados ── ☐ Não perturbe.
4. **Mundo**: Marcar este lugar · Destinos · ☐ Mapa · ☐ Mini-mapa · Eventos · ☐ Buscar ── Ilha de Boas-vindas · Ilha anterior · Próxima ilha ── Foto · Zoom ▸ ── Sobre a ilha · Sobre este terreno · Gerenciar esta ilha · Gerenciar terrenos · Minhas propriedades · Comprar este terreno · Mercado imobiliário ── Mostrar ▸ · ☐ Desempenho… ── Ambiente ▸ · ☐ Silenciar o som.
5. **Construir**: ☐ Construir · Ferramenta ▸ · Agrupar · Desagrupar ── Focar / Aproximar da seleção ── Objeto ▸ · Scripts ▸ ── Opções ▸ · Enviar ▸ (Imagem, Animação, Modelo, Pacote .zip) · Editar terreno ── Desfazer · Refazer. Mercado e Ofertas de itens (hoje em "Conteúdo") vão para Eu e Construir › Objeto.
6. **Ajuda**: Primeiros passos · Atalhos e controles · Manual dos scripts ── Denunciar este lugar · Relatar um problema ── Sobre o LifeVerse.
7. **Desenvolver** (oculto, ligado por Ctrl+Alt+Q ou nas Configurações): Desempenho · Exportar diagnóstico · Configurações avançadas.

**Não entram** os itens NA e os DE ainda sem serviço (casa, altura do corpo, som, sites de ajuda, administração). Ficam listados aqui e em `FALTA_FAZER.md`, não como botões mortos.

## Ordem de implementação proposta

1. **Folha ⋮ com submenus** (Fase 3): categorias do SL, submenus, itens com marca, itens cinza com dica do porquê, atalho mostrado a partir de `KeyBindings` (deixa de vir do texto), setas, Enter e Esc. Comandos num registro único (id, nome, ícone, atalho, visibilidade, habilitado, marca, ação) chamado pelo ⋮, pela barra e pelos atalhos, para cada coisa ter uma só implementação.
2. **Atalhos Ctrl** do SL que não brigam (Ctrl+I, M, P, T, H, F, G, K, O, R, U, B, E, Q, Shift+F/G/A/M/S/U) e correção do "Ctrl esquerdo = descer".
3. **Itens NI**: só ligar ao que existe (estado Ausente/Ocupado, Sempre correr, sentar, voar, ferramentas da construção, agrupar, grade, abrir janelas na aba certa).
4. **PA e PI pequenos e só do cliente**: Tirar todas as roupas e anexos, lugares visitados, zoom, ambiente, silenciar, mostrar anexos de tela, refazer o corpo, Sobre, fechar janela (Ctrl+W), Desenvolver oculto.
5. **PI com servidor**: parar animações, limites de terrenos e linhas de proibição, filtros de seleção, permissões padrão, envio de som. Cada um com teste em dois clientes.
6. **Validação (Fase 5)**: um teste automático que abre cada item do registro e confere a janela certa, a contagem de janelas e o estado da marca; autoteste do mundo; dois clientes para os itens M; tabela final de paridade.
