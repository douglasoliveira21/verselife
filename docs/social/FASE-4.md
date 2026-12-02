# Sistema social — Fase 4: mensagens privadas e histórico (2/12/2026)

Auditoria em [AUDITORIA.md](AUDITORIA.md); fases anteriores em [FASE-2.md](FASE-2.md) e [FASE-3.md](FASE-3.md). A voz segue adiada.

## O que já existia e foi reaproveitado
A tabela `social.messages` (canal privado, `ClientMessageId` contra duplicidade, `ReadAt`, `DeletedAt`), o envio com limite de 20 mensagens em 10 s, a recusa por bloqueio e pelas escolhas de privacidade e pela permissão do amigo (Fase 2), o histórico paginado, o aviso ao vivo `message`, o contador (`social/summary`), a denúncia de mensagem (`POST social/reports` já aceita `messageId`) e o bloqueio. Mensagens para quem está offline ficam guardadas e aparecem quando a pessoa abre a conversa.

## O que foi acrescentado

### API (migração `Phase110PrivateConversations`, [SQL](migracao-Phase110.sql): três colunas anuláveis em `social.messages` e duas tabelas novas)
- `social.messages`: `delivered_at` (chegou), `edited_at` (editada) e `reply_to_message_id` (a quem responde).
- `social.conversation_settings`: por pessoa e conversa, fixada, arquivada, silenciada. `social.message_hides`: "excluir para mim".
- `GET /api/v1/social/conversations?archived=`: a lista, fixadas primeiro e depois a mais recente, com a última mensagem, não lidas, fixada, arquivada, silenciada.
- `GET /api/v1/social/conversations/{id}/messages?q=&page=&pageSize=`: a conversa (a página 1 é a mais nova), com a resposta citada, editada, entregue, lida, e se ainda dá para editar. Busca pelo texto em toda a conversa. **Abrir a conversa marca como entregue** o que a outra pessoa mandou.
- `POST .../conversations/{id}/read`: marca como lidas; quem enviou recebe `messages_read` ao vivo.
- `PUT .../conversations/{id}/settings`: fixar (no máximo 5), arquivar, silenciar. Arquivar desafixa. **Uma mensagem nova tira a conversa do arquivo**, a menos que esteja silenciada.
- `DELETE /api/v1/social/messages/{id}/mine`: excluir para mim. **A outra pessoa continua vendo a mensagem.** Vale também no endpoint antigo de mensagens.
- `PUT /api/v1/social/messages/{id}`: editar o texto, só quem enviou, até 15 minutos depois; a outra pessoa recebe `message_edited`.
- `POST /api/v1/social/messages` aceita `replyToMessageId` (precisa ser desta conversa e visível a quem responde, senão `bad_reply`). Passa a gravar `delivered_at` quando a pessoa está conectada. O aviso `message` leva `silenced` se o destinatário silenciou a conversa ou o amigo.

### Jogo: `ConversationsWindow` (nova, no gerenciador de janelas e no tema existentes; 680 × 500; lista de 220 px à esquerda)
- Lista com Conversas e Arquivadas, a prévia ("Você: …"), o número de não lidas e 📌 nas fixadas.
- A conversa: balões com hora, "editada" e, nas suas, "enviada", "entregue" ou "lida"; citação da mensagem respondida; "Mensagens anteriores" para o histórico.
- Em cada mensagem (⋯): Responder, Copiar, Editar (só as suas, 15 min), Excluir para mim e Denunciar (as dos outros).
- No alto: Perfil, Fixar, Arquivar, Silenciar, Buscar na conversa e Bloquear (com confirmação).
- Atualiza sozinha ao chegar mensagem, edição ou leitura. O botão "Mensagem" dos amigos, do perfil e do menu da pessoa, e o menu **Comunicar › Conversas** (Ctrl+T), abrem essa janela.

### O que foi retirado para não duplicar
- A aba **Mensagens** da janela Social (uma lista simples das últimas 50) e as **abas privadas do chat** da barra de baixo: agora só os grupos ficam como abas ali. Uma mensagem privada que chega aparece como aviso e na janela de conversas.

## Testes
- API: `ConversationsTests` (6): lista com não lidas e fixadas; respostas, entrega e leitura; excluir para mim sem afetar o outro; editar só o autor e só por 15 min; arquivar, fixar (limite 5) e silenciar; busca e páginas. Filtro de grupos, social, amizade, busca, notificações, mensagens e privacidade: **322 aprovados, 9 pulados** (PostgreSQL).
- EditMode: **351 aprovados, 1 pulado** (`ConversationsWindowTests`).
- Autoteste do mundo com a API simulada: a lista de conversas, as marcas ("lida"), a resposta com a mensagem citada indo à API e a edição indo à API **passam**. O autoteste ainda **para no menu radial em páginas** ("6 2"), de outro trabalho, depois dessas verificações.

## Não verificado / pendente
- **Não vi a janela na tela** (nem foto): foi testada por comportamento. Falta conferir o desenho com o mouse e as dimensões.
- **Dois clientes e PostgreSQL**: não testados. A entrega depende da pessoa estar conectada ao canal ao vivo (`ConnectionCount`).
- **Reconexão:** a janela recarrega ao receber qualquer aviso e ao abrir; não há recarga própria ao voltar a conexão ao vivo.
- **Implantação:** o SQL `Phase110` vem depois do `Phase109` e do `Phase108`, aplicados pelo dono antes da API nova. Sem as colunas novas, enviar e ler mensagens falha.
- Não existe: apagar para todos, "digitando…", anexos e reações; não foram pedidos. A denúncia usa um motivo fixo.
