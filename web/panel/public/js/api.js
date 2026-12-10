// Talking to the API, with the same account as the game. The access token and the administrator's MFA code stay only in the memory of the page; the token that renews the sign-in
// stays in sessionStorage, which dies with the tab. Nothing is ever written to localStorage or to cookies.

const API = (window.LIFEVERSE && window.LIFEVERSE.api) || "";
const KEPT = "lv.refresh";

let access = "", expires = 0, mfa = "", mfaUntil = 0, renewing = null, expired = () => {};

export const session = { user: null, isAdmin: false, roles: [], get verified() { return mfa !== "" && Date.now() < mfaUntil; }, can(...wanted) { return wanted.includes("*") || wanted.some(r => this.roles.includes(r)); } };

export class ApiError extends Error {
  constructor(status, message, code) { super(message); this.status = status; this.code = code || ""; }
}

/** What to do when the sign-in can no longer be renewed. */
export function whenExpired(action) { expired = action; }
export const address = path => API + path;

export function clear() { access = ""; mfa = ""; mfaUntil = 0; session.roles = []; expires = 0; session.user = null; session.isAdmin = false; sessionStorage.removeItem(KEPT); }

function keep(answer) { access = answer.accessToken; expires = Date.parse(answer.accessTokenExpiresAt); session.user = answer.user; sessionStorage.setItem(KEPT, answer.refreshToken); }

async function raw(path, options) {
  try { return await fetch(API + path, options); }
  catch { throw new ApiError(0, "Não consegui falar com o servidor. Confira a conexão e tente de novo."); }
}

const BY_ERROR = {
  same_person: "Quem pediu não pode aprovar o próprio pedido. Outra pessoa com o papel financeiro precisa aprovar.",
  daily_issue_limit: "Passa do limite de emissão de 24 horas desta pessoa administradora.", not_pending: "Este pedido já foi decidido ou venceu.",
  wrong_code: "Código errado. Confira o horário do celular e use o código que está na tela agora.", already_enabled: "O aplicativo autenticador já está ligado nesta conta.",
  no_setup: "Comece de novo a configuração do aplicativo.", not_listed: "Esta conta não está na lista de administradores do servidor (LIFEVERSE_ADMIN_USER_IDS).",
  keep_your_security_role: "Você não pode tirar de si mesmo o papel de segurança.", not_yourself: "Peça para outra pessoa da administração fazer isto na sua conta.",
  unknown_role: "Papel desconhecido.", no_authenticator: "Esta pessoa não tem aplicativo autenticador.", reason_required: "Escreva o motivo (de 3 a 200 letras).",
  would_be_negative: "O saldo ficaria negativo.", invalid_adjustment: "Valor, motivo ou chave inválidos.", try_again: "Outra mudança chegou antes. Tente de novo.",
};

const BY_STATUS = { 400: "O servidor recusou o pedido.", 403: "Você não tem acesso a isto.", 404: "Não encontrado.", 409: "Outra mudança chegou antes. Atualize e tente de novo.", 413: "O arquivo é grande demais.", 429: "Muitas tentativas seguidas. Espere um minuto." };

async function failure(response) {
  let body = null;
  try { body = await response.json(); } catch { /* not every refusal comes with words */ }
  const first = body && body.errors ? Object.values(body.errors).flat()[0] : null;
  const words = (body && (BY_ERROR[body.error] || body.message || first || body.detail)) || BY_STATUS[response.status] || (response.status >= 500 ? `O servidor está com problemas (erro ${response.status}).` : `Erro ${response.status}.`);
  return new ApiError(response.status, words, body && body.error);
}

const json = body => ({ method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });

export async function login(name, password) {
  const response = await raw("/api/v1/auth/login", json({ login: name, password }));
  if (response.status === 401) throw new ApiError(401, "Usuário ou senha incorretos.");
  if (!response.ok) throw await failure(response);
  clear(); keep(await response.json()); await who();
}

/** One renewal at a time: the token that renews can be used only once. */
function renew() {
  if (!renewing) {
    renewing = (async () => {
      const token = sessionStorage.getItem(KEPT);
      if (!token) return false;
      const response = await raw("/api/v1/auth/refresh", json({ refreshToken: token }));
      if (!response.ok) { if (response.status === 401 || response.status === 400) sessionStorage.removeItem(KEPT); return false; }
      keep(await response.json()); return true;
    })().finally(() => { renewing = null; });
  }
  return renewing;
}

/** Goes on with the sign-in of this tab, if there is one. */
export async function resume() {
  if (!sessionStorage.getItem(KEPT) || !(await renew())) return false;
  await who(); return true;
}

async function who() { session.isAdmin = (await api("/api/v1/admin/status")).isAdmin === true; }

export async function logout() {
  const token = sessionStorage.getItem(KEPT);
  if (token) { try { await raw("/api/v1/auth/logout", json({ refreshToken: token })); } catch { /* the sign-in ends here either way */ } }
  clear();
}

export async function send(path, { method = "GET", body, file, headers = {} } = {}) {
  if (access && Date.now() > expires - 30000) await renew();
  const request = () => {
    const sent = { ...headers };
    if (access) sent.Authorization = "Bearer " + access;
    if (mfa && path.startsWith("/api/v1/admin/")) sent["X-Admin-MFA"] = mfa;
    if (body !== undefined) sent["Content-Type"] = "application/json";
    if (file !== undefined) sent["Content-Type"] = "application/octet-stream";
    return { method, headers: sent, body: file !== undefined ? file : body !== undefined ? JSON.stringify(body) : undefined };
  };
  let response = await raw(path, request());
  if (response.status === 401 && (await renew())) response = await raw(path, request());
  if (response.status === 401) { clear(); expired(); throw new ApiError(401, "Sua sessão acabou. Entre de novo."); }
  return response;
}

export async function api(path, options) {
  const response = await send(path, options);
  if (!response.ok) throw await failure(response);
  if (response.status === 204) return null;
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

/** The administrator's second step: the code of the authenticator app (or, until it is set up, the shared code of the server). The answer is a short session, kept only while the page is open. */
export async function verifyAdmin(code) {
  const response = await send("/api/v1/admin/verify", { method: "POST", headers: { "X-Admin-MFA": code } });
  if (response.status === 403) throw new ApiError(403, "Código incorreto ou vencido.");
  if (!response.ok) throw await failure(response);
  const answer = await response.json();
  mfa = answer.token; mfaUntil = Date.parse(answer.expiresAt) - 15000; session.roles = answer.roles || [];
  return answer;
}

/** Ends the second step on this page (after the authenticator is switched on, the server asks for the new code). */
export function endAdminStep() { mfa = ""; mfaUntil = 0; session.roles = []; }

/** A picture only the signed-in person may read, as an address the page can show (null when there is none). */
export async function picture(path) {
  const response = await send(path);
  return response.ok ? URL.createObjectURL(await response.blob()) : null;
}
