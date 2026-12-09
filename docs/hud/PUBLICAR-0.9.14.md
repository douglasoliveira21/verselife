# Publicar a 0.9.14 (sentar e HUDs)

Preparado em 9/12/2026. Compilado do commit `ffaccb9`; fora do commit, só a versão em `ProjectSettings.asset` mudou.

O que mudou está detalhado em [HUD.md](HUD.md) e [SENTAR.md](../sentar/SENTAR.md).

## O que muda em relação à 0.9.13

### Sentar e levantar
- Dá para sentar em qualquer objeto.
- Para levantar, use o botão "Levantar" ou ande.
- A câmera acompanha a pessoa sentada.
- Os assentos podem ter modos de controle, definidos por scripts Lua de assento.

### HUDs como no Second Life
- **Onde ficam:** uma construção pode ser anexada a um dos oito pontos da tela.
- **Como aparecem:**
  - em camadas;
  - com transparência;
  - com as cores e as imagens da construção, iguais de dia, de noite e na chuva.
- **O que dá para fazer com elas:**
  - receber cliques;
  - travar;
  - minimizar.
- **Editor da HUD:** compacto, cabe numa tela de 720p.

### Correção
- O duplo clique no chão volta a fazer o avatar andar.

## 1. API e servidor da ilha

Já foram implantados em 9/12/2026:
- **API:** commit `ffaccb9`.
- **Servidor da ilha:** `unity-server-0.9.14`.

Não há nada a fazer.

## 2. Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.14\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.14-unity.exe` (enviar no painel) | 100.896.514 | `bb5d6352a8a0fe79ceabc37777f02bd47832ad9aa93d4b1f6e2f2efd3789ea02` |
| `LifeVerse-unity-windows-0.9.14.zip` (o jogo sem instalador) | 122.765.020 | `1148da890cbc536dc7f80ce4c28abf5c5de44ee97a52ef6c6c199d28ebf22ee2` |

Passos no painel:
1. Abra **Versão do jogo**.
2. Escolha `LifeVerse-Setup-0.9.14-unity.exe`.
3. Marque **Obrigatória** ou **Opcional**.
4. Cole o texto abaixo.
5. Clique em **Enviar e publicar**.

**Obrigatória ou opcional?** Recomendo **obrigatória**. Os jogos até a 0.9.13 não mostram as HUDs nem o botão "Levantar", e quem estiver numa versão antiga não vê os outros sentados do jeito certo.

### Texto para "o que mudou"
> Agora dá para sentar em qualquer objeto e levantar pelo botão ou andando. Construções podem virar HUDs na tela, como no Second Life, com camadas, transparência e cliques. O duplo clique no chão volta a andar.

## 3. Conferir no jogo

### Sentar e levantar
1. Clique com o botão direito num objeto e escolha **Sentar**. O avatar senta e aparece o botão "Levantar".
2. Levante pelo botão. Sente de novo e levante andando.

### HUDs
1. No inventário, anexe uma construção como HUD num ponto da tela.
2. Ela deve aparecer com as cores e as imagens certas.
3. Abra o editor da HUD e mude:
   - a camada;
   - a transparência;
   - a opção "Recebe cliques".
4. Salve.
5. Se a HUD tiver um script, um clique nela deve chegar ao script, que roda na ilha.

### Duplo clique
Dê um duplo clique no chão: o avatar anda até lá.

## Se algo der errado
- **O jogo:** retirar a publicação no painel faz o jogo voltar a oferecer a 0.9.13.
- **A ilha:** no serviço `island-supervisor`, volte `SERVER_URL` e `SERVER_SHA256` aos valores da `unity-server-0.9.8`. O hash é `9fcdb12e3c2c31275573858892196082894ef33c081629fee6aedec00bcd164f`. Depois, implante. Se o contêiner não trocar, use **Stop** e depois **Start**; veja [DEPLOY_UNITY_ISLANDS.md](../unity-migration/DEPLOY_UNITY_ISLANDS.md).

## O que foi verificado

### Testes, no código do commit
- **.NET:** API com 2929 aprovados e 0 falhas; Wire com 33 de 33.
- **Ilha:** 103 de 103.
- **EditMode:** 496 aprovados de 498, com 0 falhas.

### Autoteste e versão do pacote
- **Autoteste do mundo no pacote 0.9.14:** **aprovado, com 482 verificações**, na primeira rodada. O teste rodou em `artifacts\unity-0.9.14\windows`, que tem o mesmo conteúdo do instalador, em 1280×720 com GPU. Os passos de sentar e das HUDs estão incluídos.
- **Versão gravada no pacote:** 0.9.14.

### Produção
- **API:** a rota dos scripts das HUDs responde, e a saúde responde `Healthy`.
- **Ilha:** o supervisor subiu com o servidor novo, nas portas UDP 7800-7802.

## O que não foi verificado
- Entrar numa ilha em produção com a 0.9.14.
- Sentar e usar uma HUD com script, com duas pessoas.
- Testar com mouse de verdade.
- Instalar por cima de uma versão já instalada.
