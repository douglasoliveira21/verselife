# Fase 7 — Desempenho

## O que mudou
- **Taxa de rede por distância** (`shared/Building/PhysicsLod.cs`, `IslandServer.Physics.cs`): cada pessoa recebe as poses por conta própria. Corpo a até 40 m: no máximo 10 por segundo; até 100 m: 3 por segundo; mais longe: 1 por segundo. Corpo que adormece é avisado na hora, a qualquer distância. Quem entra recebe tudo e isso entra na conta do que já foi dito a ela.
- **Distância de simulação** (`IIslandPhysics.Viewers`, `UnityIslandPhysics`): a ilha diz onde estão as pessoas a cada intervalo de pose. Corpo a mais de 160 m de todos congela onde está (guarda a velocidade) e volta quando alguém chega a menos de 140 m (margem de 20 m, sem tremer na borda). Dormindo, cinemático ou na mão não congela. Com ilha vazia nada se move. Um script que empurra um corpo congelado o acorda; no próximo intervalo ele congela de novo se continuar longe.
- **Reuso**: cilindros do mesmo tamanho dividem uma malha (antes, uma por corpo); a geometria de colisão de um modelo é lida do JSON uma vez por texto (antes, a cada releitura do mundo, para cada objeto); caches limitados (256 cilindros, 512 cascos, 512 geometrias). O limite de 200 corpos continua.

## Testes
- Ilha (.NET): 5 novos (taxa perto x longe, cada pessoa com a sua distância e a física sabendo onde todos estão, adormecer vai na hora, regras de `PhysicsLod`). 84 passam.
- PhysX (cenário 13 do `PhysicsSelfCheck`): 100 corpos caem e assentam: 0,08 ms por passo no editor sem tela; a maioria dorme; congelar longe e voltar a cair perto. Unity: 388 de 389 passam (1 ignorado). API: 2847 passam, 54 ignorados (Postgres).

## Não verificado
Só medi no editor em modo sem gráficos, não no servidor dedicado real nem com jogadores; os 0,08 ms são de cenário limpo (corpos quase sem contato). A taxa por distância não foi vista num cliente real (a interpolação do cliente já aguenta intervalos maiores: ela desliza até 0,5 s e depois para).
