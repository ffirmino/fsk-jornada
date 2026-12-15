import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/** Ícones de traço desenhados para o FSK Jornada (24x24, stroke=currentColor). */
const CAMINHOS: Record<string, string> = {
  inicio: 'M4 11l8-7 8 7M6 9.5V20h4v-5h4v5h4V9.5',
  relogio: 'M12 7v5l3 2M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0z',
  pessoas: 'M16 20v-1.5a3.5 3.5 0 0 0-3.5-3.5h-5A3.5 3.5 0 0 0 4 18.5V20M10 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zM20 20v-1.5a3.5 3.5 0 0 0-2.5-3.35M15.5 4.15a3.5 3.5 0 0 1 0 6.7',
  equipes: 'M12 3l9 5-9 5-9-5 9-5zM3 13l9 5 9-5M3 17.5l9 5 9-5',
  predio: 'M4 21V5l8-3v19M12 8h8v13M8 7h.01M8 11h.01M8 15h.01M16 12h.01M16 16h.01M2 21h20',
  usuarios: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM5 20a7 7 0 0 1 9.5-6.5M19 15v6M16 18h6',
  paleta: 'M12 21a9 9 0 1 1 9-9c0 2.5-2 3.5-4 3.5h-2a2 2 0 0 0-1.5 3.3c.4.5.5 1 .5 1.2 0 .6-.9 1-2 1zM7.5 11h.01M10 7h.01M15 7.5h.01',
  sair: 'M15 4h3a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2h-3M10 16l-4-4 4-4M6 12h11',
  mais: 'M12 5v14M5 12h14',
  busca: 'M11 18a7 7 0 1 0 0-14 7 7 0 0 0 0 14zM20 20l-4-4',
  fechar: 'M6 6l12 12M18 6L6 18',
  calculadora: 'M6 3h12a1 1 0 0 1 1 1v16a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1zM8 7h8v3H8zM8 14h.01M12 14h.01M16 14h.01M8 17.5h.01M12 17.5h.01M16 17.5h.01',
  aprovar: 'M9 12l2 2 4-4M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0z',
  local: 'M12 21s-7-6.2-7-11.5A7 7 0 0 1 19 9.5C19 14.8 12 21 12 21zM12 12a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5z',
  troca: 'M7 4L3 8l4 4M3 8h14M17 20l4-4-4-4M21 16H7',
  dedo: 'M12 11v4M8.5 7.5A5 5 0 0 1 17 11v2a9 9 0 0 1-1 4M7 11c0 3-.5 5-2 7M12 3a8 8 0 0 1 8 8v1M4.3 7A8 8 0 0 1 8 4',
  calendario: 'M4 6h16v15H4zM4 10h16M8 3v4M16 3v4',
  seta: 'M9 6l6 6-6 6',
  voltar: 'M15 6l-6 6 6 6',
  jornada: 'M12 7v5l3 2M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0zM3 12h2M19 12h2M12 3v2M12 19v2',
  email: 'M4 6h16v12H4zM4 7l8 6 8-6',
  copiar: 'M9 9h10v10H9zM5 15V5h10',
  lixeira: 'M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3',
  engrenagem: 'M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6zM19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z',
  lapis: 'M4 20h4L19 9l-4-4L4 16zM13.5 6.5l4 4',
  cadeado: 'M6 11h12v10H6zM8 11V8a4 4 0 0 1 8 0v3',
  olho: 'M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z',
  'olho-fechado': 'M3 3l18 18M10.6 5.1A10.7 10.7 0 0 1 12 5c6.5 0 10 7 10 7a17.6 17.6 0 0 1-3.2 4.2M6.6 6.6C3.8 8.4 2 12 2 12s3.5 7 10 7a9.7 9.7 0 0 0 5.4-1.6M9.9 9.9a3 3 0 0 0 4.2 4.2',
  caixa: 'M3 13l3-8h12l3 8v6H3zM3 13h5l1 3h6l1-3h5',
  check: 'M5 12l5 5L20 7',
  espelho: 'M7 3h7l5 5v13H7zM14 3v5h5M10 12h6M10 16h6M10 8h1',
  painel: 'M4 20V10M10 20V4M16 20v-7M22 20H2',
  impressora: 'M7 9V3h10v6M7 17H4v-7h16v7h-3M7 14h10v7H7z',
  'relogio-lista': 'M4 6h9M4 11h6M4 16h5M17 12a5 5 0 1 0 0 10 5 5 0 0 0 0-10zM17 14.5V17l1.6 1',
  envio: 'M3 11l18-8-8 18-2-8-8-2zM11 13l10-10',
  baixar: 'M12 4v11M7 10l5 5 5-5M5 20h14',
  banco: 'M3 10l9-5 9 5M5 10v8M9.5 10v8M14.5 10v8M19 10v8M3 20h18',
  grafico: 'M4 20V10M10 20V4M16 20v-7M22 20H2',
  camera: 'M4 8h3l2-3h6l2 3h3v11H4zM12 17a4 4 0 1 0 0-8 4 4 0 0 0 0 8',
  atestado: 'M7 3h7l5 5v13H7zM14 3v5h5M13 11v6M10 14h6',
  alerta: 'M12 9v4M12 17h.01M10.3 3.9L2 18a2 2 0 0 0 1.7 3h16.6a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z',
};

@Component({
  selector: 'fj-icone',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<svg [attr.width]="tamanho()" [attr.height]="tamanho()" viewBox="0 0 24 24" fill="none" stroke="currentColor"
    stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="d()" /></svg>`,
  styles: `:host { display: inline-flex; flex: none; }`,
})
export class Icone {
  readonly nome = input.required<string>();
  readonly tamanho = input(20);
  protected readonly d = computed(() => CAMINHOS[this.nome()] ?? '');
}
