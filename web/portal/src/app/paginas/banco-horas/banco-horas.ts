import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { mensagemDeErro } from '../../core/erro';
import { Permissao } from '../../core/modelos';
import { ExtratoBanco, MovimentoBanco, RelatoriosService } from '../../core/relatorios.service';
import { SessaoService } from '../../core/sessao.service';
import { competenciaAtual, hm, nomeCompetencia } from '../../core/tempo';
import { lerHoras } from '../../core/timesheet.service';
import { Icone } from '../../layout/icone';

const ROTULO: Record<MovimentoBanco['tipo'], string> = {
  Apuracao: 'Fechamento do mês', Pagamento: 'Pago em folha', Desconto: 'Descontado em folha', Ajuste: 'Ajuste do RH', Vencimento: 'Venceu: pagar como extra',
};

@Component({
  selector: 'fj-banco-horas',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './banco-horas.html',
  styleUrl: './banco-horas.scss',
})
export class BancoHoras {
  private readonly servico = inject(RelatoriosService);
  private readonly sessao = inject(SessaoService);
  protected readonly hm = hm;
  protected readonly rotulo = ROTULO;
  protected readonly nome = nomeCompetencia;
  protected readonly ehRh = this.sessao.pode(Permissao.PeriodoFechar);
  protected readonly extrato = signal<ExtratoBanco | null>(null);
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly lancando = signal(false);
  protected readonly form = signal({ tipo: 'Pagamento', horas: '', sinal: 1, competencia: competenciaAtual(), motivo: '' });
  private colaboradorId: string | null = null;

  constructor() {
    inject(ActivatedRoute).queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      this.colaboradorId = q.get('colaboradorId');
      void this.carregar();
    });
  }

  private async carregar(): Promise<void> {
    try { this.extrato.set(await this.servico.extrato(this.colaboradorId)); }
    catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected alterar(k: 'tipo' | 'horas' | 'competencia' | 'motivo' | 'sinal', v: string | number): void {
    this.form.update(f => ({ ...f, [k]: v }));
  }

  protected async lancar(): Promise<void> {
    const e = this.extrato();
    const f = this.form();
    const min = lerHoras(f.horas);
    if (!e || !min) { this.erro.set('Informe as horas como 7:30, 7h30 ou 7,5.'); return; }
    this.lancando.set(true);
    this.erro.set(null);
    try {
      this.extrato.set(await this.servico.lancarBanco({
        colaboradorId: e.colaboradorId, tipo: f.tipo, minutos: f.tipo === 'Ajuste' ? min * f.sinal : min,
        competenciaFolha: f.tipo === 'Ajuste' ? null : f.competencia, motivo: f.motivo,
      }));
      this.aviso.set('Lançamento registrado no banco.');
      this.form.update(x => ({ ...x, horas: '', motivo: '' }));
    } catch (err) {
      this.erro.set(mensagemDeErro(err));
    } finally {
      this.lancando.set(false);
    }
  }

  protected dataBr(iso: string | null): string { if (!iso) return '—'; const [a, m, d] = iso.slice(0, 10).split('-'); return `${d}/${m}/${a}`; }
}
