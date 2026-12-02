# Sistema social do LifeVerse: relatório final (2/12/2026)

Pedido do dono de 1/12/2026: amizades, grupos, mensagens privadas, chat de grupo, chamadas e salas de voz, presença, notificações, bloqueios e denúncias, "como no Second Life", **reaproveitando o que já existe**. Feito em fases, cada uma com o seu documento: [auditoria](AUDITORIA.md), [Fase 2](FASE-2.md), [Fase 3](FASE-3.md), [Fase 4](FASE-4.md), [Fase 5](FASE-5.md), [Fase 8](FASE-8.md), [Fase 9](FASE-9.md) e esta (Fase 10). **A voz (Fases 6 e 7) foi adiada por decisão do dono.**

## 1. Auditoria inicial
Quase todo o ecossistema já existia: amizades, grupos completos (cargos, permissões, auditoria, chat, anúncios, eventos, terrenos, tesouraria), mensagens privadas, presença, bloqueios, denúncias, a central de notificações e o painel de moderação. As lacunas reais eram: favoritos, listas e permissões por amigo; regras e fundador do grupo; ações de mensagem (responder, editar, arquivar, fixar, excluir para mim); modo de escrita, fixadas e "quem está aqui" no chat de grupo; avisos persistentes de amigos e de mensagens; validação das denúncias; e a **voz**, que só existe como voz de proximidade dentro da ilha.

## 2. Sistemas existentes reutilizados
`Friendships`, `UserBlocks`, `UserMutes`, `SocialMessages`, `SocialGroups` e todo o `GroupService`, `NotificationHub` (WebSocket), `NotificationCenter`, `PrivacyJson`, `PlayerLocations`, o painel de moderação, o `FloatingWindow`/`Hud`/tema Varanda, o menu radial da pessoa (`PersonContextActions`) e o relé de voz (inalterado).

## 3. Sistemas ampliados
A central de notificações (convites de amizade, amigos, mensagens, excluir), a janela de grupos e o perfil do grupo, o chat do grupo, a janela da pessoa, o menu do botão direito sobre um amigo, o mapa de amigos, o envio de mensagens, os pedidos de amizade e de casamento, os convites de grupo e as denúncias.

## 4. Funcionalidades novas
| Fase | Funcionalidade |
|---|---|
| 2 | Favoritos, listas e sete permissões por amigo (ver online, onde está, ilha, teleportar, mensagens, convites, chamadas), cancelar pedido, aviso de pedido recusado, "Ir" até o amigo |
| 3 | Regras e fundador do grupo, grupos favoritos, busca e páginas de membros |
| 4 | Janela de conversas: lista, responder, editar (15 min), excluir para mim, arquivar, fixar, silenciar, buscar, entrega e leitura |
| 5 | Chat de grupo: aberto, só equipe ou bloqueado (com prazo), três mensagens fixadas, quem está online, bloqueios e silenciados respeitados |
| 8 | Central: pedidos de amizade, avisos de amigos, mensagens não lidas, excluir; denúncias validadas; bloqueio no pedido de casamento |
| 9 | Ações de amigo no menu do avatar e na janela da pessoa; mapa de amigos respeitando as permissões |
| 10 | Testes no PostgreSQL real, consultas em lote, limite de frequência, revisão de segurança |
| (antes) | Notas e scripts no inventário e arrastar do inventário para o mundo (rodada anterior, fora deste pedido) |

## 5. Arquivos criados
**API:** `Modules/Social/FriendBook.cs`, `FriendBookEndpoints.cs`, `Conversations.cs`, `SocialReports.cs`; migrações `Phase108` a `Phase112`.
**Jogo:** `UI/FriendSettingsWindow.cs`, `ConversationsWindow.cs`, `FriendActions.cs`.
**Testes:** `FriendBookTests`, `GroupPhase3Tests`, `ConversationsTests`, `GroupChatTests`, `SocialSafetyTests`, `PersonMenuFriendTests`, `SocialPostgresTests` (API); `FriendListTests`, `GroupPhase3Tests`, `ConversationsWindowTests`, `GroupChatTests`, `NotificationCenterSocialTests`, `FriendActionsTests` (EditMode).
**Documentos:** os desta pasta, com os SQLs das migrações.

## 6. Arquivos modificados (principais)
`SocialEndpoints.cs`, `PeopleEndpoints.cs`, `RelationEndpoints.cs`, `NotificationCenter.cs`, `GroupService*.cs`, `GroupEndpoints.cs`, `MapOverlays.cs`, `ProfileService.cs`, `PersonContextActions.cs` (compartilhado); `SocialWindow`, `GroupsHubWindow`, `GroupProfileWindow`, `NotificationCenterWindow`, `PeopleWindows`, `PeopleHubWindow`, `GameApp*.cs`, `LiveEvents`, `SettingsWindow`, `UserSettings`; `LocalIslandApi` (a API de teste aprende "duplicate").

## 7. Banco: o que muda (aplicar nesta ordem; todas só somam)
| Migração | O que faz |
|---|---|
| `Phase108` | tabela `social.friend_settings` |
| `Phase109` | `groups.rules`, `groups.founder_user_id`, `group_members.is_favorite` |
| `Phase110` | `messages.delivered_at`, `edited_at`, `reply_to_message_id`; tabelas `conversation_settings` e `message_hides` |
| `Phase111` | `groups.chat_mode`, `chat_locked_until`; `messages.pinned_at` |
| `Phase112` | tabela `social.notices`; `reports.category` e `message_snapshot` |
SQL pronto de cada uma em `docs/social/migracao-Phase10x.sql`. **Nenhuma foi aplicada em produção; é o dono que autoriza e aplica**, antes de implantar a API nova (ela falha sem elas).

## 8. Dependências adicionadas
**Nenhuma.** Nenhum pacote novo, nenhum serviço novo, nenhum segundo sistema de voz, de janelas ou de tema.

## 9. Testes e resultado da compilação
API: **559 aprovados, 0 pulados** no filtro de grupos, social, amizade, notificações, conversas, mensagens, privacidade, perfil, mapa, pessoa, contexto e administração, **com o PostgreSQL ligado** (inclui os 4 de `SocialPostgresTests`). Suíte inteira da API com o PostgreSQL ligado, uma vez: tudo passou, menos `SearchPostgresTests.EightThousandRealThings…`, teste de desempenho com concorrência que falhou sob a carga da suíte toda e **passa sozinho (4 de 4)**; ele não toca no sistema social. Jogo, no editor da Unity: EditMode 356 aprovados, 1 pulado (última rodada, Fase 9). O jogo montado e o autoteste do mundo foram rodados nas Fases 2 a 9; esta fase só mexeu na API.

## 10. Testes com clientes simultâneos
**Não foram feitos com duas instâncias reais do jogo.** O que existe: o autoteste do mundo roda **três jogadores num processo** contra a ilha de verdade com uma API simulada (ele cobre o que chega à API em cada tela social), os testes de API simulam dois usuários (A e B) em cada regra, e o PostgreSQL real foi usado nesta fase. Isso **não** substitui duas pessoas jogando; fica registrado como pendência.

## 11. Fase 10: o que foi feito agora
- **PostgreSQL real:** as migrações 108 a 112 aplicam num banco vazio, e os testes `SocialPostgresTests` rodam a lista de amigos, conversas, central, denúncias e o chat de grupo no PostgreSQL (o provider em memória esconde erros de tradução de consulta).
- **Consultas em lote:** a lista de amigos, "quem está online" no grupo e os amigos do mapa faziam de 1 a 3 consultas por pessoa; agora fazem duas no total. A lista de conversas e as não lidas da central traziam a última mensagem com uma consulta por conversa (até 200); agora vem na mesma consulta.
- **Limite de frequência** (240 por minuto por pessoa) nas rotas novas de amigos, conversas e notas e scripts.
- **Revisão de segurança** das rotas novas, abaixo.

### Revisão de segurança das rotas novas
| Verificação | Resultado |
|---|---|
| Toda rota exige sessão | Sim (`RequireAuthorization` nos grupos de rotas) |
| Ler/alterar o que é de outra pessoa | As mensagens, ajustes de conversa, exclusões, avisos e permissões são sempre filtrados pela pessoa da sessão; editar mensagem só o autor; fixar, trancar e silenciar só com a permissão do cargo, no grupo do pedido |
| Existência de coisas que a pessoa não vê | Denunciar mensagem de outra conversa ou de grupo alheio devolve "não encontrado" |
| Bloqueios | Respeitados em mensagem, pedido de amizade, convite de grupo, chat de grupo, teleporte, oferta de item, seguir, busca, mapa, casamento. Coberto por teste |
| Privacidade da localização | Amigos no mapa e na lista só mostram o que cada um permite (brecha do mapa fechada na Fase 9) |
| Validação de entrada | Tamanhos (nome, lista, texto, regras, motivo), listas fechadas (modo do chat, categoria, tipo de nota), minutos do bloqueio, limites (20 listas, 5 conversas fixadas, 3 mensagens fixadas, 200 avisos) |
| Spam | Pedidos de amizade pendentes (50), mensagens por tempo, chat de grupo por tempo, 20 denúncias por dia, limite por minuto nas rotas novas |
| Auditoria administrativa | Modo do chat, fixar e apagar mensagens, silenciar e mudanças do grupo vão para o histórico do grupo; a revisão das denúncias e suas decisões já eram auditadas no painel |
| Injeção | Todas as consultas são do EF Core, sem texto montado à mão |

## 12. Pendências
- **Voz (Fases 6 e 7):** chamadas privadas, salas de voz, convites e controles. Decisão do dono: depois. Pede escolher entre repassar o áudio no servidor de ilha (só mesma ilha, protocolo 14) ou pela API (qualquer ilha, sem custo medido). As permissões "me chamar por voz" já são gravadas.
- **Aplicar as migrações 108 a 112** e implantar a API nova (dono).
- **Duas pessoas jogando de verdade**, e **ver as telas** novas com mouse e teclado (nenhuma foi vista por uma pessoa).
- **Retenção:** só há limite para os avisos de amigos (200 por pessoa); mensagens, denúncias e o histórico do grupo ficam sem prazo, esperando decisão de produto.
- **Menor:** sons por tipo de aviso, arrastar amigos entre listas, responder e editar no chat de grupo, contador de não lidas por grupo, "digitando…".

## 13. Limitações de infraestrutura
O servidor de ilha em produção não respondeu nas portas UDP 7800 a 7802 em 30/11/2026 (ver [PUBLICAR-0.8.1.md](../locomocao-atmosfera/PUBLICAR-0.8.1.md)): sem ele, nenhum jogo entra em ilha, e o chat ao vivo dos grupos e as mensagens ao vivo dependem do canal da API, não da ilha. O áudio passa só pela ilha. O autoteste do mundo para num ponto do menu radial em páginas (trabalho de outra frente), depois das verificações sociais. As bibliotecas compartilhadas chegam ao jogo por DLLs fora do git: rodar `unity\UnityPlugins\build-plugins.ps1` antes de montar uma versão.
