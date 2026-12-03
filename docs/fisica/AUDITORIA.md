# Física universal dos objetos importados: auditoria (2/12/2026)

Pedido do dono de 2/12/2026: física completa para tudo o que é importado (colisão, gravidade, massa, atrito, elasticidade, estados, compostos, empurrar e pegar, multiplayer com autoridade do servidor, persistência, ferramentas no editor existente, desempenho, segurança e testes com dois clientes), "como no Second Life". Regra do pedido: **auditar primeiro, reaproveitar, não criar sistema paralelo.** Este documento é a auditoria; nada foi alterado no código.

## 1. O que já existe e funciona (a reaproveitar)

| Peça | Onde | Estado |
|---|---|---|
| Regras e limites das configurações físicas (`PhysicsJson`) | `shared/Building/PhysicsRules.cs`, espelho no API em `backend/Modules/Worlds/ObjectPhysics.cs` (um teste compara os dois) | Modo `static`/`physical`, forma (`none`, `box`, `convex`, `triangle`, `sphere`, `cylinder`), massa 0,01 a 10 000 kg, atrito e quique 0 a 1, 7 materiais, valida NaN e infinito |
| Simulação no servidor de ilha | `unity/UnityClient/Assets/LifeVerse/Server/UnityIslandPhysics.cs` (PhysX da Unity, `Physics.Simulate` a 60 Hz) | Corpo rígido por objeto físico, colisor fixo para o que é sólido e parado, terreno como malha, gravidade, rolar, quicar, empilhar, parar e dormir; limite de 200 corpos |
| Núcleo do servidor | `unity/UnityIslandServer/Core/IslandServer.Physics.cs`, `IIslandPhysics.cs` | Sincroniza objetos a cada 0,5 s, empurrão de quem anda, impulso, velocidade e gravidade por script, contatos, poses a 10 Hz só do que mudou, estado completo para quem entra |
| Cliente | `World/WorldObjects.cs` (`ApplyPoses`) | Aplica as poses ao objeto desenhado |
| Obstáculos para o avatar | `shared/Networking/ObstacleField.cs` | Paredes, pisos e degraus simples (caixa, cilindro, esfera) para a simulação de movimento do servidor |
| Editor de construção | `UI/BuildTool/BuildWindow.Features.cs` | Aba de física: forma, material, atrito, quique, massa, "físico" |
| Administração | `backend/Modules/Worlds/IslandPhysics.cs`, migração Phase74 | Congelar e liberar objetos físicos, aba Física da ilha |
| Validação de teste | `PhysicsSelfCheck.cs`, `PhysicsComparisonReport.cs`, 32 cenários contra o Godot | Bola cai, para e dorme; caixa fixa recebe a bola; quem anda chuta; impulso por script; quique; terreno esculpido; objeto removido |
| Importação | `UI/Upload/ModelUploadWindow*.cs`, `backend/Modules/Assets` | Importa modelos (FBX, OBJ, glTF) e cria objeto com `physicsJson = {collision, shape}` |
| Veículos | `shared/Vehicles/VehiclePhysics.cs`, `docs/PHASE29_PHYSICS_VEHICLES.md` | Núcleo de estado, sem PhysX (fora do escopo deste pedido) |

## 2. Lacunas reais contra o pedido (o que está quebrado ou falta)

1. **O servidor não conhece a geometria de um modelo importado.** `PhysicsBodyDefinition` carrega só tipo, posição, rotação, escala e `PhysicsJson`; `UnityIslandPhysics.AddShape` devolve **caixa do tamanho da escala** para qualquer coisa que não seja esfera ou cilindro (o próprio código diz "an imported model has no geometry here"). Uma cadeira, um armário ou uma bola GLB viram uma caixa. Não existe collider convexo, composto nem de malha no servidor.
2. **Modelo importado nasce estático.** O envio grava só `collision` e `shape`, sem `mode: physical`. Ele não cai nem é empurrado até alguém marcar "físico" à mão em cada objeto; o pedido quer o contrário (física pronta sem configurar).
3. **Falta o estado Kinematic.** O modo só aceita `static` ou `physical`.
4. **Faltam propriedades:** gravidade por objeto (a aba tem "Physics Gravity" marcado como indisponível), densidade, arrasto linear e angular, centro de massa, inércia, combinações de atrito e quique, "pode ser empurrado" e "pode ser movido por outros".
5. **Não há objetos compostos.** Cada objeto é um corpo; uma cadeira de várias peças não vira um corpo com colisores filhos, e a ligação entre peças (linkset) não vira junta nem corpo único.
6. **A posição final nunca é salva.** O servidor só persiste terreno, ambiente e localização de jogadores. Quando uma caixa cai e para, o banco continua com a posição de quando foi colocada: ao reiniciar a ilha, tudo volta. Também não se guardam velocidade nem estado.
7. **Poses sem suavização.** O cliente grava a posição direto a 10 Hz, sem interpolação nem correção: o movimento sai em degraus. Quem entra recebe o estado completo, o que está certo.
8. **Pegar, mover, girar, soltar e arremessar** não existem como interação física (hoje o editor teletransporta o objeto e o servidor "recoloca" o corpo).
9. **Ferramenta para ver os colisores** (visualização dos limites físicos reais) não existe no jogo; existe só uma pré-visualização de colisor no envio de modelos.
10. **Desempenho:** o limite é fixo (200 corpos), sem distância de simulação, sem cache de colisores por modelo e sem taxa de envio por distância.
11. **Segurança:** os limites de massa, atrito e quique são validados, mas não há limite de velocidade para impulso, nem de arremesso, nem validação de quem pode empurrar o objeto de outra pessoa (o empurrão por andar vale para qualquer corpo).
12. **Avatar x objetos:** a colisão do avatar é do cliente (colisor exato do modelo) e do servidor (caixa simples). O avatar empurra objetos pelo servidor (`Push`), por proximidade e velocidade, sem colisão real entre os dois mundos.
13. **O host .NET simples não tem física.** Só o servidor dedicado Unity (PhysX) simula. É preciso confirmar qual deles roda em produção (o servidor de ilha de produção não respondeu nas portas UDP em 30/11/2026).

## 3. O que não está nos pedidos mas pesa

- A simulação roda no servidor, com a Unity em modo `Script`; o cliente não simula. Isso já é a "autoridade do servidor" pedida, então **não vamos criar simulação no cliente**.
- A comparação com o Godot existe porque o Godot foi removido; o relatório continua valendo como linha de base de comportamento.
- Nenhum teste existente usa **dois clientes reais**; o autoteste do mundo roda três jogadores num processo contra a ilha de verdade.

## 4. Plano em fases (cada uma com testes e documento)

| Fase | Entrega | Mexe em |
|---|---|---|
| 1 | **Geometria no servidor:** o servidor passa a receber de cada modelo importado a forma de colisão (caixa, esfera, cápsula, casco convexo ou compostos de caixas e cascos) calculada na importação e guardada com o item; cache por modelo; malha não convexa só para objeto estático | API (campo novo no ativo/objeto), `UnityIslandPhysics`, importação |
| 2 | **Propriedades e estados:** `static`/`dynamic`/`kinematic`, gravidade, arrasto, centro de massa, combinações, "pode ser empurrado"; valores padrão sensatos para importados (dinâmico leve, material pelo tipo); migração dos objetos existentes sem mudar o que já funciona | `PhysicsRules` (e espelho no API), servidor, editor |
| 3 | **Objetos compostos:** um corpo por linkset com colisores filhos; peças independentes quando configurado | servidor, editor |
| 4 | **Rede e persistência:** interpolação e correção no cliente, salvar posição de repouso por evento (quando o corpo dorme) e ao fechar a ilha, velocidade só quando necessário; restauração ao reiniciar | cliente, servidor, API |
| 5 | **Pegar, mover, soltar e arremessar** com a ferramenta existente; autoridade e permissões; limites de velocidade e força | cliente, servidor |
| 6 | **Editor:** seção de física no painel de propriedades já existente (sem barra nova) e visualização dos colisores | editor |
| 7 | **Desempenho:** distância de simulação, reuso de colisores, taxa de rede por distância, teste com 100 corpos | servidor |
| 8 | **Testes:** automatizados e em execução real (os 10 testes do pedido), e **dois clientes**; relatório final | tudo |

## 5. Decisões que dependem do dono

1. **Como a geometria chega ao servidor.** (a) Calcular na importação (no cliente que envia) e guardar formas simples no banco junto do item: leve, funciona em qualquer host. (b) O servidor baixar a malha do ativo e gerar o casco ao carregar: mais exato, mais pesado e mais lento. Recomendo (a), com caixa, esfera, cápsula, cascos convexos e compostos, e a malha original só para o que é estático.
2. **Padrão para importados:** nascerem **dinâmicos** (caem sozinhos, como pede o texto) ou estáticos até alguém marcar. Recomendo dinâmicos com massa estimada pelo volume, e estático para o que for marcado como construção.
3. **Banco de dados:** haverá migração (campos novos de física no objeto e na forma do ativo). Eu preparo o SQL e você aplica, como antes.
4. **Servidor de ilha em produção:** qual roda, o dedicado Unity com PhysX ou o host .NET? Sem o primeiro, nenhuma física funciona no jogo publicado.
5. **Teste com dois clientes:** posso rodar dois clientes Unity no mesmo computador contra a ilha local (processos separados, com a API de teste); isso prova o servidor e a sincronização, mas não substitui duas pessoas jogando.
