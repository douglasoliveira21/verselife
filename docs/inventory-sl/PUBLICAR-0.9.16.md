# Publicar a 0.9.16 (inventário completo, como no Second Life)

Preparado em 10/12/2026. Compilado do commit `e8330b6`, mais três correções do jogo ainda sem commit:
- uma linha repetida na árvore (a mesma camada em «Roupa atual» e na pasta dela) não troca mais o tipo do item;
- os botões da linha nunca quebram em duas linhas;
- o texto ao lado do nome some inteiro quando a linha fica estreita.

Fora do código, só a versão em `ProjectSettings.asset` mudou.

**A 0.9.16 fala o protocolo 14 (animação tocada no mundo).** O jogo e o servidor da ilha precisam ir ao ar **juntos**: um jogo 0.9.16 não entra numa ilha 0.9.14, e um jogo 0.9.14 não entra numa ilha 0.9.16. Por isso a publicação tem de ser **obrigatória**.

## O que muda em relação à 0.9.15
Os relatórios das fases têm os detalhes: [relatório final](RELATORIO-FINAL-COMPLETO.md).
- **Pastas e itens:**
  - pastas novas (cartões de visita, álbum de fotos, configurações, materiais e outras);
  - «Itens recebidos»;
  - dar uma pasta inteira.
- **Links e aparências:** links para itens; uma aparência salva vira uma pasta de links e se veste de uma vez.
- **Roupas e corpo:**
  - subpastas de Roupas por tipo;
  - tatuagem, alfa e camada universal, que funcionam também em corpos importados.
- **Menus:**
  - o botão direito muda conforme o tipo do item;
  - propriedades;
  - ponto de anexo;
  - gestos ligados e desligados;
  - tocar uma animação, que os outros veem.
- **Arrastar:**
  - soltar no próprio avatar veste ou anexa;
  - soltar uma imagem num objeto muda a face sob o cursor;
  - até três janelas do inventário, sincronizadas.
- **Desempenho:**
  - a árvore só desenha o que está na tela, com páginas de 100;
  - uma atualização não faz a árvore piscar;
  - as propriedades ao lado mostram uma miniatura.
- **Biblioteca:** fica no pé da árvore e tem «Copiar».

Fotos nesta pasta, por exemplo [fase7-biblioteca.png](fase7-biblioteca.png), [fase6-pasta-com-2500-itens.png](fase6-pasta-com-2500-itens.png) e [fase5-duas-janelas.png](fase5-duas-janelas.png).

## 1. Antes do jogo: banco, API, painel e ilha (nesta ordem)

1. **Banco:** aplicar as migrações, uma por vez e nesta ordem. Cada uma só acrescenta e pode ser rodada de novo sem efeito.
   - [migracao-Phase116.sql](migracao-Phase116.sql)
   - [migracao-Phase117.sql](migracao-Phase117.sql)
   - [migracao-Phase118.sql](migracao-Phase118.sql)
   - [migracao-Phase119.sql](migracao-Phase119.sql)
   - [migracao-Phase120.sql](migracao-Phase120.sql)
2. **API e painel:** implantar a partir do commit `e8330b6` (ou mais novo).
   - O painel ganha **Administração → Biblioteca**.
   - A biblioteca começa vazia.
3. **Servidor da ilha:** subir o arquivo abaixo para um endereço que o Easypanel baixe sem login. No serviço `island-supervisor`, trocar `SERVER_URL` e `SERVER_SHA256` e implantar. Se o contêiner não trocar, use **Stop** e depois **Start**; veja [DEPLOY_UNITY_ISLANDS.md](../unity-migration/DEPLOY_UNITY_ISLANDS.md).

| Arquivo (em `artifacts\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerseServer-linux-0.9.16.tar.gz` | 64.217.262 | `3272817ae83ee0f344490c4ec45586b5846d2223df9bb3e136fe095d9a6d6be5` |

## 2. Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.16\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.16-unity.exe` (enviar no painel) | 100.958.984 | `4dffd94fb8f78097f2d76c5fb2e85fecbd14acb44ac9fcfbe04fd0ca19d19367` |
| `LifeVerse-unity-windows-0.9.16.zip` (o jogo sem instalador) | 122.844.158 | `7f658f94b043e628502f543c08301fbc8a96ef29b98db04f3ca247fb0d26cdbd` |

Passos no painel:
1. Abra **Versão do jogo**.
2. Escolha `LifeVerse-Setup-0.9.16-unity.exe`.
3. Marque **Obrigatória**.
4. Cole o texto abaixo.
5. Clique em **Enviar e publicar**, logo depois que a ilha nova estiver no ar.

### Texto para "o que mudou"
> Inventário completo, como no Second Life: pastas novas, itens recebidos, links e aparências, tatuagens e camadas no corpo, menus por tipo de item, arrastar para o avatar e para objetos, até três janelas e a Biblioteca pública. Pastas com milhares de itens abrem sem travar.

## 3. Conferir no jogo
1. Abra o inventário. A árvore mostra as pastas novas e, no pé, a **Biblioteca**.
2. Com a biblioteca vazia, ela diz que está vazia. Ponha um item pelo painel e use **Copiar** no jogo: o item aparece na pasta do tipo dele.
3. Clique com o botão direito num item de roupa: aparecem **Vestir** e **Adicionar**.
4. Arraste uma peça de roupa até o próprio avatar: ele a veste.
5. Abra uma segunda janela do inventário (no ⋮). Mova um item numa janela: a outra mostra a mudança.
6. Com duas contas, toque uma animação: a outra pessoa a vê.

## Se algo der errado
Retire a publicação no painel e volte a ilha para `unity-server-0.9.14`. As migrações só acrescentam e podem ficar.

**Atenção:** depois de retirar, o jogo oferece de novo a 0.9.14. Ela só entra numa ilha 0.9.14, então a ilha tem de voltar também.

## O que foi verificado
- **Autoteste do mundo no pacote 0.9.16** (`artifacts\unity-0.9.16\windows`, o mesmo conteúdo do instalador, em 1280×720 com GPU): **aprovado com 508 verificações**, com fotos e sem fotos.
  - As primeiras rodadas pararam em verificações da árvore: a etiqueta «vestido», as propriedades ao lado e palavras quebradas.
  - Elas apareceram porque a Lixeira tinha ficado aberta, lembrada de uma rodada anterior, e o mesmo item aparecia em dois lugares.
  - Daí vieram as três correções do jogo listadas no alto.
- **EditMode:** 523 aprovados de 525, 2 pulados, 0 falhas (inclui um teste novo para a linha repetida).
- **API (do commit `e8330b6`):** 3.044 de 3.045 com PostgreSQL real. A falha é o teste de carga da busca, que passou sozinho.
- **Ilha:** 103 de 104. A falha é o teste de 64 jogadores numa rede ruim, já anotado.

## O que não foi verificado
- O servidor da ilha 0.9.16 rodando no Easypanel.
- Entrar numa ilha em produção com a 0.9.16.
- Testar com mouse de verdade e com duas pessoas.
- Instalar por cima de uma versão já instalada.
