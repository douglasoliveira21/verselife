# LIRSS — Fase 1: auditoria da renderização e do carregamento

4/12/2026, sobre o `main` (jogo 0.9.5, commit `e021388`). Nenhum código do jogo foi alterado; só entrou um cronômetro no teste de desempenho e um teste de medição (ver o fim).

Medições nesta máquina: RTX 2060 SUPER, i5-12400, 1920×1080 em tela cheia, predefinição **Alto**, jogo montado.

## 1. Resumo

1. **O gargalo de hoje é o processador, e a causa são as chamadas de desenho.** Com 10.000 objetos simples o jogo desenha **97 mil chamadas por quadro** e cai para **28 FPS** (CPU 36 ms, GPU 24 ms). Cada cubo tem 6 faces, cada face vira um material e uma chamada própria, repetida na profundidade, no G-buffer e nas sombras.
2. **Quase não há material compartilhado:** 10.000 objetos criaram **30.854 materiais**. A chave do material é o texto inteiro do material do objeto mais o número da face, então duas cores diferentes, ou a mesma cor escrita de outro jeito, nunca dividem nada. Malhas, ao contrário, já são compartilhadas (85 no total).
3. **Modelos importados não são compartilhados.** Cada objeto que usa um modelo lê o arquivo do disco, confere o SHA-256 e importa o glTF **de novo**: 50 cadeiras iguais são 50 cópias das malhas, materiais e texturas na memória de vídeo.
4. **Imagens custam caro na linha principal do jogo:** uma 2048×2048 leva 65 a 84 ms para decodificar, mais 30 ms se for mapa de dados (cópia linear) e mais 64 ms se for ORM. Ficam sem compressão (RGBA32, 21 MB cada com mipmaps). Nada de textura é liberado enquanto a pessoa está na ilha.
5. **Entrar na ilha cria todos os objetos de uma vez**, num só quadro (`WorldObjects.Load`). O teste cria em blocos de 100 e mesmo assim cada bloco travou 48 a 80 ms.
6. **Já existe bastante para aproveitar:** cache em disco por hash, pré-carga pelo ponto de chegada, níveis de detalhe guardados no servidor para modelos, simplificação de malha no cliente, corte por distância, orçamento de luzes, planejador de detalhe dos avatares, painel F3 e o teste de desempenho. O LIRSS deve **evoluir isso**, não criar um segundo sistema.

## 2. Medições

### 2.1. Objetos simples (cubos, esferas, cilindros, árvores e grama espalhados em 240×240 m, 24 avatares andando)

| Objetos | FPS | Quadro médio | Pior 1 % | CPU | GPU | Chamadas de desenho | Triângulos | Materiais | Criar todos | Pior bloco de 100 |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 100 | 89,0 | 11,2 ms | 13,3 ms | 11,2 ms | 11,0 ms | 2.762 | 0,8 M | 1.159 | 0,9 s | 48 ms |
| 1.000 | 71,3 | 14,0 ms | 22,9 ms | 14,0 ms | 13,0 ms | 11.089 | 1,5 M | 3.859 | 1,6 s | 80 ms |
| 5.000 | 44,3 | 22,6 ms | 32,5 ms | 22,6 ms | 17,9 ms | 49.637 | 4,0 M | 15.860 | 4,3 s | 64 ms |
| 10.000 | 27,7 | 36,1 ms | 48,6 ms | 36,2 ms | 23,9 ms | 96.968 | 7,2 M | 30.854 | 8,2 s | 64 ms |

- A ilha vazia já custa cerca de 11 ms (céu, mar e terreno; medido antes: o mar sozinho, 3,5 ms de GPU). Sobram uns 5 ms para chegar a 60 FPS.
- Cada objeto custa perto de **10 chamadas de desenho**. Em 10.000, a CPU passa 36 ms montando o quadro e a GPU fica esperando por parte dele.
- **Cuidado com estas medições:** o leitor da placa de vídeo mostrava 56 a 94 % de uso logo antes de cada rodada, provavelmente o jogo anterior ainda fechando (depois das rodadas, 0 %). A diferença entre elas é grande o bastante para não depender disso, mas a rodada "antes e depois" final vai repetir tudo com a placa parada.
- O teste usa só formas simples, sem imagens nem modelos importados. Essas partes foram medidas à parte (abaixo); medir uma ilha cheia de modelos é parte da Fase 12.

### 2.2. Uma imagem, na linha principal do jogo (Unity, editor)

| Imagem | Arquivo | Decodificar | Mipmaps | Cópia linear (mapa normal) | Máscara a partir de ORM | Memória |
|---|---:|---:|---:|---:|---:|---:|
| PNG 512 | 404 KB | 12 ms | 0,4 ms | 3 ms | 10 ms | 1,3 MB |
| PNG 1024 | 1,6 MB | 23 ms | 1,3 ms | 5 ms | 17 ms | 5,3 MB |
| PNG 2048 | 6,4 MB | 84 ms | 6 ms | 31 ms | 64 ms | 21 MB |
| JPG 2048 | 2,9 MB | 65 ms | 9 ms | 27 ms | 70 ms | 16 MB |

Uma parede com cor, normal e ORM em 2048 trava o jogo perto de **200 ms**. Dez paredes diferentes chegando juntas são dois segundos de imagem parada. (O WebP já é decodificado fora da linha principal; PNG e JPG não.)

## 3. Como funciona hoje

### 3.1. Do servidor até a tela

| Etapa | Onde | Como |
|---|---|---|
| Entrar | `World/WorldJoin.cs` | pede o bilhete; baixa o terreno e **a lista inteira de objetos** pela API (`GET …/objects`), mais a lista de arquivos da ilha |
| Arquivos perto da chegada | `World/AssetPreloader.cs`, `shared/Loading/AssetPlanner.cs` | até 80 m e 24 MB antes de entrar, 3 downloads em paralelo; o resto depois; tudo guardado em disco pelo hash |
| Criar os objetos | `WorldObjects.Load` → `Upsert` → `Build` | um GameObject por objeto, **todos no mesmo quadro** |
| Mudanças ao vivo | `WorldObjects.ApplyOperation` | criar, mudar, apagar e as poses dos corpos físicos (deslizam entre poses) |
| Corte por distância | `WorldObjects.Cull`, a cada 0,25 s | alcance de 120 m por metro de tamanho (40 a 600 m); desliga os renderizadores; percorre todos os objetos |

### 3.2. Formas, materiais e imagens

- **Malhas das formas** (`MeshFor`): geradas pelo `PrimMesh` compartilhado e guardadas por forma e parâmetros. Bom: 85 malhas para 10.000 objetos. Um cubo tem **6 submalhas** (uma por face), para cada face poder ter cor e imagem próprias.
- **Materiais** (`Resolve`): um por (texto do material + face), num cache que nunca esvazia. Faces iguais do mesmo objeto ainda viram materiais diferentes, porque a chave leva o número da face.
- **Imagens** (`FetchAsync`, `LoadTextureAsync`): uma por arquivo (cache por id, bom), decodificada com `LoadImage` na linha principal, reduzida a no máximo 2048, RGBA32 sem compressão, mipmaps feitos na CPU. Mapas de dados ganham uma cópia linear e o ORM vira máscara, ambos pixel a pixel na linha principal. **Nunca são liberadas.**
- O *mipmap streaming* da Unity está desligado e não serviria do jeito que está: ele só atua em texturas importadas no projeto, não nas criadas em tempo de jogo a partir de bytes.

### 3.3. Modelos importados

- `BuildModel` mostra uma caixa translúcida até o modelo chegar; `LoadModelAsync` baixa, importa com glTFast (`GltfImport`) e coloca o modelo dentro do objeto.
- **Sem compartilhamento:** cada objeto faz o próprio `GltfImport`. Cada leitura do disco (`AssetPreloader.Load` → `TryRead`) lê o arquivo inteiro e calcula o SHA-256 na linha principal; downloads iguais em andamento não são unidos.
- **Níveis de detalhe:** quando a plataforma guardou níveis menores do modelo (feito no envio), o jogo troca por eles pela distância (`WorldObjects.Levels.cs`, até 2 downloads por vez). Sem eles, o jogo faz uma cópia simplificada a 25 % no próprio computador (`MeshSimplifier`), na linha principal, na primeira vez que o modelo fica longe. A troca é instantânea, sem transição.
- Modelos com faces pintadas separadamente não usam a cópia simplificada.

### 3.4. Visibilidade

| Tipo | Hoje |
|---|---|
| Fora da câmera (frustum) | automático da Unity, por renderizador |
| Escondido atrás de paredes (oclusão) | **nenhum**. A oclusão pré-calculada da Unity não serve para conteúdo criado em jogo; a oclusão pela GPU do HDRP depende do *GPU Resident Drawer*, que está desligado (`LifeVerse-HDRP.asset`, `gpuResidentDrawerSettings.mode: 0`) |
| Distância | sim, por objeto, com folga de 10 % para não piscar; configuração "Distância dos objetos" |
| Tamanho na tela | não; a distância de corte cresce com o tamanho, o que se aproxima disso |

O servidor não depende do desenho: a física é do servidor da ilha e, no jogo, a previsão de colisão usa a `ObstacleField` compartilhada, não os renderizadores. Desligar o desenho de um objeto não muda física, scripts nem sincronização.

### 3.5. Avatares

- `PlayerViews` + `AvatarDetailPlanner` (compartilhado) decidem duas vezes por segundo entre **Completo, Reduzido, Simples e Oculto**, por distância (25, 60, 120 m), por estar à frente da câmera e por um orçamento (250 mil triângulos, 10 completos, 24 reduzidos). O próprio avatar é sempre completo.
- A animação de quem está visível roda **todo quadro**, perto ou longe (medido na locomoção: 24 corpos andando custam cerca de 2,4 ms). Não há atualização mais espaçada para os distantes.
- Roupas e corpos próprios importados também passam pelo glTFast, um por pessoa.

### 3.6. Memória e criação de objetos

- Nenhuma reutilização de GameObjects: apagar destrói e criar instancia. Numa ilha estável isso pesa pouco; na entrada e em viagens entre ilhas, pesa.
- Caches estáticos (`MeshCache`, `MaterialCache`, `TextureCache`, `LinearCopies`) **nunca esvaziam**, nem ao trocar de ilha.
- O cache em disco tem limite configurável e é podado na entrada (`AssetPreloader.Prune`).
- Addressables não se aplicam: o conteúdo pesado é dos jogadores e chega pela API em tempo de jogo, não vem empacotado com o jogo.

### 3.7. O que roda na linha principal e trava

| Operação | Custo medido ou estimado |
|---|---|
| Criar todos os objetos ao entrar | 0,9 s (100) a 8,2 s (10.000), em blocos que travam 48 a 80 ms |
| Ler e conferir o hash de um arquivo do disco (a cada uso) | proporcional ao arquivo; um modelo de 20 MB são dezenas de ms |
| Decodificar PNG/JPG e fazer mipmaps | 12 a 84 ms por imagem |
| Cópia linear e máscara ORM | até 70 ms cada |
| Simplificar um modelo para a distância | proporcional aos triângulos, na primeira vez |
| Percorrer todos os objetos a cada 0,25 s (corte) | pequeno até 10.000 (não medido isolado) |

### 3.8. Diagnóstico que já existe

- **F3**: FPS, tempo do quadro e pior quadro (`UI/Minimap.cs`, `PerformanceOverlay`).
- **Teste de desempenho** no jogo montado (`Server/PerformanceBenchmark.cs`, `-lifeverse-benchmark`): FPS, pior 1 %, CPU, GPU, chamadas de desenho, triângulos, memória por quadro. Agora também o tempo de criar os objetos.
- Contadores em `WorldObjects`: objetos, cortados, modelos, texturas aplicadas, objetos com cópia simplificada.

## 4. Gargalos, em ordem de ganho

| # | Gargalo | Efeito | Correção proposta | Fase |
|---|---|---|---|---|
| G1 | Uma chamada por face, materiais únicos por objeto | 97 mil chamadas a 10.000 objetos; CPU 36 ms | Juntar faces iguais num material só; chave de material pelo **valor** (cor, rugosidade, imagem…), não pelo texto; avaliar o *GPU Resident Drawer* (desenho em lote pela GPU) | 4–5 |
| G2 | Modelo importado de novo para cada objeto | memória de vídeo multiplicada; travadas ao entrar | Um modelo por arquivo, compartilhado por todos os objetos que o usam (malhas e materiais), com contagem de uso | 3, 7 |
| G3 | Imagens decodificadas na linha principal, sem compressão, nunca liberadas | travadas de até 200 ms; 16–21 MB por imagem 2048 | Decodificar fora da linha principal; versão pequena primeiro e a grande quando o objeto pede; compressão na GPU (BC7/DXT); liberar o que ninguém usa há tempo, dentro de um teto de memória | 3 |
| G4 | Todos os objetos criados ao entrar | 1 a 8 s de criação, quadros de 50–80 ms | Fila de prioridade: perto e na frente primeiro, com orçamento de milissegundos por quadro | 2, 8 |
| G5 | Animação de todos os avatares a cada quadro | ~0,1 ms por corpo | Atualizar os distantes 30, 15 ou 10 vezes por segundo, mantendo posição e estado pelo relógio | 6 |
| G6 | Sem oclusão | desenha o que está atrás de paredes | Oclusão pela GPU do HDRP (depende de G1/GPU Resident Drawer) | 5 |
| G7 | Leitura + hash do disco a cada uso | travadas proporcionais ao arquivo | Conferir o hash uma vez por sessão; ler fora da linha principal; unir pedidos iguais | 3 |

## 5. O que será reaproveitado (sem segunda versão)

| Já existe | Papel no LIRSS |
|---|---|
| `AssetPreloader` + `AssetPlanner` (disco por hash, perto primeiro) | base do cache de arquivos; ganha prioridade dinâmica e leitura fora da linha principal |
| Níveis guardados no servidor (`WorldObjects.Levels.cs`) e `MeshSimplifier` | são o LOD1–LOD3 dos modelos; ganham transição suave e prioridade |
| `WorldObjects.Cull` e "Distância dos objetos" | viram o gerenciador de visibilidade (com tamanho na tela) |
| `AvatarDetailPlanner` | continua decidindo o detalhe dos avatares; ganha a frequência de animação |
| Orçamento de luzes e reflexos (`WorldObjects.Resources.cs`) | mantido |
| F3 e `PerformanceBenchmark` | viram o painel de diagnóstico e o teste antes e depois |
| `DownloadThrottle` | continua limitando a rede |

## 6. Plano de implementação

Na ordem pedida, cada etapa com testes, medição e registro antes da próxima.

| Etapa | O que | Onde | Risco |
|---|---|---|---|
| 2. Fila de prioridade | `ContentQueue`: nota por distância, tamanho na tela, visibilidade, seleção/edição e se o arquivo já está em disco; categorias P0–P3; vários trabalhos em paralelo com teto; pedidos obsoletos cancelados; orçamento em ms por quadro que se ajusta. Usada para criar objetos, buscar arquivos, importar modelos e decodificar imagens | novo `World/ContentQueue.cs`; `WorldObjects`, `AssetPreloader` | médio: a ordem de criação muda; o editor precisa achar objetos ainda não criados → criação imediata quando pedido |
| 3. Imagens | decodificar fora da linha principal (`Task.Run` + `LoadRawTextureData`), comprimir, versão pequena primeiro (gerada no próprio jogo e guardada no disco), troca pela grande quando a face ocupa tela; contagem de uso e liberação com teto de memória | `WorldObjects` (imagens), novo `World/TextureStore.cs` | médio |
| 4. Malhas e LOD | um modelo por arquivo compartilhado; LOD0–LOD3 pelos níveis do servidor ou pela simplificação; transição com *cross-fade* (sem piscar); objeto selecionado ou em edição sempre no LOD0; impostor só se medir ganho | `WorldObjects`, `WorldObjects.Levels.cs`, novo `World/ModelStore.cs` | médio-alto (pintura por face dos modelos e animações precisam continuar) |
| 5. Visibilidade e lotes | faces iguais num material; materiais por valor; tamanho na tela; testar o *GPU Resident Drawer* e a oclusão da GPU | `WorldObjects`, `LifeVerse-HDRP.asset` | **alto: muda a configuração do HDRP — pede sua aprovação (D1)** |
| 6. Avatares | animação espaçada para os distantes, nenhuma para os ocultos, sem mudar o que a rede manda | `AvatarView`, `PlayerViews`, `AvatarDetailPlanner` | baixo |
| 7. Memória | caches com contagem de uso e liberação por prioridade; limpar tudo ao trocar de ilha; reaproveitar GameObjects | `WorldObjects`, stores | médio |
| 8. Regiões | células de 32 m; a atual e as vizinhas na frente do movimento ganham prioridade; sair de uma célula libera aos poucos o que ninguém usa | `ContentQueue` | médio |
| 9. Desempenho adaptativo | observa tempo de quadro, CPU, GPU, memória; quando sobrecarrega reduz o orçamento por quadro e o detalhe distante; nunca mexe na resolução nem nas escolhas da pessoa | novo `World/AdaptiveBudget.cs` | baixo |
| 11. Diagnóstico | painel de renderização separado do F3 (Desenvolver → Renderização): objetos, visíveis, por LOD, texturas, memória, fila, tempos, os que mais custam | `UI/` | baixo |
| 12. Testes | o teste de desempenho com 100, 1.000, 5.000 e 10.000 objetos, com imagens e modelos importados, câmera girando, corrida, teleporte, edição e câmera livre; antes e depois | `PerformanceBenchmark`, autoteste | — |

**Não muda:** protocolo de rede, API, banco, servidor de ilha, importação, inventário, persistência, física. Tudo é do jogo. Quando a versão sair, publica-se só o jogo.

## 7. Decisões que precisam de você

| # | Decisão | Minha proposta |
|---|---|---|
| D1 | Ligar o *GPU Resident Drawer* do HDRP (desenho em lote pela GPU, base da oclusão) — é uma mudança na configuração do pipeline gráfico | Testar ligado e desligado na Fase 5, medir, e só manter ligado se ganhar sem quebrar nada; você aprova antes de ir para uma versão |
| D2 | Imagens com compressão na GPU (perde um pouco de nitidez, usa 4 a 8 vezes menos memória de vídeo) | Comprimir as de base e emissão; deixar sem compressão as normais, que perdem mais |
| D3 | Teto de memória para imagens por predefinição | Baixo 512 MB, Médio 1 GB, Alto 1,5 GB, Ultra 2 GB (valores iniciais, ajustáveis depois de medir) |
| D4 | Versões pequenas das imagens feitas pelo servidor (ganho maior, pede mudança na API e no armazenamento) | Não agora: o jogo faz a versão pequena e guarda no disco. Rever depois das medições |

## 8. Limitações desta auditoria

- As medições de objetos usam só formas simples; ilha com muitas imagens e modelos foi estimada a partir do custo de uma imagem e do código, não medida numa ilha real.
- O uso da placa de vídeo antes das rodadas estava alto (ver 2.1).
- Não foi medido em outra placa nem com outra pessoa na ilha.
- VRAM por tipo (texturas × malhas) não foi separada: o teste ainda não mede isso (entra no painel da Fase 11).

## 9. Arquivos tocados nesta fase

- `unity/UnityClient/Assets/LifeVerse/Server/PerformanceBenchmark.cs`: o teste de desempenho imprime `event=benchmark_load` (tempo de criar os objetos, pior bloco de 100, memória gerenciada, malhas e materiais).
- `unity/UnityClient/Assets/LifeVerse/Tests/EditMode/LoadingCostTests.cs`: medição do custo de uma imagem (rodada só por nome).
- Este relatório.
