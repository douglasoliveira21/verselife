# Sistema social — Fase 9: perfis, avatares e menus contextuais (2/12/2026)

Auditoria em [AUDITORIA.md](AUDITORIA.md); fases anteriores em [FASE-2.md](FASE-2.md) a [FASE-8.md](FASE-8.md). A voz (chamada privada pelo menu) segue adiada. **Esta fase não muda o banco**: não há migração nova.

## O que já existia e foi reaproveitado
O menu do botão direito sobre um avatar (`PersonContextActions`, no código compartilhado, e `GameApp.People.cs`: ver perfil, mensagem, adicionar, aceitar, cancelar ou remover amizade, oferecer ou pedir teletransporte, seguir, silenciar, bloquear, pagar, convidar para grupo, denunciar), a janela de ações da pessoa (`PersonActionsWindow`, aberta pelo perfil, pela busca de pessoas e pela lista "Perto de você"), a lista "Pessoas" e a busca global. O menu já escolhe o que oferecer pela relação real (`GET social/relation/{id}`).

## O que foi acrescentado

### Menu do botão direito sobre um amigo (código compartilhado + API)
- **Ir até o amigo** (liga só se o amigo deixa ir até ele, está online e em alguma ilha; senão aparece apagado com o motivo), **Pôr nos favoritos / Tirar dos favoritos** e **Ajustes do amigo…** (lista, silenciar avisos, as sete permissões da Fase 2).
- A relação (`GET social/relation/{id}`) passou a dizer `favorite` e `canGoTo`.
- Para **não duplicar**, "Ir", favoritar e os ajustes têm uma implementação só (`FriendActions`), usada pelo menu, pela janela da pessoa, pela lista de amigos e pela aba "Amigos agora".

### Janela da pessoa (perfil, busca, "perto de você")
Antes tinha sempre o botão "Pedir amizade", mesmo para quem já era amigo. **Agora segue a amizade de verdade:** amigo → Ir até o amigo, Pôr nos favoritos, Ajustes do amigo, Remover amizade; pedido enviado → Cancelar pedido; pedido recebido → Aceitar amizade; ninguém → Pedir amizade (apagado se a pessoa bloqueou você). "Cancelar pedido" agora usa a rota própria de cancelar (antes apagava a linha da amizade, o que também desfaria uma amizade já aceita).

### Brecha de privacidade fechada: o mapa mostrava onde os amigos estão sem olhar as permissões
A aba **Amigos agora** (`/api/v1/map/people`) mostrava ilha e posição de todo amigo online, **ignorando** as permissões por amigo da Fase 2, o "invisível" e a escolha de quem pode ver que a pessoa está online. **Agora** só aparece o amigo que deixa você ver que ele está online **e** a ilha; a posição exata só se ele deixa ver onde está (senão mostra só a ilha); o botão "Ir até" só aparece se ele deixa ir até ele; quem está invisível não aparece.

### Já cobertos por fases anteriores, conferidos
Adicionar amigo pelo perfil, pela busca, pelo menu do avatar e pela lista de pessoas próximas (todos passam pela janela/menu acima); conversa privada a partir de qualquer um deles (abre a janela de conversas da Fase 4); convidar para grupo (Fase 3, só para amigos que estão em algum grupo seu); bloquear e denunciar (Fase 8).

## Testes
- API: `MapPlacesTests` (novo teste do mapa: ilha e posição só como cada amigo permite, online, invisível e a escolha geral), `PersonMenuFriendTests` (2: ir até o amigo só se ele deixa, favorito e ajustes só para amigos) e o teste da relação em `FriendBookTests`. Filtro social, grupos, amizade, busca, notificações, mensagens, privacidade, perfil, mapa, pessoa, contexto e administração: **633 aprovados, 11 pulados** (PostgreSQL).
- EditMode: **356 aprovados, 1 pulado** (`FriendActionsTests`).
- Autoteste do mundo (API simulada): a janela da pessoa mostra o que vale para um amigo e um pedido enviado pode ser cancelado, o favorito chega à API e "Ir até o amigo" leva à ilha indicada **passam**. Ele ainda **para no menu radial em páginas** ("6 2"), de outro trabalho, depois dessas verificações.

## Importante para gerar uma versão
O código compartilhado (`shared/`) chega ao jogo pelas bibliotecas de `unity/UnityClient/Assets/LifeVerse/Plugins`, que **não vão para o git** e são geradas por `unity\UnityPlugins\build-plugins.ps1`. Rodei esse script nesta máquina (o menu novo precisa dele). **Antes de montar uma versão do jogo, rode-o de novo** (o `build-unity-client.ps1` não o chama), senão o jogo sai sem as ações novas do menu e sem o texto do aviso "pedido recusado" da Fase 8.

## Não verificado / pendente
- **Não vi o menu nem as janelas na tela**; não usei dois clientes nem PostgreSQL.
- **Chamada privada** no menu e na lista (depende da voz). **Silenciar avisos** do amigo fica dentro de "Ajustes do amigo…", não como item separado do menu.
- **Arrastar** amigos entre listas com o mouse e **mostrar o status e a ilha do amigo** no menu radial (hoje só no perfil, na lista de amigos e no mapa).
- "Convidar para grupo" no menu só aparece para quem já é seu amigo e quando você está em algum grupo (regra que já existia).
