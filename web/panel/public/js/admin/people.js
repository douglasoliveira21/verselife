// People and groups, as the administration sees them.

import { api } from "../api.js";
import { el, heading, card, grid, stat, tag, button, field, input, select, table, tabs, pager, loading, empty, coins, number, date, dateTime, short } from "../ui.js";
import { change, sendMoney, blockWallet, limitWallet } from "./actions.js";
import { device } from "../views/account.js";

const SITUATION = { active: ["ativo", "good"], suspended: ["bloqueado", "bad"], banned: ["banido", "bad"] };
const situation = status => tag((SITUATION[status] || [status])[0], (SITUATION[status] || [])[1]);
const find = { q: "", status: "", page: 1 }, found = { q: "", page: 1 }, open = { id: "", tab: "resumo" };

export async function users(page) {
  const head = heading("Usuários", "Procure uma conta e toque nela para ver os detalhes.");
  page.show(head, loading());
  const result = await api(`/api/v1/admin/panel/users?q=${encodeURIComponent(find.q)}&status=${find.status}&page=${find.page}&pageSize=25&sort=newest`);
  const q = input({ type: "search", value: find.q, placeholder: "nome ou e-mail" });
  const status = select([["", "Todas"], ["active", "Ativas"], ["suspended", "Bloqueadas"], ["banned", "Banidas"]], find.status);
  const form = el("form", { class: "row", onsubmit: event => { event.preventDefault(); find.q = q.value.trim(); find.status = status.value; find.page = 1; page.reload(); } }, field("Buscar", q), field("Situação", status), el("button", { type: "submit", class: "btn primary" }, "Buscar"));
  page.show(head, card(null, form,
    table(["Usuário", "E-mail", "Situação", "Saldo", "Último login", "Cadastro"], result.items.map(x => ({ id: x.id, cells: [x.username, x.email, situation(x.status), x.balance === null ? "—" : coins(x.balance), dateTime(x.lastLoginAt), date(x.createdAt)] })), row => { location.hash = "#/admin/usuarios/" + row.id; }),
    pager(result.total, result.page, result.pageSize, next => { find.page = next; page.reload(); })));
}

export async function user(page) {
  const id = page.id;
  if (open.id !== id) { open.id = id; open.tab = "resumo"; }
  page.show(heading("Usuário"), loading());
  const detail = await api("/api/v1/admin/panel/users/" + id);
  const u = detail.user, counts = detail.counts, refresh = () => page.reload();
  const actions = [
    u.status === "active"
      ? button("Bloquear", () => change("Bloquear " + u.username, [{ name: "kind", label: "Tipo", options: [["block", "Bloqueio (pode ser desfeito)"], ["ban", "Banimento"]], value: "block" }], "Bloquear", a => api(`/api/v1/admin/panel/users/${id}/block`, { method: "POST", body: { reason: a.reason, ban: a.kind === "ban" } }), "Conta bloqueada e desconectada.", refresh), "danger")
      : button("Desbloquear", () => change("Desbloquear " + u.username, [], "Desbloquear", a => api(`/api/v1/admin/panel/users/${id}/unblock`, { method: "POST", body: { reason: a.reason } }), "Conta desbloqueada.", refresh), "primary"),
    button("Trocar senha", () => change("Nova senha para " + u.username, [{ name: "password", label: "Senha nova (6 a 128, com maiúscula, minúscula e número)", type: "password" }], "Trocar", a => api(`/api/v1/admin/panel/users/${id}/password`, { method: "POST", body: { newPassword: a.password, reason: a.reason } }), "Senha trocada. As sessões da pessoa foram encerradas.", refresh)),
    button("Encerrar sessões", () => change("Encerrar as sessões de " + u.username, [], "Encerrar", a => api(`/api/v1/admin/panel/users/${id}/revoke-sessions`, { method: "POST", body: { reason: a.reason } }), r => r.revoked + " sessão(ões) encerrada(s).", refresh)),
    button("Voltar à lista", () => { location.hash = "#/admin/usuarios"; }),
  ];
  const wallet = detail.wallet;

  const parts = {
    resumo: async () => [card(null, grid("stats", stat("Cadastro", date(u.createdAt)), stat("Presença", u.presenceStatus || "—"), stat("Saldo", wallet ? coins(wallet.availableCoins) : "sem carteira"), stat("Itens", number(counts.inventory)), stat("Amigos", number(counts.friends)), stat("Grupos", number(counts.groups)), stat("Objetos no mundo", number(counts.objects)), stat("Ilhas", number(counts.islands))), u.bio ? el("p", {}, u.bio) : null),
      card("O que a administração já fez com esta conta", table(["Quando", "Ação", "Detalhes"], detail.history.map(h => ({ cells: [dateTime(h.createdAt), h.action, el("code", {}, h.metadataJson)] }))))],
    dinheiro: async () => {
      const log = await api(`/api/v1/admin/panel/logs?kind=economy&userId=${id}&pageSize=25`);
      return [card(null, grid("stats", stat("Saldo", wallet ? coins(wallet.availableCoins) : "sem carteira"), stat("Carteira", wallet && wallet.isBlocked ? "bloqueada" : "ativa", wallet && wallet.isBlocked ? "bad" : "good"), stat("Limite diário", wallet && wallet.dailyTransferLimit != null ? coins(wallet.dailyTransferLimit) : "geral")),
        el("div", { class: "actions" }, button("Enviar moedas", () => sendMoney(id, u.username, refresh), "primary"), button("Retirar moedas", () => sendMoney(id, u.username, refresh, -1)), button((wallet && wallet.isBlocked ? "Desbloquear" : "Bloquear") + " carteira", () => blockWallet(id, !!(wallet && wallet.isBlocked), refresh)), button("Definir limite", () => limitWallet(id, refresh)))),
        card("Últimas movimentações", table(["Quando", "Tipo", "De", "Para", "Valor", "Situação"], log.items.map(t => ({ cells: [dateTime(t.createdAt), t.type, t.from || "—", t.to || "—", coins(t.amount), t.status] }))))];
    },
    inventario: async () => {
      const r = await api(`/api/v1/admin/panel/users/${id}/inventory?pageSize=100`);
      return [card(null, el("div", { class: "tags" }, r.byCategory.map(c => tag((c.category || "sem categoria") + ": " + c.count))),
        table(["Item", "Categoria", "Direitos (dono / próximo)", "Favorito", "Obtido em"], r.items.map(i => ({ cells: [i.displayName, i.category || "—", i.ownerRights + " / " + i.nextOwnerRights, i.isFavorite ? "sim" : "", date(i.createdAt)] }))),
        r.total > r.items.length ? el("p", { class: "muted" }, `Mostrando ${r.items.length} de ${number(r.total)}.`) : null)];
    },
    amigos: async () => {
      const r = await api(`/api/v1/admin/panel/users/${id}/friends`);
      const list = (rows, label) => table(["Usuário", "Desde"], rows.map(f => ({ id: f.userId, cells: [f.username + (label ? label(f) : ""), f.since ? date(f.since) : "—"] })), row => { location.hash = "#/admin/usuarios/" + row.id; });
      return [card("Amigos", list(r.friends)), card("Pedidos pendentes", list(r.pending, f => f.direction === "sent" ? " (pedido enviado)" : " (pedido recebido)")), card("Bloqueados por esta pessoa", table(["Usuário"], r.blocked.map(b => ({ cells: [b.username] }))))];
    },
    grupos: async () => {
      const r = await api(`/api/v1/admin/panel/users/${id}/groups`);
      return [card(null, table(["Grupo", "Sigla", "Cargo", "Privacidade"], r.map(g => ({ id: g.groupId, cells: [g.name, g.tag || "—", g.role, g.privacy] })), row => { location.hash = "#/admin/grupos/" + row.id; }))];
    },
    sessoes: async () => {
      const log = await api(`/api/v1/admin/panel/logs?kind=logins&userId=${id}&pageSize=30`);
      return [card("Sessões recentes", table(["Início", "Vence", "IP", "Aparelho", "Situação"], detail.sessions.map(s => ({ cells: [dateTime(s.createdAt), dateTime(s.expiresAt), s.ipAddress || "—", device(s.userAgent), tag(s.active ? "aberta" : s.revokedAt ? "encerrada" : "vencida", s.active ? "good" : "")] })))),
        card("Logins", table(["Quando", "IP", "Aparelho"], log.items.map(x => ({ cells: [dateTime(x.createdAt), x.ipAddress || "—", device(x.userAgent)] }))))];
    },
  };
  const head = heading(u.username, u.email + " · " + short(u.id), situation(u.status));
  const list = [["resumo", "Resumo"], ["dinheiro", "Dinheiro"], ["inventario", `Inventário (${counts.inventory})`], ["amigos", `Amigos (${counts.friends})`], ["grupos", `Grupos (${counts.groups})`], ["sessoes", "Sessões"]];
  const bar = tabs(list, open.tab, name => { open.tab = name; page.reload(); });
  page.show(head, card(null, el("div", { class: "actions" }, actions)), bar, loading());
  page.show(head, card(null, el("div", { class: "actions" }, actions)), bar, await parts[open.tab]());
}

export async function groups(page) {
  const head = heading("Grupos");
  page.show(head, loading());
  const r = await api(`/api/v1/admin/panel/groups?q=${encodeURIComponent(found.q)}&page=${found.page}&pageSize=25`);
  const q = input({ type: "search", value: found.q, placeholder: "nome ou sigla" });
  const form = el("form", { class: "row", onsubmit: event => { event.preventDefault(); found.q = q.value.trim(); found.page = 1; page.reload(); } }, field("Buscar", q), el("button", { type: "submit", class: "btn primary" }, "Buscar"));
  page.show(head, card(null, form, table(["Grupo", "Sigla", "Dono", "Membros", "Privacidade", "Entrada", "Criado em"], r.items.map(g => ({ id: g.id, cells: [g.name, g.tag || "—", g.owner, number(g.members), g.privacy, g.joinPolicy, date(g.createdAt)] })), row => { location.hash = "#/admin/grupos/" + row.id; }),
    pager(r.total, r.page, r.pageSize, next => { found.page = next; page.reload(); })));
}

export async function group(page) {
  page.show(heading("Grupo"), loading());
  const r = await api("/api/v1/admin/panel/groups/" + page.id), g = r.group;
  page.show(heading(g.name, (g.tag ? `[${g.tag}] ` : "") + `${g.privacy} · entrada ${g.joinPolicy} · criado em ${date(g.createdAt)}`, button("Voltar", () => { location.hash = "#/admin/grupos"; })),
    g.description ? card("Descrição", el("p", {}, g.description)) : null,
    card(`Membros (${r.members.length})`, r.members.length ? table(["Usuário", "Cargo"], r.members.map(m => ({ id: m.userId, cells: [m.username, m.role] })), row => { location.hash = "#/admin/usuarios/" + row.id; }) : empty("Ninguém.")));
}
