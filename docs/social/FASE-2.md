# Sistema social — Fase 2: lista de amizades e permissões (1/12/2026)

Parte do pedido do dono de 1/12/2026 (amizades, grupos, mensagens, voz e notificações "como no Second Life", reaproveitando o que existe). Auditoria em [AUDITORIA.md](AUDITORIA.md). **A voz foi deixada para depois por decisão do dono.**

## O que já existia e foi reaproveitado
Pedir, aceitar, recusar e remover amizade; a tabela `Friendships`; presença e a privacidade geral (`PrivacyJson`); bloqueios; `PlayerLocations` (onde cada pessoa está); `NotificationHub`; a janela `SocialWindow`, a central de notificações e o menu radial.

## O que foi acrescentado

### API (sem Voice, sem tabela duplicada)
- **Tabela nova `social.friend_settings`** (migração `Phase108SocialFriendSettings`, [SQL](migracao-Phase108.sql); só cria a tabela e três índices): por dono e amigo, favorito, lista ("categoria", até 40 letras, no máximo 20 listas por pessoa), silenciar avisos e as **sete permissões** que o dono dá àquele amigo, uma por bit: ver que estou online, ver onde estou, ver em que ilha estou, teleportar até mim, me mandar mensagens, me convidar para grupos, me chamar por voz. **Sem linha, vale tudo**: as amizades que já existem seguem funcionando.
- `GET /api/v1/social/friends/detailed`: cada amigo com nome, status, última vez visto, ilha e posição (só o que ele permite) e o que você deu a ele.
- `PUT /api/v1/social/friends/{id}/settings`: favorito, lista, silenciar e permissões.
- `DELETE /api/v1/social/friends/requests/{id}`: cancelar um pedido enviado e ainda sem resposta.
- `GET /api/v1/social/friends/{id}/teleport-target`: a ilha (e o ponto, se ele permitir) de um amigo que deixa você ir até ele; é a única porta do "Ir até o amigo".
- Tempo real: `friend_declined` (a pessoa que pediu é avisada); `message` leva `silenced` quando o destinatário silenciou os avisos daquele amigo.

### O que o servidor passou a exigir
- **Presença** (`GET social/presence/{id}`): mostra "offline" se o amigo tirou a permissão "online".
- **Mensagem privada:** recusa com `friend_permission` (403) se o destinatário não deixa aquele amigo mandar mensagens.
- **Convite de grupo:** recusa com `friend_permission` se o amigo não deixa ser convidado e com **`blocked`** se há bloqueio entre as duas pessoas.
- **Pedido de amizade:** recusa com **`blocked`** (antes um bloqueado ainda podia pedir) e com `too_many_requests` (429) a partir de 50 pedidos pendentes enviados.
- Isso corrige duas brechas achadas na auditoria: pedido de amizade e convite de grupo **não consultavam os bloqueios**.

### Jogo
- `SocialWindow` (440 × 590, o tamanho de referência do pedido; mesma janela, não uma nova): a aba **Amigos** mostra, por seção (Favoritos, cada lista, Amigos), o ponto de status, o nome, "disponível/ausente/ocupado/offline", a ilha, "visto há…", e os botões **Mensagem**, **Ir** (só com permissão) e **Ajustes**. A aba **Pedidos** mostra **Cancelar** nos pedidos enviados e Aceitar/Recusar só nos recebidos.
- `FriendSettingsWindow` (nova, no gerenciador de janelas e no tema existentes): favorito, lista (com atalhos Família, Amigos, Conhecidos, Trabalho e "Sem lista"), silenciar avisos e as sete permissões, com Salvar.
- Um aviso de mensagem de um amigo silenciado não aparece mais na tela (a mensagem chega normalmente).
- Um favorito aparece uma vez, no alto.

## Testes
- API: `FriendBookTests` (6): permissões por nome, padrão liberado, favorito e lista, o que cada amigo deixa ver (online, ilha, posição), teleporte só com permissão e com a pessoa na ilha, cancelar só enquanto pendente, limite de 20 listas. Filtro de grupos, social, amizade, notificação, busca, privacidade, pessoas e mensagens: **342 aprovados, 12 pulados** (PostgreSQL), sem regressão.
- EditMode: **347 aprovados, 1 pulado** (`FriendListTests`: ordem e agrupamento).
- Autoteste do mundo no jogo montado, com a API simulada: a lista detalhada, a janela de ajustes com as sete permissões, o que chega à API ao salvar e o "Ir" levando à ilha que o servidor indicou **passam**.

## Correções que apareceram no caminho
- O autoteste do mundo falhava em "a cópia aparece e fica selecionada" no código que já estava no `main`: a ilha passou a pedir a operação `duplicate` à API e a **API de teste local** (`Server/LocalIslandApi.cs`) respondia 404. Ela agora copia os objetos como a API real. Isso fez o autoteste chegar às checagens sociais.
- **Ainda falha**, mais adiante e por outro assunto (não é desta fase): "o menu radial abre com as doze ações numa página" (o menu agora divide em páginas de 8, resultado `6 2`). Precisa de quem mexeu no menu radial para decidir se a expectativa ou o menu muda.

## Não verificado / pendente
- **Dois clientes de verdade** e o PostgreSQL: não testado nesta fase (a migração foi gerada, o SQL conferido à mão, a tabela é nova).
- **Implantação:** a API nova precisa do SQL aplicado antes ou junto: dono autoriza e implanta.
- Arrastar amigos entre listas com o mouse (hoje a lista se escolhe na janela de Ajustes).
- "Convidar para grupo" e "Chamar" no menu da lista de amigos entram nas fases 3, 6 e 9.
- Permissão "me chamar por voz": gravada e devolvida pela API, usada na fase de voz.
- Último acesso depende do `PresenceUpdatedAt`, que só muda quando a pessoa muda o status.
