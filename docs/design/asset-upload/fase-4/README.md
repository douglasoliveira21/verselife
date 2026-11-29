# Fase 4: a janela de modelo e os níveis de detalhe

28/11/2026. Fotos do autoteste do mundo, no editor da Unity com placa de vídeo. A janela substitui a antiga "Importar um modelo 3D" (**Construir → Importar modelo**). Código em `unity/UnityClient/Assets/LifeVerse/UI/Upload/` e `Models/`; posições geradas do [mapa](../../asset-upload-coordinate-map.json) por `unity/tools/sl-build-map/upload_layout.py`.

| Foto | O que mostra |
|---|---|
| [01](01-nivel-de-detalhe-1080.png) | Nível de detalhe, no leiaute de 1920 × 1080 |
| [02](02-fisica.png) | Física, com o casco convexo desenhado |
| [03](03-opcoes-de-envio.png) | Escala, medidas e texturas |
| [04](04-materiais.png) | Painel de materiais |
| [05](05-esqueleto.png) | Esqueleto sobre o modelo e a verificação para o avatar |
| [06](06-pesos-de-pele.png) | Pesos de pele da junta escolhida |
| [07](07-pose-no-avatar.png) | O modelo andando com a animação do jogo |
| [08](08-arestas.png) | Arestas |
| [09](09-preco.png) | Preço recebido: "Enviar" no lugar de "Calcular" |
| [10](10-janela-baixa.png) | Janela diminuída: a prévia encolhe e os botões ficam |
| [11](11-interface-125.png) | Interface ampliada em 25 % |
| [12](12-tela-720.png) | Tela de 1280 × 720 sem escala automática: a janela é desenhada menor |
| [13](13-niveis-na-janela.png) | Um nível com arquivo próprio, que vai junto com o modelo |
| [14](14-mundo-nivel-alto.png) · [15](15-mundo-nivel-medio.png) · [16](16-mundo-nivel-baixo.png) · [17](17-mundo-nivel-minimo.png) | No mundo, o nível que cada distância escolhe, fotografado de perto (modelos de teste com cada vez menos caixas) |

## Funciona

- GLB, glTF com os arquivos ao lado e COLLADA, lidos em execução, com recusa explicada.
- Prévia 3D real: girar, aproximar e deslocar (mouse e teclado), centralizar, restaurar, três iluminações, grade, eixos, texturas, arestas, colisor, esqueleto, pesos de pele, nível mostrado e poses do jogo (o modelo como corpo, ou vestido no corpo do jogo). Tudo é destruído ao fechar.
- Quatro níveis: arquivo por nível ou "usar o de cima", com triângulos, vértices e conferência contra o Alto. Os níveis com arquivo são **enviados, guardados e usados no mundo pela distância** ([formato e limites](../../asset-upload-lod-format.md); API implantada em 28/11/2026, falta o instalador). Normais calculadas de novo por ângulo.
- Materiais: superfícies, imagens com miniatura, formato, dimensões e tamanho; trocar ou tirar uma imagem; enviar sem texturas. O arquivo do computador não é alterado.
- Rigging: juntas, nomes reconhecidos, as mesmas verificações do servidor; com "Incluir pesos de pele", o envio vai para o avatar.
- Preço pedido antes; qualquer mudança pede de novo; o valor cobrado nunca passa do mostrado. Depois de enviar, "Colocar na ilha".

## Apagado, com o motivo na dica

| Controle | Espera |
|---|---|
| Gerar níveis; passo 3 (simplificar) | simplificador: o meshoptimizer não pôde ser montado ([formato e opções](../../asset-upload-lod-format.md)) |
| Passo 2 (dividir em cascos) e afastar cascos | escolha da biblioteca |
| Malha física própria ou de um nível menor | a ilha e o jogo ainda não colidem com malhas; a física própria também não tem onde ser guardada |
| Posições de juntas, travar escala, altura do avatar, juntas trocadas | o LifeVerse não aplica posições de juntas |
| Material do inventário | materiais como itens (fase seguinte) |
| Pesos (impacto, download, física, servidor) | fórmula sua; aparecem como "—" |

## Diferenças para o protótipo aprovado e para o original

- **Níveis menores:** não entram no preço. Numa API sem os níveis, só o Alto é enviado e a janela avisa.
- **Passo 1 da física** lista as colisões que a plataforma tem (malha, caixa, convexa, nenhuma) e diz o que cada uma faz hoje no mundo.
- **Escala:** começa em 1 (medidas do arquivo), ajustada só quando a maior medida sai de 0,1 a 64 m. Antes a janela sugeria 2 m.
- **Colocar na ilha** passou a ser um segundo clique, depois do envio.
- **Pose** (lista na prévia) e botão **Materiais** são extensões na faixa de ferramentas aprovada.

## Verificado

- EditMode 287/287.
- API com PostgreSQL local: 2.647 de 2.648; o que falhou é um teste de carga de scripts (`LuaLoadTests`), que passa rodando sozinho. 11 testes novos dos níveis, um deles sobre a migração real.
- Autoteste do mundo, 391 verificações: leitura dos três formatos e recusas, prévia com pixels desenhados, câmera, modos, materiais, rigging, pose, preço, envio, colocação na ilha, fechamento; em três tamanhos de tela, nenhuma aba com componentes sobrepostos; no mundo, cada distância desenha o seu nível, com menos triângulos, pedido uma vez.
- Verificação ao vivo contra a API local em PostgreSQL, 35 passos (modelo, corpo, roupa, e níveis baixados por um visitante da ilha).
- Modelo de 299.538 triângulos: leitura 0,1 s, normais 0,9 s, casco convexo 0,6 s.

## Não verificado

- Jogo gerado, produção e envio pela internet.
- Mouse e teclado de verdade (os controles de câmera foram chamados pelo teste).
- Arquivos exportados por Blender, SketchUp e outros; modelos grandes na prévia com placa de vídeo (tempo para desenhar as arestas).
- 1366 × 768, 2560 × 1440, 4K e telas ultralargas nesta rodada.
- Capturas do visualizador original para comparar lado a lado.
