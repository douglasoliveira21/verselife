# Paridade do menu ⋮ com o Second Life 26.4

Resultado das Fases 3 a 5 (30/11/2026, branch `menu-second-life`). Referência: [second-life-menu-reference.md](second-life-menu-reference.md); planejamento: [lifeverse-secondlife-feature-mapping.md](lifeverse-secondlife-feature-mapping.md).

## Como ficou

- O ⋮ ("Mais") continua sendo o único ponto de entrada. **Não há barra no topo nem outro menu.** A folha "Tudo da ilha" mantém a aparência (papel, fontes, cores do `Theme.uss`) e a seção "Sua varanda".
- **Categorias, na ordem do Second Life:** Eu · Avatar · Comunicar · Mundo · Construir · Ajuda, e **Desenvolver**, oculto até ser ligado (Mundo › Mostrar › Menu Desenvolver, ou `Ctrl+Alt+Q`).
- **Cada item** tem id, nome, ícone, atalho, marca de ligado, motivo de ficar cinza (dica ao passar o mouse), regra de visibilidade e submenu (`UI/MenuEntry.cs`).
  - Os submenus abrem ao lado do item, ao passar o mouse ou clicar, e podem ter outro submenu.
  - Itens cinza não fazem nada e explicam o porquê.
  - O atalho aparece no fim da linha.
- **Teclado:** setas para cima e para baixo na lista; direita entra no submenu ou vai ao próximo menu; esquerda volta; Enter ou Espaço executa; Esc fecha o último submenu e depois a folha. Com a folha aberta, as setas e as letras não mexem o avatar.
- **Atalhos com Ctrl, Alt e Shift** funcionam no jogo inteiro (`MenuShortcuts`), menos enquanto se digita.
  - Com Ctrl ou Alt apertado, as letras do jogo (G acenar, H dançar, B construir…) não disparam.
  - O **Ctrl esquerdo sozinho** continua agachando, depois de 0,18 s; usado num atalho, não agacha.
- **Janelas:** o menu abre a janela que já existe. Se ela já está aberta, traz para a frente (`Hud.Show`), e nunca abre duas. Os itens com marca (Inventário, Mapa, Buscar, Pessoas, Grupos…) abrem e fecham a mesma janela do botão da barra.
- **Segurança:** o menu só chama o que a API e o servidor de ilha já validam (tirar roupa e anexo, denúncia, compra, gestão da ilha). Nenhuma permissão nova foi criada no cliente.

## Tabela de paridade

Sit. = situação no LifeVerse. **Integrado**: o menu chama o que já existia. **Implementado**: feito agora. **Pendente**: fica para depois, fora do menu. **NA**: não se aplica.

### Categorias

| Second Life | LifeVerse | Resultado |
|---|---|---|
| Me | Eu | Implementada |
| Avatar | Avatar | Implementada |
| Communicate | Comunicar | Implementada |
| World | Mundo | Implementada |
| Build | Construir | Implementada |
| Help | Ajuda | Implementada |
| Advanced (oculto) | (alguns itens em Desenvolver) | Parcial: o LifeVerse junta Advanced e Develop num só menu oculto |
| Develop (oculto) | Desenvolver (oculto) | Implementada, com poucos itens |
| Admin | — | NA: a administração é o painel web `/admin` com MFA |

### Eu

| Second Life | LifeVerse | Atalho | Sit. | Comportamento |
|---|---|---|---|---|
| Profile… | Perfil… | | Integrado | Equivalente |
| Inventory… | Inventário | Ctrl+I | Integrado | Equivalente (marca, abre e fecha) |
| Places… | Marcos… | — | Integrado | Diferente: sem Ctrl+L, que no próprio SL 26.4 colide com Link |
| Visited places… | Lugares visitados ▸ | — | Implementado | Equivalente: últimas 12 ilhas, guardadas neste computador; a atual marcada e cinza |
| Picks… | Favoritos do perfil… | | Integrado | Equivalente |
| Camera Controls… | Controles da câmera | Ctrl+K | Integrado | Equivalente |
| Notifications… | Avisos… | Alt+Shift+N | Integrado | Equivalente |
| Away / Do Not Disturb | Ausente / Não perturbe | | Integrado | Equivalente (mesmo estado do topo; os outros veem) |
| Buy L$… | Comprar VerseCoin… | | Integrado | Equivalente: a compra só aparece se a API liberar pagamentos |
| Marketplace listings… | Mercado e anúncios… | | Integrado | Parcial: abre o Mercado, não direto nos anúncios |
| Account dashboard… | Conta e privacidade… | | Integrado | Diferente: janela do jogo em vez de site |
| Membership | — | | NA | |
| Preferences… | Configurações… | Ctrl+P | Integrado | Equivalente |
| Toolbar buttons… | Barra de ferramentas… | | Integrado | Equivalente |
| Hide all controls | Esconder a interface | Ctrl+Shift+U | Integrado | Equivalente (modo imersivo; F10 continua) |
| Show HUD Attachments | Mostrar anexos de tela | Alt+Shift+H | Implementado | Equivalente (só na sua tela) |
| (Advanced) Close Window | (oculto) | Ctrl+W | Implementado | Equivalente: fecha a janela da frente |
| Exit | Sair da ilha · Fechar o LifeVerse | Ctrl+Q | Integrado | Equivalente |
| — | Carteira…, Ofertas de itens… | | Integrado | Do LifeVerse, mantidos |

### Avatar

| Second Life | LifeVerse | Atalho | Sit. | Comportamento |
|---|---|---|---|---|
| Now wearing… | O que estou vestindo… | Ctrl+O | Integrado | Equivalente (estúdio do avatar, aba Roupas) |
| My outfits… | Meus visuais… | | Integrado | Equivalente |
| Edit shape… | Editar forma… | | Integrado | Equivalente |
| Edit outfit parts… | Corpo, roupas e animações… | | Integrado | Equivalente |
| Take off ▸ Clothes / HUD / Detach | Tirar ▸ Roupas ▸ · Anexos ▸ | | Implementado | Equivalente: lista o que está vestido; usa as mesmas chamadas da janela do avatar e da de anexos |
| Detach All | Tirar todos os anexos | | Implementado | Equivalente: um pedido por anexo, a API decide cada um |
| Remove selected attachments | — | | Pendente | |
| Hover height… | — | | Pendente | Depende de protocolo e API |
| Sit / stand | Sentar / levantar | Alt+Shift+S | Integrado | Equivalente (a mesma ação da tecla X) |
| Fly / land | Voar / pousar | Home | Integrado | Equivalente (a mesma ação da tecla F) |
| Stop animations | Parar animações | Alt+Shift+A | Implementado | **Parcial:** acenar e dançar param para todos; um gesto curto já enviado termina sozinho na tela dos outros, porque o protocolo não tem mensagem de parar |
| Walk / run / fly… | Movimento… | | Integrado | Equivalente |
| Always run | Sempre correr | Ctrl+R | Integrado | Equivalente (mesma configuração) |
| Gestures… | Gestos | Ctrl+G | Integrado | Diferente: abre o menu radial de gestos |
| Reset skeleton | Refazer o corpo | | Implementado | Equivalente: lê o avatar e os anexos de novo |
| Attachment scripts… | — | | Pendente | Anexos não rodam scripts |
| Avatar Welcome Pack… | — | | NA | |
| Help with avatars… | Ajuda com o avatar | | Integrado | Abre Atalhos e controles |

### Comunicar

| Second Life | LifeVerse | Atalho | Sit. | Comportamento |
|---|---|---|---|---|
| Conversations… | Conversas | Ctrl+T | Integrado | Equivalente (janela Social, aba Mensagens) |
| Nearby Chat… | Conversa local | Ctrl+H | Integrado | Equivalente |
| Speak | Falar | | Integrado | Equivalente: marca quando o microfone está aberto; cinza com o motivo se a voz está desligada ou proibida no terreno |
| Conversation Log… | — | | Pendente | As mensagens privadas já guardam histórico em Conversas; o chat local não é guardado (decisão de privacidade) |
| Gestures… | Gestos | Ctrl+G | Integrado | O mesmo item do Avatar |
| Friends | Amigos | Ctrl+Shift+F | Integrado | Equivalente |
| Groups | Grupos | Ctrl+Shift+G | Integrado | Equivalente |
| Nearby people | Pessoas perto | Ctrl+Shift+A | Integrado | Equivalente |
| Block List | Bloqueados… | | Integrado | Equivalente |
| Do Not Disturb | Não perturbe | | Integrado | O mesmo item de Eu |

### Mundo

| Second Life | LifeVerse | Atalho | Sit. | Comportamento |
|---|---|---|---|---|
| Landmark This Place | Marcar este lugar… | | Integrado | Parcial: abre a aba Marcos para dar o nome (não cria com um clique) |
| Destinations… | Destinos… | | Integrado | Equivalente |
| World map | Mapa do mundo | Ctrl+M | Integrado | Equivalente |
| Mini-map | Mini-mapa | Ctrl+Shift+M | Integrado | Equivalente |
| Events | Eventos… | Ctrl+E | Integrado | Equivalente (aba Eventos) |
| Search… | Buscar | Ctrl+F | Integrado | Equivalente |
| Legacy Search… | — | | NA | |
| Teleport home / Set home | Ilha de Boas-vindas | | Pendente | Não existe "casa" na API; a Ilha de Boas-vindas ocupa o lugar |
| — | Ilha anterior · Próxima ilha | | Integrado | Do LifeVerse, mantidos |
| Snapshot | Tirar foto | Ctrl+Shift+S | Integrado | Equivalente (F12 continua) |
| 360 snapshot | — | | Pendente | |
| Zoom level ▸ | Zoom ▸ Afastar / Padrão / Aproximar | Ctrl+8 / 9 / 0 | Implementado | Equivalente |
| Place profile | Sobre a ilha… | | Integrado | Equivalente |
| About land | Sobre este terreno… | | Integrado | Equivalente |
| Region / Estate | Gerenciar esta ilha… | | Integrado | Equivalente; a API recusa quem não gerencia |
| — | Gerenciar terrenos… · Mercado imobiliário… | | Integrado | Do LifeVerse, mantidos |
| My land holdings… | Minhas propriedades… | | Integrado | Equivalente |
| Buy this land | — | | Pendente | A compra continua em Sobre este terreno e no Mercado imobiliário |
| My Linden Home… | — | | NA | |
| Show ▸ Ban lines / Beacons / Property lines / Land owners / Coordinates | — | | Pendente | |
| Show ▸ Advanced Menu | Mostrar ▸ Menu Desenvolver | Ctrl+Alt+Q | Implementado | Equivalente (junta o "Show Develop Menu") |
| Improve graphics speed… | Desempenho | F3 | Integrado | Diferente: abre o painel de desempenho |
| Environment ▸ Sunrise / Midday / Sunset / Midnight | Ambiente ▸ Nascer do sol / Meio-dia / Pôr do sol / Meia-noite | Ctrl+Shift+O / Y / N / Z | Implementado | Equivalente (só para você) |
| Environment ▸ Use Shared Environment | Ambiente ▸ Céu da ilha | Ctrl+Shift+X | Implementado | Equivalente |
| Environment ▸ Personal Lighting… | Ambiente ▸ Hora e clima só para você… | | Integrado | Equivalente |
| Environment ▸ Midday (Legacy) / Switch to Shared after teleport / Pause Clouds | — | | NA / Pendente | |
| Mute/unmute sound | Silenciar o som | Ctrl+Alt+Shift+M | Implementado | Equivalente: zera o volume geral e devolve o anterior |

### Construir

| Second Life | LifeVerse | Atalho | Sit. | Comportamento |
|---|---|---|---|---|
| Build | Construir | Ctrl+B | Integrado | Equivalente (B continua) |
| Select Build Tool ▸ Focus / Move / Edit / Create / Land | Ferramenta ▸ Focar / Mover / Editar / Criar / Terreno | Ctrl+1…5 | Integrado | Equivalente: as cinco ferramentas da janela de construção |
| Link / Unlink | Agrupar / Desagrupar | Ctrl+L / Ctrl+Shift+L | Integrado | Equivalente; cinza sem seleção |
| Edit Linked Parts / Select Elements | — | | Pendente | |
| Focus / Zoom to Selection | — | | Pendente | Também precisa de outra tecla: H é gesto |
| Object ▸ Take | Objeto ▸ Guardar no inventário… | | Integrado | Equivalente |
| Object ▸ Duplicate | Objeto ▸ Duplicar | Ctrl+D | Integrado | Equivalente |
| Object ▸ Return / Delete | Objeto ▸ Apagar, devolver e mais… | | Integrado | Diferente: abre o menu da construção, que pede confirmação |
| Object ▸ Buy / Take Copy | — | | Pendente | A compra continua ao clicar no objeto |
| Object ▸ Save Back to Object Contents | — | | NA | |
| — | Objeto ▸ Colocar do inventário… | | Integrado | Do LifeVerse |
| Scripts ▸ | Scripts ▸ Script de um objeto… · Manual dos scripts… | | Integrado | Parcial: reiniciar, ligar e desligar pendentes; recompilar LSL/Mono não se aplica |
| Pathfinding ▸ | — | | NA | |
| Options ▸ Snap to Grid / Grid Options… | Opções ▸ Encaixar na grade · Opções da grade… | — / Ctrl+Shift+B | Integrado | Equivalente; sem G sozinho (é gesto) |
| Options ▸ filtros de seleção, realces, permissões padrão | — | | Pendente | |
| Upload ▸ Model… | Enviar ▸ Modelo… | Ctrl+Alt+U | Integrado | Equivalente (janela do Windows) |
| Upload ▸ Image… / Bulk… | Enviar ▸ Imagem, pacote .zip e outros (no inventário)… | Ctrl+U | Integrado | Diferente: os envios de imagem e pacote ficam no inventário |
| Upload ▸ Animation… | Enviar ▸ Animação (no avatar)… | | Integrado | Equivalente |
| Upload ▸ Sound… / Material… | — | | Pendente | O cliente não envia som; material só dentro do modelo |
| (Build ▸ Land Tool) | Editar terreno | T | Integrado | Equivalente |
| Undo / Redo | Desfazer / Refazer | Ctrl+Z / Ctrl+Y | Integrado | Equivalente; cinza sem construção |

### Ajuda

| Second Life | LifeVerse | Sit. | Comportamento |
|---|---|---|---|
| Knowledge Base / Wiki / Forums / Support / Blogs | — | Pendente | Não há sites públicos de ajuda |
| — | Primeiros passos · Atalhos e controles · Manual dos scripts | Integrado | Do LifeVerse, mantidos |
| Report Abuse | Denunciar esta ilha… | Implementado | Mesma denúncia da busca; ilha fora da busca, ilha própria e limite diário viram mensagens claras |
| Report Bug | Relatar um problema… | Implementado | Parcial: grava o diagnóstico e diz onde está; ainda não há canal para enviar |
| Bumps, Pushes & Hits | — | NA | |
| About | Sobre o LifeVerse | Implementado | Versão, Unity, servidor, ilha, sistema, placa de vídeo e memória |

### Desenvolver (oculto)

| Second Life | LifeVerse | Sit. |
|---|---|---|
| Advanced ▸ Performance Tools | Desempenho (F3) | Integrado |
| Develop ▸ Consoles / Show Info | Exportar diagnóstico | Integrado (parcial) |
| Advanced ▸ Show Debug Settings | Todas as configurações… | Integrado |
| Show Develop Menu | Esconder este menu (Ctrl+Alt+Q) | Implementado |
| Force an Error, Simulate a Memory Leak, Admin | — | NA: nunca para jogadores |
| Rendering / Network / Cache / XUI / Avatar | — | Pendente, a escolher |

## Testes

| Teste | Onde | Resultado (30/11/2026) |
|---|---|---|
| EditMode (inclui 5 novos em `MenuTests`) | Unity 6000.6.9f1 | **322 aprovados, 0 falhas, 1 pulado** (o que abre a janela real do Windows, como antes) |
| Autoteste do mundo no jogo montado (`-lifeverse-world-selfcheck`) | `Builds/Windows/LifeVerse.exe` | **424 aprovados** (eram 415) |

O que o autoteste confere no menu:
- a ordem dos menus na folha, com o Desenvolver escondido;
- nenhum atalho repetido;
- o submenu abrindo ao lado do item;
- fechar a folha fecha os submenus;
- seis itens rodados duas vezes cada, sem abrir janela duplicada;
- Inventário abrindo de verdade, com a marca seguindo;
- Ausente e Disponível;
- Agrupar cinza com o atalho mostrado;
- o menu Desenvolver aparecendo ao ligar;
- a versão em "Sobre".

Nas teclas, o autoteste confere que Ctrl+G encontra os Gestos do menu e não acena, que depois de um atalho o Ctrl segurado não agacha, e que o Ctrl sozinho continua agachando.

### Não verificado

- **Navegação por teclado dentro da folha** (setas, Enter, Esc): o código existe, mas nenhum teste automático aperta essas teclas na folha.
- **Mouse de verdade** passando sobre os itens para abrir submenus. As fotos do autoteste mostram a aparência, mas uma pessoa precisa experimentar.
- **Dois clientes** para os itens que os outros veem: estado, tirar roupa e anexo, sentar, voar, parar gestos. Eles usam as mesmas chamadas já testadas nas janelas e teclas, mas o caminho pelo menu não foi visto em dois clientes.
- Telas pequenas e escalas de interface diferentes. A folha rola quando falta altura; o submenu muda de lado quando não cabe.
- Ctrl+F com a janela de Configurações em foco mas fora do campo de busca: abre a busca global também.

## Diferenças justificadas

1. **Sem Ctrl+L para Marcos:** no próprio XML do SL 26.4 ele colide com Link.
2. **G e H sozinhos continuam sendo gestos:** "Snap to Grid" e "Focus on Selection" do SL usam essas letras.
3. **Advanced e Develop viraram um menu oculto só (Desenvolver)**, com poucos itens seguros.
4. **"Casa" é a Ilha de Boas-vindas**, até a API ter uma casa.
5. **Os envios de imagem e pacote continuam no inventário**, onde já viviam; o menu leva até lá.
6. **"Sua varanda" ficou na folha.** Eu tinha proposto levá-la para Eu › Barra de ferramentas, mas mantê-la evita perder um caminho que as pessoas já usam; Barra de ferramentas também está em Eu.
