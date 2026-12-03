# Relatório final — física universal dos objetos importados

Data: 3/12/2026. Nada foi commitado. Detalhe de cada fase em `FASE-1.md` a `FASE-7.md`; a auditoria está em `AUDITORIA.md`.

## Resposta curta
A física está implementada e testada **em simulação (PhysX real no Unity sem tela) e nos testes de protocolo**, mas **não foi testada com dois clientes Unity reais, nem com a ilha reiniciada de verdade, nem com o banco real, nem vista numa tela**. Por isso o pedido ("é obrigatório testar com dois clientes") **não está cumprido**.

## Os 10 testes do pedido

| # | Teste | Situação | Como foi verificado |
|---|---|---|---|
| 1 | Caixa importada | Aprovado na simulação | Autoteste PhysX 14: cai, bate, dorme, é empurrada. Modelo importado repousa pela forma que veio com ele (cenário 8). Nunca com um FBX real no jogo. |
| 2 | Bola importada | Aprovado na simulação | Cenários 1, 3, 5: cai, rola, quica (bounce configurável 0 e 1), reage ao impacto. |
| 3 | Cadeira de vários meshes | Aprovado na simulação | Cenários 10 e 14: peças ligadas são um corpo, não se separam, tomba (mais de 30 graus), colide. |
| 4 | Objeto pesado | Aprovado na simulação | Cenário 14: o mesmo empurrão move a caixa de 2 kg e o armário de 400 kg muito menos. |
| 5 | Empilhamento | Aprovado na simulação | Cenário 14: 5 caixas ficam empilhadas, dormem (sem vibrar), sem atravessar. |
| 6 | Colisão com avatar | **Não aprovado / parcial** | O avatar não tem colisor físico no servidor: empurra os corpos por proximidade e velocidade (`Push`) e a colisão do avatar com objetos é do cliente. Não verificado em jogo. |
| 7 | Multiplayer, 2 clientes Unity | **Não executado com clientes Unity** | Só com dois clientes de protocolo no núcleo da ilha (poses por distância para cada pessoa, quem entra recebe tudo, quem pega ou solta). Duplicação e divergência permanente não foram vistas num cliente real. |
| 8 | Persistência após reiniciar a ilha | **Não executado de ponta a ponta** | Verificado por partes: salva a pose ao dormir (`PUT physics-rest`), ao fechar a ilha e com repetição se a API falha; 13 testes da API para o endpoint; ler o objeto onde o corpo dormiu não o acorda (PhysX). Falta reiniciar a ilha real contra o banco. |
| 9 | Estático, dinâmico, cinemático | Aprovado na simulação | Cenário 9 e testes da API: cada estado se comporta como deve; trocar o estado mantém as propriedades (`PhysicsStatesTests`). |
| 10 | Desempenho (100 corpos) | Aprovado na simulação | Cenário 13: 100 corpos, 0,08 ms por passo no editor sem tela, a maioria dorme; taxa de rede por distância e congelamento longe de todos. Não medido no servidor dedicado com jogadores. |

## Diagnóstico e causa raiz
Ver `AUDITORIA.md` (13 achados). Em resumo: o servidor Unity já simulava corpos físicos, mas um modelo importado virava uma caixa do tamanho da escala (sem a forma de colisão do modelo), não havia estados cinemático, gravidade, arrasto e centro de massa por objeto, o repouso não era salvo, o cliente desenhava as poses em degraus, não havia pegar e arremessar, nem como ver os colisores, nem controle de desempenho.

## Sistemas reutilizados
`PhysicsRules` e `PhysicsJson`, `IIslandPhysics`/`UnityIslandPhysics`, mensagem `physics` e a operação de construção (os comandos de pegar vão dentro dela, sem mudar o protocolo), `BuildOperations`, `EditPhysics` e o painel de construção existente (aba Recursos), `FloatingWindow`, `ObjectContextActions` (menu do objeto), `WorldObjects`.

## Componentes novos
`shared/Building`: `GrabRules`, `PoseMath`, `PhysicsLod`. API: `AssetCollision` (geometria de colisão do modelo), `PhysicsRestEndpoints`. Ilha: `IslandServer.Grab`, `IslandScripting.Rest`. Cliente: `GameApp.Hold`, `BuildPhysicsWindow`, `ColliderWires`, `WorldObjects.Colliders`. Testes: `PhysicsRestTests`, `GrabRulesTests`, `PhysicsStatesTests`, `PhysicsGlideTests`, `ColliderWiresTests`, `PhysicsSelfCheckTests` e 14 cenários do autoteste PhysX.

## Alterações
- **Unity (cliente):** interpolação das poses, "Segurar" no menu, G/Esc/clique para soltar e arremessar, caixas Cinemático/Gravidade/Empurrável e janela "Mais sobre a física" no painel que já existia, desenho dos colisores.
- **Servidor da ilha:** estados e propriedades por objeto, geometria composta, pegar/soltar/arremessar com limites, salvar repouso, poses por distância e congelamento a mais de 160 m, caches.
- **Banco:** migração `Phase114AssetCollision` (geometria de colisão do modelo). **Não aplicada**; o SQL está em `migracao-Phase114.sql`. Os dados antigos continuam valendo.
- **Multiplayer:** nenhuma mensagem nova; as poses agora vão por pessoa e no ritmo da distância; operações de pegar vão dentro de `SubmitBuildOperation`; mensagem `rest` avisa a nova revisão.

## Testes executados (última rodada, 3/12/2026)
- API: 2847 aprovados, 0 falhas, 54 ignorados (PostgreSQL).
- Ilha (núcleo): 84 aprovados, 0 falhas. `LatencyTests.SixtyFourPlayersPlayThroughABadNetwork` falhou de vez em quando em rodadas anteriores (não usa física); não investigado.
- Unity EditMode: 389 testes, 388 aprovados, 0 falhas, 1 ignorado.

## Problemas pendentes
1. Dois clientes Unity reais e reinício real da ilha (testes 7 e 8) não foram feitos.
2. Colisão do avatar com objetos (teste 6) não existe no servidor; avatar carregando um objeto pode atravessá-lo.
3. A migração Phase114 precisa ser aplicada pelo dono; falta confirmar qual servidor de ilha roda em produção (só o dedicado Unity tem PhysX).
4. Os campos "Gravidade" (multiplicador) e "Densidade" do painel continuam indisponíveis; velocidade não é salva (só a pose de repouso).
5. Objetos antigos sem geometria no estado do cliente mostram uma caixa no visualizador de colisores.
6. Nada foi visto numa tela: botões do painel, visualizador, mão e deslize das poses.
7. A permissão "mover" por objeto não vale para a mão (vale dono ou editor da ilha).
