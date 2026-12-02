# Sistema social — Fase 5: chat dos grupos (2/12/2026)

Auditoria em [AUDITORIA.md](AUDITORIA.md); fases anteriores em [FASE-2.md](FASE-2.md), [FASE-3.md](FASE-3.md) e [FASE-4.md](FASE-4.md). A voz segue adiada.

## O que já existia e foi reaproveitado
O chat de cada grupo (`GET/POST /api/v1/groups/{id}/chat`, histórico, mensagens na mesma tabela `social.messages`, limite de 20 mensagens em 30 s, silenciar membro, apagar mensagem própria ou de quem tem cargo abaixo), o aviso ao vivo `group_message`, os anúncios oficiais (permissão de publicar anúncios, fixados e apagados) e o histórico administrativo do grupo.

## O que foi acrescentado

### API (migração `Phase111GroupChatModes`, [SQL](migracao-Phase111.sql): só soma três colunas)
- `social.groups.chat_mode` (`open`, padrão) e `chat_locked_until`; `social.messages.pinned_at`.
- **Quem pode escrever**, por `PUT /api/v1/groups/{id}/chat-settings` `{mode, minutes}` (precisa da permissão de moderar o chat):
  - **open:** todos os membros;
  - **staff:** só o líder e quem modera o chat ou publica anúncios (`chat_staff_only`);
  - **locked:** ninguém (`chat_locked`), por 1 a 10080 minutos ou até alguém abrir; um bloqueio com prazo vencido vira chat aberto sozinho.
  Os membros recebem `group_chat_mode` ao vivo e o histórico administrativo guarda `chat_mode`.
- **Mensagens fixadas**: `POST/DELETE /groups/{id}/chat/{mensagem}/pin`, só com a permissão de moderar o chat, no máximo 3 (`too_many_pinned`); entram no histórico (`message_pinned`, `message_unpinned`). A mais nova fixada vem primeiro.
- `GET /groups/{id}/chat-info`: o modo, se você pode escrever, se pode moderar, até quando está silenciado e as fixadas.
- `GET /groups/{id}/online`: os membros online, ausentes ou ocupados, **só como cada um deixa você ver** (a escolha de privacidade dele e, se são amigos, a permissão "online" da Fase 2).
- **Bloqueios e silenciados no chat do grupo:** quem você bloqueou, quem bloqueou você e quem você silenciou **não aparecem no seu chat e não recebem seu aviso** (e você não recebe o deles). Era uma brecha: o chat de grupo ignorava os bloqueios.

### Jogo: aba **Chat** do perfil do grupo (a janela existente)
- Faixa com o estado ("Chat restrito…", "Chat bloqueado até…", "Você está silenciado…"), os que estão online agora, as mensagens fixadas e a conversa.
- Quem modera vê **Abrir o chat**, **Só a equipe**, **Bloquear por 15 min**, **por 1 hora** e **até abrir**.
- Em cada mensagem: **Apagar** (as suas, ou qualquer uma para quem modera), **Fixar**, **Silenciar** o autor por 1 hora (com a permissão) e **Denunciar** (reaproveita `social/reports`, que já aceita `messageId`).
- **Mensagens anteriores** carrega o histórico de 50 em 50. **Histórico de moderação** lista, para quem pode ver o histórico do grupo, o que foi apagado, silenciado, fixado e as mudanças do chat.
- O campo para escrever fica desligado quando você não pode escrever; Enter envia; a aba atualiza sozinha com mensagens e mudanças de modo, sem perder o que você estava digitando.

## Testes
- API: `GroupChatTests` (4): o modo (aberto, equipe e bloqueio com prazo e aberto sozinho, só quem modera muda), fixadas (só moderador, máximo 3, a mais nova primeiro, marcadas na conversa), bloqueados e silenciados nem veem nem ouvem, online segue a privacidade. Filtro de grupos, social, amizade, busca, notificações, mensagens e privacidade: **326 aprovados, 9 pulados** (PostgreSQL).
- EditMode: **354 aprovados, 1 pulado** (`GroupChatTests`: endereço das páginas, as frases do modo, as ações de moderação).
- Autoteste do mundo (API simulada): a aba do chat com a mensagem fixada e os controles de moderação, o bloqueio por 15 minutos e a mensagem chegando à API **passam**. Ele ainda **para no menu radial em páginas**, de outro trabalho, depois dessas verificações.

## Não verificado / pendente
- **Não vi a aba na tela**, só testei o comportamento; **dois clientes e PostgreSQL** não foram usados.
- **Implantação:** o SQL `Phase111` vem depois do 110, 109 e 108, aplicados pelo dono antes da API nova; sem as colunas novas o chat de grupo falha.
- A permissão para escrever num chat restrito é "moderar o chat" ou "publicar anúncios" (não criei uma permissão nova, para não mexer nos cargos existentes).
- Responder, editar e "digitando…" no chat de grupo não existem (não foram pedidos); a denúncia usa um motivo fixo.
- Os avisos de mensagem de grupo ainda aparecem como aviso e na aba do chat da barra de baixo; não há contador de não lidas por grupo.
