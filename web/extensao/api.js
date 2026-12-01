// Cliente da API do FSK Jornada para a extensão.
// O refresh token fica em chrome.storage.local (só esta extensão lê); o access token em
// chrome.storage.session (some quando o navegador fecha).

const PADRAO = { apiUrl: 'https://localhost:7180', portalUrl: 'http://localhost:4200' };

export async function configuracao() {
  const c = await chrome.storage.local.get(['apiUrl', 'portalUrl']);
  return { apiUrl: (c.apiUrl || PADRAO.apiUrl).replace(/\/$/, ''), portalUrl: (c.portalUrl || PADRAO.portalUrl).replace(/\/$/, '') };
}

export class ErroApi extends Error {
  constructor(mensagem, codigo, status) { super(mensagem); this.codigo = codigo; this.status = status; }
}

async function lerErro(r) {
  let corpo = null;
  try { corpo = await r.json(); } catch { /* sem corpo */ }
  const msg = corpo?.title ?? (r.status === 403 ? 'Você não tem permissão para isso.' : r.status === 429 ? 'Muitas tentativas. Aguarde um minuto.' : `Erro ${r.status}`);
  return new ErroApi(msg, corpo?.codigo ?? null, r.status);
}

async function bruto(caminho, { metodo = 'GET', corpo, cabecalhos = {}, token } = {}) {
  const { apiUrl } = await configuracao();
  let r;
  try {
    r = await fetch(`${apiUrl}/api/v1${caminho}`, {
      method: metodo,
      headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...cabecalhos },
      body: corpo === undefined ? undefined : JSON.stringify(corpo),
    });
  } catch {
    throw new ErroApi(`Não foi possível falar com a API em ${apiUrl}. Ela está rodando?`, 'sem_conexao', 0);
  }
  if (!r.ok) throw await lerErro(r);
  return r.status === 204 ? null : r.json();
}

async function salvarSessao(s) {
  await chrome.storage.session.set({ accessToken: s.accessToken });
  await chrome.storage.local.set({ refreshToken: s.refreshToken });
}

export async function entrar(email, senha) {
  const s = await bruto('/auth/login', { metodo: 'POST', corpo: { email, senha } });
  await salvarSessao(s);
  return s;
}

async function renovar() {
  const { refreshToken } = await chrome.storage.local.get('refreshToken');
  if (!refreshToken) return false;
  try {
    await salvarSessao(await bruto('/auth/refresh', { metodo: 'POST', corpo: { refreshToken } }));
    return true;
  } catch {
    await sair(false);
    return false;
  }
}

/** Chamada autenticada; num 401 renova pelo refresh uma vez e repete. */
export async function api(caminho, opcoes = {}) {
  let { accessToken } = await chrome.storage.session.get('accessToken');
  if (!accessToken && !(await renovar())) throw new ErroApi('Entre para continuar.', 'nao_autenticado', 401);
  ({ accessToken } = await chrome.storage.session.get('accessToken'));
  try {
    return await bruto(caminho, { ...opcoes, token: accessToken });
  } catch (e) {
    if (e.status !== 401 || !(await renovar())) throw e;
    ({ accessToken } = await chrome.storage.session.get('accessToken'));
    return bruto(caminho, { ...opcoes, token: accessToken });
  }
}

export async function sair(avisarApi = true) {
  const { refreshToken } = await chrome.storage.local.get('refreshToken');
  if (avisarApi && refreshToken) { try { await bruto('/auth/logout', { metodo: 'POST', corpo: { refreshToken } }); } catch { /* já expirada */ } }
  await chrome.storage.session.remove('accessToken');
  await chrome.storage.local.remove(['refreshToken']);
}

export async function temSessao() {
  const { refreshToken } = await chrome.storage.local.get('refreshToken');
  return !!refreshToken;
}
