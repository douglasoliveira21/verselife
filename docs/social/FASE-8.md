# Sistema social — Fase 8: notificações, bloqueios e denúncias (2/12/2026)

Auditoria em [AUDITORIA.md](AUDITORIA.md); fases anteriores em [FASE-2.md](FASE-2.md) a [FASE-5.md](FASE-5.md). A voz (Fases 6 e 7) segue adiada, então "chamada recebida", "chamada perdida" e "convite para sala de voz" ficam para quando ela existir.

## O que já existia e foi reaproveitado
A central de notificações (`/api/v1/notifications/center`, o sino, a janela `NotificationCenterWindow`) que lê os avisos de grupo, os convites de grupo e os avisos de imóveis sem copiá-los; marcar como lida (uma ou todas); busca, "só não lidas" e páginas; avisos ao vivo e as escolhas de quais aparecem na tela; o bloqueio de pessoas; a denúncia (`POST social/reports`); a revisão pelo painel de administração, com decisão e auditoria (`ModerationCases`, `AdminAudits`); os limites de mensagens por tempo e de pedidos de amizade pendentes.

## O que foi acrescentado

### Notificações (migração `Phase112SocialNoticesAndReports`, [SQL](migracao-Phase112.sql))
- **Antes**, pedido de amizade, "aceitou" e "recusou" só existiam ao vivo: quem estava offline nunca ficava sabendo. **Agora:**
  - **Convites** inclui os **pedidos de amizade** pendentes, com Aceitar e Recusar ali mesmo (derivados da tabela de amizades, sem cópia); ficam de fora os de quem bloqueou você ou foi bloqueado.
  - **Amigos** (nova): o que o amigo fez (aceitou ou recusou seu pedido), guardado na tabela nova `social.notices` (até 200 por pessoa; os mais antigos saem).
  - **Mensagens** (nova): uma linha por conversa com mensagens não lidas ("2 mensagens de Bia" e a prévia); ficam de fora as arquivadas, as silenciadas e as de pessoas bloqueadas. Marcar como lida marca a conversa.
- `POST /api/v1/notifications/center/delete`: **excluir** avisos próprios (os de grupo, de sistema e de amigos), um a um ou todos de uma categoria. Convites e mensagens não se excluem aqui (saem ao ser respondidos ou lidos). Marcar como lida ganhou as fontes novas. O contador do sino soma as categorias novas.
- **Configurar:** em Configurações › Interface, "Avisos na tela" agora tem **Amigos**, **Mensagens privadas** e **Sistema** separados (antes eram um só), além de Grupos e Convites; o pedido de amizade segue **Convites**. O som dos avisos segue "Sons da interface".
- **Histórico:** a central lista também as lidas (desmarque "Só não lidas"); excluir é a única forma de sumirem.

### Denúncias (mesma migração: `reports.category` e `reports.message_snapshot`)
- Antes qualquer um denunciava qualquer mensagem, sem checar nada, em qualquer quantidade. **Agora:**
  - **categoria** (spam, assédio, ódio, sexual, golpe, ameaça, outro);
  - só se denuncia **o que se pode ver**: mensagem privada só entre as duas pessoas, mensagem de grupo só de quem é do grupo (senão a resposta é "não encontrado", sem confirmar que existe);
  - não se denuncia a si mesmo; se a denúncia diz de quem é a mensagem, tem de ser o autor;
  - o **texto da mensagem fica guardado** na denúncia, então a revisão não depende dela ainda existir ou de ter sido editada;
  - **a mesma coisa não é denunciada duas vezes** (devolve a que já está aberta) e **no máximo 20 denúncias por dia** (`429 too_many_reports`).

### Bloqueios
Já valiam para mensagens, pedidos de amizade (Fase 2), convites de grupo (Fase 3), chat de grupo (Fase 5), convites de teleporte, ofertas de item, seguir, busca, mapa e feed. **Brecha achada e fechada:** o **pedido de casamento** ignorava o bloqueio (`blocked`).

## Testes
- API: `SocialSafetyTests` (8): denúncia validada, só o que se vê e o texto guardado, 20 por dia, pedido de amizade nos convites e sem bloqueados, avisos de amigos (ler, excluir, não mexer nos de outra pessoa), limite de 200, mensagens não lidas por conversa (silenciadas fora), casamento com bloqueio. Filtro social, grupos, amizade, notificações, mensagens, perfil, casamento, administração e denúncias: **466 aprovados, 10 pulados** (PostgreSQL).
- EditMode: **356 aprovados, 1 pulado** (`NotificationCenterSocialTests` e o teste das categorias de aviso, atualizado).
- Autoteste do mundo (API simulada): a central contando a aba Amigos, aceitar o pedido de amizade pela central e apagar um aviso, chegando à API, **passam**; os avisos de pedido de amizade agora seguem "Convites". Ele ainda **para no menu radial em páginas**, de outro trabalho, depois dessas verificações.

## Não verificado / pendente
- **Não vi a janela na tela**, nem usei dois clientes ou PostgreSQL.
- **Implantação:** o SQL `Phase112` vem depois do 111, 110, 109 e 108, aplicados pelo dono antes da API nova; sem as colunas e a tabela novas, a central, as denúncias e aceitar amizade falham.
- Não existe: sons diferentes por tipo de aviso (só liga e desliga os sons da interface), avisos de **chamada** e **sala de voz** (dependem da voz), **convites para eventos** como aviso próprio (os de grupo já aparecem como avisos de grupo) e uma fila de revisão de denúncias no jogo (a revisão é no painel de administração, que já existia).
- Os avisos que chegam ao vivo continuam sem se gravar quando você está conectado (a central lê dos mesmos lugares que já existiam); só os de amigos passaram a ser gravados.
