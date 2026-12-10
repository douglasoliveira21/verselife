// The frame of the panel: the entrance, the menu (the administration only for who is an administrator) and which page is on screen.

import { session, resume, login, logout, whenExpired, verifyAdmin } from "./api.js";
import { el, button, field, input, card, heading, empty, icon, toast, releasePictures } from "./ui.js";
import { home, profile, security } from "./views/account.js";
import { wallet } from "./views/wallet.js";
import { islands, social, inventory } from "./views/world.js";
import { download } from "./views/download.js";
import { dashboard } from "./admin/dashboard.js";
import { users, user, groups, group } from "./admin/people.js";
import { logs, adminIslands, moderation } from "./admin/records.js";
import { economy } from "./admin/economy.js";
import { release } from "./admin/release.js";
import { library } from "./admin/library.js";

const ACCOUNT = [["inicio", "Início", "home", home], ["perfil", "Perfil", "user", profile], ["seguranca", "Segurança", "lock", security], ["carteira", "Carteira", "coin", wallet],
  ["ilhas", "Ilhas e terrenos", "island", islands], ["social", "Social", "people", social], ["inventario", "Inventário", "bag", inventory], ["baixar", "Baixar o jogo", "download", download]];
const ADMIN = [["admin", "Painel", "chart", dashboard], ["admin/usuarios", "Usuários", "people", users], ["admin/grupos", "Grupos", "people", groups], ["admin/ilhas", "Ilhas", "island", adminIslands],
  ["admin/moderacao", "Moderação", "flag", moderation], ["admin/economia", "Economia", "coin", economy], ["admin/biblioteca", "Biblioteca", "bag", library], ["admin/logs", "Registros", "list", logs], ["admin/versao", "Versão do jogo", "box", release]];
const DETAIL = { "admin/usuarios": user, "admin/grupos": group };

const root = document.getElementById("app");
let turn = 0, main = null, shell = null;

// ---- theme: follows the computer until the person chooses; the choice lasts while the tab does ----
const chosen = sessionStorage.getItem("lv.theme"); if (chosen) document.documentElement.dataset.theme = chosen;
const dark = () => (document.documentElement.dataset.theme || (matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light")) === "dark";
function themeButton() {
  const control = button(dark() ? "Tema claro" : "Tema escuro", () => {
    const next = dark() ? "light" : "dark"; document.documentElement.dataset.theme = next; sessionStorage.setItem("lv.theme", next);
    control.replaceWith(themeButton());
  }, "small", dark() ? "sun" : "moon");
  return control;
}

const route = () => decodeURIComponent(location.hash.replace(/^#\/?/, ""));

function entrance(message = "") {
  turn++; releasePictures(); shell = null;
  const name = input({ autocomplete: "username", required: true, name: "login" }), password = input({ type: "password", autocomplete: "current-password", required: true, name: "password" });
  const status = el("p", { class: "error-line", role: "alert" }, message);
  const enter = el("button", { type: "submit", class: "btn primary" }, "Entrar");
  const form = el("form", {
    onsubmit: async event => {
      event.preventDefault(); enter.disabled = true; status.textContent = "";
      try { await login(name.value.trim(), password.value); password.value = ""; if (!route() || route() === "baixar") location.hash = "#/inicio"; draw(); }
      catch (error) { status.textContent = error.message; enter.disabled = false; }
    },
  }, field("Usuário ou e-mail", name), field("Senha", password), enter, status);
  root.replaceChildren(el("div", { class: "entrance" }, card(null, el("p", { class: "brand" }, "LifeVerse"), el("p", { class: "muted" }, "Entre com a mesma conta do jogo."), form,
    el("p", { class: "links" }, el("a", { href: "#/baixar" }, "Baixar o jogo")))));
  name.focus();
}

function frame() {
  const links = (list) => list.map(([id, label, symbol]) => el("a", { href: "#/" + id, "data-route": id }, icon(symbol), el("span", {}, label)));
  const display = session.user.displayName || session.user.username;
  const side = el("nav", { class: "side", "aria-label": "Menu" }, el("p", { class: "brand" }, "LifeVerse"), el("h3", {}, "Minha conta"), links(ACCOUNT),
    session.isAdmin ? [el("h3", {}, "Administração"), links(ADMIN)] : null, el("div", { class: "spacer" }),
    el("div", { class: "who" }, el("span", { class: "face" }, display.slice(0, 1).toUpperCase()), el("div", {}, el("b", {}, display), el("small", {}, session.isAdmin ? "Administrador" : "@" + session.user.username))),
    el("div", { class: "actions" }, themeButton(), button("Sair", async () => { await logout(); location.hash = ""; entrance(); }, "small", "out")));
  main = el("main", { id: "main", tabindex: "-1" });
  const open = button("Menu", () => shell.classList.toggle("open"), "small", "menu");
  shell = el("div", { class: "shell" }, el("div", { class: "topbar" }, el("p", { class: "brand" }, "LifeVerse"), open), side, main);
  side.addEventListener("click", event => { if (event.target.closest("a")) shell.classList.remove("open"); });
  root.replaceChildren(shell);
}

/** The page the administrator sees until the MFA code of the server is given. */
function secondStep(page) {
  const code = input({ type: "password", required: true, name: "mfa" }), go = el("button", { type: "submit", class: "btn primary" }, "Confirmar");
  page.show(heading("Área do administrador", "Falta o segundo passo."), card("Código MFA", el("form", {
    onsubmit: async event => {
      event.preventDefault(); go.disabled = true;
      try { await verifyAdmin(code.value.trim()); code.value = ""; draw(); } catch (error) { toast(error.message, "bad"); go.disabled = false; }
    },
  }, field("Código MFA do servidor", code, "Pedido uma vez enquanto a página está aberta. Ele não é guardado."), el("div", { class: "actions end" }, go))));
  code.focus();
}

async function draw() {
  const path = route();
  if (!session.user) { if (path === "baixar") return anonymousDownload(); return entrance(); }
  if (!shell) frame();
  const mine = ++turn; releasePictures();
  const [section, ...rest] = path.split("/");
  const key = section === "admin" ? ["admin", rest[0]].filter(Boolean).join("/") : section || "inicio";
  const id = section === "admin" ? rest[1] : rest[0];
  const entry = ACCOUNT.concat(ADMIN).find(([name]) => name === key);
  for (const link of shell.querySelectorAll("a[data-route]")) { if (link.dataset.route === key) link.setAttribute("aria-current", "page"); else link.removeAttribute("aria-current"); }

  const target = main;
  const page = { id, show: (...nodes) => { if (mine === turn) target.replaceChildren(...nodes.flat().filter(Boolean)); }, reload: () => draw(), current: () => mine === turn };
  if (!entry || (section === "admin" && !session.isAdmin)) { document.title = "LifeVerse · Painel"; page.show(heading("Página não encontrada"), card(null, empty("Esta página não existe ou não é da sua conta."))); return; }
  if (section === "admin" && !session.verified) { secondStep(page); return; }
  const view = id && DETAIL[key] ? DETAIL[key] : entry[3];
  try { await view(page); }
  catch (error) { if (session.user) page.show(heading(entry[1]), card("Não foi possível mostrar", el("p", { class: "bad" }, error.message), button("Tentar de novo", () => draw(), "primary"))); }
  document.title = entry[1] + " · LifeVerse";
}

function anonymousDownload() {
  const mine = ++turn; shell = null;
  const box = el("main", {}); root.replaceChildren(box);
  const page = { show: (...nodes) => { if (mine === turn) box.replaceChildren(...nodes.flat().filter(Boolean), el("p", {}, el("a", { href: "#/" }, "Entrar na minha conta"))); } };
  download(page).catch(error => page.show(heading("Baixar o jogo"), card(null, el("p", { class: "bad" }, error.message))));
}

whenExpired(() => entrance("Sua sessão acabou. Entre de novo."));
addEventListener("hashchange", draw);
resume().catch(() => false).then(draw);
