# Atualização automática do jogo

Publica-se uma versão nova enviando o instalador no painel `/admin`. Quem já tem o jogo vê a tela de atualização antes de entrar, aperta um botão e o jogo se atualiza e abre de novo. Não é preciso desinstalar, mandar o arquivo para ninguém, mexer em variáveis nem reimplantar a API a cada versão.

## Antes da primeira vez (uma vez só)

1. **Implantar a API** a partir desta versão. Não há migração de banco: o instalador e a ficha da versão ficam no armazenamento de arquivos (MinIO).
2. Recomendado, no Easypanel: `ClientRelease__PublicBaseUrl=https://<endereço público da API>`. Sem ela, a API monta o link pelo pedido e depende de o proxy informar `X-Forwarded-Proto: https`; o jogo recusa baixar por `http`.
3. O painel já exige `LIFEVERSE_ADMIN_USER_IDS` e `LIFEVERSE_ADMIN_MFA_TOKEN` (ver [ADMINISTRATION.md](ADMINISTRATION.md)).

## A cada versão

1. **Gerar o instalador** com um número maior que o atual (três números, como `0.7.1`):

   ```powershell
   scripts\build-unity-client.ps1 -Version 0.7.1 -Installer
   ```

   Sai em `artifacts\unity-0.7.1\LifeVerse-Setup-0.7.1-unity.exe`. O número fica gravado no projeto (`bundleVersion`) e no próprio arquivo; faça o commit dessa mudança.
2. **Publicar:** em `https://<API>/admin` → **Versão do jogo** → escolher o `.exe` (a versão é preenchida pelo nome do arquivo) → **Obrigatória** ou **Opcional** → escrever o que mudou → **Enviar e publicar**.
3. Pronto. O arquivo vai em partes de 8 MB; se o token de acesso (15 minutos) vencer no meio, a página pede um novo e continua de onde parou.

A API recusa: versão igual ou menor que a atual, arquivo que não é programa do Windows, instalador sem número de versão (gerado antes desta mudança) e instalador de **outro número** que o digitado, porque isso faria todo mundo atualizar sem parar.

**Retirar esta publicação** (na mesma aba) faz a API voltar a responder o que está na configuração (`ClientRelease:*`). O arquivo continua no armazenamento.

## O que o jogador vê

| Situação | Tela |
|---|---|
| Obrigatória | Cobre a entrada: **Atualizar agora** ou **Sair do jogo** |
| Opcional | Aviso na entrada com **Atualizar agora**; a tela aberta tem **Depois** |
| Publicada com o jogo parado na entrada | Aparece em até um minuto |

**Atualizar agora** baixa o instalador, confere o SHA-256, executa sem perguntas (`/SILENT /RELAUNCH=1`), fecha o jogo, e o instalador abre a versão nova. O Windows pede permissão de administrador uma vez (o instalador cria a regra do Firewall).

Quem já está **dentro** de uma ilha não é interrompido: vê a tela na próxima vez que abrir o jogo ou voltar à entrada. Sem resposta da API, o jogo não bloqueia ninguém.

## A primeira versão por este caminho

Os jogos instalados hoje não têm a tela nova. Com a `0.7.1` publicada como obrigatória, eles mostram o aviso antigo na entrada, com **Baixar e instalar**: a pessoa aperta uma vez para baixar, outra para abrir, e segue o instalador à mão. Da `0.7.1` em diante é um botão só. Jogos gerados antes de o aviso antigo existir precisam receber o instalador como antes.

## Cuidados

- **Quem tem a conta de administrador e o token MFA põe um programa no computador de todos os jogadores.** Guarde-os bem e troque o token MFA se ele já circulou.
- O instalador **não é assinado**. Computadores com o Controle de Aplicativo Inteligente do Windows podem bloqueá-lo; um certificado de assinatura de código resolve.
- Se o jogador negar a permissão do Windows, o jogo já terá fechado; ao abrir de novo a tela volta.
- Cada versão publicada ocupa espaço no armazenamento (cerca de 100 MB); as antigas podem ser apagadas à mão em `client-releases/`.
- A exigência é feita pelo jogo na entrada; a API não recusa o login de um programa antigo ou modificado.

## Como funciona

- API: `Modules/Platform/ClientReleaseStore.cs` e `ClientReleaseEndpoints.cs`. `GET /api/v1/client/release` responde a versão publicada (Windows) ou a configuração; `GET /api/v1/client/download/{arquivo}` entrega o instalador atual; `/api/v1/admin/releases` recebe e publica (administrador + MFA, com registro de auditoria).
- Jogo: `UI/GameApp.Update.cs`, `UI/UpdateScreen.cs`, `UI/UpdateDownloader.cs`.
- Instalador: `installer/LifeVerse.iss`.

Fotos da tela, tiradas no autoteste: [obrigatória](design/atualizacao/ui-update-required.png), [instalando](design/atualizacao/ui-update-installing.png), [falha](design/atualizacao/ui-update-failed.png), [opcional](design/atualizacao/ui-update-optional.png).
