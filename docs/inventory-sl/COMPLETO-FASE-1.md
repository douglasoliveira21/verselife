# Inventário completo, fase 1: estrutura no servidor (9/12/2026)

Esta fase segue a [auditoria 2](AUDITORIA-2.md) e as decisões do dono: outfits com links, camadas numa fase própria, tipos de verdade para cartões, fotos e configurações, e o tema "Varanda". **Nada foi commitado nem implantado.**

## 1. O que já existia e foi reaproveitado
- As pastas de sistema (`SystemFolders`), com o roteamento de itens novos no `SaveChangesAsync`.
- As ofertas e transferências (`ItemTransfers`), o histórico de donos (`RecordOwner`) e a auditoria (`ItemAudit`).
- Os itens de texto (`TextItems`).
- A validação de materiais dos objetos (`MaterialAssets`) e a do ambiente das ilhas (`IslandEnvironmentManagement.Check`).
- O envio de imagens.
- A árvore "Meu inventário" e o menu do botão direito.

Nenhum sistema paralelo foi criado.

## 2. O que é novo

### Pastas de sistema
São sete pastas novas:
- Itens recebidos;
- Aparências;
- Favoritos;
- Materiais;
- Cartões de contato;
- Álbum de fotos;
- Configurações.

Cada pessoa ganha as sete na próxima vez que abre o inventário.

### Itens recebidos
- Presentes, transferências, compras, revendas e itens dados por scripts vão para lá.
- Cada item guarda quem enviou e quando.
- **Pasta inteira dada:**
  - quem dá faz uma oferta só, em lote;
  - quem recebe aceita ou recusa tudo de uma vez;
  - as subpastas são montadas de novo dentro de "Itens recebidos";
  - itens sem direito de transferir ficam com quem deu e são contados.

### Tipos novos
- Cartão de contato: "Ver perfil" abre o perfil da pessoa.
- Material.
- Configuração de ambiente.
- Foto, que só aceita imagem.

### Busca e filtros
- Busca por criador.
- Filtros "recebidos" e "usados".
- Visão "received".
- Contador de recebidos no resumo.

### Auditoria
As operações de organizar agora deixam registro: mover, renomear, excluir, restaurar e as operações de pasta.

### No jogo
- Ícones das sete pastas novas.
- Nomes e ícones dos quatro tipos novos.
- No menu do botão direito:
  - o cartão tem "Ver perfil";
  - a foto tem "Visualizar";
  - material e configuração por enquanto só têm organizar, copiar e excluir. Aplicá-los vem na fase dos menus; nada finge funcionar.

## 3. O que foi corrigido ou conferido
- **Restaurar da lixeira:** confirmei que o item volta para a pasta original. Se ela foi apagada de vez, ele vai para a pasta do seu tipo. Agora há um teste para isso.
- **Auditoria:** antes só cobria direitos, ofertas, cópia e apagar de vez. Agora cobre também as operações de organizar.

## 4. Arquivos
### Novos
- `backend/Data/Migrations/20261209173226_Phase116InventoryReceived.cs` (e `.Designer.cs`).
- `docs/inventory-sl/migracao-Phase116.sql`.
- `tests/LifeVerse.Api.Tests/InventoryReceivedTests.cs`.
- Este relatório.

### Alterados
- **API:**
  - `Data/Entities.cs`, `Data/ItemEntities.cs`, `Data/LifeVerseDbContext.cs` e o snapshot;
  - `Modules/Inventory/SystemFolders.cs`, `ItemTransfers.cs`, `ItemRightsService.cs`, `ItemRightsEndpoints.cs`, `InventoryEndpoints.cs`, `InventoryOrganizer.cs` e `TextItems.cs`;
  - `Modules/Assets/AssetEndpoints.cs`, `AssetStorage.cs`, `AssetVersioning.cs` e `Uploads/UploadStores.cs`.
- **Compartilhado:** `shared/Items/InventoryContextActions.cs`.
- **Jogo:** `UI/InventoryManagerWindow.cs`, `.Tree.cs` e `.Context.cs`.
- **Testes:** `SystemFoldersTests.cs` e `InventoryTreeTests.cs`.
- **Docs:** `docs/INVENTORY.md` (Fase 8).

## 5. Banco
A migração **Phase116** só acrescenta, sem apagar nem mudar nada:
- quatro colunas que aceitam nulo (`items.received_at`, `items.received_from_user_id`, `item_offers.batch_id`, `item_offers.folder_path`);
- dois índices.

**Não foi aplicada em produção.** O dono autoriza, aplica e implanta a API.

## 6. Testes executados
- **API, suíte inteira com PostgreSQL real (local):** 2.997 de 2.997 aprovados, nenhum pulado.
  - Numa rodada só com os testes do PostgreSQL, dois testes de fora do inventário falharam pela carga: um de teleporte e o de busca com 8.000 itens. Os dois passaram sozinhos.
- **`InventoryReceivedTests`:** 13 testes. Um deles roda no PostgreSQL: aplica as migrações num banco vazio, dá e aceita uma pasta, e confere a contagem por lote, a busca por criador e os nomes na lista.
- **EditMode da Unity:** 498 de 500, com os 2 pulados de sempre. Inclui o teste novo dos tipos novos.
- **Autoteste do mundo com GPU (1280×720):** 484 verificações aprovadas.

## 7. O que não foi verificado
- **As pastas novas numa tela:** a API de teste do autoteste não liga as pastas de sistema, então a foto da árvore não as mostra.
- **Com dois jogadores de verdade:** dar uma pasta e aceitar o lote.
- **Na janela do jogo:**
  - ainda não há botão para "dar uma pasta", nem para aceitar ou recusar o lote; a API está pronta e o botão vem na fase dos menus;
  - as propriedades do item ainda não mostram "recebido de".
- **Em produção:** nada, porque a migração não foi aplicada e a API não foi implantada.

## 8. Próxima fase
Fase 2: links de inventário e outfits ("Aparências" com links, "Look atual" como pasta de links, troca atômica, aviso de links quebrados). Precisa de outra migração.
