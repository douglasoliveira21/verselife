# Níveis de detalhe: um arquivo por nível (opção B, aprovada)

28/11/2026, Fase 4. **A opção B foi aprovada pelo dono em 28/11/2026 e está implementada no código. Nada foi implantado:** a produção continua guardando só o nível Alto até a API ser reimplantada. A seção "Implementado" diz o que saiu diferente e o que ficou de fora.

## O que existia antes

- Um modelo é um asset com uma versão: um arquivo (`inventory.asset_versions`: hash, chave no armazenamento, tamanho).
- Em jogo, de longe, o cliente cria em memória uma malha mais leve por agrupamento de vértices (`World/MeshSimplifier.cs`, só acima de 3.000 triângulos). Não preserva bem a silhueta nem os pesos de pele.
- O manifesto da ilha lista um arquivo por modelo (`B/Modules/Assets/AssetManifest.cs`).

## Opções

| | A. Tudo dentro de um GLB (`MSFT_lod`) | B. Um arquivo por nível, ligado à versão | C. Não guardar |
|---|---|---|---|
| Banco | nada | uma tabela nova | nada |
| API | validar a extensão | campos extras no envio, nível no download, manifesto | nada |
| Download | sempre os quatro | só o nível que a distância pede | um arquivo |
| Clientes antigos | veriam o Alto (o carregador atual não usa a extensão; **a confirmar com teste**) | não mudam | não mudam |
| Pedido da especificação (§41: baixar sob demanda) | não atende | atende | não atende |
| Níveis feitos pela pessoa | guardados | guardados | perdidos |

**Recomendo B.**

## B em detalhe

### Banco (migração só aditiva)

Tabela `inventory.asset_version_parts`:

| Coluna | Tipo | Observação |
|---|---|---|
| `id` | uuid | chave |
| `asset_version_id` | uuid | versão dona; apagada junto com ela |
| `role` | texto | `lod_medium`, `lod_low`, `lod_lowest` (e `physics`, mais tarde) |
| `content_hash`, `storage_key`, `byte_size` | | como na versão |
| `triangles`, `vertices` | int | medidos pelo servidor |
| `created_at` | timestamptz | |

Única por (`asset_version_id`, `role`). O nível Alto continua sendo o arquivo da própria versão, então nada que existe muda de lugar.

### API

- `POST /api/v1/uploads` (caminho `asset`): arquivos opcionais `lodMedium`, `lodLow`, `lodLowest`. O servidor mede cada um e recusa o envio inteiro se um nível não for um GLB autocontido, usar material que o Alto não tem, tiver outra quantidade de peças ou superfícies, ou tiver mais triângulos que o nível acima (as mesmas regras que a janela já mostra).
- `POST /api/v1/uploads/quotes`: as medidas e os hashes dos níveis entram na cotação.
- `GET /api/v1/assets/{id}/download?level=medium|low|lowest`: mesma permissão do arquivo principal; 404 se não há o nível.
- Manifesto: cada modelo ganha `levels: [{role, hash, size}]`. Quem não conhece o campo ignora.

### Regras que precisam acompanhar

- **Arquivo repetido:** hoje o mesmo Alto da mesma pessoa vira outro item do asset já guardado. Com níveis, o asset só é reaproveitado se o conjunto inteiro for igual; senão os níveis novos se perderiam.
- Os níveis contam no espaço do inventário e acompanham versão, cópia, venda e exclusão.
- Pacotes (`.zip`) continuam levando só o arquivo principal na primeira entrega.

### Cliente

- A janela envia os níveis escolhidos como arquivo; "usar o de cima" não envia nada para aquele nível.
- No mundo, a troca por distância (opção "LOD de objetos") passa a baixar o nível quando precisar dele, com o limite de downloads e o cache atuais. Sem níveis guardados, continua a malha leve feita em jogo.

### Ordem

1. Banco e API, com testes em PostgreSQL local. **Pede a sua autorização para implantar** (a API aplica a migração ao subir).
2. Envio pela janela.
3. Uso no mundo e fotos por distância.

## Gerar níveis automaticamente (outra decisão, ainda bloqueada)

Você aprovou o meshoptimizer (P6). Nesta máquina ele não pode ser montado: não há compilador C++ (nem Visual Studio Build Tools, clang, gcc ou cmake) e o Controle de Aplicativo Inteligente do Windows está ligado, o que pode bloquear uma DLL montada aqui e não assinada. Não contornei a proteção.

| Caminho | O que pede de você | Risco |
|---|---|---|
| Instalar o Visual Studio Build Tools (C++) | instalar o programa | a proteção do Windows ainda pode bloquear a DLL; um plugin por plataforma |
| Simplificador próprio em C# (colapso de arestas por quádricas, preservando costuras, materiais e pesos) | **mudar a decisão P6** | mais trabalho; mais lento que o nativo; a qualidade precisa de testes |
| Binário pronto de terceiros | aprovar a origem e o download | confiar num binário de fora; continua sem assinatura |

Recomendo o simplificador próprio em C#: funciona no cliente e no servidor sem DLL nova. O mesmo bloqueio vale para o teste isolado do CoACD e do V-HACD (física), que também precisa de compilador ou de binários prontos.

## Física: o que descobri e precisa vir antes

Lendo o código para a aba Física:

- Com colisão **Malha exata** (o padrão da importação), o jogo hoje **não colide** com o modelo: as pessoas o atravessam. `shared/Networking/ObstacleField.cs` ignora essa forma e o cliente Unity não cria colisor de malha (o Godot criava).
- Com colisão **Convexa**, a ilha usa a caixa dos limites.

A janela diz isso na própria aba. Guardar uma malha física própria ou cascos só faz sentido depois que a ilha e o jogo colidirem com eles.

## Implementado

- **Banco:** migração `Phase106AssetVersionParts`, só aditiva: tabela `inventory.asset_version_parts` e coluna `inventory.uploads.parts_hash` (vazia nas linhas antigas).
- **API:** como descrito acima. Regras de compatibilidade em `shared/Building/ModelLevels.cs`, usadas pelo servidor e pela janela. Rotas: envio, cotação, capacidades (anunciam `levels`), os dois downloads e o manifesto. A cota do inventário conta os níveis.
- **Janela:** envia os níveis que têm arquivo; um nível que não combina trava o envio; para uma plataforma que não anuncia `levels`, avisa que só o Alto vai.
- **Mundo:** pela distância (limites: a opção "LOD de objetos" e três partes iguais do que sobra), baixa o nível quando precisar, no máximo dois por vez, com cache por hash. Sem níveis guardados, continua a malha leve feita em jogo.
- **Preço:** os níveis menores **não entram no preço** (o proposto). Se quiser cobrar, é uma mudança pequena.
- **Mudança em relação ao proposto:** a cotação leva o hash e o tamanho de cada nível, não as medidas.

Fora desta entrega:

- O arquivo do Alto continua sendo baixado para todo modelo: um objeto distante não começa pelo nível baixo.
- Um nível já baixado fica na memória enquanto o objeto existir.
- Pacotes `.zip` e novas versões publicadas pela janela de versões não levam níveis.
- Um modelo cuja lista a ilha ainda não anunciou usa a malha leve feita em jogo até a próxima releitura (de 15 em 15 segundos).

## Implantação (pede a sua autorização)

1. Commit e push. O deploy da API **aplica a migração sozinho** ao subir.
2. Um jogo antigo continua funcionando com a API nova; um jogo novo com a API antiga envia só o Alto e avisa.
3. Gerar e distribuir o instalador novo, quando quiser.

## Decisões ainda abertas

1. Gerar níveis: simplificador próprio em C#, instalar compilador ou binário pronto?
2. Colisão de modelos: corrigir agora (movimento no cliente e na ilha) ou depois?

Os pesos (download, física, servidor, impacto) continuam em "—": a fórmula é sua, e ainda não a propus.
