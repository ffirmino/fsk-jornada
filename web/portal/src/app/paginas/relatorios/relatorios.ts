import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { mensagemDeErro } from '../../core/erro';
import { SituacaoFiscal, ConfiguracaoBanco, Folha, Ocorrencias, PainelBanco, RelatoriosService } from '../../core/relatorios.service';
import { competenciaAtual, hm, nomeCompetencia, somarMeses } from '../../core/tempo';
import { Icone } from '../../layout/icone';

type Aba = 'folha' | 'ocorrencias' | 'banco' | 'fiscal';

@Component({
  selector: 'fj-relatorios',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './relatorios.html',
  styleUrl: './relatorios.scss',
})
export class Relatorios {
  private readonly servico = inject(RelatoriosService);
  private readonly rota = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly hm = hm;
  protected readonly aba = signal<Aba>('folha');
  protected readonly competencia = signal(competenciaAtual());
  protected readonly nome = nomeCompetencia;
  protected readonly nomeMes = computed(() => nomeCompetencia(this.competencia()));
  protected readonly podeAvancar = computed(() => this.competencia() < competenciaAtual());
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);

  protected readonly folha = signal<Folha | null>(null);
  protected readonly busca = signal('');
  protected readonly linhas = computed(() => {
    const t = this.busca().trim().toLowerCase();
    return (this.folha()?.linhas ?? []).filter(l => !t || l.colaborador.toLowerCase().includes(t) || (l.equipe ?? '').toLowerCase().includes(t));
  });

  protected readonly ocorrencias = signal<Ocorrencias | null>(null);
  protected readonly filtroCodigo = signal<string | null>(null);
  protected readonly itensOcorrencia = computed(() =>
    (this.ocorrencias()?.itens ?? []).filter(i => !this.filtroCodigo() || i.codigo === this.filtroCodigo()));

  protected readonly painel = signal<PainelBanco | null>(null);
  protected readonly fiscal = signal<SituacaoFiscal | null>(null);
  protected readonly afdDe = signal('');
  protected readonly afdAte = signal('');
  protected readonly baixando = signal<string | null>(null);
  protected readonly config = signal<ConfiguracaoBanco>({ ativo: false, prazoMeses: 6 });

  constructor() {
    this.rota.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      this.aba.set((q.get('aba') as Aba) ?? 'folha');
      this.competencia.set(q.get('competencia') ?? competenciaAtual());
      void this.carregar();
    });
  }

  protected ir(params: Record<string, string | null>): void {
    void this.router.navigate([], { relativeTo: this.rota, queryParams: params, queryParamsHandling: 'merge' });
  }
  protected mudarMes(n: number): void { this.ir({ competencia: somarMeses(this.competencia(), n) }); }

  private async carregar(): Promise<void> {
    this.erro.set(null);
    try {
      switch (this.aba()) {
        case 'folha': this.folha.set(null); this.folha.set(await this.servico.folha(this.competencia())); break;
        case 'ocorrencias': this.ocorrencias.set(null); this.ocorrencias.set(await this.servico.ocorrencias(this.competencia())); break;
        case 'fiscal': {
          const [a, m] = this.competencia().split('-').map(Number);
          this.afdDe.set(`${this.competencia()}-01`);
          this.afdAte.set(`${this.competencia()}-${String(new Date(a, m, 0).getDate()).padStart(2, '0')}`);
          this.fiscal.set(await this.servico.situacaoFiscal());
          break;
        }
        case 'banco': {
          const [p, c] = await Promise.all([this.servico.painelBanco(), this.servico.configBanco()]);
          this.painel.set(p);
          this.config.set(c);
          break;
        }
      }
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  protected baixar(tipo: 'folha' | 'ocorrencias'): void {
    this.servico.csv(`/api/v1/relatorios/${tipo}.csv`, this.competencia(), `${tipo}-${this.competencia()}.csv`)
      .catch(e => this.erro.set(mensagemDeErro(e)));
  }

  protected async baixarFiscal(tipo: 'afd' | 'aej'): Promise<void> {
    this.erro.set(null);
    this.baixando.set(tipo);
    try {
      if (tipo === 'afd') await this.servico.baixar('/api/v1/fiscal/afd', { de: this.afdDe(), ate: this.afdAte() }, 'AFD.zip');
      else await this.servico.baixar('/api/v1/fiscal/aej', { competencia: this.competencia() }, `AEJ-${this.competencia()}.zip`);
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.baixando.set(null);
    }
  }

  protected async salvarConfig(): Promise<void> {
    this.erro.set(null);
    try {
      this.config.set(await this.servico.configurarBanco(this.config()));
      this.aviso.set(this.config().ativo
        ? `Banco de horas ligado: o saldo de cada mês fechado vai para o banco, com ${this.config().prazoMeses} meses para compensar.`
        : 'Banco de horas desligado: as horas extras voltam a ir para a folha.');
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  protected dataBr(iso: string | null): string { if (!iso) return '—'; const [a, m, d] = iso.slice(0, 10).split('-'); return `${d}/${m}/${a}`; }
  protected h(min: number): string { return min ? hm(min) : '—'; }
}
