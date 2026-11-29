// Getting the game: the version published now and its installer. This page is open to anybody, signed in or not.

import { api } from "../api.js";
import { el, heading, card, loading, icon } from "../ui.js";

export async function download(page) {
  const head = heading("Baixar o jogo", "O LifeVerse para Windows.");
  page.show(head, loading());
  const release = await api("/api/v1/client/release?platform=windows");
  const link = /^https?:\/\//i.test(release.downloadUrl || "") ? release.downloadUrl : "";
  page.show(head, card(release.latest ? "Versão " + release.latest : "Instalador",
    release.notes ? el("p", {}, release.notes) : null,
    link ? el("p", {}, el("a", { class: "btn primary", href: link, rel: "noopener" }, icon("download", 16), el("span", {}, "Baixar o instalador")))
      : el("p", { class: "muted" }, "O link do instalador ainda não foi publicado."),
    release.sha256 ? el("p", {}, el("code", {}, "SHA-256: " + release.sha256)) : null,
    el("p", { class: "muted" }, "Quem já tem o jogo não precisa baixar de novo: ele se atualiza sozinho quando sai uma versão nova.")));
}
