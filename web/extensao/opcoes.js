import { configuracao, sair } from './api.js';

const $ = id => document.getElementById(id);
const atual = await configuracao();
$('apiUrl').value = atual.apiUrl;
$('portalUrl').value = atual.portalUrl;

$('form').addEventListener('submit', async ev => {
  ev.preventDefault();
  const apiUrl = $('apiUrl').value.trim().replace(/\/$/, '');
  const portalUrl = $('portalUrl').value.trim().replace(/\/$/, '');
  const origem = new URL(apiUrl).origin + '/*';
  const local = /^https?:\/\/localhost(:\d+)?$/.test(new URL(apiUrl).origin);
  if (!local && !(await chrome.permissions.request({ origins: [origem] }))) {
    $('msg').textContent = 'Sem a permissão de acesso, a extensão não consegue falar com essa API.';
    $('msg').hidden = false;
    return;
  }
  if (apiUrl !== atual.apiUrl) await sair(false); // outra API = outra sessão
  await chrome.storage.local.set({ apiUrl, portalUrl });
  $('msg').textContent = 'Salvo.';
  $('msg').hidden = false;
});
