# Publicar a 0.8.2 (menu ⋮ como o do Second Life)

Preparado em 30/11/2026 a partir do commit `d46179f`. **Só o jogo muda:** o servidor de ilha, a API, o painel e o banco continuam como estão (o protocolo segue 13). A 0.8.2 já traz tudo da 0.8.1 (janela "Abrir" do Windows nos envios), então **publique a 0.8.2 no lugar da 0.8.1**.

## Arquivos (em `artifacts\unity-0.8.2\`, fora do git)

| Arquivo | Para quê | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.8.2-unity.exe` (99.567.453 bytes) | enviar no painel | `959a0db67ebcc212b6dd63c0b1b0efb2f3e350ce7b1f6f28c0ecb9430697b59a` |
| `LifeVerse-unity-windows-0.8.2.zip` | o jogo sem instalador | `fe724585afcea7431285d9b6a08565b93658f6930195f4f447b87d5cbcae1bbc` |

## Passo a passo

1. Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.8.2-unity.exe` → **Opcional** (nada no servidor mudou; a 0.8.0 continua entrando nas ilhas) → texto abaixo → **Enviar e publicar**.
2. Num computador com a 0.8.0: na entrada aparece o aviso, **Atualizar agora**, o jogo reabre na 0.8.2.
3. Abrir o ⋮ e conferir os menus Eu, Avatar, Comunicar, Mundo, Construir e Ajuda.

### Texto para "o que mudou"

> O menu ⋮ foi reorganizado como o do Second Life: Eu, Avatar, Comunicar, Mundo, Construir e Ajuda, com submenus e atalhos (Ctrl+I inventário, Ctrl+M mapa, Ctrl+P configurações e outros). Escolher arquivos para enviar agora abre a janela "Abrir" do Windows.

## Se algo der errado

Retirar a publicação no painel faz a API voltar a oferecer a 0.8.0. Quem já atualizou fica na 0.8.2, que conversa com o mesmo servidor.

## O que foi verificado (30/11/2026)

No pacote `artifacts\unity-0.8.2\windows` (o mesmo conteúdo do instalador):

- verificação da janela de arquivos (janela real, em janela e em tela cheia exclusiva): aprovada;
- autoteste do mundo: 424 aprovadas, incluindo o menu ⋮ (ordem, submenus, janelas sem duplicar, marcas, atalhos e o Ctrl).

No código do commit: EditMode 322 aprovados, 1 pulado.

## O que não foi verificado

- Uma pessoa usando o menu com o mouse e o teclado, e a janela "Abrir" com o mouse.
- Os itens que os outros veem, com dois clientes.
- O instalador sendo executado sobre a 0.8.0 instalada.
- O servidor de ilha em produção não respondeu nas portas UDP 7800 a 7802 em 30/11/2026, por volta das 18:45 UTC ([PUBLICAR-0.8.1.md](PUBLICAR-0.8.1.md)).
