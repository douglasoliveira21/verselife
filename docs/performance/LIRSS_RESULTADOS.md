# LIRSS — resultados (fases 2 a 12)

Data: 2026-12-05. Máquina: RTX 2060 Super, 12 núcleos, Windows 11. Jogo montado (Windows, Mono), tela cheia 1920×1080, qualidade **Alto**, a mesma cena da auditoria (`LIRSS_AUDIT.md`): objetos espalhados em 240×240 m e 24 avatares andando, câmera parada.
Antes de cada medição: nenhum outro jogo aberto e a placa de vídeo em 0 % (medido com `nvidia-smi`).

## 1. Antes e depois

### 1.1. Objetos simples

| Objetos | FPS antes | FPS depois | Pior 1 % antes → depois | CPU antes → depois | Chamadas de desenho antes → depois | Materiais antes → depois |
|---|---|---|---|---|---|---|
| 100 | 89,0 | **99,9** | 13,3 → 12,2 ms | 11,2 → 10,0 ms | 2.762 → 2.101 | 1.159 → 772 |
| 1.000 | 71,3 | **92,6** | 22,9 → 13,3 ms | 14,0 → 10,8 ms | 11.089 → 5.599 | 3.859 → 1.671 |
| 5.000 | 44,3 | **73,6** | 32,5 → 24,0 ms | 22,6 → 13,6 ms | 49.637 → 21.164 | 15.860 → 5.671 |
| 10.000 | 27,7 | **53,4** | 48,6 → 26,3 ms | 36,2 → 18,7 ms | 96.968 → 39.933 | 30.854 → 10.669 |

Com o **GPU Resident Drawer** ligado (decisão D1), mesma cena:

| Objetos | FPS sem → com | Pior 1 % sem → com | Chamadas sem → com |
|---|---|---|---|
| 5.000 | 73,6 → **74,5** | 24,0 → **16,2 ms** | 21.164 → 18.012 |
| 10.000 | 53,4 → **59,5** | 26,3 → **22,1 ms** | 39.933 → 34.391 |

Ganhou nos dois casos, então fica ligado (ver 4). O alvo de 60 FPS é atingido até perto de 10.000 objetos simples nesta placa; 10.000 com o ajuste automático no passo 2 dá 59,5.

### 1.2. Com imagens e modelos (24 imagens PNG de 1024 px em um terço dos objetos, 6 modelos importados em um décimo)

Não havia esta medição na auditoria (é nova); fica como referência para as próximas.

| Objetos | FPS | Pior 1 % | Chamadas | Imagens cheias na placa | Memória de texturas |
|---|---|---|---|---|---|
| 1.000 | 90,1 | 15,7 ms | 5.222 | 3 | 345 MB |
| 5.000 | 66,6 | 21,1 ms | 19.993 | 1 | 343 MB |

Só as imagens vistas de perto ficam com o tamanho cheio; as demais ficam na cópia pequena (até 256 px). A câmera da medição está longe da maioria dos objetos, por isso tão poucas cheias.

### 1.3. Entrada na ilha (criar os objetos)

| Objetos | Antes: tempo, quadros travados | Depois: até tudo aparecer | Pior quadro depois | Custo da fila por quadro (pior) |
|---|---|---|---|---|
| 100 | 0,9 s, blocos de 48 ms | 0,9 s | 30 ms | 5,2 ms |
| 1.000 | 1,6 s, blocos de 80 ms | 2,0 s | 34 ms | 7,6 ms |
| 5.000 | 4,3 s, blocos de 64 ms | 8,8 s | 40 ms | 8,0 ms |
| 10.000 | 8,2 s, blocos de 64 ms | 28,1 s (22,2 s com o GPU Resident Drawer) | 81 ms (47 ms com ele) | 14,9 ms |

- Antes, tudo era criado de uma vez e o jogo ficava parado. Agora a lista chega inteira, mas os objetos são criados **aos poucos, os mais perto e na frente primeiro**, alguns milissegundos por quadro. O jogo continua andando e o que está perto aparece primeiro.
- O preço é que uma ilha muito grande demora mais para ficar **completa**: 10.000 objetos levam 28 s, porque o ajuste automático reduz o tempo da fila quando os quadros passam do alvo. O que falta é o que está longe e atrás.
- O **primeiro quadro** da medição custa 760 a 1.150 ms em todas as quantidades, inclusive com 100 objetos (leitura da lista: 3 ms). Ele carrega o trabalho de antes da medição (a troca da qualidade gráfica que a medição faz), não a criação dos objetos; por isso aparece separado (`first_frame_ms`). A causa exata não foi medida isoladamente.

## 2. O que foi feito, por fase

| Fase | O que mudou | Arquivos |
|---|---|---|
| 2. Fila de prioridade | Objetos que chegam com a ilha esperam numa fila; classes P0–P3 por distância, se estão na frente, tamanho na tela, se são clicáveis, custo; reordena quando a câmera anda ou vira; sem duplicados; o que o jogo pede na hora (selecionar, editar, um teste) é criado na hora; tempo por quadro ajustável | `World/ContentPriority.cs`, `World/WorldObjects.Queue.cs`, `WorldObjects.cs` |
| 3. Imagens | Lidas e decodificadas fora da linha principal (PNG/JPG pelo leitor da Unity, WebP pelo nosso), reduzidas, com mipmaps e **comprimidas em BC1/BC3** fora da linha principal (só cores; mapas normais não, D2); cópia pequena sempre, a cheia só quando o objeto aparece grande na tela; a cheia volta para a pequena 15 s depois de não ser mais vista de perto; teto de memória por qualidade (D3: Baixo 512 MB, Médio 1 GB, Alto 1,5 GB, Ultra 2 GB); faces que usam o mesmo arquivo dividem a imagem; sem `Texture2D.LoadImage` no caminho das ilhas | `World/PictureWork.cs`, `World/WorldObjects.Pictures.cs`, `UI/GameApp.cs` |
| 4. Detalhe (LOD) | Faces iguais desenhadas juntas (uma chamada em vez de seis); material pelo **valor** (cor, imagem, rugosidade…) e não pelo texto; modelos com níveis guardados usam LOD1–3 e os outros uma cópia simplificada **compartilhada**; objeto selecionado ou em edição fica sempre com detalhe máximo | `WorldObjects.cs`, `WorldObjects.Models.cs`, `WorldObjects.Levels.cs` |
| 5. Visibilidade | Além da distância: objetos pequenos demais na tela (abaixo de ~2 pixels) não são desenhados, com folga para não piscar. Só desliga o desenho: física, scripts e rede não mudam | `WorldObjects.cs` (`Cull`) |
| 6. Avatares | O esqueleto dos avatares distantes é atualizado a cada 2 quadros, e o dos fora da tela a cada 8, com o tempo acumulado (não perde passo nem dessincroniza); o próprio avatar e os completos nunca são reduzidos | `Avatar/AvatarView.cs`, `Avatar/PlayerViews.cs` |
| 7. Memória | Modelo importado **uma vez por arquivo** e copiado para cada objeto (malhas, materiais e imagens divididos), com contagem de uso; solto 60 s depois que ninguém usa; imagens sem uso soltas; imagens não ficam guardadas no processador | `WorldObjects.Models.cs`, `WorldObjects.Pictures.cs` |
| 8. Regiões | A fila usa a posição **prevista** do jogador (1,5 s à frente pela velocidade) para ordenar; não há grade de células explícita (ver 5) | `UI/GameApp.cs` (`Focus`), `WorldObjects.Queue.cs` |
| 9. Ajuste automático | Mede o tempo do quadro (processador e placa) e, passando de 16,7 ms por 1 s, alivia um passo (fila mais curta, imagens cheias mais tarde, detalhe menor mais cedo, objetos minúsculos fora); volta passo a passo depois de 4 s folgado. Nunca muda resolução nem a qualidade escolhida | `World/AdaptiveBudget.cs` |
| 11. Painel | Desenvolver › Renderização: FPS, passo do ajuste, objetos (desenhados, ocultos, pequenos demais, na fila), fila por classe, níveis de detalhe, imagens (cheias, lendo, memória e teto), modelos compartilhados, avatares por detalhe, memória gráfica, próximos da fila, mais pesados. Só mostra | `UI/RenderStatsWindow.cs`, `UI/GameApp.Menus.cs` |
| 12. Medição | A medição passou a criar os objetos pela fila (como numa entrada real), mede a entrada, e tem a variante com imagens e modelos | `Server/PerformanceBenchmark.cs`, `Server/WorldSyncSelfCheck.cs` |

## 3. Verificação

- **Testes EditMode:** 444, 442 passam, 0 falham, 2 pulados (as medições manuais `LoadingCostTests`, marcadas `Explicit`). Novos: `ContentQueueTests`, `PictureWorkTests`, `LoadingCostTests`.
- **Autoteste do mundo** (jogo montado, janela 1280×720): passou, 440 verificações.
- Defeitos que o autoteste achou nas mudanças e que foram corrigidos:
  1. Faces juntadas mudam o número de partes da malha: a verificação passou a olhar a malha por face (que continua com 6 partes para escolher e pintar faces).
  2. Uma imagem que falhava (ex.: depois de fechar a prévia de uma ilha) era tentada de novo a cada quadro; agora espera 30 s, e cada imagem é lida pelo mundo que a pediu.
  3. Imagens não ficam mais legíveis no processador; a verificação de cor lê pela placa.
  4. Um modelo importado começado por outro cliente que não alcança o arquivo fazia o pedido do primeiro falhar; agora quem pediu tenta com o próprio carregador (o mesmo para imagens).
  5. O objeto recém-criado fica selecionado e, pela regra da fase 4, não troca de detalhe; a verificação de distâncias tira a seleção, e uma verificação nova confere que **selecionado fica no nível 0 mesmo longe**.
  6. O ajuste automático mexia nos níveis durante o autoteste; o autoteste roda com ele desligado e a medição o liga.
  7. Uma lista do servidor falso do autoteste era lida sem trava (corrida); agora é lida por uma cópia sob trava.

## 4. Decisões

- **D1 — GPU Resident Drawer:** medido ligado e desligado (1.1). Ganhou, então ficou **ligado** (`LifeVerse-HDRP.asset`, `gpuResidentDrawerSettings.mode: 1`; `GraphicsSettings.asset`, `m_BrgStripping: 2`, que mantém as variantes de shader de que ele precisa). Conferido com ele ligado: autoteste do mundo passou (440), testes EditMode 442/444 sem falhas, e as 100 fotos do autoteste comparadas com as de antes (diferença média de 0,9 em 255 por pixel; as maiores, até 3, são chuva, partículas e relógio; vistas uma a uma as mais diferentes, nada some nem muda de cor). **O dono aprova antes de publicar uma versão com ele.**
- **D2, D3, D4:** aplicadas como aprovadas (compressão só em cores; tetos por qualidade; sem imagens pequenas feitas pelo servidor).

## 5. Limitações e o que não foi feito

- **Transição suave entre níveis de detalhe** (fade): não feita. A troca usa folga de 10 % para não piscar, mas é instantânea.
- **Oclusão** (não desenhar o que está atrás de paredes): não ligada. Com o GPU Resident Drawer ligado ela passa a ser possível no HDRP (`enableOcclusionCullingInCameras`); precisa ser medida antes.
- **Regiões/células:** não há grade explícita; a prioridade pela posição prevista cobre o "carregar na direção em que se anda", mas não descarrega regiões inteiras.
- **Hash do disco uma vez por sessão (G7):** não feito; a leitura do disco do `AssetPreloader` só passou a não prender a linha principal.
- **Cenários da fase 12 não medidos com números:** girar a câmera rápido, correr, teleportar, câmera livre, entrar e sair de região. O autoteste passa por andar, entrar em ilha, editar objetos e faces, níveis de modelo e teleporte, mas não mede FPS nesses momentos.
- **Entrada de ilhas muito grandes** mais lenta para ficar completa (1.3).
- Medido numa máquina só; Mono, não IL2CPP.
