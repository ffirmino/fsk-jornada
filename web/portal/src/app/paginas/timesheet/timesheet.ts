import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { mensagemDeErro } from '../../core/erro';
import { Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { competenciaAtual, hm, nomeCompetencia, somarMeses } from '../../core/tempo';
import {
  Cliente, DiaTimesheet, Lancamento, lerHoras, Projeto, RelatorioHoras, SituacaoConciliacao, TimesheetMes, TimesheetService,
} from '../../core/timesheet.service';
import { Icone } from '../../layout/icone';

type Aba = 'lancar' | 'projetos' | 'relatorio';
interface Formulario { id: string | null; data: string; projetoId: string; horas: string; narrativa: string; faturavel: boolean | null; }

const DIAS = ['dom', 'seg', 'ter', 'qua', 'qui', 'sex', 'sáb'];

@Component({
  selector: 'fj-timesheet',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './timesheet.html',
  styleUrl: './timesheet.scss',
})
export class TimesheetPagina {
  private readonly servico = inject(TimesheetService);
  private readonly rota = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly sessao = inject(SessaoService);

  protected readonly hm = hm;
  protected readonly gerencia = this.sessao.pode(Permissao.ProjetosGerenciar);
  protected readonly aba = signal<Aba>('lancar');
  protected readonly competencia = signal(competenciaAtual());
  protected readonly nomeMes = computed(() => nomeCompetencia(this.competencia()));
  protected readonly podeAvancar = computed(() => this.competencia() < competenciaAtual());
  protected readonly colaboradorId = signal<string | null>(null);

  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly ocupado = signal(false);

  // Lançar
  protected readonly mes = signal<TimesheetMes | null>(null);
  protected readonly projetos = signal<Projeto[]>([]);
  protected readonly form = signal<Formulario>(this.vazio());
  protected readonly soPendentes = signal(false);
  protected readonly podeLancar = computed(() => !!this.mes()?.proprio && !this.mes()?.periodoFechado);
  protected readonly diasVisiveis = computed(() => {
    const dias = (this.mes()?.dias ?? []).filter(d => d.trabalhado > 0 || d.lancado > 0 || d.tipo === 'Util');
    const hoje = new Date().toISOString().slice(0, 10);
    return dias.filter(d => d.data <= hoje && (!this.soPendentes() || (d.situacao !== 'Conciliado' && d.situacao !== 'Livre'))).reverse();
  });
  protected readonly gruposProjeto = computed(() => {
    const g = new Map<string, Projeto[]>();
    for (const p of this.projetos()) g.set(p.cliente, [...(g.get(p.cliente) ?? []), p]);
    return [...g.entries()].map(([cliente, itens]) => ({ cliente, itens }));
  });
  /** Faturável do formulário: o que a pessoa marcou ou, sem escolha, o padrão do projeto. */
  protected readonly faturavelEfetivo = computed(() => {
    const f = this.form();
    return f.faturavel ?? this.projetos().find(p => p.id === f.projetoId)?.faturavel ?? true;
  });
  protected readonly maiorProjeto = computed(() => Math.max(1, ...(this.mes()?.porProjeto ?? []).map(p => p.minutos)));

  // Projetos (cadastro)
  protected readonly clientes = signal<Cliente[]>([]);
  protected readonly todosProjetos = signal<Projeto[]>([]);
  protected readonly novoCliente = signal({ nome: '', documento: '' });
  protected readonly edicaoProjeto = signal<{ id: string | null; clienteId: string; nome: string; codigo: string; faturavel: boolean; ativo: boolean } | null>(null);

  // Relatório
  protected readonly relatorio = signal<RelatorioHoras | null>(null);
  protected readonly filtroCliente = signal<string>('');
  protected readonly aberto = signal<string | null>(null);

  constructor() {
    this.rota.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      const aba = (q.get('aba') as Aba) ?? 'lancar';
      this.aba.set(aba !== 'lancar' && !this.gerencia ? 'lancar' : aba);
      this.competencia.set(q.get('competencia') ?? competenciaAtual());
      this.colaboradorId.set(q.get('colaboradorId'));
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
        case 'lancar': {
          const [mes, projetos] = await Promise.all([this.servico.mes(this.competencia(), this.colaboradorId()), this.servico.projetos()]);
          this.mes.set(mes);
          this.projetos.set(projetos);
          if (!this.form().projetoId && projetos.length) this.form.update(f => ({ ...f, projetoId: projetos[0].id }));
          // Dia sugerido dentro do mês aberto na tela (hoje, ou o último dia do mês passado).
          const hoje = new Date().toISOString().slice(0, 10);
          if (!this.form().id && (this.form().data < mes.de || this.form().data > mes.ate))
            this.form.update(f => ({ ...f, data: hoje < mes.ate ? hoje : mes.ate }));
          break;
        }
        case 'projetos': {
          const [c, p] = await Promise.all([this.servico.clientes(), this.servico.projetos(false)]);
          this.clientes.set(c);
          this.todosProjetos.set(p);
          break;
        }
        case 'relatorio': {
          if (!this.clientes().length) this.clientes.set(await this.servico.clientes());
          this.relatorio.set(await this.servico.relatorio(this.competencia(), this.filtroCliente() || null));
          break;
        }
      }
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  // ---------- Lançar ----------

  private vazio(data?: string, projetoId?: string): Formulario {
    return { id: null, data: data ?? new Date().toISOString().slice(0, 10), projetoId: projetoId ?? this.projetos?.()[0]?.id ?? '', horas: '', narrativa: '', faturavel: null };
  }

  protected alterar<K extends keyof Formulario>(k: K, v: Formulario[K]): void {
    // Trocar de projeto volta ao faturável padrão dele.
    this.form.update(f => ({ ...f, [k]: v, ...(k === 'projetoId' ? { faturavel: null } : {}) }));
  }

  protected novoNoDia(d: DiaTimesheet): void {
    const falta = Math.max(0, d.trabalhado - d.lancado);
    const ultimo = d.lancamentos.at(-1)?.projetoId ?? this.form().projetoId;
    this.form.set({ ...this.vazio(d.data, ultimo), horas: falta ? this.paraHoras(falta) : '' });
    this.focar();
  }

  protected editar(l: Lancamento): void {
    this.form.set({ id: l.id, data: l.data, projetoId: l.projetoId, horas: this.paraHoras(l.minutos), narrativa: l.narrativa, faturavel: l.faturavel });
    this.focar();
  }

  protected cancelarEdicao(): void { this.form.set(this.vazio(this.form().data, this.form().projetoId)); }

  protected async salvar(): Promise<void> {
    const f = this.form();
    const minutos = lerHoras(f.horas);
    if (!minutos) { this.erro.set('Informe as horas como 7:30, 7h30 ou 7,5.'); return; }
    await this.executar(async () => {
      const corpo = { projetoId: f.projetoId, data: f.data, minutos, narrativa: f.narrativa, faturavel: this.faturavelEfetivo() };
      if (f.id) await this.servico.alterar(f.id, corpo); else await this.servico.lancar(corpo);
      this.aviso.set(f.id ? 'Lançamento atualizado.' : `${hm(minutos)} lançadas em ${this.dataCurta(f.data)}.`);
      this.form.set({ ...this.vazio(f.data, f.projetoId) });
    });
  }

  protected async excluir(l: Lancamento): Promise<void> {
    if (!confirm(`Excluir ${hm(l.minutos)} de ${l.projeto} em ${this.dataCurta(l.data)}?`)) return;
    await this.executar(async () => { await this.servico.excluir(l.id); this.aviso.set('Lançamento excluído.'); });
  }

  protected async copiarParaProximo(d: DiaTimesheet): Promise<void> {
    const proximo = (this.mes()?.dias ?? []).find(x => x.data > d.data && x.tipo === 'Util' && x.lancado === 0);
    if (!proximo) { this.erro.set('Não há um próximo dia útil vazio neste mês.'); return; }
    await this.executar(async () => {
      await this.servico.copiarDia(d.data, proximo.data);
      this.aviso.set(`Lançamentos de ${this.dataCurta(d.data)} copiados para ${this.dataCurta(proximo.data)}.`);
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

  private focar(): void { setTimeout(() => document.getElementById('ts-horas')?.focus(), 0); }

  // ---------- Projetos ----------

  protected async salvarCliente(): Promise<void> {
    const c = this.novoCliente();
    await this.executar(async () => {
      await this.servico.salvarCliente(null, { nome: c.nome, documento: c.documento || null, ativo: true });
      this.novoCliente.set({ nome: '', documento: '' });
      this.aviso.set('Cliente cadastrado.');
    });
  }

  protected async alternarCliente(c: Cliente): Promise<void> {
    await this.executar(async () => { await this.servico.salvarCliente(c.id, { nome: c.nome, documento: c.documento, ativo: !c.ativo }); });
  }

  protected novoProjeto(clienteId: string): void {
    this.edicaoProjeto.set({ id: null, clienteId, nome: '', codigo: '', faturavel: true, ativo: true });
  }
  protected editarProjeto(p: Projeto): void {
    this.edicaoProjeto.set({ id: p.id, clienteId: p.clienteId, nome: p.nome, codigo: p.codigo ?? '', faturavel: p.faturavel, ativo: p.ativo });
  }
  protected alterarProjeto(k: 'nome' | 'codigo' | 'faturavel' | 'ativo', v: string | boolean): void {
    this.edicaoProjeto.update(e => (e ? { ...e, [k]: v } : e));
  }
  protected async salvarProjeto(): Promise<void> {
    const e = this.edicaoProjeto();
    if (!e) return;
    await this.executar(async () => {
      await this.servico.salvarProjeto(e.id, { clienteId: e.clienteId, nome: e.nome, codigo: e.codigo || null, faturavel: e.faturavel, ativo: e.ativo });
      this.edicaoProjeto.set(null);
      this.aviso.set('Projeto salvo.');
    });
  }
  protected projetosDo(clienteId: string): Projeto[] { return this.todosProjetos().filter(p => p.clienteId === clienteId); }

  // ---------- Relatório ----------

  protected filtrar(clienteId: string): void { this.filtroCliente.set(clienteId); void this.carregar(); }
  protected csv(): void {
    this.servico.baixarCsv(this.competencia(), this.filtroCliente() || null).catch(e => this.erro.set(mensagemDeErro(e)));
  }

  // ---------- Apresentação ----------

  protected dataCurta(iso: string): string { const [, m, d] = iso.split('-'); return `${d}/${m}`; }
  protected diaSemana(iso: string): string { return DIAS[new Date(iso + 'T12:00:00').getDay()]; }
  protected paraHoras(min: number): string { return `${Math.floor(min / 60)}:${String(min % 60).padStart(2, '0')}`; }
  protected rotulo(s: SituacaoConciliacao, d: DiaTimesheet): string {
    switch (s) {
      case 'Conciliado': return 'Conciliado';
      case 'FaltaLancar': return `Falta ${hm(d.trabalhado - d.lancado)}`;
      case 'AcimaDoTrabalhado': return `${hm(d.lancado - d.trabalhado)} acima`;
      default: return 'Sem trabalho';
    }
  }
  protected classe(s: SituacaoConciliacao): string {
    return s === 'Conciliado' ? 'ok' : s === 'FaltaLancar' ? 'destaque' : s === 'AcimaDoTrabalhado' ? 'off' : '';
  }
  protected pct(a: number, b: number): number { return b ? Math.min(100, Math.round((a / b) * 100)) : 0; }
}
