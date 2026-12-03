# Física universal: Fase 3, objetos compostos (3/12/2026)

## Como as peças ligadas já existiam
Objetos ligados (o "linkset" do jogo) são objetos com o mesmo `GroupId`; a raiz é a que não tem `ParentObjectId`. Cada um guarda a própria pose no mundo. Nada disso chegava à física: cada peça era um corpo à parte (ou fixa).

## O que mudou

| Camada | Arquivo | O quê |
|---|---|---|
| Ilha (núcleo) | `unity/UnityIslandServer/Core/Scripting/IslandScripting.cs` | `PhysicsBodyDefinition` ganhou `GroupId` e `ParentId` (opcionais, o resto do código não muda) |
| Servidor de ilha | `Server/UnityIslandPhysics.cs` | Se a **raiz** do grupo é um corpo, o conjunto vira **um corpo só**: as outras peças viram colisores filhos, com a posição e a rotação de cada uma em relação à raiz. Valem a forma, a escala, o atrito e o quique de cada peça (a geometria importada também); peça fantasma ou gatilho não entra. **A raiz decide** modo, gravidade, arrasto e centro de massa, como no Second Life; a massa é a soma das peças. As poses de todas as peças saem a cada passo (a da raiz mais as filhas calculadas), então o cliente atual as move sem mudar. Ordens de script (impulso, velocidade, gravidade) dadas a uma peça valem para o corpo |
| Regra de segurança | | Se a raiz **não** é um corpo, nada muda: as peças seguem como antes (sem quebrar mundos existentes) |

## Testes

- PhysX real (autoteste, 30 verificações ou mais): um conjunto de duas peças é um corpo só, a raiz e a peça mantêm a posição relativa, uma bola largada em cima da peça filha repousa nela (sem o colisor filho cairia 1 m), e uma ordem dada à peça move o conjunto inteiro. O teste procura um trecho plano da ilha, porque num chão inclinado o conjunto tomba.
- Unity EditMode: 378, 377 aprovados, 0 falhas, 1 ignorado.
- Núcleo da ilha (`LifeVerse.IslandServer.Tests`): 73 aprovados; numa das rodadas houve 1 falha que não se repetiu na seguinte, não investigada.

## Não verificado

- Nenhum cliente real viu um conjunto se mover: o cliente aplica poses por objeto, e isso é suposto, não testado.
- Se alguém mexe numa peça de um conjunto em movimento pelo editor, o corpo é remontado (a assinatura muda); não testado em jogo.
- Peças filhas marcadas como físicas à parte são ignoradas enquanto a raiz for um corpo.
- Juntas (dobradiças, molas) entre peças soltas não existem.
- Sem tela no editor para isso (Fase 6).
