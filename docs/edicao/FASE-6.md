# Fase 6: OBJ no envio (4/12/2026)

![mesa OBJ](fase-6-obj.png)

A imagem é do HDRP de verdade. É uma mesa escrita em OBJ, com o seu `.mtl`, que foi convertida e carregada pelo jogo:
- o tampo usa a imagem de madeira que o `.mtl` aponta (o nome dela tem espaços e vem depois de opções);
- a perna é azul, metálica e meio transparente, como o `.mtl` pede.

## Como funciona
Funciona igual ao `.dae`: o jogo converte o OBJ num único `.glb` no computador da pessoa, e só esse `.glb` é enviado. A API e a ilha continuam recebendo e checando apenas GLB, então **o servidor não mudou**.

- `Models/ObjConverter.cs` (novo) lê:
  - **Peças:** cada objeto ou grupo (`o`, `g`) vira uma peça, e cada material (`usemtl`) vira uma parte. Na Fase 4 isso já dá para pintar separado.
  - **Faces:** faces de qualquer número de cantos, cortadas em triângulos. Índices negativos e linhas que continuam na seguinte (`\`).
  - **Coordenadas da imagem:** a vertical é virada, porque o OBJ conta de baixo e o glTF de cima.
  - **Normais:** as normais do arquivo são usadas. Onde o arquivo não tem normais, cada lado plano ganha a sua.
  - **Do `.mtl`:**
    - a cor (`Kd`) e a transparência (`d` ou `Tr`);
    - o brilho próprio (`Ke`);
    - o polimento (`Ns`), que vira aspereza;
    - a extensão PBR (`Pr`, `Pm`), que tem prioridade sobre o polimento;
    - as imagens de cor (`map_Kd`), de relevo (`map_Bump`, `bump` ou `norm`, com a força `-bm`) e de brilho (`map_Ke`).
  - **Ignorado, com aviso na janela de envio:** curvas, linhas, pontos e grupos de suavização.
  - **Recusado, com o motivo:**
    - arquivo binário;
    - número inválido;
    - face que aponta para um vértice que não existe;
    - arquivo sem faces;
    - mais de 100 MB ou mais de 1,3 milhão de triângulos.
- `Models/ObjUploadPackager.cs` (novo):
  - procura o `.mtl` e as imagens **só dentro da pasta do `.obj`**, com a mesma busca do `.dae`: primeiro onde o arquivo diz, depois pelo nome, até 3 pastas para dentro;
  - nunca lê fora dessa pasta e nunca busca na internet;
  - converte imagens TGA e BMP para PNG.
- `UI/Upload/ModelUploadWindow.Model.cs` e `UI/FilePicker.cs`:
  - a escolha de arquivo agora mostra `.obj`;
  - quem tentar enviar `.fbx` recebe uma mensagem explicando que é preciso exportar como `.glb` (ou `.obj`).

## FBX
Continua de fora, como propus na auditoria:
- O FBX é um formato fechado. Lê-lo sem a biblioteca nativa da Autodesk é um trabalho grande e arriscado.
- Esta máquina não tem compilador C++ para usar essa biblioteca.

O caminho é exportar `.glb` ou `.obj` no Blender, no Maya ou no 3ds Max. Se você quiser FBX mesmo assim, ele vira uma fase própria.

## Testes
- `Tests/EditMode/ObjImportTests.cs` (3, todos passam):
  - **Mesa com `.mtl` e imagem:**
    - vira um GLB válido, com duas peças com nome;
    - a imagem é achada mesmo com opções antes do nome e espaços no nome;
    - polimento vira aspereza;
    - transparência fica em modo de mistura;
    - `Pr` e `Pm` têm prioridade;
    - a coordenada vertical da imagem é virada;
    - as normais planas não juntam cantos de lados diferentes;
    - a ordem dos cantos do arquivo é mantida (o tampo fica virado para cima);
    - só a linha `l` gera aviso.
  - **Erros e avisos:**
    - sem o `.mtl`, o modelo vem com um aviso;
    - um `.mtl` fora da pasta não é lido;
    - um arquivo sem faces, um índice fora do arquivo, um índice negativo além do começo, um número inválido e um arquivo binário são recusados, cada um com o seu motivo.
  - **No jogo:** o glTFast carrega o arquivo convertido, o tampo e a perna viram as faces 1000 e 2000, e a perna é pintada sozinha.
- `Tests/EditMode/ModelImportTests.cs` (COLLADA): continua passando.
- Suíte EditMode completa: 433 aprovados, 1 ignorado, 0 falhas.
  - Depois dela, mudei só os dados do teste de OBJ e rodei esse teste de novo: 3 de 3.

## Não verificado
- Não testei com arquivos OBJ exportados por Blender, Maya ou 3ds Max de verdade. O teste usa um OBJ escrito à mão que segue o padrão.
- Não testei o envio de ponta a ponta até a API: a conversão termina no mesmo `.glb` que o envio de `.glb` já usa.
