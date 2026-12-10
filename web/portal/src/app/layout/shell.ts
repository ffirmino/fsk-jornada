import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { MinhaAssinatura, PlataformaService } from '../core/plataforma.service';
import { ActivatedRoute, NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map } from 'rxjs';
import { Permissao } from '../core/modelos';
import { SessaoService } from '../core/sessao.service';
import { Icone } from './icone';

interface ItemMenu { rota: string; rotulo: string; icone: string; permissao?: string; exato?: boolean; }

const MENU: ItemMenu[] = [
  { rota: '/', rotulo: 'Meu ponto', icone: 'relogio', exato: true },
  { rota: '/espelho', rotulo: 'Meu espelho', icone: 'espelho', permissao: Permissao.EspelhoProprio, exato: true },
  { rota: '/espelhos', rotulo: 'Espelhos da equipe', icone: 'painel', permissao: Permissao.EspelhoEquipe },
  { rota: '/ajustes', rotulo: 'Ajustes', icone: 'caixa', permissao: Permissao.AjusteSolicitar },
  { rota: '/timesheet', rotulo: 'Timesheet', icone: 'relogio-lista', permissao: Permissao.TimesheetLancar },
  { rota: '/atestados', rotulo: 'Atestados', icone: 'atestado', permissao: Permissao.AjusteSolicitar },
  { rota: '/banco-horas', rotulo: 'Banco de horas', icone: 'banco', permissao: Permissao.EspelhoProprio },
  { rota: '/relatorios', rotulo: 'Relatórios', icone: 'grafico', permissao: Permissao.PeriodoFechar },
  { rota: '/contabilidade', rotulo: 'Contabilidade', icone: 'envio', permissao: Permissao.PeriodoFechar },
  { rota: '/fechamento', rotulo: 'Fechamento', icone: 'cadeado', permissao: Permissao.PeriodoFechar },
  { rota: '/calculadora', rotulo: 'Calculadoras', icone: 'calculadora', permissao: Permissao.Calculadoras },
  { rota: '/plataforma', rotulo: 'Empresas', icone: 'predio', permissao: Permissao.SistemaAdministrar },
  { rota: '/administracao', rotulo: 'Administração', icone: 'engrenagem', permissao: Permissao.SistemaAdministrar },
  { rota: '/colaboradores', rotulo: 'Colaboradores', icone: 'pessoas', permissao: Permissao.CadastrosLer },
  { rota: '/equipes', rotulo: 'Equipes', icone: 'equipes', permissao: Permissao.CadastrosLer },
  { rota: '/estabelecimentos', rotulo: 'Estabelecimentos', icone: 'predio', permissao: Permissao.CadastrosLer },
  { rota: '/jornadas', rotulo: 'Jornadas', icone: 'jornada', permissao: Permissao.CadastrosLer },
  { rota: '/feriados', rotulo: 'Feriados', icone: 'calendario', permissao: Permissao.CadastrosLer },
  { rota: '/usuarios', rotulo: 'Usuários', icone: 'usuarios', permissao: Permissao.UsuariosGerenciar },
  { rota: '/dispositivos', rotulo: 'Meus dispositivos', icone: 'dedo', permissao: Permissao.PontoRegistrar },
  { rota: '/aparencia', rotulo: 'Aparência', icone: 'paleta' },
];

@Component({
  selector: 'fj-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  protected readonly sessao = inject(SessaoService);
  private readonly router = inject(Router);
  private readonly rota = inject(ActivatedRoute);

  protected readonly eu = this.sessao.eu;
  private readonly plataforma = inject(PlataformaService);
  /** Aviso do teste e do bloqueio da empresa ativa (recarrega ao trocar de empresa). */
  protected readonly assinatura = signal<MinhaAssinatura | null>(null);
  protected readonly ehGestor = computed(() => this.sessao.permissoes().has(Permissao.PeriodoFechar) || this.sessao.permissoes().has(Permissao.UsuariosGerenciar));
  private readonly carregarAssinatura = effect(() => {
    if (!this.eu()) return;
    this.plataforma.minha().then(a => this.assinatura.set(a.controlada ? a : null)).catch(() => this.assinatura.set(null));
  });
  protected readonly menu = computed(() => MENU.filter(i => !i.permissao || this.sessao.permissoes().has(i.permissao)));
  protected readonly iniciais = computed(() =>
    (this.eu()?.nome ?? '?').split(' ').filter(Boolean).slice(0, 2).map(p => p[0]).join('').toUpperCase());

  protected readonly titulo = toSignal(
    this.router.events.pipe(
      filter(e => e instanceof NavigationEnd),
      map(() => {
        let r = this.rota;
        while (r.firstChild) r = r.firstChild;
        return (r.snapshot.title as string | undefined)?.replace(' · FSK Jornada', '') ?? '';
      })),
    { initialValue: '' });

  protected dataBr(iso: string | null): string { if (!iso) return ''; const [a, m, d] = iso.split('-'); return `${d}/${m}/${a}`; }

  protected trocar(evento: Event): void {
    void this.sessao.trocarEmpresa((evento.target as HTMLSelectElement).value);
  }
}
