# Publicar a 0.9.19 ("Exibir na busca")

Preparado em 10/12/2026. O jogo foi compilado do commit `41152ab`. Fora do código, só a versão em `ProjectSettings.asset` mudou.

**Mudam a API e o jogo.** O servidor da ilha continua o mesmo da 0.9.17, e o protocolo continua o 14.

## O que muda

- **A caixa "Exibir na busca"**, na aba Geral do Construir, agora funciona. Ela fica guardada no objeto (`showInSearch` nas permissões), sem coluna nova no banco.
- **A Busca ganha o tipo "Objeto à venda".** O objeto aparece na aba **Lojas** e em **Tudo**, com nome, ilha e preço, e o botão **"Ir até o objeto"**.
- **Quando ele aparece:** só se estiver à venda, com a caixa marcada e numa ilha pública. Ele some quando sai da venda, é apagado ou a ilha fecha.
- **Quanto demora:** a busca se atualiza a cada 30 segundos, então um objeto recém-marcado leva até meio minuto para aparecer.

## Ordem

### 1. Deploy da API (Easypanel)

- Faça o deploy do serviço da API com o commit `41152ab` ou mais novo.
- Ao iniciar, a API aplica sozinha a migração **Phase123SearchObjects**. Ela **só cria um índice** (`IX_objects_updated_at` em `world.objects`) e não apaga nem altera dados.
- Na primeira passada, a busca lê todos os objetos uma vez. Depois, lê só os que mudaram.
- O jogo 0.9.18 continua funcionando com a API nova. Ele só não tem a caixa ligada, e na aba "Tudo" mostra o tipo novo com o nome cru ("object").

### 2. Publicar o jogo

Os arquivos estão em `artifacts\unity-0.9.19\`, fora do git.

| Arquivo | Bytes | SHA-256 |
|---|---|---|
| `LifeVerse-Setup-0.9.19-unity.exe` (enviar no painel) | 100.966.873 | `e8b6847e2afe9bce696c9cbf7d20ea730642e148e24be514616b1bc9ea4c8d3e` |
| `LifeVerse-unity-windows-0.9.19.zip` (o jogo sem instalador) | 122.848.573 | `cb6d95320048d01d3681d0a228564c16e9a640ca0edf9bcec80972542f30dd0a` |

No painel, em **Versão do jogo**:
1. Envie o instalador.
2. **Obrigatória:** não é preciso. Marque se quiser que todos tenham a caixa.
3. Cole o texto abaixo e publique.

### Texto para "o que mudou"
> Objetos à venda podem aparecer na Busca: marque "Exibir na busca" na aba Geral do objeto. Na Busca, a aba Lojas mostra o objeto com o preço e um botão para ir até ele.

## Conferir no jogo

1. Selecione o objeto e abra a aba **Geral**. Marque **À venda** com o preço, depois marque **Exibir na busca**.
2. A ilha precisa ser **pública**.
3. Espere uns 30 segundos. Abra a **Busca**, vá na aba **Lojas** e procure o nome do objeto.
4. Abra o resultado e clique em **Ir até o objeto**. Com outra conta, clique no objeto para comprar.

## Testes desta versão

- **API:**
  - testes de busca e de propriedades, em memória e no PostgreSQL, incluindo um teste novo com objetos à venda;
  - suíte completa: 3072 de 3076 passaram. Os 4 que falharam são testes de tempo e passam quando rodados sozinhos.
- **Unity:** 523 testes EditMode passaram.
- **Pacote do jogo:** contém o código novo.
- **Não testado:** dentro do jogo de verdade, com a API em produção.
