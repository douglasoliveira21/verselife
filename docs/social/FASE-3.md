# Sistema social — Fase 3: grupos, cargos e hierarquia (2/12/2026)

Auditoria em [AUDITORIA.md](AUDITORIA.md); amizades em [FASE-2.md](FASE-2.md). A voz segue adiada.

## O que o pedido pedia e o que já existia
Os grupos eram a parte mais completa do LifeVerse ([GROUPS.md](../GROUPS.md), [GROUPS_REDESIGN.md](../GROUPS_REDESIGN.md)). Item a item:

| Pedido | Estado | O que fiz |
|---|---|---|
| Criar com nome, etiqueta, descrição, imagem, categoria, fundador, data, membros, visibilidade, entrada aberta, por aprovação ou convite, limite | Existia (o "identificador" é a etiqueta de 2 a 5 letras) | Reutilizado |
| **Regras do grupo** | **Não existia** | **Novo**: texto de até 2000 letras |
| **Fundador** | Só o líder atual, que muda na transferência | **Novo**: quem criou, que não muda |
| Cargos: Líder (proprietário), Administrador, Moderador, Membro, e cargos próprios com nível e permissões independentes | Existia (4 cargos de sistema, até 20 cargos próprios, o nível decide quem age sobre quem, ninguém dá o que não tem) | Reutilizado. "Oficial" é um cargo próprio que se cria (nível abaixo de Moderador); "Visitante" é quem não é membro e vê o perfil público do grupo |
| Permissões: convidar, aprovar, expulsar, banir e desbanir, alterar informações, anúncios, cargos e permissões, moderar mensagens, eventos, transferir propriedade | Existia (19 permissões, mais terrenos, cofre, loja, propostas) | Reutilizado. **Alterar a imagem** fica dentro de "Editar o perfil do grupo", não separada (separar mudaria o que cada cargo já guarda); **fixar mensagens** do chat entra na Fase 5 |
| Convites, solicitações, aprovações, recusas, expulsões, banimentos, promoções, rebaixamentos, transferência, histórico administrativo | Existia (com auditoria) | Reutilizado |
| Lista de membros | Existia, sem busca nem páginas | **Ampliado**: busca pelo nome, filtro por cargo e páginas |
| Favoritar grupos | **Não existia** | **Novo** |
| Grupo ativo, alternar, meus grupos, pesquisar públicos, convites e solicitações pendentes | Existia | Reutilizado |

## O que foi acrescentado

### API
- **Banco** (migração `Phase109GroupsRulesFounderFavorite`, [SQL](migracao-Phase109.sql); só **soma três colunas**, nenhuma tabela nova, nada é apagado): `social.groups.rules` (texto, vazio por padrão), `social.groups.founder_user_id` (nulo nos grupos antigos: valem como "o líder") e `social.group_members.is_favorite` (falso por padrão). A Fase 2 (`Phase108`) vem antes.
- Criar e editar o grupo aceitam `rules` (até 2000 letras, quebras de linha mantidas; mais que isso devolve `bad_rules`). Editar as regras exige a mesma permissão de editar o perfil e vai para o histórico do grupo.
- `GET /api/v1/groups/{id}` devolve `rules` e `founderName` (para qualquer pessoa que vê o grupo, inclusive visitante de grupo público).
- `PUT /api/v1/groups/{id}/favorite` `{favorite}`: só membro. `GET /api/v1/groups/mine` traz `isFavorite` em cada grupo e **os favoritos vêm primeiro**.
- `GET /api/v1/groups/{id}/members?q=&roleId=&page=&pageSize=` (página de 0, no máximo 100). Sem `pageSize` devolve todos, como antes.

### Jogo (nas janelas existentes, `GroupsHubWindow` e `GroupProfileWindow`)
- **Meus grupos:** estrela ☆/★ em cada grupo para favoritar; os favoritos ficam no alto.
- **Perfil do grupo › Geral:** "Fundado por X (o líder agora é Y)" quando mudou, o texto das regras e o botão "Pôr nos favoritos".
- **Perfil do grupo › Membros:** campo de busca pelo nome, Anterior e Próxima (25 por página).
- **Perfil do grupo › Configurações:** campo "Regras do grupo". **Criar grupo, passo 1:** campo "Regras do grupo (opcional)".

## Testes
- API: `GroupPhase3Tests` (5): regras e fundador guardados e mostrados a visitantes, o fundador fica quando a liderança muda e vale o líder nos grupos antigos, editar regras só com permissão e com limite, favoritos primeiro e só para membros, membros com busca, filtro e páginas sem repetir ninguém. Filtro de grupos, social, amizade, busca e notificações: **302 aprovados, 4 pulados**, sem regressão.
- EditMode: **348 aprovados, 1 pulado** (`GroupPhase3Tests`: o endereço da lista de membros com busca e página).
- Autoteste do mundo (API simulada): o favorito chega à API; as verificações de grupo que ele alcança seguem passando. Ele ainda **para no menu radial em páginas** ("6 2"), de outro trabalho, antes das verificações de grupo mais tarde (linhas 1844 em diante); essas **não foram reexecutadas**.

## Não verificado / pendente
- **PostgreSQL e dois clientes:** nada desta fase foi rodado em PostgreSQL nem com duas pessoas. A migração é só soma de colunas.
- **Implantação:** o SQL `Phase108` (Fase 2) e depois `Phase109` precisam ser aplicados pelo dono antes da API nova; sem as colunas, a API nova falha ao ler grupos.
- Uma pessoa mexendo com o mouse na janela de grupos (estrela, busca, páginas).
- Cargos "Oficial" e "Visitante" como modelos prontos não existem; "Oficial" se cria à mão.
- Medidas de janela do pedido (760×600 e 820×620) diferem das atuais (780×540 e janela do perfil de grupo): não mudei os tamanhos do que já está em uso.
