// Publishing a new version of the game: the installer goes in parts, so no proxy cuts a large upload.

import { api, send } from "../api.js";
import { el, heading, card, grid, stat, button, field, input, select, loading, ask, toast, megabytes, dateTime } from "../ui.js";

const PART = 8 * 1024 * 1024;

/** Sends the file part by part, going on from where the server says it is, and gives the id of the upload. */
async function sendInstaller(file, progress) {
  const id = (await api("/api/v1/admin/releases/uploads", { method: "POST" })).uploadId;
  let at = 0, failures = 0;
  while (at < file.size) {
    let response = null;
    try { response = await send(`/api/v1/admin/releases/uploads/${id}?offset=${at}`, { method: "PUT", file: file.slice(at, at + PART) }); }
    catch (error) { if (error.status === 401) throw error; }
    if (response && (response.ok || response.status === 409)) { at = (await response.json()).received; failures = 0; progress(at / file.size); continue; }
    if (response && response.status < 500) throw new Error(`O servidor recusou o envio (erro ${response.status}).`);
    if (++failures >= 5) throw new Error("A conexão falhou várias vezes. Tente de novo.");
    await new Promise(resolve => setTimeout(resolve, 1500 * failures));
    try { at = (await api("/api/v1/admin/releases/uploads/" + id)).received; } catch { /* asked again on the next turn */ }
  }
  return id;
}

export async function release(page) {
  const head = heading("Versão do jogo", "Publicar aqui faz quem já tem o jogo se atualizar sozinho.");
  page.show(head, loading());
  const current = await api("/api/v1/admin/releases"), p = current.published;
  const now = card("No ar agora",
    p ? grid("stats", stat("Versão", p.version), stat("Menor versão que entra", p.minimum || "qualquer"), stat("Instalador", megabytes(p.size)), stat("Publicada em", dateTime(p.publishedAt)))
      : el("p", { class: "muted" }, `Nada publicado por aqui. O jogo segue a configuração do servidor: versão ${current.configured.latest || "—"}, mínima ${current.configured.minimum || "—"}.`),
    p && p.notes ? el("p", {}, p.notes) : null, p ? el("p", {}, el("code", {}, "SHA-256 " + p.sha256)) : null,
    p ? button("Retirar esta publicação", async () => {
      if (!(await ask(`Retirar a versão ${p.version}?`, [], "Retirar", "O jogo volta a seguir a configuração do servidor."))) return;
      try { await api("/api/v1/admin/releases/current", { method: "DELETE" }); toast("Publicação retirada.", "good"); page.reload(); } catch (error) { toast(error.message, "bad"); }
    }, "danger") : null);

  const file = input({ type: "file", accept: ".exe", name: "installer" }), version = input({ placeholder: "0.7.1", name: "version" }), notes = el("textarea", { maxlength: "1000", placeholder: "O que mudou (aparece na tela de atualização)" });
  const must = select([["yes", "Obrigatória: ninguém entra sem atualizar"], ["no", "Opcional: o jogo só avisa"]], "yes");
  file.addEventListener("change", () => { const match = file.files[0] && file.files[0].name.match(/(\d+\.\d+\.\d+)/); if (match) version.value = match[1]; });
  const bar = el("progress", { max: "100", value: "0", hidden: true }), state = el("p", { class: "muted", role: "status" });
  const publish = el("button", { type: "submit", class: "btn primary" }, "Enviar e publicar");
  const form = el("form", {
    onsubmit: async event => {
      event.preventDefault();
      const chosen = file.files[0], number = version.value.trim(), mandatory = must.value === "yes";
      if (!chosen) { toast("Escolha o instalador (.exe).", "bad"); return; }
      if (!/^\d+\.\d+\.\d+$/.test(number)) { toast("A versão tem três números, como 0.7.1.", "bad"); return; }
      if (chosen.size > current.maxBytes) { toast("O arquivo passa de " + megabytes(current.maxBytes) + ".", "bad"); return; }
      if (!(await ask(`Publicar a versão ${number}${mandatory ? " como obrigatória" : " como opcional"}?`, [], "Publicar", `Vai para todos os jogadores. Arquivo: ${chosen.name} (${megabytes(chosen.size)}).`))) return;
      publish.disabled = true; bar.hidden = false; bar.value = 0;
      try {
        const id = await sendInstaller(chosen, done => { bar.value = Math.round(done * 100); state.textContent = `Enviando… ${Math.round(done * 100)}% de ${megabytes(chosen.size)}`; });
        state.textContent = "Conferindo e publicando…";
        await api(`/api/v1/admin/releases/uploads/${id}/publish`, { method: "POST", body: { version: number, mandatory, notes: notes.value } });
        toast(`Versão ${number} publicada.`, "good"); page.reload();
      } catch (error) { state.textContent = error.message; toast(error.message, "bad"); publish.disabled = false; }
    },
  }, el("div", { class: "row" }, field("Instalador (.exe)", file), field("Versão que está no instalador", version), field("Atualização", must)), field("O que mudou", notes), publish, bar, state,
    el("p", { class: "muted" }, "A versão precisa ser a mesma com que o jogo foi gerado e maior que a atual. Quem está na tela de entrada vê o aviso em até um minuto."));
  page.show(head, now, card("Publicar uma versão nova", form));
}
