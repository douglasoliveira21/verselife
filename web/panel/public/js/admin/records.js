// Records, islands and moderation.

import { api } from "../api.js";
import { el, heading, card, tag, button, field, input, select, table, tabs, pager, loading, ask, toast, coins, dateTime, short } from "../ui.js";
import { device } from "../views/account.js";

const filter = { kind: "admin", q: "", days: "30", page: 1 };

export async function logs(page) {
  const head = heading("Registros", "O que a administração fez, os logins e o dinheiro.");
  page.show(head, loading());
  const r = await api(`/api/v1/admin/panel/logs?kind=${filter.kind}&q=${encodeURIComponent(filter.q)}&days=${filter.days}&page=${filter.page}&pageSize=50`);
  const q = input({ type: "search", value: filter.q, placeholder: "nome, ação ou IP" });
  const days = select([["1", "24 horas"], ["7", "7 dias"], ["30", "30 dias"], ["365", "1 ano"]], filter.days);
  const form = el("form", { class: "row", onsubmit: event => { event.preventDefault(); filter.q = q.value.trim(); filter.days = days.value; filter.page = 1; page.reload(); } }, field("Buscar", q), field("Período", days), el("button", { type: "submit", class: "btn primary" }, "Filtrar"));
  const person = row => { if (row.id) location.hash = "#/admin/usuarios/" + row.id; };
  const list = filter.kind === "logins"
    ? table(["Quando", "Usuário", "IP", "Aparelho", "Encerrada"], r.items.map(x => ({ id: x.userId, cells: [dateTime(x.createdAt), x.username, x.ipAddress || "—", device(x.userAgent), x.revokedAt ? dateTime(x.revokedAt) : ""] })), person)
    : filter.kind === "economy"
      ? table(["Quando", "Tipo", "De", "Para", "Valor", "Situação"], r.items.map(x => ({ cells: [dateTime(x.createdAt), x.type, x.from || "—", x.to || "—", coins(x.amount), x.status] })))
      : table(["Quando", "Administrador", "Ação", "Alvo", "Detalhes"], r.items.map(x => ({ cells: [dateTime(x.createdAt), x.admin || short(x.adminUserId), x.action, x.targetType ? x.targetType + " " + short(x.targetId) : "—", el("code", {}, x.metadataJson)] })));
  page.show(head, tabs([["admin", "Administração"], ["logins", "Logins"], ["economy", "Economia"]], filter.kind, kind => { filter.kind = kind; filter.page = 1; page.reload(); }),
    card(null, form, list, pager(r.total, filter.page, 50, next => { filter.page = next; page.reload(); })));
}

export async function adminIslands(page) {
  const head = heading("Ilhas", "Suspender tira a ilha do ar; reativar devolve.");
  page.show(head, loading());
  const list = await api("/api/v1/admin/islands");
  page.show(head, card(null, table(["Ilha", "Estado", "Lotação", "Mudou em", ""], list.map(i => {
    const suspended = i.runtimeState === "suspended";
    return { cells: [i.name, tag(i.runtimeState, i.runtimeState === "running" ? "good" : suspended ? "bad" : ""), i.maxPlayers, dateTime(i.updatedAt),
      button(suspended ? "Reativar" : "Suspender", async () => {
        if (!(await ask((suspended ? "Reativar " : "Suspender ") + i.name + "?", [], suspended ? "Reativar" : "Suspender"))) return;
        try { await api(`/api/v1/admin/islands/${i.id}/${suspended ? "resume" : "suspend"}`, { method: "POST" }); toast("Feito.", "good"); page.reload(); } catch (error) { toast(error.message, "bad"); }
      }, "small " + (suspended ? "primary" : "danger"))] };
  }))));
}

export async function moderation(page) {
  const head = heading("Moderação", "Denúncias esperando decisão.");
  page.show(head, loading());
  const reports = await api("/api/v1/admin/moderation");
  const decide = async (report, decision, label) => {
    const answer = await ask(label + " a denúncia", [{ name: "notes", label: "Anotação (obrigatória)" }], label);
    if (!answer) return;
    if (!answer.notes.trim()) { toast("Escreva a anotação.", "bad"); return; }
    try { await api(`/api/v1/admin/moderation/${report.id}/decide`, { method: "POST", body: { decision, notes: answer.notes } }); toast("Decisão registrada.", "good"); page.reload(); } catch (error) { toast(error.message, "bad"); }
  };
  page.show(head, card(null, table(["Quando", "Motivo", "Denunciado", "Decisão"], reports.map(x => ({
    cells: [dateTime(x.createdAt), x.reason, x.reportedUserId ? button(short(x.reportedUserId), () => { location.hash = "#/admin/usuarios/" + x.reportedUserId; }, "small") : "—",
      el("div", { class: "actions" }, button("Arquivar", () => decide(x, "dismissed", "Arquivar"), "small"), button("Agir", () => decide(x, "actioned", "Agir sobre"), "small primary"), button("Escalar", () => decide(x, "escalated", "Escalar"), "small"))],
  })))));
}
