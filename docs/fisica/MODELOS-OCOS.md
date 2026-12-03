# Modelos ocos: entrar por portas e andar em pisos (3/12/2026)

Problema: um modelo importado era uma caixa (ou um casco convexo) para quem anda. Casas, galpões e portas não podiam ser atravessados.

## O que mudou
- `shared/Building/CollisionVoxels.cs`: a casca do modelo em cubinhos (grade de até 48 por lado do cubo do modelo; mais grossa se o texto passar de 48 KB). Só a superfície, então o interior fica vazio, a porta é um buraco e o piso segura a pessoa. Guardado em trechos por coluna, em base 64.
- `CollisionGeometry` ganhou `voxels` (validado igual na API e no jogo). `CollisionBuilder.Hollow` calcula na importação quando a colisão escolhida é "malha" (padrão); caixa e convexo continuam sólidos.
- `ObstacleField`: forma nova `Voxels` (colisão da esfera do avatar contra os cubinhos, piso por coluna, degraus de até 40 cm). A ilha (movimento autoritativo) e o jogo (previsão) usam o mesmo código, então concordam. Vale só para modelo parado: corpo físico ou cinemático continua sendo a caixa/casco.
- API: a lista de objetos (`GET .../objects`) passa a trazer a forma do modelo (como o conteúdo da ilha já trazia), para o jogo prever as mesmas paredes.
- PhysX da ilha: objeto fixo com voxels vira poucas caixas (até 600) em vez de um bloco, então bolas e corpos entram na casa.

## Como usar
Importar de novo o arquivo (o mesmo arquivo serve: a forma é atualizada no mesmo item) com a colisão em "malha". Objetos já colocados ganham a forma pelo item, sem precisar recolocar. Modelos pequenos (até 6 m) nascem físicos: para andar dentro, ponha o objeto como estático.

## Testes
- API: `CollisionVoxelsTests` (5): a sala é casca, a porta é um buraco, ida e volta do texto e texto corrompido recusado, validação, avatar entra pela porta de uma casa de 10 m e é parado pelas paredes. Todos passam.
- Unity: cenário 15 do autoteste PhysX (bola solta dentro de uma casa oca fica dentro, não em cima do telhado). EditMode 388 de 389 (1 ignorado). Ilha 84.

## Limites e não verificado
- Resolução: o cubinho é 1/48 do lado maior (casa de 10 m: 21 cm). O piso pode parecer até uma espessura de cubinho acima do visual, e frestas e paredes finas menores que isso viram um cubinho inteiro.
- Testado com uma sala de triângulos montada nos testes, **não com uma casa real importada** nem com o jogo na tela; a orientação do modelo (eixo z) segue o que a Fase 1 já fazia e não foi conferida visualmente.
- Para valer em produção: implantar a API, o servidor de ilha Unity novo e a versão nova do jogo.
