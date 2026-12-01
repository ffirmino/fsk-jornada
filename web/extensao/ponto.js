// Registro de ponto: dispositivo, localização, host nativo (opcional) e envio.
import { api, ErroApi } from './api.js';

const HOST_NATIVO = 'com.fsk.jornada';

/** Hostname e usuário do Windows pelo host nativo. Sem o host instalado, devolve null. */
export function infoDaMaquina() {
  return new Promise(resolve => {
    try {
      chrome.runtime.sendNativeMessage(HOST_NATIVO, { acao: 'info' }, resposta => {
        if (chrome.runtime.lastError || !resposta) resolve(null);
        else resolve(resposta);
      });
    } catch {
      resolve(null);
    }
  });
}

export function localizacao() {
  const vazio = { latitude: null, longitude: null, precisaoM: null };
  return new Promise(resolve => {
    if (!navigator.geolocation) return resolve(vazio);
    navigator.geolocation.getCurrentPosition(
      p => resolve({ latitude: +p.coords.latitude.toFixed(6), longitude: +p.coords.longitude.toFixed(6), precisaoM: Math.round(p.coords.accuracy) }),
      () => resolve(vazio),
      { enableHighAccuracy: true, timeout: 10000, maximumAge: 30000 });
  });
}

function chaveDispositivo(eu) { return `dispositivo_${eu.usuarioId}_${eu.empresaAtiva.id}`; }

async function tokenDispositivo(eu, maquina) {
  const chave = chaveDispositivo(eu);
  const salvo = (await chrome.storage.local.get(chave))[chave];
  if (salvo) return salvo;
  const nome = maquina?.hostname ? `Extensão Chrome · ${maquina.hostname}` : 'Extensão Chrome';
  const r = await api('/dispositivos', { metodo: 'POST', corpo: { nome, tipo: 'Extensao' } });
  await chrome.storage.local.set({ [chave]: r.token });
  return r.token;
}

export async function registrar(eu) {
  const [coords, maquina] = await Promise.all([localizacao(), infoDaMaquina()]);
  const corpo = { ...coords, hostname: maquina?.hostname ?? null, horaDispositivo: new Date().toISOString() };
  const idempotencia = crypto.randomUUID();
  const enviar = async token => api('/marcacoes', { metodo: 'POST', corpo, cabecalhos: { 'X-Dispositivo-Token': token, 'Idempotency-Key': idempotencia } });
  try {
    return await enviar(await tokenDispositivo(eu, maquina));
  } catch (e) {
    if (!(e instanceof ErroApi) || e.codigo !== 'dispositivo_nao_autorizado') throw e;
    await chrome.storage.local.remove(chaveDispositivo(eu)); // revogado: autoriza de novo e tenta uma vez
    return enviar(await tokenDispositivo(eu, maquina));
  }
}
