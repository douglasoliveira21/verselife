# Inventário estilo Second Life — fase 3 (arrastar e soltar)

Código: `UI/InventoryManagerWindow.Drag.cs`.

- Arrasta-se um item ou uma pasta (as pastas de sistema e "Roupa atual/Achados/Lixeira" não se movem); se a linha arrastada faz parte da seleção, vai tudo o que está selecionado.
- Alvos: **pasta** (inclusive as de sistema) move para lá (`POST /inventory/move`, tudo ou nada); **Lixeira** manda para a lixeira; **aba Conteúdo** de um objeto e **mundo** valem para um item só, como antes.
- A linha sob o cursor acende em verde (aceita) ou vermelho (não aceita: pasta dentro dela mesma ou do que ela guarda, pasta de sistema na lixeira, vários itens no mundo) e a etiqueta que acompanha o cursor diz o que acontece ao soltar. Soltar fora de qualquer alvo só avisa.
- O servidor continua sendo a autoridade (ciclos, nome repetido, direitos).

Testes EditMode: 365, 364 aprovados, 1 pulado; novos: regra de pasta dentro de pasta e leitura do alvo. O arrasto com o mouse não foi feito num jogo aberto. Esc durante o arrasto está ligado à linha que o começou e não foi exercitado.
