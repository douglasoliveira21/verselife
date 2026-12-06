# Publicar a 0.9.13 (tempo das ilhas)

Preparado em 6/12/2026, compilado do commit `8dae5ef`, sem mudanças fora do commit, exceto a versão em `ProjectSettings.asset`. Detalhes do que mudou em [CLIMA.md](CLIMA.md).

## O que muda em relação à 0.9.12
- **Chuva melhor:**
  - gotas com forma, que acompanham a luz do céu;
  - vento na tempestade;
  - a chuva começa e para aos poucos;
  - anéis e respingos onde as gotas caem;
  - raios com trovão na tempestade.
- **Chão molhado em qualquer ilha:** escurece e brilha com a chuva e seca depois. Aparecem poças em chão plano.
- **Tempo da ilha:** o dono pode escolher "Aleatório (muda a cada 20 min)", que é igual para todos.
- **Vento:** nenhum no tempo limpo, só uma brisa no nublado e na neblina.

## 1. API (antes ou junto com o jogo; precisa de autorização)
- **Por que implantar:** a API passa a aceitar o clima `random` e mostra a predefinição "Tempo que muda".
- **Se não implantar:** o jogo funciona, mas salvar "Aleatório" na janela da ilha dá "Clima desconhecido.".
- **Banco:** a mudança não precisa de migração.
- **Servidor da ilha:** nada a fazer.

## 2. Publicar o jogo

| Arquivo (em `artifacts\unity-0.9.13\`, fora do git) | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.13-unity.exe` (enviar no painel) | 100.855.707 | `55ca7cdccf172445733082deea15f6b289dc0d041cf62db431ab09f68728f620` |
| `LifeVerse-unity-windows-0.9.13.zip` (o jogo sem instalador) | 122.702.751 | `a30c3381e4a2b570c50268f025bc271cbb91cf021589dc4483864a7a51e841db` |

Painel → **Versão do jogo** → escolher `LifeVerse-Setup-0.9.13-unity.exe` → **Opcional** → texto abaixo → **Enviar e publicar**.

- **Substitui a 0.9.12:** se a 0.9.12 ainda não foi publicada, basta publicar a 0.9.13, que também traz a câmera ALT.
- **Recomendo publicar como obrigatória** se o "Aleatório" for usado. Os jogos até a 0.9.12 mostram tempo limpo numa ilha com tempo aleatório.

### Texto para "o que mudou"
> Chuva nova, com gotas, respingos, raios e trovões. O chão das ilhas fica molhado e forma poças. O dono da ilha pode deixar o tempo aleatório. No tempo limpo não há mais som de vento.

## 3. Conferir no jogo
1. Mundo › hora e clima só na minha tela › Tempestade: a chuva entra aos poucos e cai inclinada, os anéis aparecem no chão e no mar, e vêm raios com trovão.
2. Esperar meio minuto: o chão escurece e brilha, e aparecem poças em lugares planos.
3. Trocar para Limpo: a chuva para e as poças somem quando o chão seca, em uns 2 a 3 minutos. Não há som de vento.
4. Com a API implantada, numa ilha sua: Gerenciar a ilha › Ambiente › Clima › Aleatório. Duas pessoas na ilha veem o mesmo tempo.

## Se algo der errado
- **O jogo:** retirar a publicação no painel volta a oferecer a versão anterior.
- **Desempenho:** em Configurações, o preset "Baixo" reduz a chuva para 40 % e desliga a neblina.

## O que foi verificado
- **.NET:** 2915 aprovados, 0 falhas.
- **EditMode:** 481 aprovados de 483, 0 falhas (2 medições manuais puladas).
- **Autoteste do mundo no pacote 0.9.13** (`artifacts\unity-0.9.13\windows`, o mesmo conteúdo do instalador): **aprovado, 461 verificações**, na primeira rodada. Os passos do tempo estão incluídos.
- **Versão gravada no pacote:** 0.9.13.
- **Fotos com GPU:** [CLIMA.md](CLIMA.md).

## O que não foi verificado
- Uma ilha com chuva com duas pessoas, e o custo em quadros por segundo.
- A API com `random` em produção.
- O instalador rodando sobre uma versão já instalada.
