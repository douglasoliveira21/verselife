// The numbers of the whole game.

import { api } from "../api.js";
import { el, heading, card, grid, stat, table, bars, loading, button, coins, number, dateTime } from "../ui.js";

export async function dashboard(page) {
  page.show(heading("Painel", "Os números do jogo."), loading());
  const o = await api("/api/v1/admin/panel/overview");
  const u = o.users, i = o.islands, c = o.content, s = o.social, e = o.economy;
  const block = (title, entries) => card(title, grid("stats", entries.map(([label, value, tone]) => stat(label, value, tone))));
  page.show(heading("Painel", "Atualizado em " + dateTime(o.generatedAt), button("Atualizar", () => page.reload())),
    block("Pessoas", [["Usuários", number(u.total)], ["Ativos", number(u.active), "good"], ["Bloqueados", number(u.blocked), u.blocked ? "bad" : ""], ["Online agora", number(u.online)], ["Sessões abertas", number(u.activeSessions)], ["Logins em 24 h", number(u.logins24h)], ["Novos em 24 h", number(u.new24h)], ["Novos em 7 dias", number(u.new7d)], ["Novos em 30 dias", number(u.new30d)]]),
    el("div", { class: "grid two" }, bars("Cadastros por dia", o.charts.signups), bars("Logins por dia", o.charts.logins), bars("Transações por dia", o.charts.transactions)),
    block("Mundo", [["Ilhas", number(i.total)], ["Ilhas no ar", number(i.running)], ["Servidores ativos", number(i.servers)], ["Objetos", number(c.objects)], ["Arquivos", number(c.assets)], ["Itens em inventários", number(c.inventoryItems)], ["Produtos à venda", number(c.products)]]),
    block("Social", [["Grupos", number(s.groups)], ["Participações", number(s.memberships)], ["Amizades", number(s.friendships)], ["Denúncias abertas", number(s.openReports), s.openReports ? "warn" : ""]]),
    block("Economia", [["Moedas nas carteiras", coins(e.coinsInWallets)], ["Carteiras", number(e.wallets)], ["Carteiras bloqueadas", number(e.blockedWallets)], ["Transações em 24 h", number(e.transactions24h)], ["Volume em 24 h", coins(e.volume24h)], ["Pedidos pendentes", number(e.pendingCoinOrders)]]),
    el("div", { class: "grid two" },
      card("Maiores saldos", table(["Usuário", "Saldo"], o.topBalances.map(b => ({ cells: [b.username, coins(b.coins)] })))),
      card("Últimas ações da administração", table(["Quando", "Quem", "Ação"], o.recentActions.map(a => ({ cells: [dateTime(a.createdAt), a.admin || "?", a.action] }))))));
}
