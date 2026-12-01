import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { EspelhoEquipe, ResumoEspelho } from '../../core/modelos';
import { competenciaAtual, hm, nomeCompetencia, somarMeses } from '../../core/tempo';
import { Icone } from '../../layout/icone';

type Ordem = 'nome' | 'saldo' | 'pendencias' | 'he';

@Component({
  selector: 'fj-espelhos',
  imports: [RouterLink, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './espelhos.html',
  styleUrl: './espelhos.scss',
})
export class Espelhos {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly rota = inject(ActivatedRoute);

  protected readonly hm = hm;
  protected readonly competencia = signal(competenciaAtual());
  protected readonly dados = signal<EspelhoEquipe | null>(null);
  protected readonly erro = signal<string | null>(null);
  protected readonly busca = signal('');
  protected readonly ordem = signal<Ordem>('nome');

  protected readonly nomeMes = computed(() => nomeCompetencia(this.competencia()));
  protected readonly podeAvancar = computed(() => this.competencia() < competenciaAtual());

  protected readonly linhas = computed(() => {
    const termo = this.busca().trim().toLowerCase();
    const lista = (this.dados()?.colaboradores ?? [])
      .filter(c => !termo || c.nome.toLowerCase().includes(termo) || (c.equipe ?? '').toLowerCase().includes(termo));
    const chave: Record<Ordem, (c: ResumoEspelho) => number | string> = {
      nome: c => c.nome,
      saldo: c => c.totais?.saldo ?? 0,
      pendencias: c => -this.pendencias(c),
      he: c => -((c.totais?.heUtil ?? 0) + (c.totais?.heDescanso ?? 0)),
    };
    const f = chave[this.ordem()];
    return [...lista].sort((a, b) => { const x = f(a), y = f(b); return x < y ? -1 : x > y ? 1 : a.nome.localeCompare(b.nome); });
  });

  protected readonly soma = computed(() => {
    const ts = this.linhas().map(l => l.totais).filter(t => !!t);
    const s = (f: (t: NonNullable<ResumoEspelho['totais']>) => number) => ts.reduce((a, t) => a + f(t), 0);
    return {
      trabalhado: s(t => t.minutosTrabalhados), he: s(t => t.heUtil + t.heDescanso), noturno: s(t => t.noturnoFicto),
      atrasos: s(t => t.atrasos), faltas: s(t => t.faltasDias), saldo: s(t => t.saldo), pendencias: this.linhas().reduce((a, l) => a + this.pendencias(l), 0),
    };
  });

  constructor() {
    this.rota.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      this.competencia.set(q.get('competencia') ?? competenciaAtual());
      void this.carregar();
    });
  }

  protected mudarMes(n: number): void {
    void this.router.navigate([], { relativeTo: this.rota, queryParams: { competencia: somarMeses(this.competencia(), n) } });
  }

  protected pendencias(c: ResumoEspelho): number {
    const t = c.totais;
    return t ? t.diasInconsistentes + t.dsrPerdidos + t.alertasCerca : 0;
  }

  protected iniciais(nome: string): string { return nome.split(' ').filter(Boolean).slice(0, 2).map(p => p[0]).join('').toUpperCase(); }

  private async carregar(): Promise<void> {
    this.erro.set(null);
    this.dados.set(null);
    try {
      this.dados.set(await firstValueFrom(this.http.get<EspelhoEquipe>('/api/v1/espelho/equipe', { params: { competencia: this.competencia() } })));
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }
}
