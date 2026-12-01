import { api, configuracao, entrar, sair, temSessao, ErroApi } from './api.js';
import { infoDaMaquina, registrar } from './ponto.js';

const $ = id => document.getElementById(id);
let eu = null;

function mostrar(tela) {
  for (const t of ['carregando', 'tela-login', 'tela-ponto']) $(t).hidden = t !== tela;
}

function erro(el, msg) { $(el).textContent = msg ?? ''; $(el).hidden = !msg; }

/** Cores da empresa (definidas pelo Admin no portal), com texto legível por contraste. */
function aplicarTema(tema) {
  const raiz = document.documentElement.style;
  const contraste = hex => {
    const n = parseInt(hex.slice(1).padEnd(6, hex.slice(1)), 16);
    const [r, g, b] = [n >> 16 & 255, n >> 8 & 255, n & 255].map(c => { c /= 255; return c <= .03928 ? c / 12.92 : ((c + .055) / 1.055) ** 2.4; });
    return (.2126 * r + .7152 * g + .0722 * b) > .35 ? '#1d2a2e' : '#ffffff';
  };
  if (tema?.primaria) { raiz.setProperty('--primaria', tema.primaria); raiz.setProperty('--sobre-primaria', contraste(tema.primaria)); }
  if (tema?.destaque) { raiz.setProperty('--destaque', tema.destaque); raiz.setProperty('--sobre-destaque', contraste(tema.destaque)); }
}

function relogio() {
  const agora = new Date();
  $('relogio').textContent = agora.toLocaleTimeString('pt-BR');
  const d = agora.toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: 'long' });
  $('data').textContent = d.charAt(0).toUpperCase() + d.slice(1);
}

async function carregarHoje() {
  const hoje = await api('/marcacoes/hoje');
  $('sem-colaborador').hidden = hoje.temColaborador;
  $('registrar').hidden = !hoje.temColaborador;
  $('registrar').textContent = `Registrar ${hoje.proximoTipo.toLowerCase()}`;
  $('jornada').hidden = !hoje.jornada;
  $('jornada').textContent = hoje.jornada ? `${hoje.horarioPrevisto ?? 'folga hoje'} · ${hoje.jornada}` : '';

  const lista = $('marcacoes');
  lista.replaceChildren();
  if (!hoje.marcacoes.length) {
    const li = document.createElement('li'); li.className = 'vazio'; li.textContent = 'Nenhuma marcação ainda';
    lista.append(li);
  }
  for (const m of hoje.marcacoes) {
    const li = document.createElement('li');
    const tipo = document.createElement('span'); tipo.className = 'tipo'; tipo.textContent = m.tipo + (m.foraCerca ? ' · fora da cerca' : '');
    const hora = document.createElement('span'); hora.className = 'hora'; hora.textContent = m.hora;
    li.append(tipo, hora);
    lista.append(li);
  }
}

async function abrirPonto() {
  eu = await api('/auth/me');
  aplicarTema(eu.temaEmpresa);
  $('nome').textContent = eu.nome;
  $('empresa').textContent = eu.empresaAtiva.nome;
  $('iniciais').textContent = eu.nome.split(' ').filter(Boolean).slice(0, 2).map(p => p[0]).join('').toUpperCase();
  relogio();
  setInterval(relogio, 1000);
  await carregarHoje();
  infoDaMaquina().then(m => { $('maquina').textContent = m?.hostname ? `🖥 ${m.hostname}` : ''; });
  mostrar('tela-ponto');
}

async function iniciar() {
  mostrar('carregando');
  try {
    if (await temSessao()) { await abrirPonto(); return; }
  } catch (e) {
    if (e instanceof ErroApi && e.codigo === 'sem_conexao') { mostrar('tela-login'); erro('erro-login', e.message); return; }
  }
  mostrar('tela-login');
}

$('form-login').addEventListener('submit', async ev => {
  ev.preventDefault();
  erro('erro-login', null);
  $('botao-entrar').disabled = true;
  try {
    await entrar($('email').value.trim(), $('senha').value);
    $('senha').value = '';
    await abrirPonto();
  } catch (e) {
    erro('erro-login', e.message);
  } finally {
    $('botao-entrar').disabled = false;
  }
});

$('registrar').addEventListener('click', async () => {
  const botao = $('registrar');
  botao.disabled = true;
  botao.textContent = 'Registrando…';
  erro('erro-ponto', null);
  try {
    const c = await registrar(eu);
    const hora = new Date(c.dataHora).toLocaleTimeString('pt-BR');
    $('comp-titulo').textContent = `${c.tipo} registrada às ${hora}`;
    $('comp-detalhe').textContent = `NSR ${c.nsr} · ${c.empresa}`;
    if (c.foraCerca) {
      const f = document.createElement('span'); f.className = 'fora'; f.textContent = ` · fora da cerca (${c.distanciaM} m)`;
      $('comp-detalhe').append(f);
    }
    $('comp-hash').textContent = c.hash;
    $('comprovante').hidden = false;
    await carregarHoje();
  } catch (e) {
    erro('erro-ponto', e.message);
    await carregarHoje().catch(() => {});
  } finally {
    botao.disabled = false;
  }
});

$('sair').addEventListener('click', async () => { await sair(); location.reload(); });
$('abrir-opcoes').addEventListener('click', () => chrome.runtime.openOptionsPage());
$('abrir-portal').addEventListener('click', async ev => {
  ev.preventDefault();
  chrome.tabs.create({ url: (await configuracao()).portalUrl });
});

iniciar();
