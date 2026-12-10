// The VerseCoin economy: what circulates, the wallets worth a look and one person's wallet.

import { api, session } from "../api.js";
import { el, heading, card, grid, stat, button, field, input, table, loading, empty, toast, coins, number, dateTime } from "../ui.js";
import { sendMoney, blockWallet, limitWallet, change } from "./actions.js";

const WHY = { sent_near_daily_limit: "enviou quase o limite do dia", many_transfers_sent: "muitas transferências enviadas", received_from_many_people: "recebeu de muita gente" };
let chosen = null;

export async function economy(page) {
  const head = heading("Economia VerseCoin", "Nada aqui muda um saldo sem motivo registrado.");
  page.show(head, loading());
  const [s, suspicious, wallet, check] = await Promise.all([api("/api/v1/admin/economy/summary"), api("/api/v1/admin/economy/suspicious"), chosen ? api("/api/v1/admin/economy/wallets/" + chosen.id) : null, api("/api/v1/admin/economy/reconciliation")]);
  const approvals = await api("/api/v1/admin/economy/approvals");
  const refresh = () => page.reload();
  const pick = person => { chosen = { id: person.id, name: person.username }; page.reload(); };
  const q = input({ type: "search", placeholder: "nome do jogador" }), results = el("div", { class: "actions" });
  const search = el("form", {
    class: "row", onsubmit: async event => {
      event.preventDefault();
      try { const list = await api("/api/v1/admin/users?q=" + encodeURIComponent(q.value.trim())); results.replaceChildren(...(list.length ? list.slice(0, 8).map(u => button(u.username, () => pick(u), "small")) : [empty("Ninguém encontrado.")])); }
      catch (error) { toast(error.message, "bad"); }
    },
  }, field("Buscar por nome ou e-mail", q), el("button", { type: "submit", class: "btn primary" }, "Buscar"));
  page.show(head,
    grid("stats", stat("Moedas nas carteiras", coins(s.coinsInWallets)), stat("Carteiras", number(s.wallets)), stat("Bloqueadas", number(s.blockedWallets)), stat("Vendidas (total)", coins(s.coinsSoldTotal)), stat("Estornadas (total)", coins(s.coinsRefundedTotal)), stat("Ajustes da administração", coins(s.adminAdjustmentsTotal)), stat("Transações em 24 h", number(s.transactionsLast24h)), stat("Volume em 24 h", coins(s.volumeLast24h)), stat("Pedidos pendentes", number(s.pendingCoinOrders)), stat("Em revisão", number(s.ordersInReview)), stat("Receita", (s.revenueCentsTotal / 100).toLocaleString("pt-BR", { style: "currency", currency: "BRL" }))),
    reconciliation(check, pick), waiting(approvals, refresh),
    card("Carteiras para olhar (últimas 24 h)", suspicious.length ? table(["Usuário", "Por quê"], suspicious.map(w => ({ id: w.userId, cells: [w.username, w.reasons.map(r => WHY[r] || r).join(", ")] })), row => pick({ id: row.id, username: row.cells[0] })) : empty("Nada fora do normal.")),
    card("Carteira de um jogador", search, results,
      wallet ? el("div", {}, el("h3", {}, chosen.name), grid("stats", stat("Saldo", coins(wallet.availableCoins)), stat("Situação", wallet.isBlocked ? "bloqueada" : "ativa", wallet.isBlocked ? "bad" : "good"), stat("Limite diário", wallet.dailyTransferLimit != null ? coins(wallet.dailyTransferLimit) : "geral")),
        session.can("finance") && el("div", { class: "actions" }, button("Enviar moedas", () => sendMoney(chosen.id, chosen.name, refresh), "primary"), button("Retirar moedas", () => sendMoney(chosen.id, chosen.name, refresh, -1)), button(wallet.isBlocked ? "Desbloquear" : "Bloquear", () => blockWallet(chosen.id, wallet.isBlocked, refresh)), button("Definir limite", () => limitWallet(chosen.id, refresh))),
        table(["Data", "Tipo", "Valor", "Situação"], wallet.recent.map(t => ({ cells: [dateTime(t.createdAt), t.type, el("span", { class: t.direction === "in" ? "in" : "out" }, (t.direction === "in" ? "+ " : "− ") + coins(Math.abs(t.amount))), t.status] })))) : null));
}

/** The check of the ledger: every wallet, group chest and hold against its entries, every transaction closing, all the accounts adding up to zero. */
function reconciliation(r, pick) {
  const ok = r.balanced;
  const gaps = [];
  if (r.walletsDivergent) gaps.push(table(["Usuário", "Carteira", "Livro", "Diferença"], r.wallets.map(w => ({ id: w.userId, cells: [w.username, coins(w.wallet), coins(w.ledger), coins(w.difference)] })), row => pick({ id: row.id, username: row.cells[0] })));
  if (r.chestsDivergent) gaps.push(table(["Grupo", "Cofre", "Livro", "Diferença"], r.chests.map(g => ({ cells: [g.name, coins(g.chest), coins(g.ledger), coins(g.difference)] }))));
  return card("Conferência do livro contábil",
    el("p", { class: ok ? "in" : "out" }, ok ? "Tudo confere: cada saldo é igual à soma dos lançamentos." : "Há diferenças entre os saldos e os lançamentos. Nenhum saldo foi mudado por esta conferência."),
    grid("stats",
      stat("Em circulação (livro)", coins(r.inCirculation)), stat("Emitidas", coins(r.issued)), stat("Destruídas", coins(r.burned)), stat("Saldo de abertura", coins(r.opening)),
      stat("Carteiras com diferença", number(r.walletsDivergent) + " de " + number(r.walletsChecked), r.walletsDivergent ? "bad" : "good"),
      stat("Cofres com diferença", number(r.chestsDivergent) + " de " + number(r.chestsChecked), r.chestsDivergent ? "bad" : "good"),
      stat("Reservas de terreno", coins(r.heldInHolds) + " / livro " + coins(r.holdAccountBalance), r.heldInHolds === r.holdAccountBalance ? "good" : "bad"),
      stat("Transações que não fecham", number(r.unbalancedTransactions), r.unbalancedTransactions ? "bad" : "good"),
      stat("Transações antigas sem lançamentos", number(r.transactionsWithoutEntries)),
      stat("Soma de todas as contas", coins(r.sumOfAllAccounts), r.sumOfAllAccounts === 0 ? "good" : "bad")),
    ...gaps,
    el("p", { class: "muted" }, "Conferido em " + dateTime(r.checkedAt)));
}

const STATUS = { pending: "aguardando", executed: "aprovado e feito", rejected: "recusado", expired: "venceu" };

/** The large adjustments waiting for a second person with the financial role, and the last ones decided. */
function waiting(list, refresh) {
  const pending = list.filter(a => a.status === "pending"), done = list.filter(a => a.status !== "pending");
  const decide = (a, approve) => change((approve ? "Aprovar " : "Recusar ") + coins(Math.abs(a.amount)) + (a.amount > 0 ? " para " : " de ") + a.user, [], approve ? "Aprovar" : "Recusar",
    answer => api(`/api/v1/admin/economy/approvals/${a.id}/${approve ? "approve" : "reject"}`, { method: "POST", body: { reason: answer.reason } }), approve ? "Aprovado: o ajuste foi feito." : "Pedido recusado.", refresh);
  const value = a => el("span", { class: a.amount > 0 ? "in" : "out" }, (a.amount > 0 ? "+ " : "− ") + coins(Math.abs(a.amount)));
  return card("Ajustes esperando aprovação",
    el("p", { class: "muted" }, "Ajustes grandes só acontecem quando outra pessoa com o papel financeiro aprova. Quem pediu não pode aprovar. Um pedido vence em 24 horas."),
    pending.length ? table(["Pedido em", "Por", "Jogador", "Valor", "Motivo", ""], pending.map(a => ({
      cells: [dateTime(a.createdAt), a.requestedBy, a.user, value(a), a.reason,
        session.can("finance") ? el("div", { class: "actions" }, a.mine ? el("small", { class: "muted" }, "esperando outra pessoa") : button("Aprovar", () => decide(a, true), "small primary"), button(a.mine ? "Cancelar" : "Recusar", () => decide(a, false), "small")) : ""],
    }))) : empty("Nenhum ajuste esperando."),
    done.length ? el("details", {}, el("summary", {}, "Últimos decididos"), table(["Decidido em", "Pedido por", "Jogador", "Valor", "Situação", "Decidido por"],
      done.map(a => ({ cells: [dateTime(a.decidedAt), a.requestedBy, a.user, value(a), STATUS[a.status] || a.status, a.decidedBy || ""] })))) : null);
}
