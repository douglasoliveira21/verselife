// Changes the administration makes: every one asks for a reason, and the API records it.

import { api } from "../api.js";
import { ask, toast, coins } from "../ui.js";

const REASON = { name: "reason", label: "Motivo (obrigatório)" };

/** Asks for the reason (and what else is needed), sends the change and says how it went. */
export async function change(title, fields, confirm, send, done, then) {
  const answer = await ask(title, [...fields, REASON], confirm);
  if (!answer) return;
  if (answer.reason.trim().length < 3) { toast("Escreva o motivo (pelo menos 3 letras).", "bad"); return; }
  try { const result = await send(answer); toast(typeof done === "function" ? done(result, answer) : done, "good"); if (then) then(); }
  catch (error) { toast(error.message, "bad"); }
}

const key = () => crypto.randomUUID().replaceAll("-", "");

export function sendMoney(id, name, then, sign = 1) {
  return change((sign > 0 ? "Enviar moedas para " : "Retirar moedas de ") + name, [{ name: "amount", label: "Quantidade (VC$)", type: "number" }], sign > 0 ? "Enviar" : "Retirar", async answer => {
    const amount = parseInt(answer.amount, 10);
    if (!amount || amount <= 0) throw new Error("Informe uma quantidade maior que zero.");
    const result = await api(`/api/v1/admin/economy/wallets/${id}/adjust`, { method: "POST", body: { amount: sign * amount, reason: answer.reason, idempotencyKey: key() } });
    return { amount, waiting: result && result.status === "pending_approval" };
  }, ({ amount, waiting }) => waiting ? `Pedido de ${coins(amount)} enviado. Ele só acontece quando outra pessoa com o papel financeiro aprovar (prazo de 24 horas).`
    : coins(amount) + (sign > 0 ? " enviados. A pessoa recebe um aviso." : " retirados."), then);
}

export function blockWallet(id, blocked, then) {
  return change((blocked ? "Desbloquear" : "Bloquear") + " a carteira", [], "Confirmar", answer => api(`/api/v1/admin/economy/wallets/${id}/block`, { method: "POST", body: { blocked: !blocked, reason: answer.reason } }), blocked ? "Carteira desbloqueada." : "Carteira bloqueada.", then);
}

export function limitWallet(id, then) {
  return change("Limite diário de envio", [{ name: "limit", label: "Moedas por dia (vazio = o limite geral)", type: "number" }], "Salvar",
    answer => api(`/api/v1/admin/economy/wallets/${id}/limit`, { method: "POST", body: { dailyLimit: answer.limit === "" ? null : parseInt(answer.limit, 10), reason: answer.reason } }), "Limite salvo.", then);
}
