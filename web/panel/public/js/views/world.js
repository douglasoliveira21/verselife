// What a person holds and who they are with: islands and land, friends and groups, and the inventory (to look at).

import { api } from "../api.js";
import { el, heading, card, grid, stat, tag, button, field, input, select, table, tabs, pager, photo, islandPicture, loading, empty, coins, number, date, dateTime, plural } from "../ui.js";

const STATE = { online: ["no ar", "good"], offline: ["desligada", ""], starting: ["ligando", "warn"], restarting: ["reiniciando", "warn"] };
const HOLD = { own: "seu", sale: "à venda", rent: "para alugar", rented: "alugado", transfer: "em transferência", common: "comum" };

export async function islands(page) {
  const head = heading("Ilhas e terrenos", "O que é seu no mundo. As mudanças são feitas dentro do jogo.");
  page.show(head, loading());
  const held = await api("/api/v1/properties/mine");
  const summary = held.summary || {}, own = held.islands || [], parcels = held.parcels || [], contracts = held.contracts || [];
  const island = i => {
    const [words, tone] = STATE[i.state] || [i.state, ""];
    return el("article", { class: "tile" }, photo(islandPicture(i.coverImageUrl, i.id), "island", "Foto de " + i.name), el("h3", {}, i.name),
      el("div", { class: "tags" }, tag(words, tone), i.isPublic ? tag("pública") : tag("privada"), i.salePrice != null ? tag("à venda por " + coins(i.salePrice), "warn") : null, i.tenant ? tag("alugada") : null),
      el("p", {}, `${number(i.visitors)}/${number(i.maxPlayers)} pessoas · ${number(i.objects)}/${number(i.maxObjects)} objetos`),
      el("p", {}, plural(i.parcels, "terreno", "terrenos") + (i.hosting ? ` · plano ${i.hosting.plan} até ${date(i.hosting.expiresAt)}` : "")));
  };
  const parcel = p => el("article", { class: "tile" }, photo(islandPicture(p.imageUrl, p.islandId), "island", "Foto de " + (p.name || p.code)), el("h3", {}, p.name || p.code),
    el("div", { class: "tags" }, tag(HOLD[p.kind] || p.kind), p.salePrice != null ? tag(coins(p.salePrice), "warn") : null, p.rentPrice != null ? tag(coins(p.rentPrice) + " / " + plural(p.rentPeriodDays, "dia", "dias"), "warn") : null),
    el("p", {}, `${p.island} · ${p.code} · ${number(p.area)} m²`), el("p", {}, `${number(p.objects)}/${number(p.maxObjects)} objetos` + (p.tenant ? " · com " + p.tenant : "")));
  page.show(head,
    grid("stats", stat("Ilhas", number(summary.islands)), stat("Terrenos", number(summary.parcels)), stat("Alugados de outros", number(summary.rentedIn)), stat("Alugados por você", number(summary.rentedOut)), stat("Renda mensal", coins(summary.monthlyRevenue)), stat("Vencendo logo", number(summary.expiringSoon), summary.expiringSoon ? "warn" : "")),
    card("Suas ilhas", own.length ? grid("photos", own.map(island)) : empty("Você ainda não tem uma ilha.")),
    card("Seus terrenos", parcels.length ? grid("photos", parcels.map(parcel)) : empty("Você ainda não tem um terreno.")),
    contracts.length ? card("Contratos de aluguel", table(["Lugar", "Seu papel", "Com quem", "Preço", "Vence", "Situação"], contracts.map(c => ({
      cells: [c.target === "island" ? c.island : `${c.island} · ${c.code}`, c.role === "tenant" ? "inquilino" : "proprietário", c.role === "tenant" ? c.landlord : c.tenant, coins(c.price) + " / " + plural(c.periodDays, "dia", "dias"), dateTime(c.expiresAt), tag(c.status === "active" ? "ativo" : c.status === "grace" ? "em tolerância" : "encerrado", c.status === "active" ? "good" : "")],
    })))) : null);
}

export async function social(page) {
  const head = heading("Social", "Amigos e grupos. Conversas e convites ficam dentro do jogo.");
  page.show(head, loading());
  const [friends, groups] = await Promise.all([api("/api/v1/social/friends"), api("/api/v1/groups/mine")]);
  page.show(head, grid("two",
    card(`Amigos (${friends.length})`, table(["Nome"], friends.map(f => ({ cells: [f.username] })))),
    card(`Grupos (${groups.length})`, groups.length ? grid("items", groups.map(g => el("article", { class: "tile" },
      photo(g.imageUrl ? `/api/v1/groups/${g.id}/image` : null, "people", "Imagem do grupo " + g.name), el("h3", {}, (g.tag ? `[${g.tag}] ` : "") + g.name),
      el("p", {}, plural(g.members, "membro", "membros")), g.title ? el("p", {}, g.title) : null))) : empty("Você não participa de grupos."))));
}

const CATEGORIES = [["", "Tudo"], ["objects", "Objetos"], ["textures", "Imagens"], ["models", "Modelos"], ["clothing", "Roupas"], ["accessories", "Acessórios"], ["animations", "Animações"], ["sounds", "Sons"], ["scripts", "Scripts"], ["packages", "Construções"]];
const SYMBOL = { textures: "image", clothing: "user", accessories: "user" };
const browse = { page: 1, search: "", category: "" };

export async function inventory(page) {
  const head = heading("Inventário", "Os seus itens, para consultar. Usar, mover e dar é dentro do jogo.");
  page.show(head, loading());
  const query = new URLSearchParams({ view: "all", page: browse.page, pageSize: 48, sort: "date" });
  if (browse.search) query.set("search", browse.search); if (browse.category) query.set("types", browse.category);
  const result = await api("/api/v1/inventory/items?" + query);
  const search = input({ type: "search", value: browse.search, placeholder: "nome do item" });
  const filter = el("form", { class: "row", onsubmit: event => { event.preventDefault(); browse.search = search.value.trim(); browse.page = 1; page.reload(); } }, field("Buscar", search), el("button", { type: "submit", class: "btn primary" }, "Buscar"));
  const item = i => el("article", { class: "tile" },
    photo(i.category === "textures" ? `/api/v1/assets/${i.assetId}/download` : null, SYMBOL[i.category] || "box", i.name), el("h3", {}, (i.favorite ? "★ " : "") + i.name),
    el("p", {}, (CATEGORIES.find(([id]) => id === i.category) || [null, i.category])[1] + " · " + date(i.createdAt)));
  page.show(head, card(null, filter, tabs(CATEGORIES, browse.category, id => { browse.category = id; browse.page = 1; page.reload(); }),
    result.items.length ? grid("items", result.items.map(item)) : empty("Nenhum item encontrado."),
    pager(result.total, result.page, result.pageSize, next => { browse.page = next; page.reload(); })));
}
