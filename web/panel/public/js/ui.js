// The pieces the pages are made of. Everything that comes from the server goes into the page as text, never as HTML.

import { picture } from "./api.js";

export function el(tag, attributes, ...children) {
  const element = document.createElement(tag);
  for (const [name, value] of Object.entries(attributes || {})) {
    if (value === false || value === null || value === undefined) continue;
    if (name === "class") element.className = value;
    else if (name.startsWith("on")) element.addEventListener(name.slice(2), value);
    else if (name === "value") element.value = value;
    else element.setAttribute(name, value === true ? "" : value);
  }
  for (const child of children.flat(Infinity)) {
    if (child === null || child === undefined || child === false || child === "") continue;
    element.append(child instanceof Node ? child : document.createTextNode(String(child)));
  }
  return element;
}

// ---- icons (lines in a 24-unit box, as in the game) ----
const ICONS = {
  home: "M4 11l8-7 8 7M6 10v10h12V10", user: "M12 4a4 4 0 1 0 0 8a4 4 0 0 0 0-8M4 21c1-5 5-6 8-6s7 1 8 6", lock: "M6 11h12v10H6zM8 11V8a4 4 0 0 1 8 0v3",
  coin: "M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18M12 7v10M9.5 9.5h4a1.8 1.8 0 0 1 0 3.6h-3", island: "M3 18c3-2 6-2 9 0s6 2 9 0M12 15V6M12 6c-3-3-6-2-7 0 3-1 5 0 7 0M12 6c3-3 6-2 7 0-3-1-5 0-7 0",
  people: "M9 5a3.5 3.5 0 1 0 0 7a3.5 3.5 0 0 0 0-7M2.5 20c.8-4 3.5-5 6.5-5s5.700 1 6.500 5M16 6a3 3 0 0 1 0 6M17 15c2.500.4 4 1.8 4.500 5", bag: "M5 8h14l-1 13H6zM9 8V6a3 3 0 0 1 6 0v2",
  download: "M12 3v12M7 10l5 5 5-5M4 21h16", chart: "M4 20h16M7 16v-5M12 16V6M17 16v-8", list: "M8 6h12M8 12h12M8 18h12M4 6h.01M4 12h.01M4 18h.01", shield: "M12 3l8 3v6c0 5-3.500 8-8 9-4.500-1-8-4-8-9V6z",
  flag: "M5 21V4M5 4h12l-2.500 4L17 12H5", box: "M12 3l8 4.500v9L12 21l-8-4.500v-9zM4 7.500l8 4.500 8-4.500M12 12v9", out: "M14 4H5v16h9M10 12h11M17 8l4 4-4 4",
  sun: "M12 8a4 4 0 1 0 0 8a4 4 0 0 0 0-8M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.500 1.500M17.500 17.500L19 19M19 5l-1.500 1.500M6.500 17.500L5 19", moon: "M20 14.500A8.500 8.500 0 0 1 9.500 4a8.500 8.500 0 1 0 10.500 10.500z", menu: "M4 7h16M4 12h16M4 17h16", image: "M4 5h16v14H4zM8 10a1.500 1.500 0 1 0 .01 0M4 17l5-5 4 4 3-3 4 4",
};

export function icon(name, size = 18) {
  const space = "http://www.w3.org/2000/svg", svg = document.createElementNS(space, "svg"), path = document.createElementNS(space, "path");
  for (const [key, value] of Object.entries({ viewBox: "0 0 24 24", width: size, height: size, "aria-hidden": "true", class: "icon" })) svg.setAttribute(key, value);
  path.setAttribute("d", ICONS[name] || ICONS.list); svg.append(path); return svg;
}

// ---- words and numbers ----
export const number = value => Number(value || 0).toLocaleString("pt-BR");
export const coins = value => "VC$ " + number(value);
export const date = value => (value ? new Date(value).toLocaleDateString("pt-BR") : "—");
export const dateTime = value => (value ? new Date(value).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" }) : "—");
export const megabytes = value => (Number(value) / 1048576).toLocaleString("pt-BR", { maximumFractionDigits: 1 }) + " MB";
export const short = value => (value ? String(value).slice(0, 8) : "—");
export const plural = (count, one, many) => number(count) + " " + (Number(count) === 1 ? one : many);

// ---- blocks ----
export const button = (label, onclick, kind = "", symbol) => el("button", { type: "button", class: ("btn " + kind).trim(), onclick }, symbol ? icon(symbol, 16) : null, el("span", {}, label));
export const heading = (title, note, ...actions) => el("header", { class: "page-head" }, el("div", {}, el("h1", {}, title), note ? el("p", { class: "muted" }, note) : null), actions.length ? el("div", { class: "actions" }, actions) : null);
export const card = (title, ...body) => el("section", { class: "card" }, title ? el("h2", {}, title) : null, body);
export const grid = (kind, ...children) => el("div", { class: "grid " + kind }, children);
export const stat = (label, value, tone) => el("div", { class: "stat" }, el("span", {}, label), el("b", { class: tone || "" }, value));
export const tag = (text, tone) => el("span", { class: "tag " + (tone || "") }, text);
export const empty = text => el("p", { class: "empty" }, text);
export const loading = () => el("p", { class: "loading" }, "Carregando…");
export const field = (label, control, note) => el("label", { class: "field" }, el("span", {}, label), control, note ? el("small", {}, note) : null);
export const input = (attributes = {}) => el("input", { autocomplete: "off", ...attributes });
export function select(options, current, attributes = {}) {
  const control = el("select", attributes, options.map(([value, text]) => el("option", { value }, text)));
  if (current !== undefined && current !== null) control.value = current;
  return control;
}

export function table(columns, rows, onRow) {
  if (!rows.length) return empty("Nada por aqui.");
  return el("div", { class: "table" }, el("table", {},
    el("thead", {}, el("tr", {}, columns.map(c => el("th", { scope: "col" }, c)))),
    el("tbody", {}, rows.map(row => {
      const line = el("tr", onRow ? { class: "click", tabindex: "0", onclick: event => { if (!event.target.closest("button,a")) onRow(row); }, onkeydown: event => { if (event.key === "Enter" && event.target === line) onRow(row); } } : {},
        row.cells.map((cell, i) => el("td", { "data-label": columns[i] }, cell)));
      return line;
    }))));
}

export function pager(total, page, size, go) {
  const pages = Math.max(1, Math.ceil(total / size));
  if (pages <= 1) return null;
  const back = button("Anterior", () => go(page - 1)), next = button("Próxima", () => go(page + 1));
  back.disabled = page <= 1; next.disabled = page >= pages;
  return el("div", { class: "pager" }, back, el("span", { class: "muted" }, `Página ${page} de ${pages} · ${number(total)} no total`), next);
}

export function tabs(entries, active, choose) {
  return el("div", { class: "tabs", role: "tablist" }, entries.map(([id, label]) => el("button", { type: "button", role: "tab", "aria-selected": id === active ? "true" : "false", class: id === active ? "on" : "", onclick: () => choose(id) }, label)));
}

export function toast(text, tone = "") {
  const box = el("div", { class: "toast " + tone }, text);
  document.getElementById("toasts").append(box);
  setTimeout(() => box.remove(), 6000);
}

/** Runs a change a button asked for: the button waits, what went wrong is told, and nothing runs twice. */
export async function attempt(control, action, done) {
  if (control && control.disabled) return false;
  if (control) control.disabled = true;
  try { await action(); if (done) toast(done, "good"); return true; }
  catch (error) { toast(error.message, "bad"); return false; }
  finally { if (control) control.disabled = false; }
}

/** A box asking for a few things before a change. Gives the values by name, or null when the person gives up. */
export function ask(title, fields, confirm = "Confirmar", note) {
  return new Promise(resolve => {
    const controls = {};
    const rows = fields.map(f => {
      const control = f.options ? select(f.options, f.value) : input({ type: f.type || "text", placeholder: f.placeholder || "", value: f.value ?? "" });
      controls[f.name] = control; return field(f.label, control);
    });
    const cancel = !fields.length && confirm === "Fechar" ? null : button("Cancelar", () => dialog.close()), go = el("button", { type: "submit", class: "btn primary" }, el("span", {}, confirm));
    let answer = null;
    const form = el("form", { onsubmit: event => { event.preventDefault(); answer = Object.fromEntries(Object.entries(controls).map(([k, c]) => [k, c.value])); dialog.close(); } },
      el("h2", {}, title), note ? el("p", { class: "muted" }, note) : null, rows, el("div", { class: "actions end" }, cancel, go));
    const dialog = el("dialog", {}, form);
    dialog.addEventListener("close", () => { dialog.remove(); resolve(answer); });
    document.body.append(dialog); dialog.showModal();
    (form.querySelector("input,select") || go).focus();
  });
}

// ---- pictures ----
let shown = [];
/** Frees the pictures of the page that is being left. */
export function releasePictures() { for (const url of shown) URL.revokeObjectURL(url); shown = []; }

/** A square picture, cut at the centre; the symbol stands in while there is none. */
export function photo(path, symbol = "image", words = "") {
  const box = el("div", { class: "photo", role: "img", "aria-label": words || "Foto" }, icon(symbol, 34));
  if (path) {
    picture(path).then(url => {
      if (!url) return;
      shown.push(url);
      const image = el("img", { src: url, alt: words });
      image.addEventListener("load", () => { box.replaceChildren(image); });
    }).catch(() => { /* the symbol stays */ });
  }
  return box;
}

/** Where the platform hands out the picture of an island or of a parcel ("asset:id"). */
export function islandPicture(reference, island) {
  const match = /^asset:([0-9a-f-]{36})$/i.exec(reference || "");
  return match ? `/api/v1/worlds/islands/${island}/assets/${match[1]}/file` : null;
}

export function bars(title, data) {
  const top = Math.max(1, ...data.map(d => d.count)), space = "http://www.w3.org/2000/svg", width = 300, height = 100, step = width / Math.max(1, data.length);
  const svg = document.createElementNS(space, "svg"); svg.setAttribute("viewBox", `0 0 ${width} ${height + 16}`); svg.setAttribute("class", "bars");
  data.forEach((d, i) => {
    const tall = Math.round(d.count / top * height), bar = document.createElementNS(space, "rect"), tip = document.createElementNS(space, "title");
    for (const [k, v] of Object.entries({ x: i * step + 2, y: height - tall, width: step - 4, height: tall, rx: 2 })) bar.setAttribute(k, v);
    tip.textContent = `${d.day}: ${d.count}`; bar.append(tip); svg.append(bar);
    if (i % 2 === 0) { const text = document.createElementNS(space, "text"); text.setAttribute("x", i * step + 2); text.setAttribute("y", height + 12); text.textContent = d.day.slice(8) + "/" + d.day.slice(5, 7); svg.append(text); }
  });
  return card(title, el("p", { class: "muted" }, "Últimos 14 dias"), svg);
}
