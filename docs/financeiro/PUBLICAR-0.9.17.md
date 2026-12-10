# Publicar a 0.9.17 (Financial Core, fase 4)

Preparado em 10/12/2026, compilado do commit `3b5f08d`. Fora do código, só a versão em `ProjectSettings.asset` mudou.

**O protocolo continua o 14.** Jogo e ilha não precisam ir ao ar no mesmo minuto:
- o jogo 0.9.16 entra numa ilha 0.9.17;
- o jogo 0.9.17 entra numa ilha 0.9.16.

Mesmo assim, publique o jogo como **obrigatório**: o último passo da fase 4 só pode ser feito quando todos estiverem na 0.9.17.

## O que muda em relação à 0.9.16

- **Pagamentos a objetos com script:**
  - a janela mostra "Sai da sua carteira: VC$ …" com o valor exato;
  - ao clicar em "Pagar", o jogo pede à API o comprovante daquele pagamento, e a ilha só repassa.
- **Servidor da ilha:** sabe usar a credencial própria que o supervisor entrega, e a renova sozinho.

Detalhes em [FASE-4.md](FASE-4.md).

## 1. Servidor da ilha

1. Suba o arquivo abaixo para um endereço que o Easypanel baixe sem login, como nas outras versões.
2. No serviço `island-supervisor` → **Environment**, troque `SERVER_URL` e `SERVER_SHA256`.
3. **Ainda não** crie `LIFEVERSE_ISLAND_CREDENTIALS`.
4. Faça **Deploy**, depois **Stop** e **Start**. Veja [DEPLOY_UNITY_ISLANDS.md](../unity-migration/DEPLOY_UNITY_ISLANDS.md).
5. No log, deve aparecer `server_registered` e `server_started`.

| Arquivo (em `artifacts\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerseServer-linux-0.9.17.tar.gz` | 64.213.612 | `7cd2c2e8ea33844dc845d187685fd1d1c6249adf7f61048fe6a53572b7269283` |

## 2. Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.17\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.17-unity.exe` (enviar no painel) | 100.964.501 | `3a71a873171581ffcb320ce382a8452138b915ac8d801c01c46552ae2d9149d2` |
| `LifeVerse-unity-windows-0.9.17.zip` (o jogo sem instalador) | 122.846.744 | `f5797c207d14e330aa214ab3c074596069f6775067a2dbf68e20adf3dbd92ae3` |

Passos no painel:
1. Abra **Versão do jogo**.
2. Escolha `LifeVerse-Setup-0.9.17-unity.exe`.
3. Marque **Obrigatória**.
4. Cole o texto abaixo.
5. Clique em **Enviar e publicar**.

### Texto para "o que mudou"
> Pagamentos mais seguros: ao pagar um objeto, a janela mostra o valor exato que sai da sua carteira, e o próprio jogo confirma o pagamento com a sua conta.

## 3. Depois de publicar (os dois últimos passos da fase 4)

1. **Credencial própria das ilhas:**
   - no `island-supervisor` → **Environment**, crie `LIFEVERSE_ISLAND_CREDENTIALS=1`;
   - faça **Deploy**, depois **Stop** e **Start**;
   - no log deve aparecer `server_registered`, e **não** pode aparecer "the API gave no credential", "could not get a credential" nem `LIFEVERSE_SERVICE_KEY is required`.
2. **Quando todos estiverem na 0.9.17:**
   - no serviço `app` → **Environment**, crie `Economy__ScriptPaymentGrantRequired=true` e `IslandServer__PlatformKeyOnIslandRoutes=false`;
   - faça **Deploy**;
   - para voltar atrás, apague as duas e faça Deploy.

## 4. Conferir no jogo

1. Entre numa ilha com a 0.9.17.
2. Toque num objeto que cobra, por exemplo uma máquina com `economy.request_payment`.
   - A janela deve mostrar "Sai da sua carteira: VC$" com o valor.
3. Clique em **Pagar**.
   - O saldo cai uma vez.
   - No painel, em **Economia**, o lançamento `script_payment` tem `signedByPlayer: true`.

## Testes desta versão

- A conferência do mundo (508 checagens) e os 523 testes EditMode passaram no mesmo código, antes da correção do supervisor (que não toca no jogo).
- O servidor Linux foi compilado agora, com `Build Finished, Result: Success`. A DLL do núcleo da ilha contém a leitura da credencial nova.
- O jogo empacotado contém a chamada do comprovante.
- **Não testado:** o instalador e o servidor Linux não foram rodados nesta máquina (não há Linux aqui).
