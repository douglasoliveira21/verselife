# Painel do LifeVerse (serviço separado)

O painel saiu da API. É um site próprio (`web/panel`), servido por nginx, em que cada pessoa entra com **a mesma conta do jogo** (usuário ou e-mail e senha). A API passou a ter só dados.

## O que cada um vê

| Todos | Quem é administrador também |
|---|---|
| Início, Perfil (editar textos e quem vê) | Painel com os números |
| Segurança: trocar a própria senha, aparelhos conectados, privacidade | Usuários (bloquear, senha, sessões, moedas) e Grupos |
| Carteira: saldo, extrato e comprovante | Ilhas, Moderação, Economia, Registros |
| Ilhas, terrenos e contratos; Social; Inventário (consulta) | Versão do jogo (publicar a atualização) |
| Baixar o jogo (abre sem entrar) | |

**Administrador** é quem está em `LIFEVERSE_ADMIN_USER_IDS`. Depois de entrar, a primeira página da administração pede o **código MFA** (`LIFEVERSE_ADMIN_MFA_TOKEN`). Ele fica só na memória da página: ao recarregar, é pedido de novo. Quem decide o acesso é sempre a API; esconder o menu é só conforto.

## Implantar no Easypanel

Ordem recomendada: **painel primeiro, API depois**, para a administração não ficar sem página. Entre os dois passos o painel novo ainda não consegue entrar (a API antiga não aceita o endereço dele).

1. **Novo serviço** do tipo App, do mesmo repositório (`main`), com **Dockerfile** `web/panel/Dockerfile` e contexto na raiz do repositório.
2. Variável do painel: `API_URL=https://<endereço público da API>`.
3. Dar a ele um domínio com HTTPS (por exemplo `painel.<seu domínio>`), porta interna **80**. A verificação de saúde é `/health`.
4. **Na API**, acrescentar e reimplantar:
   - `Panel__Origins=https://<endereço do painel>` (vários separados por vírgula; sem isso o navegador é recusado);
   - `Panel__Url=https://<endereço do painel>` (opcional: manda os favoritos antigos `/admin` e `/admin/economia` para o painel).

Não há migração de banco.

**Se o navegador avisar que o certificado não é confiável** (emitido por "Easypanel"): o HTTPS do domínio ainda não tem certificado válido. Não entre com a senha assim. Confira se o domínio está no serviço do painel, com HTTPS, e se o registro DNS aponta para o servidor; depois salve e reimplante, e veja nos registros do proxy se a emissão do Let's Encrypt falhou.

## Segurança

- Tokens vão em cabeçalhos, nunca em cookies. O token de acesso e o código MFA ficam na memória; o token que renova a sessão fica em `sessionStorage` e some ao fechar a aba.
- A página só executa os próprios scripts e só fala consigo mesma e com a API (`Content-Security-Policy` em `default.conf.template`). Nada do servidor entra na página como HTML (há teste).
- A API só aceita chamadas de navegador dos endereços de `Panel__Origins`.
- Entrar, trocar a senha e conferir o código MFA têm limite por endereço (`RateLimits:AuthPerMinute`). Atrás de proxy, ligue `Network__ForwardedHeaders=true` se a API só for alcançada por ele; sem isso todos dividem o mesmo limite.
- **A senha do administrador agora abre o painel pela internet:** use senha forte, e troque o código MFA se ele já circulou.
- Trocar a própria senha encerra as outras sessões da conta.

## Desenvolver

Sem etapa de montagem: HTML, CSS e módulos JavaScript em `web/panel/public`. As letras, o fundo da entrada e o ícone são copiados do jogo pelo Dockerfile. Para testar fora do contêiner é preciso servir a pasta com esses arquivos junto, escrever `config.js` com o endereço da API e pôr o endereço da página em `Panel__Origins`.

Testes: `tests/LifeVerse.Api.Tests/PanelTests.cs` (origens, administrador e MFA, troca de senha, regras dos arquivos).

## O que o painel ainda não faz

Enviar a capa ou a foto pelo navegador, comprar moedas, mensagens, mover ou dar itens, mudar ilhas e terrenos: continua no jogo. Também não há cadastro de conta nem "esqueci a senha".

Fotos do teste local, com dados de exemplo: [entrada](design/painel/entrada.jpg), [perfil](design/painel/perfil.jpg), [segurança](design/painel/seguranca.jpg), [carteira](design/painel/carteira.jpg), [ilhas](design/painel/ilhas.jpg), [código MFA](design/painel/admin-mfa.jpg), [administração](design/painel/admin-painel.jpg), [versão do jogo](design/painel/admin-versao.jpg), [celular](design/painel/celular.jpg).
