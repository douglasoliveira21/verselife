# Publicar a 0.9.10 (aparência no estilo Second Life e tutorial da primeira entrada)

Preparado em 5/12/2026. O jogo foi compilado a partir do commit `48f02f3`.

## O que muda em relação à 0.9.9
- **Editor "Aparência":** 65 controles nos 10 grupos do Edit Shape do Second Life (corpo, cabeça, olhos, orelhas, nariz, boca, queixo, tronco, braços, pernas). Eles mudam o corpo de verdade, e as roupas acompanham. Tem espelho, desfazer/refazer, restaurar, Salvar e Salvar como.
- **Pele:**
  - cor e brilho;
  - por região (rosto, tronco e braços, pernas), uma imagem e um relevo, do inventário ou do computador (PNG, JPG ou TGA).
- **Itens:** forma e pele viram itens do inventário, que se vestem, editam, copiam e renomeiam.
- **Compatibilidade do corpo:** uma página mostra o que a forma consegue mudar no corpo em uso. Corpos importados com blend shapes conhecidos usam a escultura própria.
- **Como abrir:** botão direito em si mesmo (Editar aparência, forma, pele, compatibilidade), ⋮ › Eu › Aparência…, ou Editar numa forma ou pele do inventário.
- **Tutorial da primeira entrada:** 10 capítulos ilustrados (commit `83db539`, que não estava na 0.9.9).
- **Para os outros:** quando alguém salva a aparência, os outros a redesenham na hora, sem recarregar o corpo.

## 1. API e servidor da ilha
- **API:** já implantada em 5/12/2026, com a migração Phase115. Conferido de fora: a rota das imagens da pele responde 401 sem login, e o contrato público tem `skinSettingsJson`.
- **Servidor da ilha:** nada a fazer. Continua o `unity-server-0.9.8`, que repassa a aparência sem ler os campos novos.

## 2. Publicar o jogo

| Arquivo (em `artifacts\unity-0.9.10\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.10-unity.exe` (enviar no painel) | 100.690.884 | `50cb91e9f02596ceb08356d87baf0f6e16d95076e3dfb9b6638131939da46980` |
| `LifeVerse-unity-windows-0.9.10.zip` (o jogo sem instalador) | 121.946.180 | `7ea4d22e38d7af4c3133adf71309b6d2118f1ba0be82e353433eed5decd1c932` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.10-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

- A 0.9.10 substitui a 0.9.9: se a 0.9.9 ainda não foi publicada, basta publicar a 0.9.10.
- Tornar obrigatória fica a seu critério. Quem está numa versão anterior entra nas mesmas ilhas e vê a forma e a pele dos outros como o jogo antigo sabe mostrar: as proporções e a cor, sem os controles novos nem as imagens da pele.

### Texto para "o que mudou"
> Novo editor de aparência: mude o corpo e o rosto em detalhes, troque a pele com suas próprias imagens e guarde formas e peles no inventário. Clique com o botão direito em você mesmo e escolha "Editar aparência". Quem entra pela primeira vez ganha um tutorial ilustrado.

## 3. Conferir no jogo (de preferência com duas contas)
1. Botão direito em si mesmo → **Editar aparência**. Mudar Barriga, Nariz e Comprimento das pernas: o avatar muda no espelho.
2. **Salvar como…** → "Minha forma". Ela aparece no inventário (partes do corpo).
3. Na página **Pele**, pôr uma imagem no rosto, **Do computador…**, e **Salvar**.
4. Com a segunda conta perto: a forma e a pele aparecem nela sem sair e entrar.
5. Sair e entrar de novo: a aparência continua.
6. Vestir de novo "Minha forma" pelo inventário: a forma volta inteira.
7. **Compatibilidade do corpo:** no homem do LifeVerse diz 65 de 65.

## Se algo der errado
- **O jogo:** retirar a publicação no painel volta a oferecer a versão anterior.
- **A API:** continua aceitando os jogos antigos (os campos novos são opcionais).

## O que foi verificado
- **EditMode:** 461 aprovados de 463, 0 falhas (2 medições manuais puladas).
- **.NET:** 2897 aprovados, 0 falhas. Mais o teste da pele num PostgreSQL 18 real (migração, jsonb e a busca das imagens).
- **Autoteste do mundo:**
  - na build de desenvolvimento: aprovado, 443 verificações;
  - **no pacote 0.9.10** (`artifacts\unity-0.9.10\windows`, o mesmo conteúdo do instalador): **aprovado, 443 verificações**. A versão gravada no pacote é 0.9.10.
- **Fotos na GPU:** da forma em 10 combinações e das páginas do editor ([relatório](RELATORIO.md)).

## O que não foi verificado
- A verificação ao vivo com duas contas (os passos do item 3).
- Um corpo GLB humanoide de terceiros de verdade.
- O instalador rodando sobre uma versão já instalada.

## Publicada (5/12/2026)
Conferido de fora em `/api/v1/client/release?platform=windows`:
- **Versão:** `latest` 0.9.10 e `minimum` 0.9.10, ou seja, atualização obrigatória.
- **Instalador:** SHA-256 `50cb91e9…` e tamanho 100.690.884 bytes, iguais aos do pacote.
- **Texto de "o que mudou":** ficou vazio.
