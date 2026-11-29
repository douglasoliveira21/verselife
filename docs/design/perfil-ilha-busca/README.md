# Perfil, foto da ilha e busca de lugares (28/11/2026)

**Situação: aprovado pelo dono e aplicado no jogo em 28/11/2026.** Sem mudança de API, banco ou deploy. Os jogadores só veem as telas novas com um instalador gerado a partir desta versão, que ainda não foi feito.

## O pedido
Perfil e **Gerenciamento da ilha** mais apresentáveis na organização, com a foto (a capa) bem maior, quadrada, e a foto da ilha aparecendo na busca de lugares.

## No jogo
Fotos do autoteste (os dados são de teste e as "fotos" são cores lisas). As de tela grande usam a escala de um monitor 1920×1080.

### Gerenciamento da ilha · Geral
Foto quadrada à esquerda com o nome da ilha; enviar do computador, escolher do inventário ou tirar; como ela aparece na busca. Dados à direita e **Salvar** sempre à vista.

![Com foto](jogo/ui-island-picture.png)
![Sem foto](jogo/ui-island-no-picture.png)
![Em 1280×720](jogo/ui-island-management.png)

### Busca · Lugares
Grade de fotos quadradas; o escolhido abre ao lado, com o primeiro já aberto (isso não conta como "aberto pela pessoa" nos sinais da busca). Sem espaço ao lado, o lugar abre no lugar da grade, como nas outras abas.

![Lugares](jogo/ui-search-places.png)
![Em 1280×720](jogo/ui-search-places-small.png)

### Perfil
Capa quadrada com o rosto, fotos da galeria, nome, números e interesses. **Editar perfil** (ou **Trocar a capa**) abre o formulário, onde a capa e a foto também mudam.

![O seu](jogo/ui-profile.png)
![Editando](jogo/ui-profile-edit.png)
![De outra pessoa](jogo/ui-profile-other.png)
![Em 1280×720, sem capa](jogo/ui-profile-small.png)

## Comportamento
- **Quadrado:** a imagem é cortada no centro só na exibição; o arquivo enviado não muda.
- **Foto da ilha:** salva na hora (e grava junto os outros campos da página), como antes; agora a página se redesenha com a foto nova.
- **Capa do perfil:** pode vir do computador (antes, só do inventário, pela aba Galeria, que continua).
- **Digitado e não salvo:** trocar a capa ou a foto durante a edição do perfil não apaga o formulário.
- **Descrição da ilha, "Sobre você" e "Fora do jogo":** campos de várias linhas.
- **Teclado na grade:** setas andam por linha e por coluna; Enter escolhe.
- **Janelas:** Gerenciamento da ilha 1120×768, Busca 1180×768, Perfil 1100×768, reduzidas ao tamanho da tela. As outras seções dessas janelas ganharam o espaço sem mudar de desenho.
- **Terrenos (lotes) na busca:** continuam sem foto. Mostrá-la pede mudança na API (`SearchIndexer.ApplyParcelsAsync` não preenche a miniatura).
- **Capa da ilha que é um endereço da web:** continua sem aparecer, e a tela diz por quê.

## Código
`UI/PhotoLayout.cs` (foto quadrada e página de duas colunas), `UI/GlobalSearchWindow.Places.cs`, `UI/ProfileHubWindow.About.cs`, `UI/IslandManagementWindow.cs` (aba Geral), `UI/SectionWindow.cs` e o fim de `Theme.uss` (estilos novos, só com as cores da Varanda).

## Verificação
- EditMode **291/291** (4 testes novos das medidas).
- Autoteste do mundo no editor: **399 verificações, aprovado**, com as fotos acima. Três execuções anteriores pararam nos passos que simulam o mouse no chão, antes destas telas, e esses passos passaram nas seguintes; a provável causa é o mouse real sobre a janela, não confirmada.
- Verificação ao vivo contra a API local em PostgreSQL: **35 passos, nenhuma falha**.
- **Não verificado:** uso à mão com mouse e teclado; texto grande e contraste alto; imagens reais grandes ou WebP nas grades; produção com conta; jogo compilado.

## Como ficou o conceito
Protótipo (só no editor) em `Prototypes/ProfileIsland/`; capturas em [capturas/](capturas/) e as telas anteriores em [antes/](antes/). Diferenças do que foi aplicado: os dados do lugar ao lado aparecem em linhas separadas; os botões são **Favoritar**, **Copiar link** e **Denunciar…** (que abre o campo do motivo); em 1280×720 com a escala automática desligada, a busca mostra só a grade.
