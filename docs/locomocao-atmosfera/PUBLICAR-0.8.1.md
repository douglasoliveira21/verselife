# Publicar a 0.8.1 (janela "Abrir" do Windows nos envios)

Preparado em 30/11/2026 a partir do commit `6f595bc`. **Só o jogo muda:** o servidor de ilha, a API, o painel e o banco continuam como estão (o protocolo segue 13).

## Arquivos (em `artifacts\unity-0.8.1\`, fora do git)

| Arquivo | Para quê | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.8.1-unity.exe` (99.553.763 bytes) | enviar no painel | `5ae4dd9c976b9624f079e59ddefdb87bbc839ad725c4433a258f1af69a633f38` |
| `LifeVerse-unity-windows-0.8.1.zip` (120.231.142 bytes) | o jogo sem instalador | `643c7e690d5bd68a46ed8ca7130fac53c0db0c47e88fcfc8307410801f87e120` |

A pasta `artifacts\antigo-unity-0.8.1-20261129\` é de uma montagem anterior, feita antes de a janela ser verificada. **Não envie o instalador de lá.**

## Passo a passo

1. Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.8.1-unity.exe` → **Opcional** (recomendado: nada no servidor mudou, e a 0.8.0 continua entrando nas ilhas) → texto abaixo → **Enviar e publicar**.
2. Num computador com a 0.8.0: na entrada aparece o aviso, **Atualizar agora**, o jogo reabre na 0.8.1.
3. Abrir um envio (por exemplo, foto do perfil ou modelo 3D) e ver a janela "Abrir" do Windows.

### Texto para "o que mudou"

> Escolher arquivos para enviar (modelos, imagens, fotos, roupas e texturas) agora abre a janela "Abrir" do Windows.

## Se algo der errado

Retirar a publicação no painel faz a API voltar a oferecer a 0.8.0. Quem já atualizou fica na 0.8.1, que conversa com o mesmo servidor.

## O que foi verificado (30/11/2026)

- No pacote `artifacts\unity-0.8.1\windows` (o mesmo conteúdo do instalador):
  - verificação da janela de arquivos, com a janela real respondida pelo Windows, em janela e em tela cheia exclusiva: aprovada;
  - autoteste do mundo (415): aprovado.
- A produção respondia `Healthy`, com a 0.8.0 publicada como última e mínima.

## O que não foi verificado

- Uma pessoa usando a janela com o mouse.
- O instalador sendo executado sobre a 0.8.0 instalada.
- **O servidor de ilha em produção não respondeu** em 30/11/2026, por volta das 18:45 UTC: as portas UDP 7800, 7801 e 7802 não conectaram (duas tentativas). Em 29/11 a porta 7800 respondia protocolo 12. Isso não depende da 0.8.1, mas sem o servidor ninguém entra em ilha, em nenhuma versão: veja o serviço das ilhas no Easypanel.
