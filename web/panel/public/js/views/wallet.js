// The wallet: balance, what came in and went out, and the statement with the receipt of each entry.

import { api } from "../api.js";
import { el, heading, card, grid, stat, tag, field, select, table, loading, ask, toast, coins, number, dateTime } from "../ui.js";

export const KINDS = { transfer: "Transferência", market: "Mercado", coins: "Compra de moedas", property: "Imóveis", adjustment: "Ajuste da administração", other: "Outros" };
export const STATUS = { completed: "concluída", pending: "pendente", failed: "falhou", reversed: "estornada", cancelled: "cancelada", refunded: "devolvida" };
const filters = { days: "30", direction: "" };

export async function wallet(page) {
  const head = heading("Carteira", "Suas moedas VerseCoin. A compra de moedas é feita dentro do jogo.");
  page.show(head, loading());
  const query = "days=" + filters.days + (filters.direction ? "&direction=" + filters.direction : "");
  const [summary, entries] = await Promise.all([api("/api/v1/economy/wallet/summary?days=" + filters.days), api("/api/v1/economy/wallet/transactions?" + query)]);

  const days = select([["7", "7 dias"], ["30", "30 dias"], ["90", "90 dias"], ["365", "1 ano"]], filters.days, { onchange: () => { filters.days = days.value; page.reload(); } });
  const direction = select([["", "Entradas e saídas"], ["in", "Só entradas"], ["out", "Só saídas"]], filters.direction, { onchange: () => { filters.direction = direction.value; page.reload(); } });

  const receipt = async row => {
    try {
      const r = await api("/api/v1/economy/wallet/transactions/" + row.id);
      const lines = [["Código", r.code], ["Data", dateTime(r.createdAt)], ["Tipo", KINDS[r.kind] || r.type], ["Valor", (r.direction === "in" ? "+ " : "− ") + coins(Math.abs(r.amount))], ["Situação", STATUS[r.status] || r.status], ["Outra pessoa", r.counterparty], ["Taxa", r.fee != null ? coins(r.fee) : null], ["Recado", r.message]]
        .filter(([, value]) => value);
      await ask("Comprovante", [], "Fechar", lines.map(([label, value]) => label + ": " + value).join(" · "));
    } catch (error) { toast(error.message, "bad"); }
  };

  page.show(head,
    summary.isBlocked ? card("Carteira bloqueada", el("p", { class: "bad" }, "A administração bloqueou esta carteira. Fale com o suporte.")) : null,
    grid("stats", stat("Saldo disponível", coins(summary.available)), stat("Reservado", coins(summary.reserved)), stat("Recebido no período", coins(summary.received), "good"), stat("Gasto no período", coins(summary.spent)), stat("Movimentações", number(summary.count))),
    card("Extrato", el("div", { class: "row" }, field("Período", days), field("Mostrar", direction)),
      table(["Data", "Tipo", "Valor", "Situação"], entries.map(t => ({
        id: t.id,
        cells: [dateTime(t.createdAt), KINDS[t.kind] || t.type, el("span", { class: t.direction === "in" ? "in" : "out" }, (t.direction === "in" ? "+ " : "− ") + coins(Math.abs(t.amount))), tag(STATUS[t.status] || t.status, t.status === "completed" ? "good" : "warn")],
      })), receipt),
      entries.length ? el("p", { class: "muted" }, "Toque numa linha para ver o comprovante. São mostradas até 100 movimentações.") : null));
}
