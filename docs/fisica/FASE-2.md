# Física universal: Fase 2, estados e propriedades (3/12/2026)

## O que mudou

| Camada | Arquivo | O quê |
|---|---|---|
| Regras | `shared/Building/PhysicsRules.cs` e espelho `backend/Modules/Worlds/ObjectPhysics.cs` | Novo modo `kinematic` (corpo que só vai aonde o construtor ou um script o põe, e empurra os dinâmicos). Novas chaves: `gravity` (bool, padrão ligado), `pushable` (bool, padrão sim), `drag` e `angularDrag` (0 a 100), `com` (centro de massa, 3 números até ±1,5 no espaço normalizado). Nada novo é gravado quando o valor é o padrão, então os objetos antigos ficam idênticos. Os dois lados validam igual (teste compara) |
| Padrão para importados | `PhysicsRules.ForImport` | Modelo importado e solto no mundo nasce **dinâmico**, com massa = 35% do volume da caixa × 600 kg/m³ (limitada a 0,1 a 2000 kg). Fica **estático** se o lado maior passa de 6 m, se pesaria mais de 2000 kg ou se a colisão é "nenhuma". A escolha "malha" (só estática) vira "convexo" quando o corpo é dinâmico. Usado ao colocar logo após o envio e ao soltar do inventário |
| Servidor de ilha | `Server/UnityIslandPhysics.cs` | Aplica `isKinematic`, `useGravity`, arrasto, centro de massa e "não empurrável" (quem anda ignora; kinematic também). Impulso e velocidade de script são recusados num corpo kinematic. Mudar essas propriedades recria o corpo pela assinatura, sem perder o que já funcionava |

## Testes executados

- API: 2828 aprovados, 0 falhas, 54 ignorados (PostgreSQL). Novos: `PhysicsStatesTests` (concordância das regras, ida e volta, padrões, `ForImport`).
- Unity EditMode: 378, 377 aprovados, 0 falhas, 1 ignorado (o do diálogo de arquivos do Windows).
- PhysX real (autoteste, 24 verificações ou mais): o corpo kinematic fica parado e sustenta uma bola; sem gravidade fica no ar; arrasto 30 freia a queda; "não empurrável" ignora quem anda e o comum é empurrado.

## Não feito / não verificado

- **Sem tela no editor ainda:** não há botões para kinematic, gravidade, arrasto, centro de massa nem "pode ser empurrado". Isso é a Fase 6 (seção de física no painel que já existe). Hoje só se chega a eles por script ou JSON.
- **Só vale para o que for colocado daqui em diante.** Objetos já no mundo não mudam de modo.
- **Soltar do inventário** põe o modelo em escala 1 (1 m), como antes; o corpo dinâmico tem o tamanho dessa escala, não o do modelo real.
- O admin de congelar e liberar (Fase 74) e o custo de prims só reconhecem o modo `physical`; o kinematic não entra nessas contas.
- Densidade e gravidade como multiplicador do painel continuam apagadas.
- Nada foi testado com dois clientes nem com o banco real.
