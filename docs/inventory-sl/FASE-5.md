# Inventário estilo Second Life — fase 5 (sincronização, preferências, menus, propriedades)

Código: `UI/InventoryManagerWindow.Live.cs` e ajustes em `.Tree.cs`, `.Keys.cs`, `.Drag.cs`, `.Context.cs`.

- **`inventory_changed`:** o servidor já avisa todas as conexões da pessoa a cada mudança do inventário (`UseInventorySync`). A janela agora ouve esse aviso (só enquanto está aberta) e relê a árvore uns 400 ms depois (avisos juntos viram uma leitura), mantendo a rolagem e a seleção; não relê no meio de um arrasto. Mudanças feitas pela própria janela também disparam o aviso, e a segunda leitura é inofensiva. Conflitos de edição continuam sendo resolvidos pelo servidor (409 "stale" relê a página).
- **Preferências de visão:** aba, ordem e pastas abertas são lembradas **neste computador** (`PlayerPrefs`), não na conta; abrir em outro computador começa do padrão.
- **Menus pequenos:** fecham ao clicar fora, andam com ↑ ↓, Esc fecha, e sobem se passariam do fim da tela. Não há submenus: as partes do corpo ficam em entradas planas dentro de "Criar".
- **Propriedades:** janela com o que o servidor sabe (tipo, formato, tamanho, versão, pasta, origem, criador, datas, direitos e favorito) e botão para direitos e histórico.
- **Inventários grandes:** cada pasta carrega 50 itens por vez ("Ver mais"), a busca mostra até 100 resultados e diz quando há mais, Recentes lê 100; nada carrega o inventário inteiro. O teste de API com 8 mil itens no PostgreSQL já existia (`SearchPostgresTests`).

Testes EditMode: 367, 366 aprovados, 1 pulado. **Não testado:** duas janelas/duas sessões reais reagindo uma à outra, o fechamento ao clicar fora e o posicionamento na tela (só compilados).
