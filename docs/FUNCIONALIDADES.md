# LifeVerse: tudo o que o jogo tem hoje

Levantado em 10/12/2026, com o jogo **0.9.16** e o servidor de ilha **0.9.16** no ar. As fontes foram a documentação de cada área e o código do jogo.

O LifeVerse é um mundo 3D social, no estilo do Second Life. Cada pessoa tem um avatar, visita ilhas, conversa, constrói, compra e vende, programa objetos e cuida das próprias ilhas e terrenos. Ele tem três partes:
- o **jogo para Windows**, feito em Unity;
- os **servidores de ilha**, que simulam cada ilha;
- a **plataforma**, que é a API e o banco, mais o **painel web**.

O fim do documento diz o que ainda não existe ou ainda não está no ar.

---

## 1. Entrar no jogo

- **Instalador para Windows**, com ícone e atalho.
- **Atualização automática:**
  - na entrada, o jogo vê se há versão nova;
  - a atualização pode ser obrigatória ou opcional;
  - o jogo baixa, confere o SHA-256, instala em silêncio e reabre sozinho;
  - ele reconfere a cada minuto e avisa se uma tentativa não instalou.
- **Verificar arquivos do jogo:** confere cada arquivo instalado contra a lista do pacote.
- **Tela de entrada:**
  - fundo panorâmico e show de luzes, com seis fachos e pontos subindo;
  - música, que pode ser desligada;
  - estado dos servidores ("Online" ou "Indisponíveis"), lido de verdade a cada 20 s;
  - faixa de notícias.
- **Conta:**
  - entrar com usuário ou e-mail e senha;
  - "Lembrar senha neste computador", guardada selada pelo Windows e nunca em texto;
  - criar conta.
- **"Esqueceu sua senha?"** explica que a recuperação por e-mail ainda não existe.
- **Para onde ir:** "Onde parei", que é o último lugar ou a Ilha de Boas-vindas, ou uma ilha escolhida pelo código.
- **Carregamento inteligente:** antes de entrar, o jogo baixa os modelos e imagens perto do ponto de chegada e mostra quantos MB faltam. O resto vem depois. Tudo fica guardado em disco pelo hash, então nada se baixa duas vezes.
- **Primeiros passos:** um tutorial grande na primeira entrada, que também fica na Ajuda e mostra as teclas que a pessoa usa.
- **Ilha de Boas-vindas:** um atalho em Mundo leva até ela.

## 2. Avatar

### 2.1 Corpo e aparência
- **Corpos:**
  - corpo simples, com rosto ajustável (nariz, boca, queixo, sobrancelhas, largura da cabeça);
  - o homem padrão do LifeVerse, com esqueleto;
  - corpo próprio enviado pela pessoa em GLB, com o relatório das checagens.
- **Forma, como o Edit Shape do Second Life:** 65 controles em 10 grupos (corpo, cabeça, olhos, orelhas, nariz, boca, queixo, tronco, pernas e outros). Eles mudam o corpo, e as roupas acompanham.
- **Pele:**
  - cor e brilho;
  - imagens por região do corpo.
- **Camadas sobre o corpo, também em corpos importados:**
  - tatuagem;
  - camada universal;
  - máscara alfa, que esconde partes do corpo.
- **Formas e peles salvas** viram itens do inventário, e vestir troca a forma toda.
- **Estúdio do avatar:**
  - **Visuais salvos:** salvar, vestir, copiar, compartilhar por um código de 8 letras e trazer o de outra pessoa pelo código.
  - **Roupas próprias:** peças rígidas presas a um osso (chapéu, óculos, mochila) e roupas com esqueleto, que dobram com o corpo e são reencaixadas no corpo de quem veste.
  - **Sliders do corpo** num corpo próprio: altura, ombros, tronco, braços, pernas e cabeça.
  - **Animações próprias:** enviar clipes e escolher uma animação para cada um dos 18 estados (parado, andar, correr, pular, sentar, gestos e outros).
  - **Espelho:** a câmera fica de frente para o avatar enquanto ele é editado.
- **Variações de animação do jogo:** relaxado, atento, alegre, cansado, disparada, aceno grande, reverência, riso e outras.
- **Os outros veem na hora** a roupa, o corpo, o anexo ou a animação trocados.
- **Placa de nome:**
  - nome e ponto de presença (online, ausente, ocupado);
  - ondas quando a pessoa fala;
  - título do grupo ativo acima do nome;
  - pode ser escondida, a sua e a dos outros.
- **Primeira pessoa:** o corpo inteiro aparece, menos a cabeça. Os olhos seguem a cabeça, também nadando.

### 2.2 Anexos
- **60 pontos do corpo**, escolhidos por região: cabeça, tronco, braços, pernas, especiais e tela.
- **Vestir no corpo:** objetos, construções do inventário e imagens (uma imagem vira uma placa).
- **Editar no corpo:**
  - setas, anéis e caixas para mover, girar e escalar;
  - números para digitar, passos, desfazer e refazer;
  - prévia enquanto se digita;
  - Salvar ou Cancelar.

### 2.3 HUDs de objeto, como no Second Life
- **Pôr na tela:** qualquer objeto, construção ou acessório seu pode ir para a tela em **8 pontos** (cantos, meios e centros). Vale pelo botão direito no mundo, pelo inventário ou por um script, com permissão.
- **Como fica na tela:** a HUD é o objeto 3D de verdade, em camada própria e com transparência. Ela recebe cliques por peça e roda os scripts do objeto.
- **Editar:** editor de HUD com posição, giro, escala e camada, e um menu de HUD.
- **Escolher o ponto:** um desenho da tela mostra os 8 pontos e quantas HUDs há em cada um.

## 3. Movimento

- **Andar e correr:**
  - correr com dois toques rápidos para a frente;
  - aceleração e parada naturais;
  - andar de costas e de lado, girar no lugar;
  - inclinação e cabeça na curva, respiração;
  - pés presos ao chão, também em ladeira.
- **Andar até um ponto:** duplo clique no chão. A pessoa para ao chegar, num obstáculo ou ao usar o teclado.
- **Pular:** impulso, corpo recolhido, queda livre e aterrissagem leve, média ou forte, com baque e poeira.
- **Agachar:** com teste de teto.
- **Voar:**
  - segurar pular começa o voo;
  - pairar, subir, descer (Ctrl) e voo rápido (14 m/s);
  - curva, freio, decolagem e pouso suave.
- **Nadar**, com braçadas.
- **Sentar:**
  - em cadeiras e objetos, com o assento decidido pela ilha;
  - no chão;
  - botão **Levantar** e tecla **X**;
  - câmera de sentado;
  - modos de assento que um script pode controlar.
- **Sons de movimento:** pisadas conforme o chão, vento no voo e braçadas na água.
- **Veículos:**
  - entrar no carro com E;
  - W/S para acelerar e dar ré, A/D para esterçar, Espaço para frear, E para sair;
  - o carro vazio freia sozinho;
  - os veículos são criados e programados por script.
- **Teleporte:**
  - para um ponto do mapa ou para um marco;
  - "Trazer para cá" e "Pedir para ir até" um amigo;
  - convites de teleporte, aceitos ou recusados;
  - voltar e avançar entre as ilhas visitadas;
  - a câmera lembra para onde olhava em cada ilha.
- **Gestos:** acenar, cumprimentar, dançar, aplaudir, rir, apontar e sentar no chão.

## 4. Câmera

- **Terceira pessoa:**
  - zoom pela roda e campo de visão ajustável;
  - ombro, altura, suavização e colisão com paredes;
  - balanço.
- **Primeira pessoa:** pela roda ou pelo menu.
- **Câmera livre com ALT, como no Second Life:**
  - ALT mostra a lupa; ALT com o botão esquerdo gira em volta do ponto clicado, e a roda aproxima;
  - CTRL+ALT gira nos dois sentidos, CTRL+ALT+SHIFT desliza o foco;
  - acompanha o que se mexe e não atravessa paredes;
  - 8 opções próprias.
- **Câmera solta (ALT+V):** as teclas movem a câmera e o avatar fica parado.
- **Foco por duplo clique** em pessoas e objetos (opção).
- **R** redefine a câmera.
- **Janelas Mover e Câmera**, com controles na tela.
- **Foto (F12):** salva em Imagens/LifeVerse, em PNG ou JPG, com ou sem a interface.

## 5. Mundo e ilhas

### 5.1 O que se vê
- **Céu:** dia e noite com sol e lua, nuvens, pôr do sol e neblina.
- **Mar:**
  - cor pela profundidade, ondas e espuma no raso;
  - reflexo do céu;
  - vista debaixo d'água.
- **Chão:** relevo esculpido e texturas por camada.
- **Tempo da ilha:**
  - limpo, nublado, chuva, neblina e tempestade;
  - **"Aleatório"**, em períodos de 20 minutos, igual para todos na ilha;
  - chuva com gotas e respingos, chão molhado, poças e personagem encharcado;
  - vento: nenhum no tempo limpo, brisa no nublado e na neblina, forte na tempestade.
- **Hora e clima só para você:** cada pessoa pode ver outra hora e outro clima na própria tela.
- **Luzes de objetos:** luz pontual, luz de face, cone, sombra, projetor com imagem e reflexos, com limites de quantas acendem.
- **Texto flutuante** sobre objetos, posto por scripts.
- **Renderização inteligente (LIRSS):**
  - desenho em lote pela GPU;
  - nível de detalhe por distância para objetos e avatares;
  - qualidade automática, que baixa o nível se os quadros caem.

### 5.2 Ilhas
- **Muitas ilhas:** cada uma tem o seu servidor, aberto quando alguém chega e fechado quando fica vazia.
- **Ilhas oficiais**, criadas pela plataforma, entre elas a de Boas-vindas.
- **Gerenciamento da ilha**, para o dono e a equipe. Os outros veem só para leitura. Seções:
  - **Geral:** nome, descrição, foto, categoria, classificação, idioma, aparecer na busca e no mapa, lotação, ponto de chegada.
  - **Acesso:** pública, só convidados ou fechada; liberar pessoas com prazo.
  - **Banimentos:** com motivo e prazo, e com filtros.
  - **Permissões:** dar e trocar por pessoa.
  - **Administração:** quem está na ilha, aviso para todos ou para uma pessoa, expulsar.
  - **Objetos e prims:** uso, por dono, detalhe de cada objeto e devolver.
  - **Física:** congelar e soltar.
  - **Desempenho:** gráficos de 1, 6 ou 24 horas e scripts que mais pesam.
  - **Ambiente:** hora, clima (fixo ou aleatório), neblina, luz, cor do céu e predefinições.
  - **Mídia:** música da ilha.
  - **Terreno:** versão, backups, restaurar e prévia do relevo.
  - **Reinicialização:** agora, em minutos ou num horário, com cancelar e histórico.
  - **Histórico e auditoria**, com o antes e o depois.
  - **Regras dos terrenos**, **Terrenos** e **Propriedade** (vender ou alugar a ilha inteira).
- **Conflito:** se outra pessoa salvou antes, a seção é relida e um aviso aparece.

### 5.3 Terrenos (parcelas)
- **Gerenciamento de terrenos:**
  - visão geral e mapa de parcelas colorido;
  - demarcar terrenos;
  - lista com filtros;
  - vendas e aluguéis, contratos, prims por terreno, acesso de grupos e histórico.
- **"Sobre este terreno":**
  - nome, descrição e imagem;
  - ponto de chegada e modo de teleporte;
  - comprar, alugar, renovar, encerrar, anunciar e transferir;
  - lista de acesso por pessoa e grupo;
  - quem constrói, scripts, voz, mídia e devolver objetos soltos;
  - histórico e auditoria.
- **Aluguel recorrente**, com renovação automática quando o dono permite.
- **Avisos imobiliários:** vencimentos e pagamentos.
- **Editar o relevo:** pelo menu do chão, para o dono ou quem tem permissão.
- **Voz desligada por terreno:** o microfone fecha ao entrar e aparece um aviso.
- **Música própria do terreno.**

### 5.4 Mapa
- **Mini-mapa:**
  - zoom pela roda e norte;
  - pode girar com a câmera;
  - coordenadas, nomes das pessoas e contorno das construções.
- **Mapa-múndi:**
  - ilhas e terrenos;
  - selos de eventos, destaques, favoritas e ilhas com amigos;
  - teleporte para um ponto.
- **Marcos (landmarks):** criar, atualizar, excluir e ir até eles.
- **Antes de viajar:** o servidor confere a chegada (terreno restrito, banido, ilha cheia ou fechada) e diz o motivo.

## 6. Construir

- **Janela de construção como a do Second Life:**
  - 5 modos: Foco, Mover, Editar, Criar e Terreno;
  - abas Geral, Objeto, Recursos, Textura e Conteúdo.
- **Criar:**
  - 7 formas básicas;
  - cria onde se clica, apoiado na face, com contorno amarelo;
  - opção "manter ferramenta".
- **Editar:**
  - contorno ciano e caixa de seleção que gira com o objeto;
  - setas para mover, anéis para girar e alças para esticar, de um lado, dos dois lados ou em proporção;
  - vários objetos de uma vez;
  - eixos do Mundo ou do Objeto;
  - grade, encaixe e passos;
  - números para digitar;
  - desfazer e arrasto ao vivo.
- **Durante a edição:** o braço do avatar aponta o objeto com um feixe de pontos, e os outros veem.
- **Trava de edição:** dois não editam o mesmo objeto ao mesmo tempo.
- **Faces e texturas:**
  - escolher uma face, ou várias com Shift;
  - num modelo importado, cada peça e cada parte solta vira face;
  - repetir, deslocar, girar e espelhar por face;
  - cor e PBR (aspereza, metal) por face;
  - copiar e colar o visual, e "Restaurar original";
  - 7 texturas do sistema (compensado, xadrez, tijolos, tábuas, listras, ruído, ladrilhos) ou imagens do inventário.
- **Recursos:**
  - luz, projetor e reflexo;
  - animação de um modelo importado (ligar, clipe, tocar, pausar, repetir, velocidade);
  - física do objeto.
- **Conteúdo:** o que há dentro do objeto, em pastas (scripts, objetos, sons, animações, imagens, texturas, materiais, notas). Também tem criar nota, abrir e ver as permissões.
- **Conjuntos (linksets):** várias peças formam um objeto.
- **Assentos:** a janela "Assentos…" define onde e como se senta.
- **Ação ao clicar:** tocar, sentar, pagar (com valor padrão e 4 botões rápidos) e outras.
- **Importar modelos:**
  - GLB, glTF e DAE (Collada); OBJ com MTL e imagens, convertido no computador;
  - TGA e BMP viram PNG;
  - janela como o "Upload Model" do Second Life: prévia 3D com arestas, colisor, esqueleto, pesos de pele e poses;
  - níveis de detalhe guardados, casco convexo, materiais e verificação de rigging;
  - preço antes do envio, hoje zero porque os envios estão grátis.
- **Física dos objetos:**
  - cair, rolar, quicar, peso e empilhar;
  - peças de um conjunto como um corpo só;
  - opções cinemático, gravidade e empurrável, e ver os colisores;
  - **Segurar** um objeto e soltar ou arremessar (G, Esc ou clique).
- **Arrastar do inventário** para o chão ou para dentro de um objeto.

## 7. Scripts (Lua)

- **Onde ficam:** scripts em objetos, no conteúdo, e em HUDs. Também existem como itens do inventário.
- **Editor de scripts:**
  - cores do código e números de linha;
  - completar com Ctrl+Espaço;
  - verificação pelo servidor com os erros por linha;
  - modelos prontos;
  - reiniciar, parar, pausar;
  - abas Console, Desempenho e Permissões;
  - depurar com linhas de parada, variáveis, passo, por cima e sair;
  - tamanho da letra e Tab ajustáveis.
- **O que um script pode fazer**, com 172 funções:
  - eventos (toque, timer, colisão, chat e outros);
  - mexer no objeto: posição, giro, escala, mover e girar animado, visibilidade, cor e transparência;
  - conjuntos;
  - chat e diálogos;
  - temporizadores e memória persistente;
  - regiões e permissões pedidas ao avatar;
  - áudio, física e HTTP (para endereços externos, com proteção);
  - economia (pagar e receber);
  - NPCs e veículos;
  - mídia;
  - animação de objeto e do avatar;
  - inventário do objeto;
  - sentar e controle do assento;
  - HUD de objeto e painéis HUD;
  - efeitos, terrenos e tempo.
- **Segurança:** os scripts rodam no servidor da ilha, com limites, e só o dono depura.

## 8. Inventário (completo, como no Second Life)

- **Janela "Meu inventário":**
  - árvore de pastas, que desenha só o que está na tela e abre pastas com milhares de itens sem travar;
  - até 3 janelas abertas, sincronizadas;
  - busca, filtros e ordem;
  - propriedades ao lado, com miniatura.
- **Pastas do sistema:** Roupas (com subpastas por tipo), Partes do corpo, Objetos, Imagens, Texturas, Sons, Animações, Gestos, Scripts, Notas, Marcos, Cartões de visita, Álbum de fotos, Configurações, Materiais, Itens recebidos, Roupa atual, Favoritos, Lixeira e outras.
- **Ações:**
  - menu do botão direito que muda conforme o tipo do item;
  - renomear, copiar, colar, mover, apagar, restaurar e esvaziar a lixeira;
  - propriedades, ponto de anexo, ligar e desligar gestos;
  - tocar uma animação, que os outros veem.
- **Links e aparências:** links para itens; uma aparência salva vira uma pasta de links e se veste de uma vez.
- **Vestir e anexar:** Vestir, Adicionar e Tirar.
- **Arrastar:**
  - para o próprio avatar, para vestir ou anexar;
  - uma imagem para uma face de objeto;
  - um item para o chão ou para dentro de um objeto;
  - para pastas.
- **Dar a outra pessoa:** um item ou uma pasta inteira. As ofertas chegam em "Itens recebidos".
- **Pré-visualizar:** modelo, textura, animação e som. Também mostra o conteúdo de uma construção.
- **Notas (notecards) e scripts** criados no inventário.
- **Pacote .zip:** vira uma pasta de itens.
- **Espaço e verificação:** cota, uso por tipo e conserto de problemas.
- **Direitos do item:** copiar, modificar e transferir, os seus e os de quem receber, com histórico.
- **Biblioteca:** itens públicos no pé da árvore, com **Copiar**. Ela é montada pelo painel.

## 9. Conversa e social

- **Chat:**
  - local, com alcance;
  - abas de conversa;
  - hora nas mensagens;
  - minimizar.
- **Conversas privadas:**
  - lista;
  - responder, editar (até 15 min), excluir para mim;
  - arquivar, fixar, silenciar e buscar;
  - entregue e lido.
- **Voz:**
  - falar segurando o botão, ou microfone aberto pelo cadeado;
  - voz espacial com distância de audição;
  - silenciar tudo;
  - indicadores de fala;
  - desligada por terreno.
- **Amigos:**
  - pedir, aceitar, recusar e cancelar;
  - favoritos e listas;
  - 7 permissões por amigo: ver online, onde está, ilha, teleportar, mensagens, convites e chamadas;
  - "Ir até" o amigo;
  - amigos no mapa, respeitando as permissões.
- **Pessoas:**
  - "Perto de você", com distância;
  - "Vistos recentemente";
  - "Amigos agora", com ilha e ponto.
- **Ações com uma pessoa**, pelo botão direito ou pela janela:
  - perfil e mensagem;
  - trazer e ir até;
  - amizade;
  - bloquear;
  - pagar;
  - dar um presente do inventário.
- **Casamento no jogo:** pedir com mensagem, aceitar e recusar.
- **Perfil:**
  - foto, capa, bio, "fora do jogo" e interesses;
  - feed com texto e imagem, para todos ou só amigos;
  - galeria;
  - conquistas com ícones;
  - estatísticas;
  - favoritos;
  - grupos e terrenos à mostra.
- **Privacidade e sessões:**
  - quem vê a presença, quem manda mensagem, quem convida para grupo e quem pede amizade;
  - bloqueados;
  - sessões abertas, com encerrar.
- **Presença:** online, ausente, ocupado ou invisível.
- **Denúncias:** de pessoas, lugares e mensagens, com categoria.

## 10. Grupos

- **Central de grupos:**
  - meus grupos e o grupo ativo, cujo título aparece sobre o nome;
  - descobrir grupos, com filtros;
  - convites e avisos;
  - criar um grupo em 4 passos.
- **Perfil do grupo:**
  - **Geral:** regras, fundador e imagem.
  - **Membros:** convidar, aprovar, silenciar, expulsar, banir e mudar o cargo.
  - **Cargos:** com 19 permissões cada.
  - **Avisos:** com prazo e fixar.
  - **Chat do grupo:** aberto, só equipe ou bloqueado com prazo, com 3 mensagens fixadas.
  - **Terrenos do grupo.**
  - **Economia:** baú com dar, retirar, congelar e extrato.
  - **Propostas e votações.**
  - **Eventos:** marcar, "vou" e cancelar.
  - **Loja:** produtos e lojas no mundo.
  - **Configurações:** banidos, histórico e passar a liderança.
- **Taxa de entrada** e grupos favoritos.

## 11. Economia e comércio

- **VerseCoin (VC$):**
  - saldo na barra, atualizado ao vivo;
  - resumo de 7, 30 ou 90 dias;
  - extrato com filtros e recibo de cada movimento;
  - enviar a alguém com mensagem;
  - limites por envio e por dia.
- **Comprar VerseCoin:** pacotes com bônus. Pagamento com dinheiro real ainda não está ligado (fim do documento).
- **Mercado:**
  - buscar, comprar e receber o item no inventário na mesma operação;
  - lojas no mundo, ligadas a ilhas;
  - vender itens.
- **Pagar a objetos e por scripts:** botão Pagar, com valores rápidos.
- **Imóveis:** comprar, vender e alugar terrenos e ilhas, com contratos.
- **Taxas da plataforma** configuráveis e mostradas antes da compra.
- **Envios grátis:** modelos, imagens e animações, por decisão do dono.

## 12. Busca e descoberta

- **Busca global, com 9 abas:** Para você, Tudo, Pessoas, Lugares (em grade de fotos), Eventos, Grupos, Itens, Lojas e Favoritos.
- **Recursos da busca:**
  - sugestões enquanto digita;
  - ordem e filtros (preço, criador, direitos, só gratuitos);
  - miniaturas.
- **Detalhes de um resultado:**
  - ir até lá;
  - perfil e ações;
  - participar do evento e pôr no calendário;
  - comprar ali mesmo;
  - favoritar;
  - copiar o link do jogo (`lifeverse://…`);
  - denunciar.
- **Para você:**
  - abrir um link do jogo;
  - últimas buscas;
  - interesses e recomendados;
  - lugares populares e onde a pessoa esteve.
- **Eventos:** criar, participar e calendário. O dono da ilha permite ou bloqueia eventos de convidados.

## 13. Avisos

- **Avisos ao vivo:**
  - sino com contagem;
  - central com as abas Todas, Grupos, Convites e Sistema;
  - busca e "só não lidas";
  - marcar como lido;
  - aceitar ou recusar convites.
- **O que chega por aviso:**
  - pedidos de amizade e avisos de amigos;
  - mensagens;
  - pagamentos recebidos;
  - mudanças no grupo, como expulsão ou cargo novo;
  - avisos imobiliários.
- **Não perturbe**, quantidade e tempo dos avisos na tela.

## 14. Interface

- **Visual Varanda:**
  - placa do lugar com os rostos de quem está perto;
  - busca, saldo, sino, relógio e conexão no alto;
  - barra com o próprio rosto;
  - conversa em balões;
  - mini-mapa em cartão-postal;
  - avisos em bilhetes;
  - papel claro de dia e escuro à noite.
- **Menu ⋮, organizado como o do Second Life:** Eu, Comunicar, Mundo, Construir, Conteúdo e Ajuda, com submenus e atalhos de teclado.
- **Menu do botão direito**, conforme o que está sob o cursor:
  - **no próprio avatar:** perfil, avatar, gestos, sentar no chão, primeira pessoa e inventário;
  - **numa pessoa:** perfil, mensagem, trazer, ir até, amizade, bloquear, pagar e zoom;
  - **num objeto:** tocar, sentar, segurar, zoom, scripts, editar, anexar à HUD e anexar ao avatar;
  - **no chão:** ir até, teleportar, editar terreno, sobre este terreno, gerenciar terrenos, construir aqui, olhar e copiar o local.
- **Menu radial (Q):** tamanho, opacidade e velocidade ajustáveis, com dicas.
- **Modos da interface:** completo, compacto e imersivo (F10 esconde tudo).
- **Barra de ferramentas:**
  - escolher os botões e a ordem, também arrastando;
  - pôr embaixo ou numa borda;
  - restaurar o padrão.
- **Janelas:**
  - minimizar e mudar o tamanho, que fica guardado;
  - encaixe nas bordas e entre janelas;
  - opacidade.
- **Teclado:**
  - teclas trocáveis;
  - Esc fecha;
  - Ctrl+F busca;
  - Tab e setas movem o foco.
- **Painel de desempenho:** quadros, ping, jitter e perda de pacotes.

## 15. Configurações

- **196 opções em 18 categorias,** com busca, ajuda em cada opção, "restaurar o padrão da categoria" e até 10 perfis salvos. As categorias incluem:
  - gráficos: predefinições, sombras, oclusão, reflexos, volumétricos, suavização, escala de renderização, resolução dinâmica, distância e qualidade automática;
  - tela;
  - câmera;
  - controles;
  - áudio: geral, música, efeitos, ambiente, mídia, sons da interface e voz;
  - avatares: quantos completos, distância e detalhe;
  - mundo: ondas, distância dos objetos e mídia externa;
  - mini-mapa e mapa;
  - chat;
  - avisos;
  - interface;
  - construção;
  - scripts;
  - rede: limite de download e reconectar sozinho;
  - desempenho: cache, CPU e GPU;
  - acessibilidade: reduzir movimento, legendas, alto contraste e texto maior;
  - privacidade;
  - avançado: diagnóstico e pastas.
- **Mudar a tela** pede confirmação e volta sozinho em 15 s.
- **Configurações e teclas** são guardadas na conta.

## 16. Painel web

- **Para todos:**
  - perfil;
  - segurança: trocar a senha, aparelhos e privacidade;
  - carteira e extrato;
  - ilhas, terrenos e contratos;
  - social;
  - consulta do inventário;
  - baixar o jogo.
- **Para administradores**, com código MFA:
  - números;
  - usuários (bloquear, senha, sessões, moedas) e grupos;
  - ilhas;
  - moderação de denúncias;
  - economia: resumo, carteiras para olhar, bloquear carteira, limites e ajustes com motivo;
  - registros;
  - **Biblioteca**;
  - **Versão do jogo**, para publicar a atualização.

## 17. Segurança e operação

- **O servidor manda:** movimento, construção, física, dinheiro e direitos dos itens são decididos pela ilha e pela API.
- **Proteções:** limites de frequência contra spam e flood, operações de dinheiro sem duplicar e proteção contra corridas.
- **Rede:** proteção de endereços nos scripts e nas mídias (só https e nada interno).
- **Arquivos:** um arquivo igual de outra conta não vira seu.
- **Auditoria** de mudanças na ilha, nos terrenos e nos grupos.

---

## O que ainda não existe ou não está no ar

- **Migrações Phase116 a Phase120 do inventário completo:** não foi confirmado que já estão aplicadas no banco. Sem elas, Biblioteca, links e itens recebidos dão erro.
- **Comprar VerseCoin com dinheiro real:** o caminho de compra existe, mas só com o provedor de teste. Nenhum provedor real (Mercado Pago, Asaas ou outro) está ligado.
- **Recuperar senha por e-mail:** não existe.
- **Voz em chamadas privadas e salas de voz:** adiadas pelo dono. A voz de hoje é a da ilha, por proximidade.
- **Editor visual de HUD**, para montar uma HUD de painéis do zero: não feito (as HUDs de objeto existem).
- **Guarda-roupa de peças prontas do homem padrão:** falta conseguir os arquivos.
- **Animações próprias nos corpos simples `human_a` e `human_b`:** só tocam em corpos com esqueleto.
- **Scripts trocando as animações do jogo:** só `wave` e `dance`, com a pessoa parada.
- **19 opções das Configurações** aparecem desligadas, com o motivo. Exemplos: tradução do chat, idioma do jogo, leitor de tela, relatório de erros e escolha da saída de áudio.
- **Na física:** os campos "Gravidade" e "Densidade" do painel estão desligados, e a velocidade não é salva.
- **No clima:** não chove dentro de casas, e os objetos não ficam molhados.
- **Plataformas:** só Windows. Não há Mac, Linux, celular nem navegador.
- **Teste com pessoas reais:** muita coisa foi testada só por testes automáticos. Ainda falta jogar de verdade com mouse e teclado, com várias pessoas na mesma ilha, nas áreas mais novas: HUDs, inventário completo, edição avançada, física, câmera ALT e social novo.
