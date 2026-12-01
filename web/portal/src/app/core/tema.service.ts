import { Injectable, signal } from '@angular/core';
import { Eu } from './modelos';

export interface Tema {
  id: string;
  nome: string;
  primaria: string;   // menu lateral e painéis escuros
  destaque: string;   // botões e realces
  fundo: string;      // fundo da página
  escuro?: boolean;   // superfícies escuras (modo noturno)
}

/** Temas prontos. "empresa" usa as cores definidas pelo Admin. */
export const TEMAS: Tema[] = [
  { id: 'floresta', nome: 'Floresta', primaria: '#1f4d45', destaque: '#d4a62a', fundo: '#e3eeeb' },
  { id: 'oceano', nome: 'Oceano', primaria: '#1e3a5f', destaque: '#f2994a', fundo: '#e6edf5' },
  { id: 'grafite', nome: 'Grafite', primaria: '#2b2f36', destaque: '#4f8cff', fundo: '#eceef2' },
  { id: 'vinho', nome: 'Vinho', primaria: '#5b2136', destaque: '#e3a857', fundo: '#f3eaed' },
  { id: 'lavanda', nome: 'Lavanda', primaria: '#3d3570', destaque: '#2fbf9a', fundo: '#ecebf6' },
  { id: 'noturno', nome: 'Noturno', primaria: '#1c2731', destaque: '#d4a62a', fundo: '#0b0f12', escuro: true },
];

export const TEMA_PADRAO = TEMAS[0];

/**
 * Aplica o tema trocando variáveis CSS no :root. Nenhum componente usa cor fixa:
 * tudo lê --fj-*. As cores de texto sobre primária/destaque são calculadas pelo contraste,
 * então mesmo uma cor clara escolhida pelo Admin continua legível.
 */
@Injectable({ providedIn: 'root' })
export class TemaService {
  readonly atual = signal<Tema>(TEMA_PADRAO);

  temaDaEmpresa(eu: Eu): Tema | null {
    const { primaria, destaque } = eu.temaEmpresa;
    if (!primaria && !destaque) return null;
    return {
      id: 'empresa', nome: eu.empresaAtiva.nome,
      primaria: primaria ?? TEMA_PADRAO.primaria,
      destaque: destaque ?? TEMA_PADRAO.destaque,
      fundo: misturar(primaria ?? TEMA_PADRAO.primaria, '#ffffff', 0.88),
    };
  }

  /** Preferência do usuário > cores da empresa > Floresta. */
  aplicarDoUsuario(eu: Eu): void {
    const preferido = TEMAS.find(t => t.id === eu.temaPreferido);
    this.aplicar(preferido ?? this.temaDaEmpresa(eu) ?? TEMA_PADRAO);
  }

  aplicar(t: Tema): void {
    const raiz = document.documentElement.style;
    const escuro = !!t.escuro;
    const v: Record<string, string> = {
      '--fj-primaria': t.primaria,
      '--fj-primaria-suave': misturar(t.primaria, escuro ? '#ffffff' : '#ffffff', escuro ? 0.06 : 0.1),
      '--fj-sobre-primaria': contraste(t.primaria),
      '--fj-sobre-primaria-suave': transparente(contraste(t.primaria), 0.68),
      '--fj-destaque': t.destaque,
      '--fj-destaque-forte': misturar(t.destaque, '#000000', 0.12),
      '--fj-sobre-destaque': contraste(t.destaque),
      '--fj-fundo': t.fundo,
      '--fj-superficie': escuro ? '#151d23' : '#ffffff',
      '--fj-superficie-2': escuro ? '#222c33' : misturar(t.fundo, '#ffffff', 0.55),
      '--fj-texto': escuro ? '#e8eef0' : '#1d2a2e',
      '--fj-texto-suave': escuro ? '#9aa9b0' : '#5f6f74',
      '--fj-borda': escuro ? '#2d3940' : misturar(t.fundo, '#000000', 0.08),
    };
    Object.entries(v).forEach(([k, valor]) => raiz.setProperty(k, valor));
    document.documentElement.dataset['tema'] = escuro ? 'escuro' : 'claro';
    this.atual.set(t);
  }
}

function rgb(hex: string): [number, number, number] {
  let h = hex.replace('#', '');
  if (h.length === 3) h = h.split('').map(c => c + c).join('');
  const n = parseInt(h, 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

function hex([r, g, b]: number[]): string {
  return '#' + [r, g, b].map(x => Math.round(Math.min(255, Math.max(0, x))).toString(16).padStart(2, '0')).join('');
}

/** Mistura a com b na proporção p (0 = só a, 1 = só b). */
export function misturar(a: string, b: string, p: number): string {
  const [x, y] = [rgb(a), rgb(b)];
  return hex(x.map((c, i) => c + (y[i] - c) * p));
}

function transparente(cor: string, alfa: number): string {
  const [r, g, b] = rgb(cor);
  return `rgba(${r}, ${g}, ${b}, ${alfa})`;
}

/** Luminância relativa (WCAG 2.x). */
function luminancia(cor: string): number {
  const [r, g, b] = rgb(cor).map(c => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** Texto branco ou quase preto, o que der mais contraste sobre a cor. */
export function contraste(fundo: string): string {
  const l = luminancia(fundo);
  const comBranco = 1.05 / (l + 0.05);
  const comEscuro = (l + 0.05) / (luminancia('#1d2a2e') + 0.05);
  return comBranco >= comEscuro ? '#ffffff' : '#1d2a2e';
}
