# Publicar a 0.8.0 (avatar: andar, pular, agachar, sentar e voar)

Preparado em 29/11/2026. Leva as Fases 2 a 5. **Situação em 29/11/2026, 18:09 UTC:** o jogo foi publicado; o servidor de ilha ainda respondia protocolo 12.

**O servidor de ilha e o jogo têm de ser publicados na mesma hora:** o protocolo passou a 13 e um não conversa com o outro na versão anterior (o jogo 0.7.5 recebe "Versão do protocolo incompatível"). A **API, o painel e o banco não mudam**; não é preciso fazer push para publicar.

## Arquivos (em `artifacts\unity-0.8.0\`, fora do git)

| Arquivo | Para quê | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.8.0-unity.exe` (94,9 MB) | enviar no painel | `4ce074a9b00ff3fe793b99c6625711d4d1b1ed95eff7668cc3784f01ff0cdc83` |
| `LifeVerseServer-linux-0.8.0.tar.gz` (60,6 MB) | servidor das ilhas | `41ba460fa95f45bb6e04086175ea28a4e81f782accbe617d95b1e8a1e60a6ccc` |
| `LifeVerse-unity-windows-0.8.0.zip` (114,7 MB) | o jogo sem instalador | `712daeed496d3da3ebdacd8c8ee2ec9431c9993d0e848ef167794d80cf84d9a1` |
| `anterior-LifeVerseServer-linux-20261127.tar.gz` | cópia do pacote anterior, para voltar atrás | `9a08579be897fbaef5740d065b8fca044156e40620ea57200022c92ffd74a72b` |

## Passo a passo

Escolha um horário sem jogadores: quem estiver numa ilha cai quando o serviço troca.

1. **Anotar como está hoje.** No Easypanel, serviço das ilhas, copie os argumentos de build `SERVER_URL` e `SERVER_SHA256`. Não apague o arquivo antigo do endereço. Se o hash anotado não for o `9a08579b…` da tabela, o que está no ar é outro pacote: o endereço anotado é o caminho de volta.
2. **Subir o pacote novo** (`LifeVerseServer-linux-0.8.0.tar.gz`) para um endereço que o Easypanel baixe sem login, como da última vez ([como](../unity-migration/DEPLOY_UNITY_ISLANDS.md), seção 2; se for release do GitHub, marque como pré-lançamento). Use um nome ou endereço novo. Ainda não muda nada para os jogadores.
3. **Trocar o servidor.** Troque `SERVER_URL` e `SERVER_SHA256` pelos novos e implante. No log: `supervisor started (unity)`. A partir daqui o 0.7.5 não entra em ilha: siga direto.
4. **Conferir com o jogo novo antes de publicar.** Instale o `LifeVerse-Setup-0.8.0-unity.exe` no seu computador, entre numa ilha, ande, agache (C), sente (X) e voe (F, Shift para o rápido). Se o Windows bloquear o instalador (não é assinado), não desligue a proteção; use outro computador ou avise.
5. **Publicar o jogo.** Painel → **Versão do jogo** → o mesmo `.exe` → **Obrigatória** → texto abaixo → **Enviar e publicar**.
6. **Ver a atualização acontecer** num computador com a 0.7.5: tela de atualização, **Atualizar agora**, o jogo reabre na 0.8.0. É a primeira atualização vinda da produção.

### Texto para "o que mudou"

> Andar e correr sem escorregar. Pulos, quedas e pousos novos. Agachar (C), sentar no chão (X) e sentar em objetos (clique no objeto). Voo novo, com voo rápido segurando Shift. Atualize para entrar nas ilhas.

## Se algo der errado

- **No passo 3 ou 4 (jogo ainda não publicado):** volte `SERVER_URL` e `SERVER_SHA256` aos anotados e implante. Tudo volta ao que era.
- **Depois do passo 5:** retirar a publicação no painel não desinstala a 0.8.0 de quem já atualizou, e essas pessoas só entram com o servidor novo. Prefira corrigir para a frente (0.8.1). Por isso o passo 4 vem antes.

## O que foi verificado

**O FPS não foi medido de forma válida** (ver abaixo). Em 29/11/2026 o dono decidiu publicar sem medir. Antes da publicação, a produção respondia "Healthy" e a versão publicada era a 0.7.5, obrigatória.

- Unity, EditMode: 315 de 315.
- Pacote do jogo (`artifacts\unity-0.8.0\windows`, o mesmo conteúdo do instalador): verificação sem janela (6) e autoteste do mundo em tela cheia (410), aprovados.
- **Pacote do servidor no Linux** (WSL 2, desempacotado como o Dockerfile faz), com a API do jeito que está publicada (`origin/main`), Postgres e o serviço de ilhas: o jogo montado entrou numa ilha, andou, conversou, agachou, levantou, sentou no chão, teve um assento inexistente recusado, voou rápido (14,0 m/s medidos na ilha) e pousou: 13 de 13. Sem exceções no servidor nem falhas na API.
- O jogo 0.7.5 contra o servidor novo: recusado com "Versão do protocolo incompatível".
- O primeiro autoteste do jogo montado parou na tela de atualização porque o próprio teste supunha um jogo abaixo de 0.8.0. Corrigido o teste, o jogo foi remontado e passou. O pacote do servidor é o da primeira montagem; entre as duas só mudaram arquivos de teste.

## O que não foi verificado

- **Desempenho.** A medição no jogo montado deu 38 (Baixo), 51 (Médio), 55 (Alto) e 40 (Ultra) FPS, contra 94, 95, 88 e 86 na 0.7.5. Ela **não vale**: logo depois, outro jogo aberto no computador usava 71% da placa de vídeo. Também não dá para descartar uma piora: para saber, é preciso medir com os outros programas fechados, a 0.8.0 e a 0.7.5 na mesma sessão. A medição usa corpos simples; com 24 corpos completos nunca foi medida.
- A imagem Docker, o Easypanel, UDP pela internet.
- O instalador sendo executado sobre um jogo instalado, e a atualização vinda da produção.
- Sentar num objeto contra o servidor Linux (passou no autoteste, com o servidor dentro da Unity, e nos testes do servidor).
- Outra pessoa jogando; som e câmera numa sessão real.

## Depois de publicar

- O trabalho foi levado ao `main` e enviado ao GitHub em 29/11/2026. O envio **não** troca o servidor de ilha: ele vem do pacote indicado em `SERVER_URL`.
