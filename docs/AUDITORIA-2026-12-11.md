# Auditoria geral do jogo (11/12/2026)

Esta auditoria responde a uma pergunta: o que está faltando terminar, o que está incompleto e o que não funciona.

Ela junta:
- o que foi rodado hoje: testes automáticos, a produção vista de fora e os logs no Easypanel, só lidos;
- as listas de pendências do projeto: `docs/unity-migration/FALTA_FAZER.md` e os relatórios de cada sistema;
- uma busca no código.

**Limite:** ninguém jogou com mouse e teclado nesta auditoria. O que depende de mão humana está marcado como "nunca testado de verdade".

---

## 1. O que foi conferido hoje

### Testes automáticos

| Suíte | Resultado |
|---|---|
| API | 3021 aprovados, 0 falhas, 68 pulados (os de PostgreSQL, sem `LIFEVERSE_TEST_PG`) |
| Financial Core | 4 aprovados, 15 pulados (precisam de PostgreSQL) |
| Servidor de ilha | 104 de 105. A que falhou foi `SixtyFourPlayersPlayThroughABadNetwork` (120–180 ms, 10% de perda). Rodada de novo sozinha, passou. É a instabilidade já conhecida |
| Protocolo (Wire) | 33 aprovados |
| Unity EditMode | 525 aprovados, 0 falhas, 2 pulados (os de sempre) |
| Autoteste do mundo | 508 verificações aprovadas no pacote 0.9.21, rodado hoje mais cedo. O cliente não mudou desde então |

### Produção

- **API:** `/health` responde `Healthy`.
- **Versão do jogo:** a 0.9.21 está publicada **como obrigatória** (mínima 0.9.21), e o sha confere com o pacote.
- **Ilhas:** a "LifeVerse Plaza" ligou, rodou e desligou sozinha por inatividade (`idle_shutdown`, porta 7800 liberada). Os `502` de batimento e de scripts no log são do momento em que a API reiniciava no deploy.
- **API e Core:** o log da API está limpo, fora o problema do item 2.1.

### Código

- Nenhum `TODO`, `FIXME` ou `NotImplementedException` no código do jogo, da API, do Core e da ilha.
- O que não existe aparece na tela desligado e com o motivo, por regra do projeto.

---

## 2. Não está funcionando agora

### 2.1 Compra de VerseCoin: os avisos de pagamento do Mercado Pago são todos recusados (achado hoje)

- **No log:** muitas linhas `event=payment_webhook_unsigned provider=mercadopago has_signature=True`. O Mercado Pago está avisando, mas a assinatura não bate, então **nenhuma moeda é entregue**.
- **Causas possíveis:**
  1. a `WebhookSecret` do Easypanel não é a assinatura secreta mostrada no painel do Mercado Pago (mesma aplicação, mesmo modo: teste ou produção);
  2. o ID da order tem letras (`ORD...`). Parte da documentação do Mercado Pago pede o ID em minúsculas na conta da assinatura, e os SDKs oficiais usam o ID como chegou.
- **Feito hoje, sem commit:**
  - o código aceita os dois jeitos do ID;
  - o log passa a dizer o motivo sem mostrar o segredo: `note=signature_mismatch id_from=query request_id=yes secret=set`, ou `note=signature=exact|lowercase_id` quando bate;
  - teste novo; os 33 testes de pagamento passam.
- **Falta (dono):**
  - conferir a assinatura secreta;
  - commit, push e deploy da API;
  - pagar de novo com a conta de teste.

### 2.2 Colisão de modelos importados

- Com "Malha exata" (o padrão) as pessoas **atravessam** o modelo. Com "Convexa" a ilha usa uma caixa.
- A dica em Configurações ainda promete "entrar em casas" (`shared/Networking/ObstacleField.cs`). Ligado ao projeto de física universal (item 3.2).

### 2.3 Outros defeitos conhecidos

- **"Esqueci a senha":** não existe recuperação por e-mail, nem no jogo nem no servidor.
- **Animação própria nos corpos `human_a` e `human_b`:** nenhum arquivo toca. Só funciona em corpos com esqueleto.
- **Sentar no chão**, visto de fora: o personagem fica flutuando cerca de meio metro.
- **Aterrissar e levantar:** andar logo depois corta a animação.
- **Scripts:** `avatar.playAnimation` só aceita `wave` e `dance`, com a pessoa parada.
- **CI do GitHub:** o `ci.yml` falha em `dotnet build LifeVerse.slnx` porque não monta os plugins antes. Os testes da API não rodam lá.
- **Instalador e `.exe` sem assinatura:** o Controle Inteligente de Aplicativos do Windows pode bloquear o jogo no computador dos jogadores. Isso já aconteceu na máquina de desenvolvimento.
- **Log:** um aviso do EF, "Skip/Take sem OrderBy", numa consulta da API. Pode devolver páginas em ordem instável. A consulta não foi identificada, porque o log corta a linha.

---

## 3. Incompleto (começado, falta parte)

### 3.1 Economia e Mercado Pago

- Reembolso **parcial** (hoje só o total ou o estorno).
- Conferência diária dos pedidos com o Mercado Pago, para pegar avisos perdidos.
- Chave `FinancialCore__Paths__Coins=core` ainda desligada. Ligar depois do primeiro pagamento que der certo.

### 3.2 Física universal para objetos importados (`docs/fisica`)

Auditoria feita, 8 fases planejadas, **decisões do dono pendentes**. Isso inclui a colisão do item 2.2 e a biblioteca de cascos (CoACD ou V-HACD).

### 3.3 Envio de arquivos e modelos

- **Ainda não feito:**
  - limites de arquivo configuráveis;
  - miniaturas preenchidas;
  - limpeza de arquivos órfãos;
  - limite de frequência de envio.
- **Esperando decisão:**
  - simplificador para gerar níveis de detalhe (meshoptimizer não pôde ser montado: falta compilador C++ e o Controle Inteligente de Aplicativos está ligado);
  - fórmula dos pesos e posições de juntas.
- **Outros pontos:**
  - roupas, corpo e animações aceitam só `.glb`;
  - um modelo recém-colocado fica parado até alguém ligar a animação;
  - `GET /api/v1/inventory/items` ignora `assetId`.

### 3.4 Construção como no Second Life

O projeto de edição de 4/12/2026 fez anéis, alças, faces e várias faces. Do plano original ainda falta:
- objetos flexíveis;
- materiais PBR como itens do inventário;
- desenhar os donos no chão;
- mostrar o último dono na janela (a API já envia);
- "Importar modelo" e "Do inventário" ainda aparecem à frente da pessoa, e não onde se clica;
- **pede autorização** (banco, API ou protocolo): formas novas (tetraedro, semicilindro, semicone), formato do oco, gravidade e densidade por objeto, aplicar terreno a uma área.

### 3.5 Sistema social

- Fases 2, 3, 4, 5 e 8 feitas.
- **Voz** (chamadas e salas, fases 6 e 7): **adiada pelo dono**. A voz de hoje é só por proximidade, dentro da ilha.
- **Fase 9** (perfis, avatares, menus) e **fase 10** (testes e segurança): não feitas.

### 3.6 Interface e opções

- **Opções desligadas:** cerca de 20 opções do catálogo de Configurações aparecem desligadas, com o motivo:
  - precisam de serviço novo: tradução, relatório de erro, idioma, formato de data;
  - precisam de decisão: som dos avisos, pré-carregar ilhas favoritas, leitor de tela;
  - não fazem sentido hoje: as demais.
- **Editor visual de HUD** (montar e guardar uma HUD por janela): não feito. A API tem `/api/v1/huds`, e o cliente não usa.
- **Guarda-roupa do homem padrão:** faltam os arquivos das peças, que estão com o dono.
- **Convites de teleporte:** a opção `world.teleport_invites` não controla nada. Falta decidir o que ela faz.
- **Janelas:**
  - não dá para "destacar" abas;
  - há uma barra de ferramentas só;
  - a organização por dentro de várias janelas ainda é a antiga;
  - cerca de 90 ícones ainda não estão no estilo Varanda.
- **Inventário:** arrastar da Biblioteca para uma pasta não funciona (use «Copiar» ou duplo clique).

### 3.7 Mundo e animação

- **Chuva:** não chove dentro de casas, e os objetos não ficam molhados.
- **Primeira pessoa:** nadando ou voando, os braços quase não aparecem. Faltam animações próprias.
- **Animações que faltam:**
  - corrida de costas e passos laterais;
  - giros no lugar;
  - agachado de costas;
  - voo próprio.
- **Som:** sem som de vento no voo rápido e sem respingo na água.
- **Passageiros de veículo:** não feito no sistema de assentos.

### 3.8 Distribuição

- IL2CPP nunca verificado (falta o Visual Studio C++).
- O launcher (`launcher/`) não foi adaptado ao formato do build Unity.
- Não há especificação mínima de hardware publicada.
- **Painel web:**
  - sem cadastro e sem "esqueci a senha";
  - o administrador usa o código fixo do servidor, e não um autenticador por pessoa.

---

## 4. Feito, mas nunca testado de verdade (pede uma pessoa jogando)

- **Financial Core em produção.** Todos ligados, com o log `in_sync`, mas sem teste no jogo:
  - pagamento por script;
  - compra no mercado;
  - aluguel de terreno;
  - cofre do grupo;
  - saldo da carteira.
- **Compra de VerseCoin de ponta a ponta:** depende do item 2.1.
- **Sentar e HUDs de objeto** numa sessão real com mouse, incluindo o caminho "Pegar → Anexar à HUD".
- **Aparência (forma e pele):** troca vista por duas contas na mesma ilha.
- **Voz com microfone real.** Os testes usam som sintético.
- **Na produção:**
  - duas ilhas ao mesmo tempo (portas 7801 e 7802);
  - horas seguidas de uso (memória);
  - renovação do token de 15 minutos numa sessão longa.
- **Atualização automática** vinda da produção, de uma versão para a seguinte.
- **Modelos reais** exportados do Blender e do SketchUp. Os testes usam modelos pequenos feitos para eles.
- **Telas grandes** (1440p, 4K, 32:9) no jogo instalado.
- **FPS medido** com os outros programas fechados.

---

## 5. Segurança e operação (dono)

- **Senhas e segredos:**
  - trocar a senha do banco financeiro;
  - trocar os segredos colados no chat durante implantações antigas.
- **Arquivo local:** `docs/financeiro/sql/fase5-core-banco.sql` tem uma senha real, não pode ir para o git. Para descartar a alteração local: `git checkout -- docs/financeiro/sql/fase5-core-banco.sql`.
- **Cópias de segurança:** guardar fora desta máquina os `.pfx` e as chaves do Core.
- **Licenças:** confirmar a licença comercial da Unity e a origem e o direito de distribuição do corpo `lifeverse_man` e das animações.
- **Ferramenta de diagnóstico:** rodar no banco de produção `scripts/diagnostics/items-from-shared-uploads.sql`, que só lê.

---

## 6. Ordem sugerida

1. **Item 2.1**: conferir a assinatura secreta e implantar a correção. Sem isso, ninguém compra moedas.
2. **Item 4**: uma sessão de testes ao vivo das funções do Financial Core, com uma lista curta de passos.
3. **Itens 2.2 e 3.2**: decidir a física dos modelos importados. É o defeito mais visível para quem constrói.
4. **Item 2.3**: assinar o instalador e corrigir o CI.
5. O resto conforme a prioridade do produto.
