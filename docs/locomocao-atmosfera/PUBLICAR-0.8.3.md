# Publicar a 0.8.3 (inventário como no Second Life)

Preparado em 30/11/2026 a partir do commit `92a6a8e`. A 0.8.3 traz tudo da 0.8.2 (menu ⋮ novo, janela "Abrir" do Windows) e mais:
- arrastar itens do inventário para o chão, para um objeto e para a aba Conteúdo;
- nota e script novos no inventário;
- nota nova dentro de um objeto.

Detalhes em [INVENTORY.md, fase 7](../INVENTORY.md). **Publique a 0.8.3 no lugar da 0.8.2.**

## Antes: implantar a API

Desta vez a **API muda**. Ela ganha as rotas `/api/v1/inventory/text-items`, `/api/v1/inventory/text-assets/{id}` e `.../objects/{id}/scripts/from-inventory`. Não há migração de banco. O servidor de ilha e o protocolo (13) continuam como estão.

1. Easypanel → app da API → **Implantar** a partir do `main` (commit `92a6a8e` ou mais novo).
2. Conferir que a API respondeu `Healthy` depois da implantação.

Sem a API nova, o resto da 0.8.3 funciona, mas três coisas dão erro: criar nota ou script, abrir nota ou script e soltar um script num objeto. Arrastar para o chão, para um objeto e para a aba Conteúdo não depende dela.

## Arquivos (em `artifacts\unity-0.8.3\`, fora do git)

| Arquivo | Para quê | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.8.3-unity.exe` (99.578.137 bytes) | enviar no painel | `888a0102bd02abf7ed622ab81042def82837f9649d2129a28bfda4c459f8de7c` |
| `LifeVerse-unity-windows-0.8.3.zip` (120.261.206 bytes) | o jogo sem instalador | `1b47263a554ceb5f4e6937d42957f84f5bf7e1f9c05156c53365eb9b2f6783c2` |

## Passo a passo

1. Implantar a API (acima).
2. Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.8.3-unity.exe` → **Opcional** (a 0.8.0 e a 0.8.2 continuam entrando nas ilhas) → texto abaixo → **Enviar e publicar**.
3. Num computador com uma versão anterior: na entrada aparece o aviso, **Atualizar agora**, o jogo reabre na 0.8.3.
4. No jogo:
   - abrir o inventário, criar uma nota e um script e salvar;
   - arrastar o script para um objeto seu e conferir que ele roda;
   - arrastar uma imagem para o objeto;
   - arrastar um modelo para o chão.

### Texto para "o que mudou"

> Agora dá para arrastar itens do inventário para o chão, para um objeto e para a aba Conteúdo (com Ctrl, tudo vai para o conteúdo). Notas e scripts podem ser criados no inventário, e notas dentro de um objeto. Também traz o menu ⋮ organizado como o do Second Life e a janela "Abrir" do Windows nos envios.

## Se algo der errado

Retirar a publicação no painel faz a API voltar a oferecer a versão anterior. Quem já atualizou fica na 0.8.3, que conversa com o mesmo servidor de ilha. As rotas novas da API não mudam nada do que já existia.

## O que foi verificado (30/11/2026)

No pacote `artifacts\unity-0.8.3\windows` (o mesmo conteúdo do instalador):
- verificação da janela de arquivos: aprovada;
- autoteste do mundo: 431 verificações aprovadas, incluindo soltar itens sobre um objeto e no chão, a aba Conteúdo, nota nova no objeto e script novo no inventário (com a API simulada).

No código do commit:
- EditMode: 326 aprovados, 1 pulado;
- API, no filtro de inventário, conteúdo, scripts, pacotes, assets e envios: 494 aprovados, 12 pulados (PostgreSQL).

## O que não foi verificado

- Uma pessoa arrastando com o mouse de verdade.
- A API nova no PostgreSQL e em produção.
- O instalador sendo executado sobre uma versão instalada.
- O servidor de ilha em produção não respondeu nas portas UDP 7800 a 7802 em 30/11/2026, por volta das 18:45 UTC ([PUBLICAR-0.8.1.md](PUBLICAR-0.8.1.md)).
