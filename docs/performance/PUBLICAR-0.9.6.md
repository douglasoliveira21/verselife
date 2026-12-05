# Publicar a 0.9.6 (renderização e carregamento inteligente — LIRSS)

Preparado em 5/12/2026. A 0.9.6 traz tudo da 0.9.5 e o LIRSS ([resultados](LIRSS_RESULTADOS.md)):
- ilhas grandes bem mais leves (10.000 objetos: de 28 para 60 FPS nesta máquina);
- a entrada na ilha não trava mais: os objetos aparecem aos poucos, os mais perto primeiro;
- imagens lidas e comprimidas sem travar o jogo, com teto de memória pela qualidade gráfica;
- modelos importados carregados uma vez por arquivo;
- o painel Desenvolver › Renderização.

O jogo foi compilado a partir do commit `18b82cb`.

> **GPU Resident Drawer (D1):** esta versão sai com ele **ligado**, porque ganhou nas medições (ver [resultados](LIRSS_RESULTADOS.md), seção 4). **Aprovado pelo dono em 5/12/2026** para a 0.9.6.

## 1. API e servidor da ilha
**Nada a fazer.** A 0.9.6 não muda a API, o protocolo nem o servidor da ilha. Continuam valendo a API do `main` e o servidor `unity-server-0.9.5` da [publicação da 0.9.5](../edicao/PUBLICAR-0.9.5.md). Quem ainda estiver na 0.9.5 continua entrando nas mesmas ilhas.

## 2. Publicar o jogo
| Arquivo (em `artifacts\unity-0.9.6\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.6-unity.exe` (enviar no painel) | 99.989.107 | `db5f827928c6910a794f5c529ab93ef16f00d32d712ce595b34b11847f2fa17a` |
| `LifeVerse-unity-windows-0.9.6.zip` (o jogo sem instalador) | 121.125.856 | `bd27017af13c7ad0510978c1d7e2924699b8a68fced1ac96e8cb0b5e305e804c` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.6-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

### Texto para "o que mudou"
> Ilhas grandes ficaram muito mais leves: o jogo desenha menos coisas repetidas, carrega primeiro o que está perto e na sua frente, e não trava mais ao entrar numa ilha cheia. Imagens e modelos são carregados sem congelar a tela e usam menos memória de vídeo. Se o computador apertar, o jogo alivia sozinho o que está longe, sem mexer na qualidade que você escolheu.

## 3. Conferir no jogo
- Entrar numa ilha cheia: o jogo continua respondendo enquanto os objetos aparecem, os de perto primeiro.
- Desenvolver › Renderização: FPS, objetos na fila, imagens e memória.
- Selecionar um objeto longe: ele fica com o detalhe todo.
- Pintar faces e editar objetos continuam como na 0.9.5.

## Se algo der errado
- **Jogo:** retirar a publicação no painel volta a oferecer a 0.9.5.
- **Imagem estranha ou objeto sumindo:** a primeira suspeita é o GPU Resident Drawer; uma 0.9.6 sem ele sai em poucos minutos.

## O que foi verificado (5/12/2026)
- **EditMode:** 442 aprovados de 444, 0 falhas (2 medições manuais puladas).
- **Autoteste do mundo no pacote 0.9.6** (`artifacts\unity-0.9.6\windows`, o mesmo conteúdo do instalador): **aprovado, 440 verificações**, com o GPU Resident Drawer ligado. Antes, no jogo montado do mesmo commit, as 100 fotos do autoteste foram comparadas com as de sem ele.
- **Medições** antes e depois: [LIRSS_RESULTADOS.md](LIRSS_RESULTADOS.md).

## O que não foi verificado
- Outra placa de vídeo (só a RTX 2060 Super desta máquina), em especial placas mais antigas com o GPU Resident Drawer.
- O instalador sendo executado sobre uma versão instalada.
- Ilhas reais de produção (as medições usam ilhas geradas).
