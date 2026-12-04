# Fase 7: servidor, limites, sincronização e testes finais (4/12/2026)

## O que mudou

### Um só lugar para os limites
- `shared/Building/MaterialLimits.cs` (novo). Os mesmos números valem para a API, para a ilha e para o jogo:
  - **Tamanho da aparência:** até 32.768 caracteres (como antes).
  - **Faces com aparência própria:** até **128** (antes eram 32). As 32 bastavam para as formas básicas, mas um modelo importado tem uma face por peça e por parte.
  - **Imagens diferentes por objeto:** até 8 (como antes).
  - `Problem(json)` diz, em português, o que passou do limite. Devolve nada quando cabe.
- **Por que o tamanho não aumentou:** uma edição viaja inteira numa só mensagem da ilha, que tem no máximo 64 KB (`WireLimits.OperationJson`), e a aparência vai escapada dentro dela. Aumentar os 32 KB mudaria o protocolo. Por isso subi o número de faces, não o tamanho. A aparência de 128 faces do teste (cada uma com cor, giro, espelho, repetição, deslocamento e aspereza), inflada até perto de 32 KB, cabe numa mensagem.

### Servidor
- `backend/Modules/Assets/MaterialAssets.cs`: `MaxFaces` e `MaxTexturesPerObject` vêm de `MaterialLimits`. A mensagem de recusa cita o número.
- `backend/Modules/Worlds/BuildEndpoints.cs` e `unity/UnityIslandServer/Core/IslandServer.Build.cs`: o limite de tamanho vem de `MaterialLimits.MaxChars`, em vez do número escrito à mão em dois lugares.
- O resto não mudou:
  - a ilha recusa o que é grande demais antes de perguntar à API;
  - a API checa cada valor, a revisão, a trava e quem pode mexer;
  - só depois disso a ilha repassa a edição a todos.

### Jogo
- `UI/BuildTool/BuildWindow.cs` (`EditMaterial`): antes de enviar, o jogo aplica a mudança numa cópia de cada objeto escolhido. Se alguma cópia passar do limite, a janela diz o motivo e **nada é enviado**. Antes, a ilha recusava, e a pessoa só via um "recusado".
- `UI/BuildEditor.cs`: `ChooseAllFaces()` escolhe todas as faces do objeto (de uma forma básica ou de um modelo).
- `UI/BuildTool/BuildWindow.Texture.cs`: o botão de textura ganhou **"Escolher todas as faces"**. Ele aparece com a ferramenta de face ligada.

## Testes (rodados nesta fase)
- **Ilha** (`tests/LifeVerse.IslandServer.Tests`): **86 de 86** aprovados. Um teste é novo:
  - Ana manda uma aparência de 128 faces com quase 32 KB;
  - Beto recebe exatamente o mesmo texto;
  - a API recebe a edição;
  - uma aparência acima de 32 KB é recusada com `invalid_operation`, e a API nem é chamada.
- **API** (`tests/LifeVerse.Api.Tests`):
  - Resultado: **2.868 aprovados, 54 ignorados e 1 falha**. A falha foi `LuaDebuggerTests.StepInGoesToTheNextLine…`, do depurador de scripts, que não tem relação com esta fase. Rodado de novo, passou (38 de 38 com os testes desta fase). É um teste que depende de tempo.
  - Testes novos ou mudados:
    - **Aparência por face** (`BuildOperationsTests`): 128 faces são salvas exatamente como enviadas, e é isso que volta ao recarregar ou reconectar. Com 129 faces, ou acima de 32 KB, vem `invalid_object`, e o objeto fica como estava (mesma aparência, mesma revisão).
    - **Limites de faces** (`MaterialAssetsTests`): aceita 128 faces e recusa 129.
    - **Os três lados usam os mesmos limites** (`MaterialAssetsTests`), e `Problem` diz o motivo certo.
- **EditMode** (Unity): suíte completa com **434 aprovados, 1 ignorado e 0 falhas**. Um teste é novo em `SurfacePanelTests`:
  - "Escolher todas as faces" pega as 6 faces do cubo;
  - sem nada selecionado, não pega nada;
  - `Problem` acusa faces demais e tamanho demais.

## Não verificado
- A checagem antes de enviar, dentro de `EditMaterial`, não tem teste próprio, porque a janela de construção não é montada nos testes. A regra que ela usa (`MaterialLimits.Problem`) está testada.
- Não há teste com duas pessoas de verdade, em dois computadores. O teste de sincronização usa duas conexões reais com a mesma ilha, dentro do teste.
- **Deploy:** a API e a ilha precisam ser publicadas de novo para que 128 faces sejam aceitas. Até lá, o servidor de produção continua com 32.
