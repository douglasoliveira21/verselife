# Publicar a 0.9.15 (inventário compacto e escolha do ponto da HUD)

Preparado em 9/12/2026. Compilado do commit `484fc90`; fora do commit, só a versão em `ProjectSettings.asset` mudou.

## O que muda em relação à 0.9.14

### Inventário mais compacto
- Botões, abas, campos e linhas ficaram menores, só nessa janela.
- Pastas e itens da árvore têm a mesma altura.
- O campo de busca não empurra mais os botões do alto para fora da janela.

![Inventário compacto](inventario-compacto.png)

### Anexar à HUD
- A escolha do ponto agora é um desenho da tela, com os oito pontos no lugar real.
- Cada ponto mostra quantas HUDs já estão nele.

![Escolher o ponto](hud-escolher-ponto.png)

## 1. API e servidor da ilha

Não há nada a fazer. Continuam a API do `main` e o servidor `unity-server-0.9.14`.

## 2. Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.15\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.15-unity.exe` (enviar no painel) | 100.904.370 | `a1dc4e98b8475a5c4d1988dcdb6f1daebcfc506efb7c1cfb72c24938bff61357` |
| `LifeVerse-unity-windows-0.9.15.zip` (o jogo sem instalador) | 122.767.507 | `da85d20a93aa0051aa79cbfc2ce5c6e6563749635499b9a9b07480b07461f9f1` |

Passos no painel:
1. Abra **Versão do jogo**.
2. Escolha `LifeVerse-Setup-0.9.15-unity.exe`.
3. Marque **Obrigatória** ou **Opcional**.
4. Cole o texto abaixo.
5. Clique em **Enviar e publicar**.

**Obrigatória ou opcional?** Pode ser **opcional**: a 0.9.14 continua funcionando com a API e a ilha de agora. Se preferir todos na mesma versão, marque obrigatória.

### Texto para "o que mudou"
> O inventário ficou mais compacto, com pastas e itens alinhados. Para pôr uma HUD na tela, agora você escolhe o lugar num desenho da tela.

## 3. Conferir no jogo

### Inventário
1. Abra o inventário. As linhas de pasta e de item devem ter a mesma altura.
2. A busca, o botão de atualizar e o ⋮ devem aparecer inteiros no alto.

### Anexar à HUD
1. Clique com o botão direito num item › **Anexar à HUD**.
2. Os oito pontos aparecem no lugar da tela, e os que já têm HUD mostram um número.
3. Clique num ponto: a HUD vai para lá.

## Se algo der errado
Retirar a publicação no painel faz o jogo voltar a oferecer a 0.9.14.

## O que foi verificado
- **EditMode:** 497 aprovados de 499, com 0 falhas.
- **Autoteste do mundo no pacote 0.9.15:** **aprovado, com 484 verificações**, na primeira rodada. O teste rodou em `artifacts\unity-0.9.15\windows`, que tem o mesmo conteúdo do instalador, em 1280×720 com GPU. Ele inclui as verificações novas do inventário e da escolha do ponto.
- **Versão gravada no pacote:** 0.9.15.

## O que não foi verificado
- Testar com mouse de verdade.
- Instalar por cima de uma versão já instalada.
