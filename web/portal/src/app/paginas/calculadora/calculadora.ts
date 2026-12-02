import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { CenarioPj, EntradaPj, LinhaMemoria, ModoAnexo, SimulacaoPj } from '../../core/modelos';
import { Icone } from '../../layout/icone';
import { SimulacoesSalvas } from './simulacoes-salvas';

interface Fatia { chave: string; rotulo: string; valor: number; pct: number; }

const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

/** Calculadora PJ: quanto fica no bolso no Simples (III/V com Fator R) e qual pró-labore rende mais. */
@Component({
  selector: 'fj-calculadora',
  imports: [Icone, SimulacoesSalvas],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './calculadora.html',
  styleUrl: './calculadora.scss',
})
export class Calculadora {
  private readonly http = inject(HttpClient);
  private temporizador?: ReturnType<typeof setTimeout>;

  protected readonly entrada = signal<EntradaPj>({
    faturamentoMensal: 20000, proLabore: null, modo: 'FatorR', rbt12: null,
    folhaFuncionariosMensal: 0, outrasDespesasMensais: 0, dependentes: 0,
  });
  protected readonly calcularIdeal = signal(true);
  protected readonly avancado = signal(false);
  protected readonly simulacao = signal<SimulacaoPj | null>(null);
  protected readonly calculando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly memoriaAberta = signal(false);

  protected readonly r = computed(() => this.simulacao()?.resultado ?? null);
  protected readonly c = computed(() => this.r()?.escolhido ?? null);
  protected readonly diferencaIdeal = computed(() => {
    const r = this.r();
    return r ? r.ideal.liquidoTotal - r.escolhido.liquidoTotal : 0;
  });

  /** Para onde vai o faturamento (parte de um todo). */
  protected readonly fatias = computed<Fatia[]>(() => {
    const c = this.c();
    const fat = this.entrada().faturamentoMensal;
    if (!c || fat <= 0) return [];
    return [
      { chave: 'das', rotulo: 'DAS (Simples)', valor: c.das },
      { chave: 'inss', rotulo: 'INSS do sócio', valor: c.inssSocio },
      { chave: 'irrf', rotulo: 'IRRF do pró-labore', valor: c.irrf },
      { chave: 'div', rotulo: 'IR sobre dividendos', valor: c.irDividendos },
      { chave: 'desp', rotulo: 'Despesas e folha', valor: c.despesas },
      { chave: 'bolso', rotulo: 'No bolso', valor: Math.max(0, c.liquidoTotal) },
    ].map(f => ({ ...f, pct: (f.valor / fat) * 100 }));
  });

  protected readonly memoria = computed(() => {
    const grupos = new Map<string, LinhaMemoria[]>();
    for (const l of this.c()?.memoria ?? []) grupos.set(l.grupo, [...(grupos.get(l.grupo) ?? []), l]);
    return [...grupos.entries()].map(([grupo, linhas]) => ({ grupo, linhas }));
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.temporizador));
    void this.simular();
  }

  /** O que vai para "salvar": pró-labore nulo = ideal; receita de 12 meses só nas opções avançadas. */
  protected readonly entradaParaSalvar = computed(() => {
    const e = this.entrada();
    return { ...e, proLabore: this.calcularIdeal() ? null : e.proLabore, rbt12: this.avancado() ? e.rbt12 : null };
  });
  protected readonly nomeSugerido = computed(() => `PJ ${brl.format(this.entrada().faturamentoMensal)}/mês`);

  protected carregar(salva: unknown): void {
    const e = { ...this.entrada(), ...(salva as Partial<EntradaPj>) };
    this.entrada.set(e);
    this.calcularIdeal.set(e.proLabore === null || e.proLabore === undefined);
    this.avancado.set(!!e.rbt12 || e.folhaFuncionariosMensal > 0);
    this.agendar(0);
  }

  protected alterar<K extends keyof EntradaPj>(campo: K, valor: EntradaPj[K]): void {
    this.entrada.set({ ...this.entrada(), [campo]: valor });
    this.agendar();
  }

  protected numero(texto: string): number { const n = Number(String(texto).replace(',', '.')); return Number.isFinite(n) ? n : 0; }

  protected alternarIdeal(ideal: boolean): void {
    this.calcularIdeal.set(ideal);
    if (!ideal && this.entrada().proLabore === null) this.entrada.set({ ...this.entrada(), proLabore: this.r()?.ideal.proLabore ?? 1621 });
    this.agendar();
  }

  protected usar(c: CenarioPj): void {
    this.calcularIdeal.set(false);
    this.entrada.set({ ...this.entrada(), proLabore: c.proLabore });
    this.agendar(0);
  }

  private agendar(ms = 350): void {
    clearTimeout(this.temporizador);
    this.temporizador = setTimeout(() => void this.simular(), ms);
  }

  private async simular(): Promise<void> {
    const e = this.entrada();
    if (e.faturamentoMensal <= 0) { this.erro.set('Informe o faturamento mensal.'); return; }
    this.calculando.set(true);
    try {
      const corpo = { ...e, proLabore: this.calcularIdeal() ? null : e.proLabore, rbt12: this.avancado() ? e.rbt12 : null };
      this.simulacao.set(await firstValueFrom(this.http.post<SimulacaoPj>('/api/v1/calculadoras/pj', corpo)));
      this.erro.set(null);
    } catch (err) {
      this.erro.set(mensagemDeErro(err));
    } finally {
      this.calculando.set(false);
    }
  }

  protected moeda(v: number): string { return brl.format(v); }
  protected pct(v: number, casas = 2): string { return (v * 100).toLocaleString('pt-BR', { maximumFractionDigits: casas }) + '%'; }
  protected valorMemoria(l: LinhaMemoria): string {
    return l.descricao === 'Fator R' || l.descricao.startsWith('Anexo') ? l.valor.toLocaleString('pt-BR', { maximumFractionDigits: 4 }) + '%' : this.moeda(l.valor);
  }
  protected data(iso: string): string { return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR'); }
  protected modoRotulo(m: ModoAnexo): string { return m === 'FatorR' ? 'Fator R automático' : m === 'AnexoIII' ? 'Sempre Anexo III' : 'Sempre Anexo V'; }
}
