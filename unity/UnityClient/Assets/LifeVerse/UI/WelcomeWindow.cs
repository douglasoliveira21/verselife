using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Unity.Avatar;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>
    /// "Primeiros passos": the tutorial that covers the whole screen the first time someone enters an island, and again from Ajuda > Primeiros passos. A big card over the world, dimmed behind it:
    /// on the left a coloured poster with the drawing of the chapter and its number, on the right the title, one sentence and the moves of the chapter, each with its keys drawn as keycaps (the keys
    /// the person has now, not the defaults). Ten chapters: welcome, walking, camera, flying and swimming, talking, gestures, buying, building, inventory and looks, exploring. A rail of the chapters
    /// lets the person jump to any of them; "Pular tutorial" closes it. Closing it with "Não mostrar ao entrar" ticked, or after the last page, keeps it from opening by itself.
    /// It is still a <see cref="FloatingWindow"/> (Esc, the window list and the self-check treat it as one), only spread over the whole window layer, without a title bar.
    /// </summary>
    public sealed class WelcomeWindow : FloatingWindow
    {
        /// <summary>One move of a chapter: the keys (or, with <see cref="Icon"/>, a drawing) and what it does. In the keys, "+" joins two keys pressed together and "/" means "or"; a key that starts with "~" is written as words, not as a keycap (a mouse action).</summary>
        public readonly struct Step
        {
            public readonly string[] Keys; public readonly string Icon; public readonly string Text;
            public Step(string text, string icon = null, params string[] keys) { Text = text; Icon = icon; Keys = keys ?? Array.Empty<string>(); }
        }

        /// <summary>A chapter: its name on the rail, the drawing, the colour of the poster, the title, one sentence and the moves.</summary>
        public sealed class Chapter
        {
            public string Name, Icon, Tone, Title, Lead; public Step[] Steps;
        }

        private readonly Chapter[] _pages = Pages();
        private readonly VisualElement _card, _poster, _medal, _steps, _rail, _content; private readonly Icon _art; private readonly Label _eyebrow, _number, _of, _kicker, _title, _lead, _posterName;
        private readonly Button _back, _next, _skip; private readonly Toggle _quiet; private readonly List<Button> _chapters = new List<Button>();
        private bool _readAll;
        public int Page { get; private set; }
        public int PageCount => _pages.Length;
        public string PageText { get; private set; } = "";
        public Toggle DoNotShow => _quiet;
        public VisualElement Card => _card;

        public WelcomeWindow(UiRoot ui, bool done, Action<bool> closed) : base(ui, "welcome", "Primeiros passos", 1000f, -1f, Vector2.zero)
        {
            AddToClassList("lv-tutorial"); Bar.style.display = DisplayStyle.None; if (this.Q("window-shadow") is { } shadow) shadow.style.display = DisplayStyle.None;
            style.left = 0; style.top = 0; style.right = 0; style.bottom = 0; style.width = StyleKeyword.Auto; style.height = StyleKeyword.Auto;
            Body.AddToClassList("lv-tutorial-veil");
            Body.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());   // nothing behind the veil is clicked while the tutorial is open

            _card = new VisualElement { name = "tutorial-card" }; _card.AddToClassList("lv-tutorial-card"); Body.Add(_card);

            // the poster: drawing, chapter number
            _poster = new VisualElement { name = "tutorial-poster" }; _poster.AddToClassList("lv-tutorial-poster"); _card.Add(_poster);
            _eyebrow = UiKit.Text("PRIMEIROS PASSOS", "lv-tutorial-eyebrow", "lv-bold"); _poster.Add(_eyebrow);
            var stage = new VisualElement(); stage.AddToClassList("lv-tutorial-stage"); _poster.Add(stage);
            _medal = new VisualElement { name = "tutorial-medal" }; _medal.AddToClassList("lv-tutorial-medal"); _art = new Icon("move", 116) { name = "tutorial-art" }; _art.AddToClassList("lv-tutorial-art"); _medal.Add(_art); stage.Add(_medal);
            _posterName = UiKit.Text("", "lv-tutorial-poster-name"); stage.Add(_posterName);
            var count = new VisualElement(); count.AddToClassList("lv-tutorial-count"); _number = UiKit.Text("01", "lv-tutorial-number"); _of = UiKit.Text("de " + _pages.Length, "lv-tutorial-of", "lv-bold"); count.Add(_number); count.Add(_of); _poster.Add(count);

            // the page
            _content = new VisualElement { name = "tutorial-content" }; _content.AddToClassList("lv-tutorial-content"); _card.Add(_content);
            var close = UiKit.Button("", Close); close.name = "tutorial-close"; close.tooltip = "Fechar o tutorial"; close.AddToClassList("lv-round"); close.AddToClassList("lv-tutorial-close"); close.Add(new VarandaIcon("close", 13)); _content.Add(close);
            _kicker = UiKit.Text("", "lv-tutorial-kicker", "lv-bold"); _content.Add(_kicker);
            _title = UiKit.Text("", "lv-tutorial-title"); _content.Add(_title);
            _lead = UiKit.Text("", "lv-tutorial-lead"); _content.Add(_lead);
            _steps = new VisualElement { name = "tutorial-steps" }; _steps.AddToClassList("lv-tutorial-steps"); _content.Add(_steps);
            _content.Add(UiKit.Spacer());

            _rail = new VisualElement { name = "tutorial-rail" }; _rail.AddToClassList("lv-tutorial-rail"); _content.Add(_rail);
            for (var i = 0; i < _pages.Length; i++)
            {
                var at = i; var dot = UiKit.Button("", () => Show(at)); dot.name = "tutorial-chapter-" + i; dot.tooltip = _pages[i].Name; dot.AddToClassList("lv-tutorial-chapter"); dot.Add(new Icon(_pages[i].Icon, 18)); _rail.Add(dot); _chapters.Add(dot);
            }

            var foot = new VisualElement(); foot.AddToClassList("lv-tutorial-foot"); _content.Add(foot);
            _quiet = UiKit.Check("Não mostrar ao entrar", done, _ => { }); _quiet.name = "tutorial-quiet"; foot.Add(_quiet); foot.Add(UiKit.Spacer());
            _skip = UiKit.Button("Pular tutorial", Close, "lv-btn"); _skip.name = "tutorial-skip"; _skip.AddToClassList("lv-btn-flat"); _skip.AddToClassList("lv-tutorial-skip"); foot.Add(_skip);
            _back = UiKit.Button("Voltar", () => Show(Page - 1)); _back.name = "tutorial-back"; _back.AddToClassList("lv-tutorial-nav"); foot.Add(_back);
            _next = UiKit.Button("Próximo", Next, "lv-btn"); _next.name = "tutorial-next"; _next.AddToClassList("lv-btn-secondary"); _next.AddToClassList("lv-tutorial-nav"); _next.AddToClassList("lv-tutorial-go"); foot.Add(_next);

            Closed += () => closed?.Invoke(_quiet.value || _readAll);
            RegisterCallback<AttachToPanelEvent>(_ => { RemoveFromClassList("lv-tutorial-shown"); schedule.Execute(() => AddToClassList("lv-tutorial-shown")).ExecuteLater(30); });
            Show(0);
        }

        public void Next() { if (Page >= _pages.Length - 1) Close(); else Show(Page + 1); }

        public void Show(int page)
        {
            Page = Mathf.Clamp(page, 0, _pages.Length - 1); var p = _pages[Page]; var last = Page == _pages.Length - 1; _readAll |= last;
            foreach (var tone in new[] { "sea", "clay", "wood", "dusk", "sun", "hero" }) _poster.EnableInClassList("lv-tone-" + tone, p.Tone == tone);
            _art.Name = p.Icon; _number.text = (Page + 1).ToString("00"); _kicker.text = Page == 0 ? "Bem-vindo" : "Capítulo " + (Page + 1) + "  ·  " + p.Name; _title.text = p.Title; _lead.text = p.Lead; _posterName.text = Page == 0 ? "LifeVerse" : p.Name;
            _steps.Clear(); foreach (var step in p.Steps) _steps.Add(StepRow(step)); _steps.EnableInClassList("lv-tutorial-icons-only", p.Steps.All(s => s.Keys.Length == 0));
            for (var i = 0; i < _chapters.Count; i++) { _chapters[i].EnableInClassList("lv-tutorial-chapter-now", i == Page); _chapters[i].EnableInClassList("lv-tutorial-chapter-seen", i < Page); }
            _back.SetEnabled(Page > 0); _next.text = last ? "Começar a jogar" : Page == 0 ? "Começar o tutorial" : "Próximo"; _skip.style.display = last ? DisplayStyle.None : DisplayStyle.Flex;
            PageText = p.Title + "\n" + p.Lead + "\n" + string.Join("\n", p.Steps.Select(s => string.Join(" ", s.Keys.Select(k => k.TrimStart('~'))) + " " + s.Text));
            _content.RemoveFromClassList("lv-tutorial-turn"); _content.schedule.Execute(() => _content.AddToClassList("lv-tutorial-turn")).ExecuteLater(10);
        }

        private static VisualElement StepRow(Step step)
        {
            var row = new VisualElement(); row.AddToClassList("lv-tutorial-step");
            var keys = new VisualElement(); keys.AddToClassList("lv-tutorial-keys"); row.Add(keys);
            if (step.Icon != null) { var spot = new VisualElement(); spot.AddToClassList("lv-tutorial-spot"); spot.Add(new Icon(step.Icon, 24)); keys.Add(spot); }
            foreach (var key in step.Keys)
            {
                if (key == "+" || key == "/") { keys.Add(UiKit.Text(key == "+" ? "+" : "ou", "lv-tutorial-join", "lv-bold")); continue; }
                if (key.StartsWith("~", StringComparison.Ordinal)) { keys.Add(UiKit.Text(key.Substring(1), "lv-tutorial-mouse", "lv-bold")); continue; }
                var cap = UiKit.Text(key, "lv-tutorial-cap", "lv-bold"); if (key.Length > 1) cap.AddToClassList("lv-tutorial-cap-wide"); keys.Add(cap);
            }
            var text = UiKit.Text(step.Text, "lv-tutorial-what"); row.Add(text);
            return row;
        }

        /// <summary>The name of a key as it is written on the keycap (the side of Shift and Ctrl is left out).</summary>
        public static string Cap(Key key) => KeyBindings.KeyName(key).Replace(" esquerdo", "").Replace(" direito", "");
        private static string K(GameAction action) => Cap(KeyBindings.Of(action));

        public static Chapter[] Pages()
        {
            Chapter C(string name, string icon, string tone, string title, string lead, params Step[] steps) => new Chapter { Name = name, Icon = icon, Tone = tone, Title = title, Lead = lead, Steps = steps };
            Step S(string text, params string[] keys) => new Step(text, null, keys);
            Step I(string icon, string text) => new Step(text, icon);
            return new[]
            {
                C("Bem-vindo", "people", "hero", "Um mundo para viver, criar e se encontrar",
                    "O LifeVerse continua existindo quando você sai. Cada ilha é de alguém, e tudo o que você vê foi feito por pessoas como você. Em dois minutos você aprende o essencial.",
                    I("move", "Ande, corra, voe e nade por ilhas cheias de gente."),
                    I("chat", "Converse por texto ou voz, faça amigos e entre em grupos."),
                    I("coin", "Compre roupas, casas e objetos com VerseCoin (VC$)."),
                    I("hammer", "Construa o seu lugar e mude o terreno como quiser.")),
                C("Andar e correr", "move", "sea", "Andar e correr",
                    "Você anda para onde a câmera olha. Comece devagar e, quando pegar o jeito, corra.",
                    S("andam para frente, para os lados e para trás (as setas também servem)", K(GameAction.Forward), K(GameAction.Left), K(GameAction.Back), K(GameAction.Right)),
                    S("segure para correr", K(GameAction.Run)),
                    S("pula", K(GameAction.Jump)),
                    S("leva você até o ponto", "~Duplo clique no chão"),
                    S("senta e levanta; " + K(GameAction.Vehicle) + " entra e sai do carro", K(GameAction.Sit))),
                C("Câmera", "camera", "wood", "Olhar em volta",
                    "A câmera segue você de perto. Gire, aproxime e veja tudo pelos seus próprios olhos.",
                    S("gira a câmera", "~Botão direito", "+", "~arrastar"),
                    S("aproxima e afasta", "~Roda do mouse"),
                    S("alterna para a primeira pessoa", K(GameAction.FirstPerson)),
                    S("põe a câmera de volta atrás de você", K(GameAction.CameraReset)),
                    S("olha para uma pessoa ou um objeto", "~Duplo clique nele")),
                C("Voar e nadar", "wing", "sea", "Voar e nadar",
                    "Aqui todo mundo voa. Suba para ver a ilha de cima e mergulhe no mar que cerca cada ilha.",
                    S("liga e desliga o voo", K(GameAction.Fly)),
                    S("sobe; " + K(GameAction.Descend) + " desce (e pousa no chão)", K(GameAction.Jump)),
                    S("segure para voar rápido", K(GameAction.Run)),
                    S("você nada sozinho: é só entrar no mar", "~Na água")),
                C("Conversar", "chat", "clay", "Conversar com quem está perto",
                    "Quem está perto lê o que você escreve e ouve o que você fala. Diga oi: todo mundo aqui já foi novo um dia.",
                    S("abre a conversa; escreva e aperte Enter para enviar", K(GameAction.Chat)),
                    S("sai da conversa e volta a andar", "Esc"),
                    S("segure para falar com a voz", K(GameAction.Talk)),
                    S("conversas privadas e de grupos", "Ctrl", "+", "T"),
                    S("amigos, grupos e quem está perto ficam no menu Comunicar", "~Menu Comunicar")),
                C("Gestos", "hand", "clay", "Acenar, dançar e aplaudir",
                    "Um gesto diz muito. Use-os para cumprimentar quem chega ou animar uma festa.",
                    S("abre a roda de gestos e ações", K(GameAction.Radial)),
                    S("acena", K(GameAction.Wave)),
                    S("dança; " + K(GameAction.Applaud) + " aplaude", K(GameAction.Dance)),
                    S("cumprimenta; " + K(GameAction.Laugh) + " ri; " + K(GameAction.Point) + " aponta", K(GameAction.Greet)),
                    S("numa pessoa: perfil, mensagem, teleporte e mais", "~Botão direito")),
                C("Comprar", "coin", "sun", "Comprar com VerseCoin",
                    "VerseCoin (VC$) é o dinheiro do LifeVerse. Seu saldo fica sempre no alto da tela.",
                    S("sobre um objeto à venda: escolha Comprar", "~Botão direito"),
                    S("Mercado e anúncios: roupas, casas e objetos de todo mundo", "~Menu Eu"),
                    S("Carteira: saldo, recibos e Comprar VerseCoin", "~Carteira"),
                    S("terrenos e casas para comprar ou alugar", "~Mercado imobiliário"),
                    S("o que você compra vai para o seu inventário", "Ctrl", "+", "I")),
                C("Construir", "hammer", "wood", "Construir e moldar o terreno",
                    "Crie casas, móveis e o que imaginar, e mude o chão: suba morros, abra lagos e pinte grama ou areia.",
                    S("abre as ferramentas de construção", K(GameAction.Build)),
                    S("abre as ferramentas de terreno", K(GameAction.Terrain)),
                    S("escolhe um objeto; arraste as setas para mover", "~Clique"),
                    S("desfaz o último passo; Ctrl + D duplica", "Ctrl", "+", "Z"),
                    S("só o dono, ou quem tem permissão, muda um lugar", "~Terreno")),
                C("Inventário e visual", "bag", "dusk", "Seu inventário e o seu visual",
                    "Tudo o que é seu fica no inventário: roupas, objetos, texturas, scripts e notas.",
                    S("abre o inventário", "Ctrl", "+", "I"),
                    S("arraste um objeto do inventário para o mundo", "~Arrastar"),
                    S("o que você está vestindo, seus visuais e o corpo", "Ctrl", "+", "O"),
                    S("muda a forma do corpo: altura, rosto e mais", "~Menu Avatar")),
                C("Explorar", "globe", "sea", "Explorar o mundo",
                    "Cada ilha é um lugar diferente. Descubra onde as pessoas estão e vá até lá num instante.",
                    S("mapa do mundo: clique numa ilha e teleporte", "Ctrl", "+", "M"),
                    S("busca pessoas, lugares e muito mais", "Ctrl", "+", "F"),
                    S("tira uma foto; F12 tira sem a interface", "Ctrl", "+", "Shift", "+", "S"),
                    S("este tutorial fica em Ajuda > Primeiros passos", "~Menu Ajuda")),
            };
        }
    }
}
