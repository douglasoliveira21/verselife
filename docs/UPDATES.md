# Atualização automática do jogo

Publica-se uma versão nova enviando o instalador no [painel](PANEL.md). Quem já tem o jogo vê a tela de atualização antes de entrar, aperta um botão e o jogo se atualiza e abre de novo. Não é preciso desinstalar, mandar o arquivo para ninguém, mexer em variáveis nem reimplantar a API a cada versão.

## Antes da primeira vez (uma vez só)

1. **Implantar a API** a partir desta versão. Não há migração de banco: o instalador e a ficha da versão ficam no armazenamento de arquivos (MinIO).
2. Recomendado, no Easypanel: `ClientRelease__PublicBaseUrl=https://<endereço público da API>`. Sem ela, a API monta o link pelo pedido e depende de o proxy informar `X-Forwarded-Proto: https`; o jogo recusa baixar por `http`.
3. O painel exige conta em `LIFEVERSE_ADMIN_USER_IDS` e o código `LIFEVERSE_ADMIN_MFA_TOKEN` (ver [PANEL.md](PANEL.md)).

## A cada versão

1. **Gerar o instalador** com um número maior que o atual (três números, como `0.7.1`):

   ```powershell
   scripts\build-unity-client.ps1 -Version 0.7.1 -Installer
   ```

   Sai em `artifacts\unity-0.7.1\LifeVerse-Setup-0.7.1-unity.exe`. O número fica gravado no projeto (`bundleVersion`) e no próprio arquivo; faça o commit dessa mudança.
2. **Publicar:** no painel → **Versão do jogo** → escolher o `.exe` (a versão é preenchida pelo nome do arquivo) → **Obrigatória** ou **Opcional** → escrever o que mudou → **Enviar e publicar**.
3. Pronto. O arquivo vai em partes de 8 MB e a sessão do painel se renova sozinha durante o envio.

A API recusa: versão igual ou menor que a atual, arquivo que não é programa do Windows, instalador sem número de versão (gerado antes desta mudança) e instalador de **outro número** que o digitado, porque isso faria todo mundo atualizar sem parar.

**Retirar esta publicação** (na mesma aba) faz a API voltar a responder o que está na configuração (`ClientRelease:*`). O arquivo continua no armazenamento.

## O que o jogador vê

| Situação | Tela |
|---|---|
| Obrigatória | Cobre a entrada: **Atualizar agora** ou **Sair do jogo** |
| Opcional | Aviso na entrada com **Atualizar agora**; a tela aberta tem **Depois** |
| Publicada com o jogo parado na entrada | Aparece em até um minuto |

**Atualizar agora** baixa o instalador para `%LOCALAPPDATA%\LifeVerse\updates`, confere o SHA-256, executa sem perguntas (`/SILENT /RELAUNCH=1`) e fecha o jogo; o Windows pede a permissão de administrador e o instalador abre a versão nova. O registro da instalação fica ao lado do instalador (`*.exe.log`). Se a mesma versão continuar pendente depois de uma tentativa, a tela diz isso e oferece o navegador.

**Versões até a 0.7.3 não conseguem se atualizar sozinhas:** guardavam o instalador em `AppData\LocalLow`, de onde o Windows roda qualquer programa com integridade baixa, e ele encerrava sem fazer nada. Quem está nelas instala uma vez à mão uma versão nova, baixada **pelo navegador** (painel → Baixar o jogo) e aberta da pasta de downloads.

Quem já está **dentro** de uma ilha não é interrompido: vê a tela na próxima vez que abrir o jogo ou voltar à entrada. Sem resposta da API, o jogo não bloqueia ninguém.

## Cuidados

- **Quem tem a conta de administrador e o token MFA põe um programa no computador de todos os jogadores.** Guarde-os bem e troque o token MFA se ele já circulou.
- O instalador **não é assinado**. Computadores com o Controle de Aplicativo Inteligente do Windows podem bloqueá-lo; um certificado de assinatura de código resolve.
- Cada versão publicada ocupa espaço no armazenamento (cerca de 100 MB); as antigas podem ser apagadas à mão em `client-releases/`.
- A exigência é feita pelo jogo na entrada; a API não recusa o login de um programa antigo ou modificado.

## Como funciona

- API: `Modules/Platform/ClientReleaseStore.cs` e `ClientReleaseEndpoints.cs`. `GET /api/v1/client/release` responde a versão publicada (Windows) ou a configuração; `GET /api/v1/client/download/{arquivo}` entrega o instalador atual; `/api/v1/admin/releases` recebe e publica (administrador + MFA, com registro de auditoria).
- Jogo: `UI/GameApp.Update.cs`, `UI/UpdateScreen.cs`, `UI/UpdateDownloader.cs`.
- Instalador: `installer/LifeVerse.iss`.

Fotos da tela, tiradas no autoteste: [obrigatória](design/atualizacao/ui-update-required.png), [instalando](design/atualizacao/ui-update-installing.png), [falha](design/atualizacao/ui-update-failed.png), [opcional](design/atualizacao/ui-update-optional.png).
