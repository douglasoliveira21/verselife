# Física universal: Fase 4, repouso salvo e movimento suave (3/12/2026)

Antes desta fase a posição de um objeto que a física moveu só existia na memória da ilha: ao reiniciar a ilha, tudo voltava para onde o construtor tinha colocado. E o cliente escrevia cada pose direto no objeto, dez vezes por segundo, então a bola andava em passos.

## O que mudou

| Camada | Arquivo | O quê |
|---|---|---|
| Compartilhado | `shared/Building/PoseMath.cs` | `ToEuler`/`FromEuler`/`Between`: os três ângulos que o banco guarda (ordem da Unity: Z, depois X, depois Y) e o quaternion da simulação, nos dois sentidos |
| API | `backend/Modules/Platform/PhysicsRestEndpoints.cs` | `PUT /api/v1/platform/servers/{id}/physics-rest` (chave de serviço). Grava onde os corpos pararam. Só move objeto **físico não cinemático** (ou peça de conjunto cuja raiz é um corpo), da própria ilha, não protegido contra edição. Sobe a revisão; recusa número absurdo e mais de 200 por vez. Responde com os objetos novos e a lista dos recusados |
| Ilha (núcleo) | `Scripting/IslandScripting.Rest.cs` | `NoteRest`: a cada 0,1 s, toda pose **dormindo** que difere em mais de 1 cm ou 0,01 rad do que o objeto guarda entra numa fila e o cache já a adota (as paredes e a simulação concordam). `FlushRestAsync` manda em lotes de 100, no máximo um lote por vez, a cada 3 s. Falha de rede: a pose continua na fila e é enviada de novo; uma releitura da ilha não a desfaz (`KeepPendingRest`) |
| Ilha | `IslandServer.Physics.cs`, `IslandServer.cs` | Chama `NoteRest` no passo; ao **fechar** a ilha salva todos os corpos onde estão, dormindo ou não (usa as últimas poses do passo, nunca toca a Unity de outra thread) |
| Ilha | `IIslandPhysics.Rested(pose)` / `UnityIslandPhysics.Rested` | A pose salva vira "onde foi colocado": reler o objeto no lugar onde o corpo parou **não** é tomado por mudança do construtor (que o poria de volta e o acordaria) |
| Jogadores | mensagem `rest` | A ilha avisa os jogadores da nova revisão e posição. O cliente atualiza só o estado (a revisão certa evita um conflito 409 na próxima edição) e **não move o que desenha** |
| Cliente | `World/WorldObjects.cs` | Cada pose nova vira um deslize: o objeto vai de onde está desenhado até a pose em ~0,1 s (o tempo real da última mensagem, se for crível). Mensagem atrasada não faz pulo. Pose a mais de 6 m de onde está desenhado é pulo (corpo posto de volta, script): vai direto. Silêncio de meio segundo encerra o deslize. O que a ilha diz que o objeto é (`update`) vale mais que um deslize em curso |

## Decisões

- **Velocidade não é salva.** Um corpo que estava rolando ao fechar a ilha volta parado onde estava. Guardar velocidade exigiria uma coluna a mais e só serviria ao instante do fechamento; o repouso é o que importa e já está coberto.
- **Sem linha no histórico de construção** por salvar repouso: um objeto que rola todo dia encheria a tabela. A revisão sobe, o histórico não.
- Objeto protegido contra edição, estático, cinemático ou de outra ilha: a API recusa e a ilha larga a pose (a próxima releitura o põe de volta onde o banco diz).
- O banco **não muda de forma**: nenhuma migração nova nesta fase (só `PositionX…RotationZ`, `Revision` e `UpdatedAt` já existentes).

## Testes executados

- API: `dotnet test tests/LifeVerse.Api.Tests` → 2841 aprovados, 0 falhas, 54 ignorados (PostgreSQL). Novos (`PhysicsRestTests`, 13): grava a pose e sobe a revisão; recusa estático, cinemático, protegido, de outra ilha, inexistente; peça de conjunto acompanha a raiz; número absurdo/excesso recusa o lote inteiro; a última pose do lote vale; ida e volta dos ângulos.
- Ilha (núcleo, com física e API de mentira): 3 testes novos aprovados: salva uma vez quando o corpo dorme (nada enquanto se move, nada de novo depois), pose recusada pela API é reenviada e um deslocamento de 4 mm não é salvo, e fechar a ilha salva os corpos onde estão. `LatencyTests.SixtyFourPlayersPlayThroughABadNetwork` falha de vez em quando (1 de 3 rodadas; faltam poucas mensagens de chat com 5 % de perda): não usa física nem o código desta fase; **não investigado**.
- Unity EditMode: 384 testes, 383 aprovados, 0 falhas, 1 ignorado. Novos: `PhysicsGlideTests` (6) e o cenário 11 do autoteste PhysX: os ângulos de `PoseMath` coincidem com `Quaternion.Euler` da Unity (6 orientações, nos dois sentidos); reler o objeto onde o corpo dormiu não o acorda; sem o aviso de repouso, relê-lo em outro lugar acorda e recoloca o corpo.

## Não verificado ainda

- **Nada contra o banco real nem com a ilha Unity de verdade reiniciando**: o teste "salvar, reiniciar a ilha e achar o objeto onde parou" (teste 10 da lista do pedido) só será feito na Fase 8, com duas instâncias reais. O que existe é cada metade provada separada (a ilha manda a pose certa; a API a grava; o `island-content` já devolve o que está no banco).
- O deslize no cliente foi provado com relógio simulado, não visto a olho com a bola rolando em dois clientes.
- Conjunto ligado: as poses de todas as peças são salvas, mas só testei isso na API (peça acompanha a raiz); o salvamento de um conjunto real vindo da ilha PhysX não foi exercitado.
- Se a ilha estiver sem física (hospedeiro .NET puro), nada disso acontece, como antes.
