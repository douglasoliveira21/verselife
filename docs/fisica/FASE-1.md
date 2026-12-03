# Física universal: Fase 1, forma de colisão calculada na importação (3/12/2026)

Decisão do dono: **calcular a geometria na importação e guardar no banco** (opção "na importação" da auditoria).

## O que mudou

| Camada | Arquivo | O quê |
|---|---|---|
| Regras (compartilhado) | `shared/Building/CollisionGeometry.cs` | Formato versão 1 no espaço normalizado do modelo (centrado, lado maior = 1 m): `box`, `sphere`, `capsule`, `hull`; até 16 partes, hull de 4 a 64 pontos, coordenadas até ±1,5, até 24 KB; leitura, validação e escrita dentro do `PhysicsJson` (`"geometry"`) |
| Regras | `PhysicsRules.cs`, `ObjectPhysics.cs` (API) | Os dois validam `geometry` do mesmo jeito (teste compara) |
| Banco | `Asset.CollisionJson` (`inventory.assets.collision_json jsonb null`), migração `Phase114AssetCollision` | **Não aplicada.** SQL idempotente em `docs/fisica/migracao-Phase114.sql` |
| API | `backend/Modules/Assets/AssetCollision.cs` | `PUT /api/v1/assets/{id}/collision` (só o dono, só modelos/objetos, valida, reescreve só o que entendeu; `null` apaga). `EnforceAsync`: ao criar/alterar/colocar pacote, a geometria que o cliente mandou é **descartada** e entra a do ativo |
| API | `IslandContentEndpoints.cs` | O conteúdo que a ilha lê já sai com a forma do ativo, então objetos antigos também ganham |
| Cliente | `Models/CollisionBuilder.cs` | Calcula a forma do modelo lido: bloco vira caixa, bola vira esfera, resto vira casco convexo reduzido a 64 pontos; várias peças viram composto (até 16, as menores se juntam na última). Respeita a escolha da janela (`none`, `box`, `convex`, padrão composto) |
| Cliente | `UI/Upload/ModelUploadWindow.Send.cs` | Depois de enviar o modelo ao inventário, manda a forma por `PUT .../collision` (falhar só deixa a caixa de antes) |
| Servidor de ilha | `Server/UnityIslandPhysics.cs` | `AddGeometry`: um colisor por parte no mesmo corpo (caixa, esfera, cápsula, MeshCollider convexo com cache); vale para corpo físico e para objeto fixo; o que não tem forma continua como antes |

## Testes executados

- API: `dotnet test tests/LifeVerse.Api.Tests` → 2810 aprovados, 0 falhas, 54 ignorados (os de PostgreSQL, que exigem `LIFEVERSE_TEST_PG`). Novos: `CollisionGeometryTests` (concordância das regras, limites, leitura e escrita, dono, forma forjada descartada, mesclagem).
- Unity EditMode: 378 testes, 377 aprovados, 0 falhas, 1 ignorado. Novos: `CollisionBuilderTests` (6) e `PhysicsSelfCheckTests`.
- PhysX real (autoteste do servidor, em modo de edição): uma laje de 0,2 m e um casco de caixa, ambos importados, caem e repousam na altura da forma deles, e não na de uma caixa do tamanho da escala.

## Não verificado ainda

- Nada contra o banco: a migração não foi aplicada, então o `PUT` ainda não foi exercitado de ponta a ponta (só com banco em memória).
- Nenhum modelo real foi importado e solto no mundo com dois clientes (fica para a Fase 8).
- A malha não convexa para objeto estático ainda não existe; estático usa o mesmo composto.
- Modelos importados continuam nascendo estáticos (Fase 2).
