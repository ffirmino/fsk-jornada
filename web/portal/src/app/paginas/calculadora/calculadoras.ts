import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

/** Abas das calculadoras: PJ, CLT, Cooperado e o comparativo entre os três. */
@Component({
  selector: 'fj-calculadoras',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nav class="abas" aria-label="Calculadoras">
      @for (a of abas; track a.rota) {
        <a [routerLink]="a.rota" routerLinkActive="ativa" [routerLinkActiveOptions]="{ exact: true }" ariaCurrentWhenActive="page">{{ a.rotulo }}</a>
      }
    </nav>
    <router-outlet />
  `,
  styles: `
    .abas { display: flex; gap: 4px; margin-bottom: 18px; border-bottom: 1.5px solid var(--fj-borda); overflow-x: auto;
      a { padding: 10px 16px; font-size: 13px; font-weight: 700; color: var(--fj-texto-suave); text-decoration: none; white-space: nowrap;
        border-bottom: 3px solid transparent; margin-bottom: -1.5px;
        &.ativa { color: var(--fj-texto); border-bottom-color: var(--fj-destaque); }
        &:hover { color: var(--fj-texto); } } }
  `,
})
export class Calculadoras {
  protected readonly abas = [
    { rota: '/calculadora', rotulo: 'PJ' },
    { rota: '/calculadora/clt', rotulo: 'CLT' },
    { rota: '/calculadora/cooperado', rotulo: 'Cooperado' },
    { rota: '/calculadora/comparativo', rotulo: 'Comparativo' },
  ];
}
