// The security of the administration: one's own authenticator app and, for the security administrator, who holds which role.

import { api, session, endAdminStep } from "../api.js";
import { el, heading, card, button, field, input, table, loading, empty, toast, dateTime } from "../ui.js";
import { change } from "./actions.js";

export const ROLE_NAMES = { admin: "Administrador geral", finance: "Operador financeiro", auditor: "Auditor", payments: "Pagamentos", security: "Segurança" };
const ROLE_HINTS = {
  admin: "pessoas, grupos, ilhas, moderação, biblioteca, versão do jogo",
  finance: "ajusta, bloqueia e limita carteiras; aprova os ajustes grandes dos outros",
  auditor: "só lê: economia, conferência do livro contábil e registros",
  payments: "lê a economia (as telas de pagamento chegam na fase 5)",
  security: "quem tem qual papel, os autenticadores e os registros",
};
const names = roles => roles.length ? roles.map(r => ROLE_NAMES[r] || r).join(", ") : "nenhum papel";

export async function adminSecurity(page) {
  const head = heading("Segurança da administração", "O seu aplicativo autenticador e quem tem qual papel.");
  page.show(head, loading());
  const [mine, members] = await Promise.all([api("/api/v1/admin/mfa"), session.can("security") ? api("/api/v1/admin/security/members") : null]);
  page.show(head, authenticator(mine, page), el("p", { class: "muted" }, "Seus papéis nesta sessão: " + names(session.roles) + "."), members ? people(members, page) : null);
}

function authenticator(mine, page) {
  if (mine.enabled) return card("Meu aplicativo autenticador", el("p", { class: "good" }, "Ligado desde " + dateTime(mine.enabledAt) + "."),
    el("p", { class: "muted" }, "Para entrar na administração vale só o código do aplicativo. Trocou de celular? Peça para quem tem o papel de segurança zerar o seu autenticador e configure de novo."));
  const area = el("div", {});
  const start = button("Configurar o aplicativo", async () => {
    try { const setup = await api("/api/v1/admin/mfa/setup", { method: "POST" }); area.replaceChildren(confirming(setup, page)); start.remove(); }
    catch (error) { toast(error.message, "bad"); }
  }, "primary");
  return card("Meu aplicativo autenticador",
    el("p", {}, "Cada pessoa da administração usa um código próprio, que muda a cada 30 segundos, em vez do código único do servidor."),
    el("p", { class: "muted" }, "Serve qualquer aplicativo autenticador: Google Authenticator, Microsoft Authenticator, Authy, 1Password, Bitwarden."),
    mine.sharedCodeAllowed ? null : el("p", { class: "bad" }, "O código único do servidor já foi desligado."), el("div", { class: "actions" }, start), area);
}

function confirming(setup, page) {
  const code = input({ inputmode: "numeric", autocomplete: "one-time-code", maxlength: "6", required: true }), go = el("button", { type: "submit", class: "btn primary" }, "Ligar");
  const grouped = setup.secret.match(/.{1,4}/g).join(" ");
  return el("div", {},
    el("ol", {},
      el("li", {}, "No aplicativo, escolha adicionar uma conta e depois \"inserir uma chave de configuração\" (ou \"digitar a chave\")."),
      el("li", {}, "Nome da conta: LifeVerse. Chave: ", el("code", { class: "secret" }, grouped), ". Tipo: baseado em tempo."),
      el("li", {}, "Digite abaixo os 6 números que o aplicativo mostrar.")),
    el("p", { class: "muted" }, "No celular, este link também abre o aplicativo: ", el("a", { href: setup.uri }, "adicionar ao autenticador"), ". Não mostre a chave para ninguém."),
    el("form", {
      class: "row", onsubmit: async event => {
        event.preventDefault(); go.disabled = true;
        try {
          await api("/api/v1/admin/mfa/confirm", { method: "POST", body: { code: code.value.trim() } });
          toast("Autenticador ligado. Agora entre com o código do aplicativo.", "good"); endAdminStep(); page.reload();
        } catch (error) { toast(error.message, "bad"); go.disabled = false; }
      },
    }, field("Código do aplicativo", code), go));
}

function people(members, page) {
  const rows = members.map(m => ({
    member: m,
    cells: [m.username || m.userId, names(m.roles) + (m.allRolesByDefault ? " (todos, padrão)" : ""), m.authenticator ? "ligado" : "não", m.disabled ? el("span", { class: "bad" }, "desligada") : m.listed ? "ativa" : el("span", { class: "bad" }, "fora da lista do servidor")],
  }));
  return card("Pessoas da administração",
    el("p", { class: "muted" }, "Quem pode ser administrador é a lista LIFEVERSE_ADMIN_USER_IDS do servidor. Aqui se define o que cada pessoa da lista pode fazer. Toda mudança pede motivo e fica registrada, e a pessoa precisa entrar de novo."),
    rows.length ? table(["Pessoa", "Papéis", "Autenticador", "Situação"], rows, row => manage(row.member, page)) : empty("Ninguém na lista."),
    el("dl", { class: "roles" }, Object.entries(ROLE_NAMES).map(([key, label]) => [el("dt", {}, label), el("dd", {}, ROLE_HINTS[key])])));
}

function manage(m, page) {
  const name = m.username || m.userId, then = () => page.reload();
  const fields = Object.entries(ROLE_NAMES).map(([key, label]) => ({ name: "role_" + key, label, options: [["sim", "Sim"], ["nao", "Não"]], value: m.roles.includes(key) ? "sim" : "nao" }));
  const choice = el("div", { class: "actions" },
    button("Mudar papéis", () => change("Papéis de " + name, fields, "Salvar", answer => api(`/api/v1/admin/security/members/${m.userId}`, { method: "PUT", body: { roles: Object.keys(ROLE_NAMES).filter(key => answer["role_" + key] === "sim"), reason: answer.reason } }), "Papéis salvos.", then), "primary"),
    m.authenticator ? button("Zerar o autenticador", () => change("Zerar o autenticador de " + name, [], "Zerar", answer => api(`/api/v1/admin/security/members/${m.userId}/reset-mfa`, { method: "POST", body: { reason: answer.reason } }), "Autenticador zerado. A pessoa configura de novo ao entrar.", then)) : null,
    button(m.disabled ? "Religar" : "Desligar da administração", () => change((m.disabled ? "Religar " : "Desligar ") + name, [], "Confirmar", answer => api(`/api/v1/admin/security/members/${m.userId}/${m.disabled ? "enable" : "disable"}`, { method: "POST", body: { reason: answer.reason } }), m.disabled ? "Pessoa religada." : "Pessoa desligada da administração.", then)));
  document.getElementById("member-actions")?.remove();   // the choices for the person clicked show between the table and the list of roles
  const box = el("div", { id: "member-actions" }, el("h3", {}, name), choice);
  document.querySelector(".roles")?.before(box); box.scrollIntoView({ block: "nearest" });
}
