# Sistema social — Fase 1: auditoria (1/12/2026)

Pedido: amizades, grupos, mensagens privadas, chat de grupo, chamadas e salas de voz, presença, notificações e bloqueios, "como no Second Life", **reaproveitando o que já existe**. Esta é a auditoria que o pedido exige antes de qualquer implementação. **Nada foi mudado no código.** Tudo abaixo foi lido no código do `main` (6bbd517).

## 1. O que já existe

### API (`backend/Modules/Social`, `Groups`, `Users`)
- **Amizades** (`SocialEndpoints`, `RelationEndpoints`): `GET /api/v1/social/friends`, `friends/requests` (pedir, listar), `friends/{id}/accept`, `decline`, remover. Tabela `Friendships` (`UserId`, `FriendUserId`, `Status`). Avisos ao vivo `friend_request`, `friend_accepted`. Duplicidade e limites tratados no endpoint. Também: seguir (`UserFollows`), silenciar (`UserMutes`), relação entre duas pessoas (`relation/{id}`, `relations`).
- **Bloqueios:** `UserBlocks`, `POST/DELETE social/blocks/{id}`, lista. Bloqueio vale para mensagem privada, convite de teleporte, oferta de item, busca, mapa, feed e venda.
- **Mensagens:** `SocialMessages` (canal `private`/`group`/ilha, `ClientMessageId` contra duplicidade, `ReadAt`, `DeletedAt`). Envio com limite de 20 mensagens por 10 s, bloqueio nos dois sentidos, escolha de privacidade de quem recebe (`PrivateMessages`), grupo exige ser membro e não estar silenciado. Histórico paginado, marcar como lida, contador (`social/summary`).
- **Presença:** `PUT social/presence` (`online`, `away`, `busy`, `invisible`, `offline`) e `GET presence/{id}`; o documento de privacidade (`Users.PrivacyJson`) esconde presença, perfil, grupos e outros.
- **Grupos** — o mais completo ([GROUPS.md](../GROUPS.md), [GROUPS_REDESIGN.md](../GROUPS_REDESIGN.md)): criar, privacidade e política de entrada (aberto, por aprovação, por convite), categoria, idioma, classificação, sede, cargos com nível e permissões (os quatro de sistema e cargos próprios, título), convites com mensagem, solicitações de entrada (aprovar e negar), expulsar, banir (com prazo), silenciar, transferir e dissolver, grupo ativo, avisos, **chat do grupo** (`GET/POST groups/{id}/chat`, apagar mensagem), eventos, terrenos, tesouraria, lojas, propostas e votações, auditoria (`GroupAuditEntries`), notificações de grupo configuráveis. Tabelas: `SocialGroups`, `GroupMembers`, `GroupRoles`, `GroupInvites`, `GroupJoinRequests`, `GroupBans`, `GroupAnnouncements`, `GroupNotifications`, `GroupAuditEntries` e outras.
- **Notificações:** `NotificationHub` (WebSocket `/api/v1/notifications/ws`, até 4 conexões por pessoa), `NotificationCenter` (`GET notifications/center` com categoria, não lidas, busca e paginação; `POST center/read`).
- **Denúncias:** `SocialReports` e `POST social/reports`; `SearchReports` para busca.
- **Voz:** só o que está na seção 3.

### Jogo (`unity/UnityClient/Assets/LifeVerse/UI`)
- `SocialWindow` (Amigos, Pedidos, Mensagens, Grupos), `PeopleHubWindow` (Perto de você, Vistos recentemente, Amigos agora), `PeopleWindows`, `GameApp.People.cs`, `ChatPanel` (abas de conversas: ilha, privadas, grupos), `GroupsHubWindow` (Meus grupos, Descobrir, Convites, Avisos, Criar em 4 passos), `GroupProfileWindow` (12 abas, inclui Chat), `NotificationCenterWindow` e o sino, `AccountPrivacyWindow`, menu radial da pessoa com "Convidar" para grupo, menu ⋮ (Comunicar).
- Tudo em UI Toolkit, no tema Varanda (`Theme.uss`), com o gerenciador de janelas `FloatingWindow` e `Hud`.

## 2. Matriz

| Funcionalidade | Estado atual | Ação |
|---|---|---|
| Pedir, aceitar, recusar e remover amizade | Existe (API e jogo) | Reutilizar. Falta **cancelar** pedido enviado e aviso de recusa (`friend_declined`) |
| Lista de amigos com avatar, nome e status | Existe (`SocialWindow`, `PeopleHub`) | Reutilizar; ampliar com última atividade e localização autorizada |
| **Favoritos e categorias de amigos** | **Não existe** | Implementar (tabela nova ou colunas em `Friendships`) |
| **Permissões por amigo** (ver status, localização, ilha, teleporte, mensagens, convites, chamadas) | **Não existe** (só a privacidade global em `PrivacyJson`) | Implementar no servidor, sobre a privacidade existente |
| Silenciar notificações de um amigo | Existe `UserMutes` (silencia voz e chat); não silencia só avisos | Ampliar |
| Bloquear / desbloquear | Existe | Reutilizar |
| **Bloqueio contornado por grupo** | **Falha encontrada:** convites, solicitações e chat de grupo **não consultam `UserBlocks`** | Corrigir (Fase 8) |
| Grupos: criar, cargos, permissões, convites, solicitações, banir, expulsar, transferir, auditoria | Existe e é extenso | Reutilizar; só conferir lacunas pontuais (ver 4) |
| Grupo favorito / ativo | Ativo existe; favorito não | Ampliar |
| Mensagens privadas persistentes, entrega, histórico, offline, não lidas | Existe (`SocialMessages`, `ReadAt`, `summary`) | Reutilizar |
| **Responder, editar, excluir só para si, arquivar, fixar, silenciar, buscar** | **Não existe** (há `DeletedAt` global, sem "para si") | Implementar (tabela de estado por pessoa e conversa) |
| Chat de grupo: tempo real, histórico, moderação, silenciar, apagar | Existe | Reutilizar; **fixar mensagem** e **modo "só cargos autorizados"** a conferir |
| **Voz: chamada privada entre duas pessoas** | **Não existe** | Ampliar o Voice existente (ver 3) |
| **Voz: salas e convites** | **Não existe** | Ampliar o Voice existente |
| Voz: dispositivos, microfone, sensibilidade, volume, silenciar pessoa | Existe (proximidade) | Reutilizar nos controles da chamada |
| Presença e mensagem de status | Status existe; **mensagem personalizada** não | Ampliar |
| Notificações sociais centralizadas | Existe (central e sino) | Reutilizar; incluir chamada recebida e perdida |
| Denúncias | Existe `social/reports` | Reutilizar; denunciar **mensagem** a conferir |
| Interface | Existe, com padrão e janelas próprias | Integrar ao padrão; **não** criar janelas paralelas |

## 3. Voice: o que realmente é

- O Voice atual é **voz de proximidade dentro da ilha** (`Audio/VoiceChat.cs`): o microfone é cortado em quadros de 20 ms, 16 kHz, comprimido em Opus e enviado como `SubmitVoiceMessage` (0x16) ao **servidor de ilha**, que repassa (`ReceiveVoiceMessage`, 0x96) só a quem está a até 25 m e em terrenos onde a voz é permitida (`VoiceRelay`). Há pré-rolagem, portão de sensibilidade, proteção contra eco, dispositivos, bloqueio por terreno e controle de volume por pessoa. Nada é gravado.
- **Consequência:** esse caminho só liga quem está **na mesma ilha e perto**. Uma chamada privada entre dois amigos em ilhas diferentes **não cabe nele**: o servidor de ilha só conhece quem está nela. Isso é uma limitação real, comprovada no código, não uma preferência.
- Existe também `POST /api/v1/voice/rooms/{room}/token`, que assina um JWT para um servidor LiveKit (`Audience = "livekit"`). É sobra de uma fase antiga: **nenhum cliente Unity o usa e não há servidor LiveKit na infraestrutura** (os documentos antigos dizem "LiveKit não verificado"). Não é um Voice funcionando.

**Caminho que reaproveita sem criar um Voice novo:** manter a captura, o codec (Opus), o portão, os dispositivos e a recepção do `VoiceChat` e `VoiceListener` como estão, e ampliar o **relé**: um canal de voz identificado (chamada ou sala) em que o servidor encaminha os pacotes aos participantes do canal **sem olhar a distância nem a ilha**. Duas formas de fazer o relé:
1. **No servidor de ilha**, para quem está na mesma ilha (a mudança é pequena: um conjunto de ouvintes por canal em vez do raio de 25 m). Não resolve ilhas diferentes.
2. **Na API**, por WebSocket, para todos (a infraestrutura de tempo real já existe: `NotificationHub`). É a única que cobre chamadas entre ilhas, mas exige tráfego de áudio pela API. Precisa de decisão: a API hoje não carrega áudio, e o desempenho por esse caminho (Easypanel, um processo) não foi medido.

Mudar o protocolo (nova mensagem `Wire`, versão 14) pede publicar jogo e servidor de ilha juntos. Isso e a escolha entre (1) e (2) são decisões suas, descritas na seção 5.

## 4. Lacunas menores já vistas
- Cancelar pedido de amizade enviado: a API não tem rota própria.
- Aviso "recusada" em tempo real: não existe.
- Grupos: a conferir "mensagem fixada" e "só cargos autorizados escrevem" na aba Chat.
- Mensagens: não há contagem de não lidas **por conversa** na janela, só total; ler o histórico paginado de uma conversa inteira "carregando mais" a conferir.
- Tamanhos pedidos para as janelas (440×590, 680×500, 760×600 etc.) **diferem das atuais** (`SocialWindow` e `GroupsHubWindow` 720×620). A regra do pedido é "usar o gerenciador existente": os tamanhos entram como padrão das janelas existentes, não como janelas novas.

## 5. Decisões que dependem de você
1. **Voz entre ilhas.** Chamadas só entre quem está na mesma ilha (relé no servidor de ilha, protocolo 14), ou também entre ilhas (relé de áudio na API, com custo e risco que não medi)?
2. **Banco.** O pedido exige tabelas novas (categorias e favoritos de amigos, permissões por amigo, estado das conversas, sessões de chamada e sala). Cada migração é uma mudança de banco de produção: eu preparo e testo no PostgreSQL local, e você autoriza e implanta.
3. **Ordem.** As fases 2 a 10 do pedido são grandes. Sugiro começar pelo que não depende de voz (fase 2, amizades) e deixar a voz para depois da decisão 1.

## 6. Nesta fase
Só leitura e este documento. Não houve compilação, teste nem mudança de comportamento. Arquivos tocados: `docs/social/AUDITORIA.md` (novo).
