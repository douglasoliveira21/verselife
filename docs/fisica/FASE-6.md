# Fase 6 — Painel de física no editor e visualização dos colisores

Tudo dentro do painel de construção que já existia (aba "Recursos"); nenhuma barra nova e nenhum desenho novo.

## O que há
- **Cinemático / Com gravidade / Empurrável**: três caixas abaixo da massa. Cinemático liga `Kinematic` (e `Physical`); Gravidade e Empurrável usam as chaves `gravity` e `pushable` do `PhysicsJson`. Valem para vários objetos selecionados.
- **Mais…**: abre `BuildPhysicsWindow` ("Mais sobre a física"), no molde de `BuildLightWindow`: Arrasto, Arrasto ao girar, Centro de massa X/Y/Z (±1,5 do tamanho; botão para voltar ao meio) e "Mostrar o sólido de colisão dos selecionados".
- Toda edição passa por `EditPhysics`; a ilha valida e salva (servidor é a autoridade).
- **Colisores**: `ColliderWires` monta as linhas (caixa, esfera, cilindro, ou as partes do modelo: caixa/esfera/cápsula/casco convexo); `WorldObjects.ShowColliders` as desenha como filho do objeto, sempre à vista. Azul fixo, laranja físico, violeta cinemático, verde gatilho. Some ao fechar a ferramenta.
- `LifeVerse.Unity.World.asmdef` passou a referenciar `LifeVerse.Unity.Models` (sem ciclo).

## Testes
`ColliderWiresTests` (5). EditMode: 389 total, 388 passam, 1 ignorado, 0 falham.

## Não verificado
Nada foi visto numa tela real: posição dos botões no painel e as linhas dos colisores. Os spinners "Physics Gravity" (multiplicador) e "Physics Density" continuam indisponíveis. Modelos antigos sem geometria no estado do cliente mostram uma caixa.
