import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { EntradaClt, LinhaMemoria, RegimeEmpregador, SimulacaoClt } from '../../core/modelos';
import { Icone } from '../../layout/icone';
import { SimulacoesSalvas } from './simulacoes-salvas';

export interface Fatia { chave: string; cor: string; rotulo: string; valor: number; pct: number; }

const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

export const ENTRADA_CLT: EntradaClt = {
  salario: 5000, dependentes: 0, horasExtras50: 0, horasExtras100: 0, horasNoturnas: 0, divisorHoras: 220, diasUteis: 25, diasDescanso: 5,
  valeTransporteCusto: 0, beneficiosEmpresa: 0, outrosDescontos: 0, regime: 'Simples', rat: null, fap: null, terceiros: null,
};

export const REGIMES: { valor: RegimeEmpregador; rotulo: string }[] = [
  { valor: 'Simples', rotulo: 'Empresa no Simples (anexos I, II, III ou V)' },
  { valor: 'SimplesAnexoIV', rotulo: 'Empresa no Simples, anexo IV' },
  { valor: 'LucroPresumidoOuReal', rotulo: 'Empresa no Lucro Presumido ou Real' },
];

/** Agrupa a memória de cálculo por etapa. */
export function agruparMemoria(linhas: LinhaMemoria[]): { grupo: string; linhas: LinhaMemoria[] }[] {
  const grupos = new Map<string, LinhaMemoria[]>();
  for (const l of linhas) grupos.set(l.grupo, [...(grupos.get(l.grupo) ?? []), l]);
  return [...grupos.entries()].map(([grupo, ls]) => ({ grupo, linhas: ls }));
}

/** Calculadora CLT: líquido do empregado, custo da empresa por regime e a conta do ano (férias, 13º e FGTS). */
@Component({
  selector: 'fj-calculadora-clt',
  imports: [Icone, SimulacoesSalvas],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './clt.html',
  styleUrl: './calculadora.scss',
})
export class CalculadoraCltPagina {
  private readonly http = inject(HttpClient);
  private temporizador?: ReturnType<typeof setTimeout>;

  protected readonly regimes = REGIMES;
  protected readonly entrada = signal<EntradaClt>({ ...ENTRADA_CLT });
  protected readonly avancado = signal(false);
  protected readonly simulacao = signal<SimulacaoClt | null>(null);
  protected readonly calculando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly memoriaAberta = signal(false);

  protected readonly r = computed(() => this.simulacao()?.resultado ?? null);
  protected readonly memoria = computed(() => agruparMemoria(this.r()?.memoria ?? []));
  protected readonly nomeSugerido = computed(() => `CLT ${brl.format(this.entrada().salario)}`);

  /** Para onde vai o custo mensal da empresa. */
  protected readonly custo = computed<Fatia[]>(() => {
    const m = this.r()?.mensal;
    if (!m || m.custoEmpresa <= 0) return [];
    return [
      { chave: 'bruto', cor: 'bolso', rotulo: 'Salário bruto', valor: m.bruto },
      { chave: 'fgts', cor: 'irrf', rotulo: 'FGTS', valor: m.fgts },
      { chave: 'patronal', cor: 'das', rotulo: 'INSS patronal, RAT e terceiros', valor: m.encargosPatronais },
      { chave: 'prov', cor: 'div', rotulo: 'Provisões de 13º e 1/3 de férias, com encargos', valor: m.provisao13 + m.provisaoFerias + m.encargosProvisoes },
      { chave: 'ben', cor: 'desp', rotulo: 'Vale-transporte e benefícios', valor: m.valeTransporteEmpresa + m.beneficios },
    ].map(f => ({ ...f, pct: (f.valor / m.custoEmpresa) * 100 }));
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.temporizador));
    void this.simular();
  }

  protected alterar<K extends keyof EntradaClt>(campo: K, valor: EntradaClt[K]): void {
    this.entrada.set({ ...this.entrada(), [campo]: valor });
    this.agendar();
  }

  protected carregar(salva: unknown): void {
    const e = { ...ENTRADA_CLT, ...(salva as Partial<EntradaClt>) };
    this.entrada.set(e);
    this.avancado.set(e.horasExtras50 + e.horasExtras100 + e.horasNoturnas + e.valeTransporteCusto + e.beneficiosEmpresa + e.outrosDescontos > 0
      || e.rat !== null || e.fap !== null || e.terceiros !== null);
    this.agendar(0);
  }

  protected numero(texto: string): number { const n = Number(String(texto).replace(',', '.')); return Number.isFinite(n) ? n : 0; }
  protected opcional(texto: string, escala = 1): number | null { return String(texto).trim() === '' ? null : this.numero(texto) / escala; }

  private agendar(ms = 350): void {
    clearTimeout(this.temporizador);
    this.temporizador = setTimeout(() => void this.simular(), ms);
  }

  private async simular(): Promise<void> {
    const e = this.entrada();
    if (e.salario <= 0) { this.erro.set('Informe o salário.'); return; }
    this.calculando.set(true);
    try {
      this.simulacao.set(await firstValueFrom(this.http.post<SimulacaoClt>('/api/v1/calculadoras/clt', e)));
      this.erro.set(null);
    } catch (err) {
      this.erro.set(mensagemDeErro(err));
    } finally {
      this.calculando.set(false);
    }
  }

  protected moeda(v: number): string { return brl.format(v); }
  protected pct(v: number, casas = 2): string { return (v * 100).toLocaleString('pt-BR', { maximumFractionDigits: casas }) + '%'; }
  protected data(iso: string): string { return new Date(iso + 'T12:00:00').toLocaleDateString('pt-BR'); }
}
