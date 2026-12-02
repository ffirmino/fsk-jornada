import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { EntradaCooperado, SimulacaoCooperado } from '../../core/modelos';
import { Icone } from '../../layout/icone';
import { agruparMemoria, Fatia } from './clt';
import { SimulacoesSalvas } from './simulacoes-salvas';

const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
const ENTRADA: EntradaCooperado = { producao: 10000, taxaAdministrativa: 0.10, fundos: 0, dependentes: 0, outrosDescontos: 0, mesesNoAno: 12 };

/** Calculadora do cooperado de cooperativa de trabalho. */
@Component({
  selector: 'fj-calculadora-cooperado',
  imports: [Icone, SimulacoesSalvas],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './cooperado.html',
  styleUrl: './calculadora.scss',
})
export class CalculadoraCooperadoPagina {
  private readonly http = inject(HttpClient);
  private temporizador?: ReturnType<typeof setTimeout>;

  protected readonly entrada = signal<EntradaCooperado>({ ...ENTRADA });
  protected readonly simulacao = signal<SimulacaoCooperado | null>(null);
  protected readonly calculando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly memoriaAberta = signal(false);

  protected readonly r = computed(() => this.simulacao()?.resultado ?? null);
  protected readonly memoria = computed(() => agruparMemoria(this.r()?.memoria ?? []));
  protected readonly nomeSugerido = computed(() => `Cooperado ${brl.format(this.entrada().producao)}/mês`);

  protected readonly fatias = computed<Fatia[]>(() => {
    const r = this.r();
    if (!r || r.producao <= 0) return [];
    return [
      { chave: 'taxa', cor: 'desp', rotulo: 'Taxa da cooperativa e fundos', valor: r.taxaAdministrativa + r.fundos },
      { chave: 'inss', cor: 'inss', rotulo: 'INSS (20%)', valor: r.inss },
      { chave: 'irrf', cor: 'irrf', rotulo: 'IRRF', valor: r.irrf },
      { chave: 'outros', cor: 'div', rotulo: 'Outros descontos', valor: r.outrosDescontos },
      { chave: 'bolso', cor: 'bolso', rotulo: 'No bolso', valor: Math.max(0, r.liquido) },
    ].map(f => ({ ...f, pct: (f.valor / r.producao) * 100 }));
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.temporizador));
    void this.simular();
  }

  protected alterar<K extends keyof EntradaCooperado>(campo: K, valor: EntradaCooperado[K]): void {
    this.entrada.set({ ...this.entrada(), [campo]: valor });
    this.agendar();
  }

  protected carregar(salva: unknown): void {
    this.entrada.set({ ...ENTRADA, ...(salva as Partial<EntradaCooperado>) });
    this.agendar(0);
  }

  protected numero(texto: string): number { const n = Number(String(texto).replace(',', '.')); return Number.isFinite(n) ? n : 0; }

  private agendar(ms = 350): void {
    clearTimeout(this.temporizador);
    this.temporizador = setTimeout(() => void this.simular(), ms);
  }

  private async simular(): Promise<void> {
    if (this.entrada().producao <= 0) { this.erro.set('Informe a produção mensal.'); return; }
    this.calculando.set(true);
    try {
      this.simulacao.set(await firstValueFrom(this.http.post<SimulacaoCooperado>('/api/v1/calculadoras/cooperado', this.entrada())));
      this.erro.set(null);
    } catch (err) {
      this.erro.set(mensagemDeErro(err));
    } finally {
      this.calculando.set(false);
    }
  }

  protected moeda(v: number): string { return brl.format(v); }
  protected pct(v: number, casas = 1): string { return (v * 100).toLocaleString('pt-BR', { maximumFractionDigits: casas }) + '%'; }
  protected data(iso: string): string { return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR'); }
}
