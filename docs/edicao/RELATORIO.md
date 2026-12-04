# Relatório técnico final: edição avançada de objetos (4/12/2026)

Ponto de partida: a auditoria (`AUDITORIA.md`). Cada fase tem o seu documento, de `FASE-1.md` a `FASE-7.md`, com imagens do HDRP real e o que ficou sem verificar.

## Funcionalidades implementadas
| Fase | O que a pessoa vê |
|---|---|
| 1 | Contorno ciano em volta do objeto em edição (formas básicas, cada peça de um modelo, cada peça de um conjunto) e caixa de seleção que gira com o objeto, com marcas nos 8 cantos. |
| 2 | O braço direito do avatar sobe e aponta o objeto, com a mão em gesto de apontar, e um feixe de pontinhos vai da mão até o objeto. Os outros veem o mesmo braço e o mesmo feixe em quem está editando. |
| 3 | Manipuladores 3D: setas para mover, três anéis para girar e quadradinhos nas faces e cantos para esticar (dos dois lados, de um lado só ou na mesma proporção). Funcionam com vários objetos. |
| 4 | Modelos importados viram faces: cada peça (malha com o seu material) e cada parte solta dela pode ser escolhida com um clique e pintada sozinha, sem mexer no arquivo. |
| 5 | Painel de textura completo: várias faces com Shift; repetir, deslocar, girar e espelhar por face; PBR por face; copiar e colar cor e textura; "Restaurar original". |
| 6 | Envio de modelos `.obj`, com o `.mtl` e as imagens, convertidos para `.glb` no computador da pessoa. |
| 7 | Limites iguais no jogo, na ilha e na API (128 faces com aparência própria, antes 32); aviso antes de enviar algo grande demais; "Escolher todas as faces"; testes de sincronização e de persistência. |

## Os 17 testes pedidos
Todos foram rodados no fim da Fase 7: EditMode 434/435 (1 ignorado, de outro sistema), ilha 86/86 e API 2.868 aprovados. A API teve 1 falha num teste do depurador de scripts, que não tem relação com a edição e passou quando rodado de novo.

| # | Teste pedido | Onde está |
|---|---|---|
| 1 | Selecionar primitivo | `SelectionOutlineTests.APrimitiveGetsARimThatLeavesItsOwnMeshAndMaterialAlone`, `EditHandlesTests.EachModeShowsItsOwnHandles` |
| 2 | Selecionar objeto importado | `SelectionOutlineTests.EveryPieceOfAModelOrALinksetIsOutlined`, `ModelFacesTests.AClickChoosesTheLegUnderTheCursorAndOnlyItLightsUp` |
| 3 | Ativar e desativar o modo de edição | `SelectionOutlineTests.APrimitiveGetsARim…` (o contorno some ao sair), `EditPointingTests.TheArmComesUpToTheObjectWithTheStreamAndGoesBackDown` |
| 4 | Animação do braço | `EditPointingTests.TheArmComesUp…`, `PointingLeavesTheLegsToTheirWalk`, `TheIslandsLeaseSaysWhichBodyPointsAndAtWhat` |
| 5 | Efeito de partículas | `EditPointingTests.TheParticlesSettingThinsOrTurnsOffTheStream`, `AHiddenBodyShowsNoStream` |
| 6 | Mover, girar e redimensionar | `EditHandlesTests` (9 testes: anéis, faces, cantos, vários objetos, setas) |
| 7 | Selecionar uma face | `ModelFacesTests.AClickChoosesTheLeg…`, `SurfacePanelTests.ShiftChoosesSeveralFacesAndTheyLightUpTogether` |
| 8 | Trocar a textura de uma face só | `ModelFacesTests.OneLegIsPaintedAloneAndTheFileIsLeftAsItWas`, `SurfacePanelTests.AChangeGoesToEveryChosenFaceAndOnlyToThem` |
| 9 | Trocar várias faces | `SurfacePanelTests.AChangeGoesToEveryChosenFace…`, `CopyKeepsTheLookOfTheFaceAndPasteMakesAnotherTheSame` |
| 10 | Trocar todas as faces | `SurfacePanelTests.EveryFaceCanBeChosenAtOnceAndALookBeyondTheLimitsIsCaughtBeforeSending`; sem face escolhida, a mudança vale para o objeto inteiro (`ModelFacesTests.TheWholeObjectAPartAndAnIslandLayer…`) |
| 11 | Mudar UV e repetição | `SurfacePanelTests.APictureIsMirroredAndTurnedOnOneFaceOfAPrimitive`, `ModelFacesTests.OneLegTurnsItsPictureAndAnotherMirrorsItWithoutTouchingTheFile` |
| 12 | Mudar propriedades do material | `ModelFacesTests.TheWholeObjectAPartAndAnIslandLayer…` (aspereza, metal, cor), `MaterialAssetsTests` (faixas de valores) |
| 13 | Salvar e recarregar | API: `BuildOperationsTests.APerFaceLookIsSavedAsSentReadBackWholeAndOneBeyondTheLimitsChangesNothing` |
| 14 | Persistência ao reconectar | O mesmo teste da API (o que volta é exatamente o que foi salvo), mais `ModelFacesTests.APaintedModelLoadsPaintedForSomeoneArrivingLater` |
| 15 | Sincronizar entre dois clientes | Ilha: `APerFaceLookReachesTheOtherPlayerWholeAndAnOversizedOneNeverLeavesTheIsland`; braço dos outros: `EditPointingTests.TheIslandsLeaseSays…` |
| 16 | Permissões de edição | API: `OnlyTheOwnerAnAdminOrTheParcelOwnerCanChangeAnObject`; ilha: `EditLocksKeepOthersOut…`; jogo: `EditHandlesTests.ArrowsStillMoveAndAnObjectSomeoneElseEditsCannotBeGrabbed` |
| 17 | O objeto original não é corrompido | `SelectionOutlineTests.APrimitiveGetsARim…` (malha e materiais intactos); `ModelFacesTests.OneLegIsPainted…AndTheFileIsLeftAsItWas` e `OneLegTurns…WithoutTouchingTheFile`; `SurfacePanelTests.RestoreOriginalTakesOffTheLookAndKeepsTheRest`; na API, uma edição recusada não muda nada |

Os testes do jogo usam as mesmas funções que o mouse e os botões chamam. A sincronização usa duas conexões reais com a ilha, dentro do teste. **Nenhum teste foi feito com duas pessoas de verdade.**

## Arquivos criados
- **Documentos:** `docs/edicao/` (auditoria, `FASE-1` a `FASE-7`, este relatório e 8 imagens).
- **Compartilhado:** `shared/Building/MaterialLimits.cs`.
- **Jogo:**
  - `Avatar/EditBeam.cs` e `Avatar/SkeletalBody.Aim.cs`;
  - `UI/BuildEditor.Handles.cs`;
  - `World/WorldObjects.Outline.cs` e `World/WorldObjects.ModelFaces.cs`;
  - `Models/ObjConverter.cs` e `Models/ObjUploadPackager.cs`.
- **Testes:** `Tests/EditMode/` `SelectionOutlineTests`, `EditPointingTests`, `EditHandlesTests`, `ModelFacesTests`, `SurfacePanelTests` e `ObjImportTests`.

## Arquivos modificados
- **API:**
  - `backend/Modules/Assets/MaterialAssets.cs`: números de face de modelo e limites compartilhados;
  - `backend/Modules/Worlds/BuildEndpoints.cs`: limite de tamanho.
- **Ilha:** `unity/UnityIslandServer/Core/IslandServer.Build.cs` (`peerId` nas travas e limite de tamanho).
- **Jogo:**
  - `Avatar/AvatarView.cs`, `Avatar/PlayerViews.cs`, `Avatar/SkeletalBody.cs`;
  - `UI/BuildEditor.cs`, `UI/GameApp.cs`, `UI/FilePicker.cs`, `UI/Upload/ModelUploadWindow.Model.cs`;
  - `UI/BuildTool/BuildWindow.cs`, `BuildWindow.Texture.cs`, `BuildWindow.Top.cs`;
  - `World/WorldObjects.cs`.
- **Testes:** `tests/LifeVerse.Api.Tests/MaterialAssetsTests.cs` e `BuildOperationsTests.cs`, `tests/LifeVerse.IslandServer.Tests/IslandServerTests.cs`.

## Sistemas reaproveitados
Nenhum sistema paralelo foi criado.
- **Edição e envio:** a mesma edição "update", com revisão, trava de edição, desfazer e arrasto ao vivo.
- **Validação:** a mesma da API (`MaterialAssets.ValidateSettings`, `BuildEndpoints.Validate`) e da ilha (`ValidBuildCommand`).
- **Corpo do avatar:** o IK de dois ossos das pernas (`TwoBoneIk`) e a forma de mão `Point`, que já existia.
- **Efeitos:** o material de efeitos (`EffectMaterial`, HDRP Unlit) e a opção de partículas (`LandingDust.Quality`). Nenhum shader novo.
- **Aparência:** o formato `materialJson.faces[]` das formas básicas, estendido para os modelos (`1000 × (peça + 1) + parte`).
- **Envio de modelos:** o caminho do `.dae` (`DaeUploadPackager.FindTexture` e `ReadTexture`), que termina no mesmo `.glb`.
- **Interface:** a janela de construção, em UI Toolkit, e os campos que estavam desativados na folha.

## Problemas encontrados (e corrigidos)
- **Imagem da Fase 4:** o modelo saiu minúsculo, porque é normalizado para cerca de 1 m. A câmera passou a enquadrar pela caixa da malha.
- **Teste da Fase 5:** a contagem de triângulos de várias faces estava errada. O teste passou a contar pelas partes da malha.
- **OBJ de teste:** os cantos estavam em ordem invertida, e o tampo sumia. Os dados foram corrigidos, e o teste agora confere a ordem.
- **OBJ sem normais:** a primeira versão separava um quadrado em dois. As normais planas agora juntam os cantos pelo lado plano, não pelo triângulo.
- **Limite de tamanho:** a aparência não pode passar de 32 KB sem mudar o protocolo (a mensagem tem até 64 KB). O que subiu foi o número de faces.
- **Teste instável fora desta área:** `LuaDebuggerTests.StepInGoesToTheNextLine…` falhou uma vez e passou quando rodado de novo.
- **Achados pelo autoteste do mundo no pacote 0.9.5** (corrigidos em `d9c6c43`, com teste de EditMode novo para cada um; EditMode passou a 436 aprovados e 1 ignorado):
  - **Caixa da seleção:** a caixa de um objeto selecionado incluía o contorno da Fase 1, então "Alinhar" e os tamanhos erravam pela largura da borda. A caixa agora ignora o contorno, o destaque de face e as linhas de colisão.
  - **Mídia:** a checagem de limite da Fase 7 rodava a mudança duas vezes, e aplicar mídia num objeto dava erro. A checagem agora usa uma cópia descartável.
- **Autoteste do mundo desatualizado:** ele não era rodado havia algumas versões e tinha expectativas antigas de outros projetos:
  - a física dos modelos importados e o menu radial em páginas: atualizados;
  - o inventário (abre na árvore) e a conversa privada (janela própria): atualizados.
  - No caminho apareceu um defeito do menu ⋮: o atalho espremia "Silenciar o som" para fora da caixa. Corrigido em `d1a2835`.
  - Resultado: o autoteste do mundo no pacote 0.9.5 passou inteiro, com 439 verificações.

## Pendente
- **Publicar a 0.9.5:** passo a passo em [PUBLICAR-0.9.5.md](PUBLICAR-0.9.5.md).
- **Deploy da API e da ilha.** Sem isso, a produção não tem:
  - o braço dos outros (`peerId`, Fase 2);
  - os números de face de modelo (Fase 4);
  - as 128 faces (Fase 7).
- **Teste com duas pessoas de verdade,** feito por você, em dois computadores.
- **FBX:** fica de fora. É um formato fechado, e esta máquina não tem compilador C++ para a biblioteca da Autodesk. O caminho é exportar `.glb` ou `.obj`.
- **Modelos com esqueleto** (roupas, modelos animados): ainda sem contorno e sem divisão em partes.
- **Ainda desativados na folha de textura:** "Repetições por metro", "Alinhar faces planas" e "Alinhar".
- **Materiais PBR como item do inventário:** dependem de mudança na API.

## Limitações técnicas
- **Tamanho da aparência:** no máximo 32 KB e 128 faces com aparência própria por objeto.
- **Distância:** os níveis de detalhe (LOD) mostram a aparência original. Por isso, um modelo com partes pintadas usa sempre a versão completa.
- **Peças muito grandes:** acima de 400 mil vértices ficam sem contorno (só a caixa). Uma peça com mais de 64 partes soltas fica sendo uma parte só.
- **Imagem girada:** o giro é feito nas coordenadas da imagem da malha, porque o HDRP não gira imagens. A mídia da internet não gira.
- **Feixe:** em chão claro, os pontos aparecem fracos, porque são aditivos como os outros efeitos.
- **Testes:**
  - nada foi usado dentro do jogo com o mouse de verdade;
  - a janela de construção inteira não é montada nos testes, então as regras dela foram separadas em funções puras e testadas;
  - o OBJ foi testado com um arquivo escrito à mão, não com um exportado pelo Blender, pelo Maya ou pelo 3ds Max.
