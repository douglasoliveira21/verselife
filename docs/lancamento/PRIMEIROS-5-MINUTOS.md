# Os primeiros 5 minutos de quem chega ao LifeVerse

Avaliação de 5/12/2026, pedida pelo dono para saber o que falta para um lançamento em que as pessoas entendam a proposta do jogo.

**Como foi feita:**
- leitura do caminho no código: cadastro (`backend/Modules/Identity/AuthService.cs`), ilha inicial (`backend/Modules/Worlds/WelcomeAndLocation.cs`), roupa e corpo iniciais (`shared/Avatar/AvatarRules.cs`, `BuiltInWearableCatalog.cs`) e o guia "Primeiros passos" (`UI/PersonalWindows.cs`);
- fotos reais das telas e do mundo, tiradas no editor da Unity (`-lifeverse-ui-shots` e `-lifeverse-world-preview`).

**O que não foi feito:** não houve uma sessão de ponta a ponta com uma conta nova contra um servidor, porque a pilha local completa (banco, API, supervisor e ilha Linux no WSL) não está no repositório. Também não se jogou contra a produção. Por isso o ponto exato de chegada e o guia aberto sobre o mundo não foram vistos em foto.

## O caminho de hoje, minuto a minuto

| Momento | O que a pessoa vê | Impressão |
|---|---|---|
| Abrir o jogo | Tela de entrada linda: vila à beira-mar, "Um mundo para viver, criar e se encontrar" ([foto](img/ui-login.jpg)) | **Ótima.** Vende exatamente a proposta. |
| Criar a conta | Usuário, e-mail e senha | Bom. |
| Entrar | Campos "Começar em" e "Código da ilha (opcional)", com um código longo (GUID) | Confuso para quem chega: parece coisa técnica. |
| Chegar na ilha | A Ilha de Boas-vindas é criada **vazia**: um quadrado de grama plana com uma borda de areia e o mar em volta. As ilhas oficiais (Plaza, Tropical, Sandbox) prometem na descrição "caminhos, árvores, iluminação, bancos", mas nada disso existe: o campo `template` delas não é lido por ninguém ([foto de uma ilha de teste](img/world-island.jpg); a nova é ainda mais plana) | **O maior choque.** A tela de entrada promete uma vila; o jogo entrega um campo vazio. |
| Ver o próprio avatar | Todo mundo nasce no **mesmo homem**, com "Sem camiseta", "Sem calça", "Descalço" e careca. Não há corpo feminino no corpo padrão, e o guarda-roupa dele não existe no repositório (item 3.6 do FALTA_FAZER) | Ninguém se reconhece no personagem. Para um jogo social, é o segundo maior problema. |
| Guia "Primeiros passos" | 6 páginas de texto (andar, câmera, conversar, construir, explorar), abrindo sozinho na primeira entrada | Correto, mas é um manual. A pessoa lê e não faz nada guiado. **Atualizado no mesmo dia:** virou um tutorial grande, que cobre a tela, com 10 capítulos ilustrados e as teclas desenhadas (`UI/WelcomeWindow.cs`). Ainda não conduz a pessoa no mundo. |
| Olhar em volta | Ninguém por perto, nada para fazer, nenhum lugar indicado para ir | Sem um motivo, a pessoa fecha o jogo. |

A interface dentro do jogo está bonita e organizada ([foto](img/ui-hud.jpg)), e andar, voar, nadar, os sons e o clima estão bons. O problema não é técnico: falta **conteúdo** e um **começo conduzido**.

## O que fazer, por ordem de impacto

### 1. Uma Ilha de Boas-vindas de verdade (impacto máximo)
Construir a ilha onde todos chegam, já pronta, com:
- **ponto de chegada** numa praça pequena, com bancos, árvores, luz e uma placa "Bem-vindo";
- **um caminho com estações**, cada uma ensinando uma coisa fazendo: andar até a fonte, subir numa plataforma voando, sentar num banco, trocar de roupa num provador, criar uma caixa numa área de construção livre, e um **portal** para os lugares cheios;
- **vitrines do que o jogo permite:** uma casa montada, um barzinho ou palco e uma praia.

O jogo já tem objetos, árvores e grama gerados, textos flutuantes, scripts Lua (portas, elevadores) e teleporte; quase tudo pode ser montado com o que existe. O que falta decidir é **como** a ilha nasce:
- a. salva como um "pacote de ilha" no repositório e carregada quando a ilha de boas-vindas é criada (vale para qualquer servidor novo); ou
- b. construída à mão por você dentro do jogo, na produção (mais rápido, mas fica só lá).

### 2. As ilhas oficiais com o que a descrição promete
Plaza, Tropical e Sandbox deveriam nascer pelo `template`: a praça com caminhos, árvores e bancos; a tropical com relevo, praia e palmeiras; a Sandbox como está, plana para construir. Ou então tirar a promessa das descrições.

### 3. Primeiro avatar com escolha
- Nascer **vestido**, com uma roupa básica.
- Na criação da conta, escolher entre pelo menos **dois corpos** (masculino e feminino), com cabelo e algumas roupas.
- Depende de arquivos: o guarda-roupa do homem padrão (3.6) e um corpo feminino com a mesma origem e licença. Sem eles, a alternativa é usar os corpos simples (`human_a`, `human_b`), que já têm camiseta, calça e tênis, como padrão para quem chega.

### 4. Tirar o técnico da entrada
Esconder "Código da ilha" atrás de um "Avançado" e deixar "Começar em" com nomes amigáveis ("Ilha de Boas-vindas", "Último lugar").

### 5. Dar motivo para voltar e encontrar gente
- Na chegada, um painel "**Acontecendo agora**" com os lugares onde há gente.
- Eventos com hora marcada no beta fechado: as pessoas precisam se encontrar para o jogo fazer sentido.

## Proposta de ordem
1. Decidir a forma da ilha de boas-vindas (1-a ou 1-b) e montá-la.
2. O primeiro avatar vestido. Já com os corpos simples, se os arquivos do 3.6 demorarem.
3. A entrada sem o técnico (pequeno).
4. As ilhas oficiais pelo `template`.
5. "Acontecendo agora" e o beta fechado com horários.

Todos os itens 1 a 4 mudam o que a API cria (ilhas, roupa inicial). Por isso pedem implantação da API, autorizada por você, além de um cliente novo.
