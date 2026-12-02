import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { CLASSE_STATUS, ROTULO_STATUS } from '../../core/ajustes.service';
import { mensagemDeErro } from '../../core/erro';
import { AceitesPeriodo, AtestadosService } from '../../core/atestados.service';
import { ConfiguracaoApuracao, Integridade, PendenciasPeriodo, Periodo, StatusPeriodo } from '../../core/modelos';
import { nomeCompetencia } from '../../core/tempo';
import { Icone } from '../../layout/icone';

/** RH: dia de início do período, homologação e o fechamento mês a mês. */
@Component({
  selector: 'fj-fechamento',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './fechamento.html',
  styleUrl: './fechamento.scss',
})
export class Fechamento {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/periodos';

  protected readonly nomeCompetencia = nomeCompetencia;
  protected readonly rotuloStatus = ROTULO_STATUS;
  protected readonly classeStatus = CLASSE_STATUS;
  protected readonly dias = Array.from({ length: 28 }, (_, i) => i + 1);

  protected readonly config = signal<ConfiguracaoApuracao | null>(null);
  protected readonly integridade = signal<Integridade | null>(null);
  protected readonly periodos = signal<Periodo[] | null>(null);
  protected readonly aberto = signal<string | null>(null);
  protected readonly pendencias = signal<PendenciasPeriodo | null>(null);
  protected readonly reabrindo = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly confirmando = signal<string | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly aceites = signal<AceitesPeriodo | null>(null);
  private readonly atestados = inject(AtestadosService);

  constructor() { void this.carregar(); }

  private async carregar(): Promise<void> {
    try {
      const [c, p, i] = await Promise.all([
        firstValueFrom(this.http.get<ConfiguracaoApuracao>(`${this.base}/configuracao`)),
        firstValueFrom(this.http.get<Periodo[]>(this.base)),
        firstValueFrom(this.http.get<Integridade>(`${this.base}/integridade`)),
      ]);
      this.config.set(c);
      this.integridade.set(i);
      this.periodos.set(p);
      if (this.aberto()) await this.verPendencias(this.aberto()!, true);
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  protected async salvarConfig(dia: number, exige: boolean): Promise<void> {
    await this.executar(async () => {
      this.config.set(await firstValueFrom(this.http.put<ConfiguracaoApuracao>(`${this.base}/configuracao`,
        { diaInicioPeriodo: dia, exigeHomologacaoIndividual: exige })));
      this.aviso.set('Configuração salva.');
    });
  }

  protected async verPendencias(competencia: string, manter = false): Promise<void> {
    if (this.aberto() === competencia && !manter) { this.aberto.set(null); return; }
    this.aberto.set(competencia);
    this.pendencias.set(null);
    this.aceites.set(null);
    try {
      this.pendencias.set(await firstValueFrom(this.http.get<PendenciasPeriodo>(`${this.base}/${competencia}/pendencias`)));
      if (this.periodos()?.find(p => p.competencia === competencia)?.status === 'Fechado')
        this.aceites.set(await this.atestados.aceitesDoPeriodo(competencia));
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  protected async iniciar(p: Periodo): Promise<void> {
    await this.executar(async () => {
      await firstValueFrom(this.http.post(`${this.base}/${p.competencia}/iniciar-fechamento`, {}));
      this.aviso.set(`${nomeCompetencia(p.competencia)} em fechamento: só o RH lança ajustes agora.`);
    });
  }

  protected async fechar(p: Periodo): Promise<void> {
    await this.executar(async () => {
      const r = await firstValueFrom(this.http.post<Periodo>(`${this.base}/${p.competencia}/fechar`, {}));
      this.confirmando.set(null);
      this.aviso.set(`${nomeCompetencia(p.competencia)} fechado. Hash ${r.hashFechamento?.slice(0, 12)}…`);
    });
  }

  protected async reabrir(p: Periodo): Promise<void> {
    await this.executar(async () => {
      await firstValueFrom(this.http.post(`${this.base}/${p.competencia}/reabrir`, { motivo: this.motivo().trim() }));
      this.reabrindo.set(null);
      this.motivo.set('');
      this.aviso.set(`${nomeCompetencia(p.competencia)} reaberto.`);
    });
  }

  private async executar(acao: () => Promise<void>): Promise<void> {
    this.ocupado.set(true);
    this.erro.set(null);
    this.aviso.set(null);
    try {
      await acao();
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.ocupado.set(false);
    }
  }

  protected rotulo(s: StatusPeriodo, emCurso: boolean): string {
    return s === 'Fechado' ? 'Fechado' : s === 'EmFechamento' ? 'Em fechamento' : emCurso ? 'Em curso' : 'Aberto';
  }
  protected classe(s: StatusPeriodo, emCurso: boolean): string {
    return s === 'Fechado' ? 'ok' : s === 'EmFechamento' || !emCurso ? 'destaque' : '';
  }
  protected data(iso: string): string { return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' }); }
  protected quando(iso: string): string { return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }); }
}
