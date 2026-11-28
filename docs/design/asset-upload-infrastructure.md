# Importação de assets: projeto da infraestrutura (Fase 3)

28/11/2026. **P1 a P6 aprovados pelo dono, implementados e implantados por ele em 28/11/2026** (conferido de fora às 19:50 UTC). A seção 9 diz o que foi feito e o que ficou de fora.

> **Atenção ao deploy:** a API aplica as migrações sozinha ao subir (`backend/Program.cs`, `MigrateAsync`). Implantar uma versão com migração **muda o banco de produção** naquele momento.

## O que foi aprovado

| # | Decisão | Aprovado |
|---|---|---|
| P1 | Banco: uma tabela nova `inventory.uploads` (só acréscimo; nada existente muda) | Sim (alternativa sem migração na seção 3) |
| P2 | Rotas novas de cotação e envio, e a rota atual passando pelo mesmo serviço | Sim |
| P3 | Preços: lidos da configuração, **todos começando em zero** | Sim; os valores você define depois |
| P4 | Limite de frequência de envios por pessoa | 120 por minuto, configurável (hoje não há limite) |
| P5 | Cobrar também nova versão de um asset, pacote `.zip` e arquivos de avatar quando o preço não for zero | Sim, senão há como enviar de graça |
| P6 | Bibliotecas para as próximas fases (nada é instalado agora) | meshoptimizer para os níveis de detalhe (Fase 4); testar CoACD e V-HACD num protótipo isolado antes de escolher |

## 1. Achados que o projeto resolve

1. **Seis caminhos guardam arquivo da pessoa**, e uma taxa só no envio principal seria contornada pelos outros:

| Caminho | Rota | Onde |
|---|---|---|
| Envio principal | `POST /api/v1/assets/upload` | `Modules/Assets/AssetEndpoints.cs` |
| Nova versão | `POST /api/v1/inventory/assets/{id}/versions` | `Modules/Assets/AssetVersioning.cs` |
| Pacote `.zip` | `POST /api/v1/inventory/packs/unpack` | `Modules/Inventory/InventoryPacks.cs` |
| Corpo do avatar | `POST …/avatar/models` | `Modules/Users/AvatarModels.cs` |
| Roupa ou acessório | `POST …/avatar/wearables` | `Modules/Users/AvatarWearables.cs` |
| Animações do avatar | `POST …/avatar/animations` | `Modules/Users/AvatarAnimations.cs` |

2. **O jogo desiste de qualquer pedido em 30 segundos** (`U/World/IslandEntryClient.cs`, tempo limite do `HttpClient`), inclusive o envio de um arquivo de até 100 MB numa conexão lenta. O cliente novo (seção 7) mede o progresso e não tem esse limite.
3. A carteira, o razão com chave de idempotência única e a reserva em duas fases (`Modules/Land/PaymentHolds.cs`) servem, com um ajuste: o destino padrão de uma parte sem recebedor é a caução de terrenos (`land_escrow`); a taxa de envio precisa ir para a conta da plataforma.

## 2. Etapas do envio

| # | Etapa | Quem | Como o progresso é medido |
|--:|---|---|---|
| 1 | Seleção do arquivo | cliente | imediato |
| 2 | Inspeção local (tipo real, tamanho, SHA-256) | cliente | bytes lidos |
| 3 | Validação preliminar | cliente | passa ou recusa com motivo |
| 4 | Pré-visualização | cliente | pronta ou não |
| 5 | Configuração | pessoa | — |
| 6 | Processamento local (empacotar, converter) | cliente | passos concluídos |
| 7 | Cotação | servidor | resposta do pedido |
| 8 | Confirmação | pessoa | — |
| 9 | Envio | cliente | **bytes enviados sobre o total** |
| 10 | Validação no servidor | servidor | estado do registro |
| 11 | Processamento autoritativo (métricas) | servidor | estado |
| 12 | Armazenamento | servidor | estado |
| 13 | Registro dos dados | servidor | estado |
| 14 | Cobrança | servidor | estado |
| 15 | Item no inventário | servidor | estado |
| 16 | Disponível | servidor | estado |

Etapas sem medida mostram só "em andamento" e "feita": nenhuma barra é inventada. Na primeira entrega o servidor faz 10 a 16 dentro do próprio pedido, e o cliente os marca quando a resposta chega; separar em segundo plano fica para quando houver processamento demorado.

Cobrança: reserva antes de armazenar; liquidação **na mesma gravação** que cria o asset e o item. Falha em qualquer ponto devolve a reserva; uma reserva esquecida volta sozinha em 10 minutos (rotina já existente).

## 3. Banco (P1)

Tabela `inventory.uploads`:

| Coluna | Tipo | Para quê |
|---|---|---|
| `id` | uuid | identificador do envio |
| `user_id` | uuid | dono |
| `client_key` | texto (64) | repetição segura; único junto com `user_id` |
| `path` | texto (16) | qual dos seis caminhos |
| `category` | texto (32) | tipo |
| `file_hash`, `file_size`, `file_name` | texto, inteiro, texto | conferência |
| `metrics` | jsonb | medidas calculadas pelo servidor |
| `quoted_price`, `charged_price` | inteiro | cotado e cobrado |
| `hold_id`, `ledger_transaction_id` | uuid, opcionais | ligação com a carteira |
| `asset_id`, `item_id` | uuid, opcionais | resultado |
| `status`, `step`, `error` | texto | estado e motivo |
| `created_at`, `updated_at` | data | histórico |

Índices: (`user_id`, `client_key`) único; (`user_id`, `created_at`).

**Por que a tabela:** dá histórico e auditoria, evita dois itens quando um envio gratuito é repetido, deixa o jogo perguntar o que aconteceu depois de cair a conexão e permite limites por conta.
**Sem migração (alternativa):** cotação assinada e o razão como registro. Funciona para envios pagos; envios gratuitos repetidos criariam um segundo item, não há histórico de falhas e não dá para consultar o estado.

Nada muda em `assets`, `asset_versions` ou `items`: nome, descrição, pasta, categoria `materials` e miniatura já têm onde ficar. Níveis de detalhe (Fase 4) e prioridade de animação (Fase 5) serão propostos nas suas fases.

## 4. Rotas (P2)

| Rota | Faz |
|---|---|
| `GET /api/v1/uploads/capabilities` | Tipos aceitos, limites, tabela de preços e se a pessoa pode enviar (liga e desliga o menu) |
| `POST /api/v1/uploads/quotes` | Recebe categoria, tamanho, SHA-256 e medidas; devolve **identificador, preço, detalhamento, validade, restrições, avisos e autorização** |
| `POST /api/v1/uploads` | Arquivo, `quoteId`, `clientKey`, nome (63), descrição (127), pasta |
| `GET /api/v1/uploads/{id}` e `GET /api/v1/uploads` | Estado de um envio e histórico próprio |

- A cotação é um texto assinado pelo servidor (não ocupa o banco), preso à pessoa, ao SHA-256, ao tamanho e à categoria.
- O servidor **recalcula** as medidas do arquivo recebido. Preço maior que o cotado: recusa com `quote_changed` e a nova cotação; nunca cobra mais do que a pessoa confirmou.
- Repetir o mesmo `clientKey` devolve o resultado do primeiro envio; usar a chave para outro arquivo é `key_reused`.
- **Jogos antigos:** as seis rotas atuais continuam. Passam pelo mesmo serviço; com preço zero nada muda; com preço acima de zero respondem `quote_required`.

## 5. Preços (P3) e limites (P4)

Configuração, no padrão das taxas que já existem (`Economy:Fees:*`), todas valendo 0 até você definir:

| Chave | Preço de |
|---|---|
| `Economy:Uploads:Image` | imagem ou textura de até 1024 × 1024 |
| `Economy:Uploads:ImageLarge` | maior que isso |
| `Economy:Uploads:Sound`, `:Animation` | som, animação |
| `Economy:Uploads:ModelBase`, `:ModelPerThousandTriangles`, `:ModelPerTexture`, `:ModelPerHull` | malha: base + triângulos (todos os níveis) + texturas + cascos |
| `Economy:Uploads:QuoteMinutes` | validade da cotação (proposta: 30) |
| `RateLimits:UploadsPerMinute` | proposta: 120 |

Material é a soma das texturas novas. Isenções e limites por conta ficam para depois de haver valores. Mudar um preço exige reiniciar a API; uma tela de administração pode vir depois.

Os limites de arquivo continuam os de hoje (modelo 100 MB e 300 mil triângulos, imagem 20 MB e 8192 px, som 25 MB), passando a ser lidos da configuração. Os limites históricos do Second Life não são impostos.

## 6. Segurança

- Mesma validação estrutural de hoje, mais: SHA-256 conferido contra a cotação, tamanho do corpo limitado antes de ler, uma cotação não vale para outra pessoa, preço e permissão decididos só no servidor.
- O arquivo é lido uma vez para um temporário em disco, e não inteiro para a memória como hoje.
- Reaproveitamento só de arquivo da própria pessoa (corrigido em 28/11/2026, `Modules/Assets/AssetReuse.cs`).
- Armazenamento sem mudança. Objetos órfãos de envios que falharam depois de gravar continuam como hoje; limpeza é uma proposta futura.

## 7. Cliente: feito nesta fase

- **Tempo limite:** arquivos vão por uma conexão própria, com até 15 minutos; as outras chamadas continuam em 30 segundos (`U/World/IslandEntryClient.cs`). Isso vale para os envios que o jogo já faz.
- **Fluxo:** `U/World/UploadPipeline.cs` (`UploadJob`) percorre as dezesseis etapas com a rota atual: lê o arquivo e calcula o SHA-256, faz as conferências locais (extensão, conteúdo, tamanho), envia medindo os bytes (`U/World/ProgressContent.cs`), diz em que etapa parou e por quê, e permite cancelar. Cancelar depois que o arquivo inteiro saiu avisa que o item pode ter sido criado. As etapas de preço ficam como puladas.
- **Ainda não ligado a nenhuma janela:** as telas do jogo seguem como estavam.
- **Verificado:** seis testes novos contra um servidor local lento (o do tempo limite falha com a conexão antiga); o progresso informado ficou menos de 10 MB à frente do que o servidor recebeu num envio de 20 MB; EditMode 269/269; autoteste do mundo 391; verificação ao vivo contra a API local, 32 passos.
- **Não verificado:** envio real pela internet, o jogo gerado, e a renovação de sessão no meio de um envio.

## 8. Ordem depois da aprovação

1. Serviço único de envio com cotação, cobrança e registro; testes de repetição, estorno, concorrência e as seis rotas, em PostgreSQL local.
2. Migração, conferida num banco local. **Sem implantar.**
3. Cliente: cotação e confirmação ligadas ao fluxo.
4. Janelas aprovadas entram com cada tipo (Fases 4 a 7).

## 9. O que foi implementado (28/11/2026)

**Servidor** (`backend/Modules/Assets/Uploads/`)
- Tabela `inventory.uploads`, migração `Phase105Uploads` (só cria a tabela). Além das colunas da seção 3, há `attempt`, que impede dois pedidos de retomarem o mesmo envio.
- `GET /api/v1/uploads/capabilities`, `POST …/quotes`, `POST /api/v1/uploads`, `GET /api/v1/uploads` e `…/{id}`.
- Cobrança: reserva, gravação do arquivo e pagamento à conta `platform_revenue` na mesma transação que cria o item; qualquer falha devolve a reserva.
- As seis rotas antigas conferem o preço (com preço acima de zero respondem 402 `quote_required`) e registram o histórico. Pela rota nova todas as seis podem ser pagas (campo `path`).
- Limite de 120 envios por minuto por pessoa, o mesmo contador nas sete rotas que recebem arquivo; a cotação usa o limite da busca (240).

**Regras que o projeto não detalhava**
- Malha: cobra-se por **milhar de triângulos começado**; cascos valem 0 até existirem.
- Um arquivo que a pessoa já tem não cria asset novo e **não é cobrado**. Nova versão sempre é cobrada; uma recusada (igual à atual) devolve o dinheiro.
- Quando o preço sobe depois da cotação, o envio é recusado com a nova cotação; quando desce, cobra-se o menor.

**Cliente** (`U/World/UploadPipeline.cs`)
- `UploadJob` pede a cotação, pergunta antes de enviar quando há preço, envia pela rota nova com a mesma chave em cada tentativa e, se o preço mudar, pergunta de novo uma vez. Contra uma API sem cotação (como a produção de hoje) usa a rota antiga.
- Ainda sem janela: nenhuma tela chama esse fluxo.

**Não implementado**
- Limites de tamanho e resolução lidos da configuração (seção 5): continuam fixos no código.
- Leitura do arquivo para um temporário em disco (seção 6): ainda vai para a memória.
- Tela de administração dos preços, isenções e limites por conta; limpeza de arquivos órfãos.
- A carteira mostra a cobrança como "outros": falta o rótulo próprio.
- Contornos conhecidos: o inventário em `GET /api/v1/inventory/items` ignora o parâmetro `assetId` (o jogo filtra do lado dele).

**Verificado:** API com PostgreSQL local, 2.636 de 2.636 (12 testes do serviço e 4 de concorrência no PostgreSQL novos); pela rede com preço de exemplo, cotação, recusa sem saldo, cobrança única, repetição, contas da plataforma e limite por minuto; EditMode 272/272; verificação ao vivo do jogo sobre PostgreSQL, 33 passos; autoteste do mundo 391.

**Não verificado:** produção, a migração sobre um banco com dados de produção, o jogo gerado e envios pela internet.

## 10. Implantação

Feita em 28/11/2026. Os itens 1 e 2 se cumpriram; o 3 continua valendo e o 4 ainda não foi rodado.

1. Commit e push; o deploy **cria a tabela sozinho** ao subir.
2. Os preços ficam zerados enquanto não houver `Economy__Uploads__*` no ambiente: o jogo atual continua funcionando como hoje.
3. **Só defina um preço depois que as janelas novas estiverem no jogo:** o jogo de hoje não sabe confirmar um valor e os envios dele passariam a ser recusados.
4. Rodar `scripts/diagnostics/items-from-shared-uploads.sql` (só leitura).
