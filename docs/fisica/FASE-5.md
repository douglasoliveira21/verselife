# Física universal: Fase 5, a mão: pegar, carregar e arremessar (3/12/2026)

Antes, um objeto físico só se mexia por empurrão de quem andava, por script ou pelo editor (que o põe de volta no lugar). Agora uma pessoa pode **segurá-lo**, carregá-lo até onde olha e arremessá-lo, tudo decidido pela ilha.

## Como se usa

Botão direito no objeto → **Segurar** (só aparece em objeto que obedece à física, de quem é dono ou de editor da ilha; fica cinza se estiver bloqueado contra edição). Depois:

| Tecla | Efeito |
|---|---|
| mirar | o objeto vai até onde a câmera aponta, a 2,5 m do peito |
| roda do mouse | traz para perto (1 m) ou manda para longe (até 6 m) |
| botão esquerdo | arremessa na direção da câmera (10 m/s, um pouco para cima) |
| G ou Esc | solta |

## O que mudou

| Camada | Arquivo | O quê |
|---|---|---|
| Regras | `shared/Building/GrabRules.cs` | Limites: alcance 8 m para pegar, carregar até 6 m do peito e nunca abaixo dos pés, até 100 kg, carrega a no máximo 15 m/s, arremessa a no máximo 14 m/s, solta sozinha após 3 s sem notícias. `ClampTarget` e `ThrowVelocity` (entrada absurda ou NaN vira "nada") |
| Menu | `ObjectContextActions` | Nova ação `Hold` ("Segurar"), campo `Physical` em `ObjectFacts` |
| Ilha | `IslandServer.Grab.cs` | Operações `grab`, `hold`, `drop`, `throw` dentro da mensagem de construção (**sem mensagem nova de rede, sem mudar a versão do protocolo**). A ilha as responde sozinha, sem perguntar à API. Recusas: `grab_denied` (de outro, não existe, sentado), `grab_far`, `grab_heavy` (pesado, cinemático, não empurrável ou não é corpo), `grab_taken`. Uma mão por pessoa, uma mão por objeto. Solta quando a pessoa senta, sai ou fica 3 s sem responder |
| Física | `IIslandPhysics.Hold/Release`, `UnityIslandPhysics` | Enquanto segurado, a velocidade do corpo é dirigida para o alvo a cada passo (máx. 15 m/s) e a rotação amortecida. Peça de conjunto leva o conjunto inteiro |
| Cliente | `UI/GameApp.Hold.cs` | Manda `hold` a cada 0,1 s, lê as teclas, mostra as recusas em palavras. O clique que arremessa não abre o menu do mundo |
| Salvamento | (Fase 4) | O objeto solto ou arremessado vai dormir em algum lugar e é salvo ali, sem código novo |

## Testes executados

- API: `GrabRulesTests` (7 casos): limites do alvo, arremesso, entradas absurdas, quando o menu oferece "Segurar". Os 18 testes de menu e regras passam.
- Ilha (núcleo, com física de mentira): 4 testes novos aprovados: o dono pega, carrega para longe (o alvo é recortado a 6 m), arremessa (14 m/s no máximo, o corpo é solto, um "hold" tardio não faz nada); de outro, longe demais, pesado e inexistente são recusados com o código certo; editor da ilha pega o que não é seu, uma mão por objeto, solta após 3 s de silêncio; quem sai da ilha solta o que carrega.
- PhysX real (cenário 12 do autoteste): a bola chega ao alvo contra a gravidade e fica; a mão a leva para o lado; solta, ela cai; arremessada, voa; recusa o corpo de 500 kg, o cinemático e o que não existe. Unity EditMode: 384 testes, 383 aprovados, 0 falhas, 1 ignorado.

## Não verificado

- **Nunca joguei com isso**: o cliente (teclas, mira, roda do mouse, mensagens) compila e a ilha responde, mas ninguém segurou um objeto numa tela real, nem com dois jogadores vendo o objeto voar.
- O objeto carregado atravessa o avatar de quem o carrega? Não medi; o colisor do avatar não existe na física da ilha (quem anda só empurra), então tende a sim.
- Peso: o limite de 100 kg é do corpo todo (soma das peças); o jogador não vê o peso antes de tentar.
- Quem não é dono nem editor da ilha não pode pegar. Permissão "mover" por objeto (`PermissionsJson`) não é consultada: decisão de manter simples e seguro; se quiser, a regra muda em um lugar.
- Arremessar um conjunto grande a 14 m/s não tem limite de energia por massa.
