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

## Teste de importação com arquivo .glb (3/12/2026)
`Tests/EditMode/HollowImportTests.cs` gera uma casa de 10 x 3,2 x 8 m (8 blocos, porta descentrada na parede oeste), lê pelo mesmo caminho do envio e anda com o movimento da ilha.
- Passou: entra pela porta (1,15 m e 1,4 m), não entra pelo lado espelhado, as quatro paredes seguram por fora e por dentro, sai pela porta.
- Passou: o desenho do glTFast fica no mesmo lugar da colisão (nenhum eixo espelhado).
- Achado e corrigido: porta de 1,0 m a 1,3 m podia travar (os cubinhos engrossam o vão). Contra voxels o corpo do avatar agora estreita meio cubinho (mínimo 25 cm de raio) e o degrau sobe meio cubinho. Porta de 1,0 m continua não garantida numa casa de 10 m (o avatar tem 90 cm de largura).
- Achado e corrigido: a API recusava mover/editar um objeto cuja forma passasse de 32 KB; a forma não conta mais nesse limite (teto total 96 KB; a mensagem de rede aceita 64 KB).
- Resultado: API 2855 + 1 teste novo, ilha 84, Unity EditMode completo e os 5 testes novos passando.
- Não testado: casa de um arquivo feito por terceiros, casa girada, jogo na tela.

## Limites e não verificado
- Resolução: o cubinho é 1/48 do lado maior (casa de 10 m: 21 cm). O piso pode parecer até uma espessura de cubinho acima do visual, e frestas e paredes finas menores que isso viram um cubinho inteiro.
- Modelo de até 6 m, e **qualquer modelo arrastado do inventário**, nasce físico: a forma oca é ignorada até o objeto ser posto como estático.
- Para valer em produção: implantar a API, o servidor de ilha Unity novo e a versão nova do jogo.
