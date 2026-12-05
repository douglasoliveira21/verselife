# Publicar a 0.9.8 (movimento mais natural; voar descendo com Ctrl)

Preparado em 5/12/2026. A 0.9.8 é a 0.9.7 ([como foi publicada](PUBLICAR-0.9.7.md)) com:
- **começar e parar de andar aos poucos:** o avatar leva cerca de 0,23 s para chegar à velocidade de andar e 0,2 s para parar (antes 0,08 s e 0,05 s); correndo, cerca de 0,46 s e 0,4 s. Ao parar, o pé que ficou para trás dá um passinho em vez de escorregar no chão.
- **o seu corpo gira** para a nova direção em cerca de um quarto de segundo, em vez de virar de uma vez.
- **voando, segurar Ctrl para descer e depois apertar W** continua descendo e andando. Antes, isso virava o atalho Ctrl+W ("Fechar a janela da frente") e o avatar parava no ar.

O jogo e o servidor da ilha foram compilados a partir do commit `83ee2c7`. O GPU Resident Drawer continua ligado, como na 0.9.6.

**A aceleração é a mesma regra no jogo e no servidor da ilha: publique os dois juntos.** Com só um deles novo, o servidor corrige a posição que o jogo previu e o avatar dá pequenos trancos ao começar e ao parar. O protocolo não mudou, então a 0.9.7 continua entrando nas ilhas novas (só com esses trancos).

## 1. API
**Nada a fazer.** A API não usa a aceleração do movimento.

## 2. Atualizar o servidor da ilha
| Arquivo (em `artifacts\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerseServer-linux-0.9.8.tar.gz` | 63.907.775 | `9fcdb12e3c2c31275573858892196082894ef33c081629fee6aedec00bcd164f` |

1. No GitHub, crie uma release **pré-lançamento** com a tag `unity-server-0.9.8` e anexe o arquivo. Assim ela não vira a "latest" ([DEPLOY_UNITY_ISLANDS.md](../unity-migration/DEPLOY_UNITY_ISLANDS.md), seção 2).
2. No serviço das ilhas no Easypanel, troque os argumentos de build:
   - `SERVER_URL`: `https://github.com/douglasoliveira21/verselife/releases/download/unity-server-0.9.8/LifeVerseServer-linux-0.9.8.tar.gz`
   - `SERVER_SHA256`: `9fcdb12e3c2c31275573858892196082894ef33c081629fee6aedec00bcd164f`
3. **Implantar.** Anote antes os valores antigos (os da `unity-server-0.9.5`): eles são o caminho de volta. As ilhas abertas são encerradas e voltam sob demanda.

## 3. Publicar o jogo
| Arquivo (em `artifacts\unity-0.9.8\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.8-unity.exe` (enviar no painel) | 99.993.641 | `e7e46fbdf113f635447d8cee7565cfc981c06c283a30142785c70cc7e5f11d77` |
| `LifeVerse-unity-windows-0.9.8.zip` (o jogo sem instalador) | 121.127.626 | `f383998ee498a4d55db46cbcfcbd1a1c2e7a7a17dfcb5c64a0d89811a78ff2dd` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.8-unity.exe` → **Obrigatória** (recomendado, pelos trancos de quem ficar na 0.9.7) → texto abaixo → **Enviar e publicar**.

### Texto para "o que mudou"
> Andar e correr ficaram mais naturais: o avatar ganha e perde velocidade aos poucos, os pés não escorregam ao parar e o corpo gira suave ao mudar de direção. Voando, segurar Ctrl para descer e apertar W para ir em frente agora funciona.

## 4. Conferir no jogo
- Andar e soltar a tecla: o avatar para em um passo curto, sem deslizar.
- Correr e mudar de direção: o corpo gira suave.
- Voar, segurar Ctrl até começar a descer e então apertar W: ele desce indo para a frente.
- Com duas pessoas: cada uma vê a outra começar e parar sem trancos.

## Se algo der errado
- **Jogo:** retirar a publicação no painel volta a oferecer a 0.9.7.
- **Ilha:** voltar `SERVER_URL` e `SERVER_SHA256` aos valores da 0.9.5 e implantar. Jogo e ilha devem voltar juntos, pelo mesmo motivo dos trancos.

## O que foi verificado (5/12/2026)
- **Testes:** EditMode 443 de 445 (0 falhas, 2 medições manuais puladas); API 2.868 aprovados; ilha 85 de 86. As falhas que apareceram acontecem igual com a física antiga: `LatencyTests` (o chat em rede ruim não chegou a 1 ou 2 de 64 jogadores) e `GlobalSearchTests` sob carga, que passa sozinho.
- **Autoteste do mundo no pacote 0.9.8** (`artifacts\unity-0.9.8\windows`, o mesmo conteúdo do instalador): **aprovado, 442 verificações**, andar sem correções do servidor. Na build de desenvolvimento, uma rodada parou numa verificação da música da ilha (sem relação com o movimento) e a seguinte passou.
- **Filme de locomoção** (escorregar do pé na mudança, física antiga → nova): parando 0,028→0,004; correndo 2,245→1,615; de costas 0,601→0,512; andando 0,002→0,007; de lado 2,081→2,300; giro de 90° 0,108→0,563 (o filme vira o corpo de uma vez enquanto ele ainda freia; no jogo ele vira em ~¼ s).

## O que não foi verificado
- O movimento no jogo de verdade, contra a ilha de produção.
- O servidor Linux 0.9.8 rodando (foi compilado e empacotado aqui, não executado).
- O instalador sendo executado sobre uma versão instalada.
- Outra placa de vídeo além da RTX 2060 Super desta máquina.
