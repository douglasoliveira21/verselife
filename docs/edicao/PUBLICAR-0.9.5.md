# Publicar a 0.9.5 (edição avançada de objetos)

Preparado em 4/12/2026. A 0.9.5 traz tudo da 0.9.4 e mais a edição de objetos como no Second Life (detalhes em [RELATORIO.md](RELATORIO.md)):
- contorno e caixa de seleção;
- braço apontando, com o feixe de partículas;
- anéis e alças para girar e esticar;
- faces de modelos importados;
- painel de textura completo;
- envio de `.obj`.

**Publique a 0.9.5 no lugar da 0.9.4.**

O jogo foi compilado com o código do commit `d1a2835`. O `release.json` mostra `6227157`, porque o script grava o commit em que a compilação começou, e as últimas correções ainda não estavam commitadas nesse momento. O conteúdo é o mesmo.

## 1. Implantar a API
Easypanel → app da API → **Implantar** a partir do `main` (`d1a2835` ou mais novo). Depois, conferir que a API respondeu `Healthy`. Não há migração de banco.

O que muda:
- a API passa a aceitar os números de face de modelos importados;
- o limite sobe de 32 para 128 faces com aparência própria.

Sem a API nova, pintar uma parte de modelo importado é recusado. O resto funciona.

## 2. Atualizar o servidor da ilha
O pacote novo traz:
- o `peerId` nos avisos de edição, para os outros verem o braço de quem edita;
- o mesmo limite de tamanho, vindo de `MaterialLimits`.

O protocolo não mudou, então a 0.9.4 continua entrando nas ilhas.

| Arquivo (em `artifacts\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerseServer-linux-0.9.5.tar.gz` | 63.730.293 | `ed774e2e37f6a7d622c641492fc678e7742f1465934ee312e36d556d3b5d01b3` |

1. No GitHub, crie uma release **pré-lançamento** com a tag `unity-server-0.9.5` e anexe o arquivo. Assim ela não vira a "latest" ([DEPLOY_UNITY_ISLANDS.md](../unity-migration/DEPLOY_UNITY_ISLANDS.md), seção 2).
2. No serviço das ilhas no Easypanel, troque os argumentos de build:
   - `SERVER_URL`: `https://github.com/douglasoliveira21/verselife/releases/download/unity-server-0.9.5/LifeVerseServer-linux-0.9.5.tar.gz`
   - `SERVER_SHA256`: `ed774e2e37f6a7d622c641492fc678e7742f1465934ee312e36d556d3b5d01b3`
3. **Implantar.** Anote antes os valores antigos: eles são o caminho de volta.

## 3. Publicar o jogo
| Arquivo (em `artifacts\unity-0.9.5\`) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.5-unity.exe` (enviar no painel) | 99.828.992 | `b57059c12cbf37cff5f41ef176ef8ce90b3b36a216ddf9ada428215355e8a0c6` |
| `LifeVerse-unity-windows-0.9.5.zip` (o jogo sem instalador) | 120.504.348 | `76d624f10d1047c4efd12a4b5cccf99bb8bae67f22d057b531bc65c35cc509ab` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.5-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

### Texto para "o que mudou"
> Editar objetos ficou como no Second Life: o objeto em edição ganha contorno, o seu avatar aponta para ele com um feixe de luz, e anéis e alças giram e esticam direto no mundo. Modelos importados podem ser pintados parte por parte, com várias faces de uma vez, a imagem girada ou espelhada por face, e copiar e colar a aparência. Também dá para enviar modelos .obj.

## 4. Conferir no jogo
- Selecionar um objeto: aparecem o contorno e o braço apontando.
- Girar pelos anéis e esticar pelas alças.
- Num modelo importado, escolher uma parte com a ferramenta de face e pintá-la.
- Com duas pessoas: a outra vê o braço de quem edita (precisa da ilha nova) e a mudança de cor chega para ela.

## Se algo der errado
- **Jogo:** retirar a publicação no painel volta a oferecer a 0.9.4.
- **Ilha:** voltar `SERVER_URL` e `SERVER_SHA256` aos valores anotados e implantar.
- **API:** as mudanças só aceitam mais coisas (números de face, 128 faces); nada do que já existia muda.

## O que foi verificado (4/12/2026)
- **Testes do código:**
  - EditMode: 436 aprovados, 1 ignorado;
  - ilha: 86 de 86;
  - API: 2.868 aprovados. Um teste do depurador de scripts falhou uma vez e passou ao rodar de novo.
- **Autoteste do mundo no pacote 0.9.5** (o mesmo conteúdo do instalador): **aprovado, 439 verificações**. Para chegar lá, foi preciso:
  - **Corrigir dois defeitos desta fase** (em `d9c6c43`):
    - a caixa de um objeto selecionado incluía o contorno, e "Alinhar" errava;
    - a checagem de limite quebrava a aplicação de mídia num objeto.
  - **Corrigir um defeito do menu ⋮** (em `d1a2835`): numa tela de 1280 px, o atalho ao lado de "Silenciar o som" espremia a palavra até ela sair da caixa.
  - **Atualizar expectativas antigas de outros projetos:** a física dos modelos importados, o menu radial em páginas, o inventário que abre na árvore e a conversa privada em janela própria.
- **EditMode** depois das correções: 436 aprovados, 1 ignorado.
- **Pacote do servidor:** gerado a partir de `a9d17b4`. O que mudou depois foi só código do jogo.

## O que não foi verificado
- A API e a ilha novas em produção.
- Duas pessoas de verdade editando juntas.
- O instalador sendo executado sobre uma versão instalada.
