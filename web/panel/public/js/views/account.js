// The person's own pages: the start, the profile, and security and privacy.

import { api, session, logout } from "../api.js";
import { el, heading, card, grid, stat, tag, button, field, input, select, table, photo, loading, attempt, toast, coins, number, date, dateTime, plural, icon } from "../ui.js";

const mine = () => "/api/v1/users/" + session.user.id;

export async function home(page) {
  page.show(heading("Olá, " + (session.user.displayName || session.user.username), "O seu LifeVerse fora do jogo."), loading());
  const [wallet, held, friends, release] = await Promise.all([
    api("/api/v1/economy/wallet"), api("/api/v1/properties/mine"), api("/api/v1/social/friends"), api("/api/v1/client/release?platform=windows"),
  ]);
  const summary = held.summary || {};
  const door = (hash, title, text, symbol) => el("a", { class: "tile door", href: hash }, el("h3", {}, icon(symbol), " ", title), el("p", {}, text));
  page.show(
    heading("Olá, " + (session.user.displayName || session.user.username), "O seu LifeVerse fora do jogo."),
    grid("stats", stat("Saldo", coins(wallet.availableCoins)), stat("Ilhas suas", number(summary.islands)), stat("Terrenos seus", number(summary.parcels)), stat("Amigos", number(friends.length)), stat("Versão do jogo", release.latest || "—")),
    grid("photos",
      door("#/perfil", "Perfil", "Sua capa, sua foto e o que os outros veem.", "user"), door("#/carteira", "Carteira", "Saldo e extrato das suas moedas.", "coin"),
      door("#/ilhas", "Ilhas e terrenos", "O que é seu no mundo.", "island"), door("#/baixar", "Baixar o jogo", release.latest ? "Versão " + release.latest + " para Windows." : "O instalador do jogo.", "download")),
  );
}

export async function profile(page) {
  const head = heading("Perfil", "Como as outras pessoas veem você.");
  page.show(head, loading());
  const p = await api(mine() + "/profile/full");
  const portrait = el("div", { class: "portrait" }, photo(p.hasCover ? mine() + "/profile/cover" : null, "image", "Capa do perfil"),
    el("div", { class: "small" }, photo(p.hasPhoto ? mine() + "/profile/photo" : null, "user", "Foto do perfil")));
  const stats = p.stats;
  const bio = el("textarea", { maxlength: "1000", value: p.bio || "" }), outside = el("textarea", { maxlength: "1000", value: p.firstLifeBio || "" }), interests = input({ maxlength: "300", value: p.interests || "" });
  const settings = p.settings || {};
  const checks = [["privateProfile", "Perfil privado"], ["hideStats", "Esconder as estatísticas"], ["hideAchievements", "Esconder as conquistas"], ["showFavorites", "Mostrar os favoritos"]].map(([key, label]) => {
    const box = input({ type: "checkbox" }); box.checked = !!settings[key]; return { key, box, row: el("label", { class: "check" }, box, el("span", {}, label)) };
  });
  const save = el("button", { type: "submit", class: "btn primary" }, "Salvar o perfil");
  const form = el("form", {
    onsubmit: event => {
      event.preventDefault();
      attempt(save, () => api("/api/v1/users/me/profile/details", { method: "PUT", body: { bio: bio.value, firstLifeBio: outside.value, interests: interests.value, ...Object.fromEntries(checks.map(c => [c.key, c.box.checked])) } }), "Perfil salvo.");
    },
  }, field("Sobre você", bio), field("Fora do jogo", outside), field("Interesses (separados por vírgula)", interests), checks.map(c => c.row), el("div", { class: "actions end" }, save));
  page.show(head, el("div", { class: "profile" },
    el("div", {}, portrait, el("p", { class: "muted" }, "A capa e a foto são trocadas dentro do jogo, em Meu perfil.")),
    el("div", {},
      card(null, el("h1", {}, p.displayName), el("p", { class: "muted" }, "@" + p.username + " · no LifeVerse desde " + date(p.joinedAt)),
        stats ? grid("stats", stat("Grupos", number(stats.groups)), stat("Terrenos", number(stats.parcels)), stat("À venda", number(stats.creations)), stat("Fotos", number(stats.pictures))) : null),
      card("Editar", form))));
}

const DEVICE = [[/LifeVerse|UnityPlayer/i, "Jogo LifeVerse"], [/Edg\//, "Navegador Edge"], [/Firefox\//, "Navegador Firefox"], [/Chrome\//, "Navegador Chrome"], [/Safari\//, "Navegador Safari"]];
export const device = agent => (DEVICE.find(([pattern]) => pattern.test(agent || "")) || [null, agent ? agent.slice(0, 60) : "Aparelho não informado"])[1];

export async function security(page) {
  const head = heading("Segurança e privacidade", "Sua senha, os aparelhos conectados e quem pode falar com você.");
  page.show(head, loading());
  const [open, privacy] = await Promise.all([api("/api/v1/auth/sessions"), api("/api/v1/users/me/privacy")]);

  const current = input({ type: "password", autocomplete: "current-password", required: true }), wanted = input({ type: "password", autocomplete: "new-password", required: true, minlength: "6", maxlength: "128" }),
    again = input({ type: "password", autocomplete: "new-password", required: true });
  const change = el("button", { type: "submit", class: "btn primary" }, "Trocar a senha");
  const password = el("form", {
    onsubmit: event => {
      event.preventDefault();
      if (wanted.value !== again.value) { toast("As duas senhas novas não são iguais.", "bad"); return; }
      attempt(change, async () => { await api("/api/v1/auth/password", { method: "POST", body: { currentPassword: current.value, newPassword: wanted.value } }); current.value = wanted.value = again.value = ""; page.reload(); },
        "Senha trocada. Os outros aparelhos foram desconectados.");
    },
  }, field("Senha atual", current), field("Senha nova", wanted, "De 6 a 128 caracteres, com maiúscula, minúscula e número."), field("Repita a senha nova", again), el("div", { class: "actions end" }, change));

  const sessions = table(["Aparelho", "Entrou em", "Último uso", ""], open.map(s => ({
    cells: [el("span", {}, device(s.device), " ", s.current ? tag("este", "good") : null), dateTime(s.signedInAt), dateTime(s.lastSeenAt),
      s.current ? "" : button("Desconectar", event => attempt(event.currentTarget, async () => { await api("/api/v1/auth/sessions/" + s.id, { method: "DELETE" }); page.reload(); }, "Aparelho desconectado."), "small danger")],
  })));
  const others = open.length > 1 ? button("Desconectar todos os outros", event => attempt(event.currentTarget, async () => { await api("/api/v1/auth/sessions", { method: "DELETE" }); page.reload(); }, "Os outros aparelhos foram desconectados."), "danger") : null;

  const three = [["everyone", "Todos"], ["friends", "Só amigos"], ["nobody", "Ninguém"]], two = [["everyone", "Todos"], ["nobody", "Ninguém"]];
  const choices = [["onlineVisibility", "Quem vê quando você está online", three], ["privateMessages", "Quem pode mandar mensagem", three], ["groupInvites", "Quem pode convidar para grupos", three], ["friendRequests", "Quem pode pedir amizade", two]]
    .map(([key, label, options]) => ({ key, label, control: select(options, privacy[key]) }));
  const keep = button("Salvar a privacidade", event => attempt(event.currentTarget, () => api("/api/v1/users/me/privacy", { method: "PUT", body: Object.fromEntries(choices.map(c => [c.key, c.control.value])) }), "Privacidade salva."), "primary");

  page.show(head, grid("two", card("Trocar a senha", password), card("Privacidade", choices.map(c => field(c.label, c.control)), el("div", { class: "actions end" }, keep))),
    card("Aparelhos conectados", el("p", { class: "muted" }, plural(open.length, "aparelho com a conta aberta", "aparelhos com a conta aberta") + "."), sessions, others));
}

export async function signOut() { await logout(); }
