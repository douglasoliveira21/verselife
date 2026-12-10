// The public Library: folders and things everybody can copy into their own inventory, as in the Second Life viewer.
// Only an administrator changes it, and only with assets that are theirs (sent in the game, as any upload).

import { api } from "../api.js";
import { el, heading, card, button, field, input, select, table, loading, empty, toast, ask } from "../ui.js";

const COPY = 1, MODIFY = 2, TRANSFER = 4;
const RIGHTS = [[String(COPY | MODIFY | TRANSFER), "Copiar, modificar e transferir"], [String(COPY | MODIFY), "Copiar e modificar"], [String(COPY | TRANSFER), "Copiar e transferir"], [String(COPY), "Só copiar"]];
const said = mask => (RIGHTS.find(([value]) => Number(value) === mask) || [null, "—"])[1];
const ERRORS = { not_your_asset: "Só entram na biblioteca arquivos que são seus.", name_taken: "Já há uma pasta com esse nome aqui.", library_full: "A biblioteca chegou ao limite.", cycle: "Uma pasta não pode ir para dentro dela mesma.", invalid_name: "Nome inválido.", library_needs_copy: "Quem pega da biblioteca recebe uma cópia: a permissão de copiar é obrigatória." };
const why = error => ERRORS[error.code] || error.message;

/** The folders as a list of [id, "Pasta / Subpasta"], the top first. */
function paths(folders) {
  const byId = new Map(folders.map(f => [f.id, f]));
  const path = f => { const names = []; for (let at = f, guard = 0; at && guard < 50; at = byId.get(at.parentId), guard++) names.unshift(at.name); return names.join(" / "); };
  return [["", "Topo da biblioteca"], ...folders.map(f => [f.id, path(f)]).sort((a, b) => a[1].localeCompare(b[1], "pt-BR"))];
}

export async function library(page) {
  const head = heading("Biblioteca", "Pública e só de leitura para os jogadores: cada um copia o que quiser para o próprio inventário. Começa vazia.");
  page.show(head, loading());
  const data = await api("/api/v1/admin/library");
  const places = paths(data.folders), placeName = id => (places.find(([value]) => value === (id || "")) || [null, "—"])[1];
  const run = async (action, done) => { try { await action(); toast(done, "good"); page.reload(); } catch (error) { toast(why(error), "bad"); } };

  const folderName = input({ placeholder: "Roupas básicas", maxlength: "160" }), folderParent = select(places, "");
  const newFolder = el("form", { class: "row", onsubmit: event => { event.preventDefault(); run(() => api("/api/v1/admin/library/folders", { method: "POST", body: { name: folderName.value, parentId: folderParent.value || null } }), "Pasta criada."); } },
    field("Nome da pasta", folderName), field("Dentro de", folderParent), el("button", { type: "submit", class: "btn primary" }, "Criar pasta"));

  const folders = data.folders.length ? table(["Pasta", ""], places.slice(1).map(([id, name]) => ({ id, cells: [name, el("div", { class: "actions" },
    button("Renomear", async () => { const a = await ask("Renomear a pasta", [{ name: "name", label: "Nome", value: data.folders.find(f => f.id === id).name }], "Renomear"); if (a) run(() => api("/api/v1/admin/library/folders/" + id, { method: "PATCH", body: { name: a.name } }), "Pasta renomeada."); }, "small"),
    button("Mover", async () => { const a = await ask("Mover a pasta", [{ name: "to", label: "Para dentro de", options: places.filter(([v]) => v !== id), value: data.folders.find(f => f.id === id).parentId || "" }], "Mover"); if (a) run(() => api("/api/v1/admin/library/folders/" + id, { method: "PATCH", body: a.to ? { parentId: a.to } : { toTop: true } }), "Pasta movida."); }, "small"),
    button("Tirar", async () => { if (await ask("Tirar a pasta da biblioteca?", [], "Tirar", "Sai com tudo o que tem dentro. As cópias que os jogadores já pegaram continuam com eles.")) run(() => api("/api/v1/admin/library/folders/" + id, { method: "DELETE" }), "Pasta tirada."); }, "small danger"))] }))) : empty("Nenhuma pasta ainda.");

  const asset = select(data.myAssets.length ? data.myAssets.map(a => [a.id, `${a.name} (${a.category})`]) : [["", "Você ainda não enviou nenhum arquivo"]]);
  const entryName = input({ placeholder: "o nome do arquivo", maxlength: "160" }), entryFolder = select(places, ""), owner = select(RIGHTS, RIGHTS[0][0]), next = select(RIGHTS, RIGHTS[0][0]);
  const newEntry = el("form", { onsubmit: event => {
    event.preventDefault(); if (!asset.value) { toast("Envie o arquivo pelo jogo primeiro: ele aparece aqui.", "bad"); return; }
    run(() => api("/api/v1/admin/library/entries", { method: "POST", body: { assetId: asset.value, folderId: entryFolder.value || null, name: entryName.value.trim() || null, ownerRights: Number(owner.value), nextOwnerRights: Number(next.value) } }), "Item posto na biblioteca.");
  } }, el("div", { class: "row" }, field("Arquivo seu", asset), field("Nome na biblioteca", entryName, "Vazio: o nome do arquivo."), field("Pasta", entryFolder)),
    el("div", { class: "row" }, field("Quem copia pode", owner), field("E quem receber dele pode", next)), el("button", { type: "submit", class: "btn primary" }, "Pôr na biblioteca"));

  const entries = data.entries.length ? table(["Item", "Tipo", "Pasta", "Quem copia pode", ""], data.entries.map(e => ({ id: e.entryId, cells: [e.name, e.category, placeName(e.folderId), said(e.ownerRights), el("div", { class: "actions" },
    button("Editar", async () => { const a = await ask("Editar o item", [{ name: "name", label: "Nome", value: e.name }, { name: "folder", label: "Pasta", options: places, value: e.folderId || "" }, { name: "owner", label: "Quem copia pode", options: RIGHTS, value: String(e.ownerRights) }, { name: "next", label: "E quem receber dele pode", options: RIGHTS, value: String(e.nextOwnerRights) }], "Salvar");
      if (a) run(() => api("/api/v1/admin/library/entries/" + e.entryId, { method: "PATCH", body: { name: a.name, ...(a.folder ? { folderId: a.folder } : { toTop: true }), ownerRights: Number(a.owner), nextOwnerRights: Number(a.next) } }), "Item salvo."); }, "small"),
    button("Tirar", async () => { if (await ask(`Tirar "${e.name}" da biblioteca?`, [], "Tirar", "Quem já copiou continua com a sua cópia.")) run(() => api("/api/v1/admin/library/entries/" + e.entryId, { method: "DELETE" }), "Item tirado."); }, "small danger"))] }))) : empty("A biblioteca está vazia.");

  page.show(head, card("Pastas", newFolder, folders), card("Pôr um item", newEntry), card("Itens da biblioteca", entries));
}
