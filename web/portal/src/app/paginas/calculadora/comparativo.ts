import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { ColunaComparativo, EntradaClt, EntradaComparativo, SimulacaoComparativo } from '../../core/modelos';
import { Icone } from '../../layout/icone';
import { ENTRADA_CLT, REGIMES } from './clt';
import { SimulacoesSalvas } from './simulacoes-salvas';

const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
const brl0 = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 });
const ENTRADA: EntradaComparativo = {
  clt: { ...ENTRADA_CLT, salario: 8000 }, faturamentoPj: null, modoPj: 'FatorR', despesasPj: 0, mesesPj: 12,
  producaoCooperado: null, taxaCooperativa: 0.10, mesesCooperado: 12,
};

interface Parte { chave: string; cor: string; rotulo: string; valor: number; }
interface Linha { coluna: ColunaComparativo; partes: Parte[]; largura: number; }

/** CLT × PJ × Cooperado na mesma base anual. */
@Component({
  selector: 'fj-comparativo',
  imports: [Icone, SimulacoesSalvas],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './comparativo.html',
  styleUrls: ['./calculadora.scss', './comparativo.scss'],
})
export class ComparativoPagina {
  private readonly http = inject(HttpClient);
  private temporizador?: ReturnType<typeof setTimeout>;

  protected readonly regimes = REGIMES;
  protected readonly entrada = signal<EntradaComparativo>(structuredClone(ENTRADA));
  protected readonly simulacao = signal<SimulacaoComparativo | null>(null);
  protected readonly calculando = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected readonly r = computed(() => this.simulacao()?.resultado ?? null);
  protected readonly nomeSugerido = computed(() => `Comparativo CLT ${brl0.format(this.entrada().clt.salario)}`);

  protected readonly melhor = computed(() => {
    const cols = this.r()?.colunas ?? [];
    return cols.length ? cols.reduce((a, b) => (b.totalAnual > a.totalAnual ? b : a)) : null;
  });
  protected readonly segundo = computed(() => {
    const m = this.melhor();
    return (this.r()?.colunas ?? []).filter(c => c !== m).sort((a, b) => b.totalAnual - a.totalAnual)[0] ?? null;
  });

  /** Do que o contratante paga no ano: o que fica com o profissional, impostos e encargos, e o resto (taxa, despesas, VT). */
  protected readonly linhas = computed<Linha[]>(() => {
    const cols = this.r()?.colunas ?? [];
    const maior = Math.max(1, ...cols.map(c => c.custoAnualContratante));
    return cols.map(c => {
      const outros = Math.max(0, c.custoAnualContratante - c.totalAnual - c.impostos);
      return {
        coluna: c,
        largura: (c.custoAnualContratante / maior) * 100,
        partes: [
          { chave: 'prof', cor: 'bolso', rotulo: 'Fica com o profissional', valor: c.totalAnual },
          { chave: 'imp', cor: 'das', rotulo: 'Impostos e encargos', valor: c.impostos },
          { chave: 'out', cor: 'desp', rotulo: c.modalidade === 'Cooperado' ? 'Taxa da cooperativa' : c.modalidade === 'PJ' ? 'Despesas da empresa' : 'Vale-transporte e outros', valor: outros },
        ],
      };
    });
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.temporizador));
    void this.simular();
  }

  protected alterar<K extends keyof EntradaComparativo>(campo: K, valor: EntradaComparativo[K]): void {
    this.entrada.set({ ...this.entrada(), [campo]: valor });
    this.agendar();
  }

  protected alterarClt<K extends keyof EntradaClt>(campo: K, valor: EntradaClt[K]): void {
    this.entrada.set({ ...this.entrada(), clt: { ...this.entrada().clt, [campo]: valor } });
    this.agendar();
  }

  /** Desmarcar "mesmo custo" começa do valor que estava sendo usado. */
  protected mesmoCusto(campo: 'faturamentoPj' | 'producaoCooperado', mesmo: boolean): void {
    const atual = this.r()?.colunas.find(c => c.modalidade === (campo === 'faturamentoPj' ? 'PJ' : 'Cooperado'))?.valorMensal ?? 10000;
    this.alterar(campo, mesmo ? null : Math.round(atual));
  }

  protected usarEquivalente(campo: 'faturamentoPj' | 'producaoCooperado', valor: number): void {
    this.entrada.set({ ...this.entrada(), [campo]: Math.ceil(valor) });
    this.agendar(0);
  }

  protected carregar(salva: unknown): void {
    const s = salva as Partial<EntradaComparativo>;
    this.entrada.set({ ...structuredClone(ENTRADA), ...s, clt: { ...ENTRADA_CLT, ...(s.clt ?? {}) } });
    this.agendar(0);
  }

  protected numero(texto: string): number { const n = Number(String(texto).replace(',', '.')); return Number.isFinite(n) ? n : 0; }

  private agendar(ms = 400): void {
    clearTimeout(this.temporizador);
    this.temporizador = setTimeout(() => void this.simular(), ms);
  }

  private async simular(): Promise<void> {
    if (this.entrada().clt.salario <= 0) { this.erro.set('Informe o salário CLT.'); return; }
    this.calculando.set(true);
    try {
      this.simulacao.set(await firstValueFrom(this.http.post<SimulacaoComparativo>('/api/v1/calculadoras/comparativo', this.entrada())));
      this.erro.set(null);
    } catch (err) {
      this.erro.set(mensagemDeErro(err));
    } finally {
      this.calculando.set(false);
    }
  }

  protected moeda(v: number): string { return brl.format(v); }
  protected moeda0(v: number): string { return brl0.format(v); }
  protected pct(v: number): string { return (v * 100).toLocaleString('pt-BR', { maximumFractionDigits: 1 }) + '%'; }
  protected data(iso: string): string { return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR'); }
}
