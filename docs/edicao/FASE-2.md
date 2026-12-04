# Fase 2: braço apontando e feixe de partículas (4/12/2026)

![Braço e feixe renderizados com o HDRP](fase-2-braco-e-feixe.png)

## O que mudou
- `Avatar/SkeletalBody.Aim.cs` (novo): depois que a animação posa o corpo, só o braço direito é girado para apontar o objeto. Usa o mesmo IK de dois ossos que já serve às pernas (`TwoBoneIk`). O cotovelo fica levemente dobrado (96% do alcance). A mão faz o gesto de apontar (indicador esticado), com a forma de mão `Point` que já existia.
- `Avatar/SkeletalBody.cs`: a forma da mão direita vira "apontar" enquanto o braço está apontando. Nada mais mudou.
- `Avatar/EditBeam.cs` (novo): a fileira de pontinhos ciano que sai da ponta da mão e vai reto até o objeto.
  - Velocidade 3,2 m/s, um ponto a cada 22 cm. Cada ponto vive só o tempo de chegar ao objeto e some no fim.
  - Fica no espaço da linha mão→objeto: se a pessoa ou o objeto se move, o feixe dobra no mesmo quadro.
  - Respeita a opção de partículas (`LandingDust.Quality`): menos pontos, ou nenhum se estiver desligada.
  - Usa o mesmo material de efeitos aditivo e a textura macia dos efeitos de objetos. Nenhum shader novo.
- `Avatar/AvatarView.cs`: `EditTarget` (o centro do que a pessoa edita, ou nada).
  - O braço sobe em 0,3 s e desce em 0,3 s, suavizado. O feixe só aparece com o braço já em cima e para na hora em que a edição termina.
  - Funciona no corpo do jogo (esqueleto) e no corpo simples. Corpo escondido pela distância não mostra feixe.
- `UI/BuildEditor.cs`: guarda quem está editando o quê a partir dos avisos de edição da ilha (lock/unlock).
  - `EditorsPointing(meuPeer)`: meu corpo aponta para o centro da seleção enquanto a construção está aberta. Os dos outros apontam para o centro do que cada um segura.
- `Avatar/PlayerViews.cs`: `PointEditors` dá o alvo a cada corpo e baixa o braço de quem não edita.
- `UI/GameApp.cs`: chama isso a cada quadro, logo depois do editor.
- **Servidor da ilha** (`IslandServer.Build.cs`): os avisos `lock` e `unlock`, e a lista enviada a quem chega, agora trazem `peerId`, a conexão de quem edita. Assim os outros sabem qual avatar levantar o braço. O campo é só um acréscimo: um cliente antigo ignora, e um cliente novo com uma ilha antiga não aponta ninguém (a trava continua valendo).

## Testes
- `Tests/EditMode/EditPointingTests.cs` (6, todos passam):
  - O braço sobe aos poucos e aponta o objeto (menos de 2°). O feixe vai da mão ao objeto com o comprimento certo, segue o objeto quando ele se move, para ao sair, e o braço volta à pose da animação.
  - Andando e apontando, as pernas continuam balançando.
  - A opção de partículas afina ou desliga o feixe. A vida de cada ponto é o tempo até o objeto.
  - Corpo escondido: sem feixe.
  - O aviso da ilha com `peerId` aponta o corpo certo para o centro do objeto. O `unlock` baixa o braço. Um aviso sem `peerId` (ilha antiga) não aponta ninguém, mas a trava continua.
  - Corpo do jogo (`lifeverse_man`): a mão fica na linha do ombro ao objeto (menos de 3°). Pés, mão esquerda, cabeça e antebraço esquerdo não se mexem. O indicador direito estica e os outros dedos fecham.
- `tests/LifeVerse.IslandServer.Tests`: novo teste: lock, a lista para quem chega e unlock levam o `peerId` de quem edita. Suíte da ilha: 85 aprovados.
- Suíte EditMode completa: 409 aprovados, 1 ignorado, 0 falhas.
- Foto com o HDRP de verdade (acima, corpo simples): braço esticado até o cubo e a fileira de pontos.

## Não verificado / para saber
- Não visto dentro do jogo, nem com duas pessoas de verdade. Os outros só veem o braço depois que o **servidor da ilha for publicado de novo** (o `peerId` é novo).
- Em chão claro os pontos aparecem fracos (são aditivos, como os outros efeitos). Dá para aumentar se você achar pouco.
- A foto é do corpo simples. O corpo do jogo foi verificado por teste (posição dos ossos), não por foto.
