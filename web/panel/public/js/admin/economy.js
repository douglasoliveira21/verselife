// The VerseCoin economy: what circulates, the wallets worth a look and one person's wallet.

import { api } from "../api.js";
import { el, heading, card, grid, stat, button, field, input, table, loading, empty, toast, coins, number, dateTime } from "../ui.js";
import { sendMoney, blockWallet, limitWallet } from "./actions.js";

const WHY = { sent_near_daily_limit: "enviou quase o limite do dia", many_transfers_sent: "muitas transferências enviadas", received_from_many_people: "recebeu de muita gente" };
let chosen = null;

export async function economy(page) {
  const head = heading("Economia VerseCoin", "Nada aqui muda um saldo sem motivo registrado.");
  page.show(head, loading());
  const [s, suspicious, wallet] = await Promise.all([api("/api/v1/admin/economy/summary"), api("/api/v1/admin/economy/suspicious"), chosen ? api("/api/v1/admin/economy/wallets/" + chosen.id) : null]);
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
    card("Carteiras para olhar (últimas 24 h)", suspicious.length ? table(["Usuário", "Por quê"], suspicious.map(w => ({ id: w.userId, cells: [w.username, w.reasons.map(r => WHY[r] || r).join(", ")] })), row => pick({ id: row.id, username: row.cells[0] })) : empty("Nada fora do normal.")),
    card("Carteira de um jogador", search, results,
      wallet ? el("div", {}, el("h3", {}, chosen.name), grid("stats", stat("Saldo", coins(wallet.availableCoins)), stat("Situação", wallet.isBlocked ? "bloqueada" : "ativa", wallet.isBlocked ? "bad" : "good"), stat("Limite diário", wallet.dailyTransferLimit != null ? coins(wallet.dailyTransferLimit) : "geral")),
        el("div", { class: "actions" }, button("Enviar moedas", () => sendMoney(chosen.id, chosen.name, refresh), "primary"), button("Retirar moedas", () => sendMoney(chosen.id, chosen.name, refresh, -1)), button(wallet.isBlocked ? "Desbloquear" : "Bloquear", () => blockWallet(chosen.id, wallet.isBlocked, refresh)), button("Definir limite", () => limitWallet(chosen.id, refresh))),
        table(["Data", "Tipo", "Valor", "Situação"], wallet.recent.map(t => ({ cells: [dateTime(t.createdAt), t.type, el("span", { class: t.direction === "in" ? "in" : "out" }, (t.direction === "in" ? "+ " : "− ") + coins(Math.abs(t.amount))), t.status] })))) : null));
}
