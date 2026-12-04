# Fase 1: contorno e caixa de seleção (4/12/2026)

## O que mudou
- `World/WorldObjects.Outline.cs` (novo): contorno dos objetos em edição. Para cada peça que o objeto mostra (primitivo, cada malha de um modelo importado, cada peça de um conjunto selecionado), uma cópia da forma empurrada para fora pelas normais arredondadas, desenhada só do lado de trás e com teste de profundidade: o próprio objeto esconde a cópia e só sobra uma borda ciano nas beiradas.
  - Não mexe na malha, no material, na luz nem nas sombras do objeto (a cópia não faz nem recebe sombra).
  - Largura de cerca de 4 pixels em qualquer distância: a cópia é empurrada de novo quando a câmera anda mais de 20%.
  - Segue o objeto ao mover, girar e mudar de tamanho (é filha dele). Quando o modelo chega, ou um nível mais leve entra no lugar, as peças são lidas de novo (a cada 0,25 s).
  - Peças que somam mais de 400 mil vértices ficam sem contorno (só a caixa). Malhas não legíveis também.
  - Usa o mesmo material de efeitos (`EffectMaterial`, HDRP Unlit): nenhum shader novo.
- `WorldObjects.LocalBoundsOf`: a caixa de um objeto no espaço dele (gira e cresce com ele).
- `UI/BuildEditor.cs`: `SyncOutline` a cada quadro (some ao fechar a construção), `SelectionCorners`, e a caixa desenhada agora gira com o objeto e tem quadradinhos nos 8 cantos. A caixa continua sendo desenhada na camada da interface.

## Testes
- `Tests/EditMode/SelectionOutlineTests.cs` (5, todos passam): o contorno não altera malha nem materiais, não faz sombra e some ao sair; material corta o lado de frente e respeita profundidade; largura proporcional à distância (mesma na tela); a caixa gira e estica com o objeto e a borda fica igual num objeto esticado; peças de um modelo e de um conjunto são contornadas, a caixa de reserva escondida não.
- Foto com o HDRP de verdade (Unity em lote, com placa de vídeo): uma caixa girada aparece com a borda ciano contínua.
- Suíte EditMode completa: 403 aprovados, 1 ignorado, 0 falhas.

## Não verificado
- Não visto dentro do jogo com a interface, nem com um modelo importado real na tela (o teste do modelo usa peças montadas no teste).
- Modelos com pele (animados por esqueleto) não ganham contorno nesta fase: ganham só a caixa.
