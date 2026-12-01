import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AjustesService, CLASSE_STATUS, ROTULO_STATUS } from '../../core/ajustes.service';
import { mensagemDeErro } from '../../core/erro';
import { Ajuste, AjusteDetalhe, CaixaAjustes, MotivoAjuste, Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

type Aba = 'minhas' | 'aprovar' | 'homologar' | 'motivos';

const CAIXA: Record<Exclude<Aba, 'motivos'>, CaixaAjustes> = { minhas: 'Meus', aprovar: 'Aprovar', homologar: 'Homologar' };
const DIAS = ['dom', 'seg', 'ter', 'qua', 'qui', 'sex', 'sáb'];

@Component({
  selector: 'fj-ajustes',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ajustes.html',
  styleUrl: './ajustes.scss',
})
export class Ajustes {
  private readonly servico = inject(AjustesService);
  private readonly sessao = inject(SessaoService);
  private readonly rota = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly rotuloStatus = ROTULO_STATUS;
  protected readonly classeStatus = CLASSE_STATUS;
  protected readonly podeAprovar = this.sessao.pode(Permissao.AjusteAprovar);
  protected readonly podeHomologar = this.sessao.pode(Permissao.AjusteHomologar);
  protected readonly podeMotivos = this.sessao.pode(Permissao.CadastrosGerenciar);

  protected readonly aba = signal<Aba>('minhas');
  protected readonly lista = signal<Ajuste[] | null>(null);
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly selecionados = signal<Set<string>>(new Set());
  protected readonly ocupado = signal<string | null>(null);
  protected readonly detalhes = signal<Record<string, AjusteDetalhe>>({});
  protected readonly rejeitando = signal<string | null>(null);
  protected readonly comentario = signal('');

  protected readonly motivos = signal<MotivoAjuste[]>([]);
  protected readonly motivoEdicao = signal<(Omit<MotivoAjuste, 'id' | 'ativo'> & { id?: string }) | null>(null);

  protected readonly selecionaveis = computed(() => (this.lista() ?? []).filter(a =>
    this.aba() === 'aprovar' ? a.podeAprovar : this.aba() === 'homologar' ? a.podeHomologar : false));
  protected readonly todosMarcados = computed(() => this.selecionaveis().length > 0 && this.selecionaveis().every(a => this.selecionados().has(a.id)));

  constructor() {
    this.rota.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      const pedida = (q.get('caixa') ?? 'minhas') as Aba;
      const valida = pedida === 'aprovar' && this.podeAprovar || pedida === 'homologar' && this.podeHomologar
        || pedida === 'motivos' && this.podeMotivos || pedida === 'minhas';
      this.aba.set(valida ? pedida : 'minhas');
      void this.carregar();
    });
  }

  protected irPara(aba: Aba): void {
    void this.router.navigate([], { relativeTo: this.rota, queryParams: { caixa: aba } });
  }

  protected async carregar(): Promise<void> {
    this.erro.set(null);
    this.selecionados.set(new Set());
    this.detalhes.set({});
    try {
      if (this.aba() === 'motivos') {
        this.motivos.set(await this.servico.motivos(true));
        return;
      }
      this.lista.set(null);
      this.lista.set(await this.servico.listar(CAIXA[this.aba() as Exclude<Aba, 'motivos'>]));
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
      this.lista.set([]);
    }
  }

  // ---------- Decisões ----------

  protected async agir(a: Ajuste, acao: 'aprovar' | 'homologar' | 'cancelar'): Promise<void> {
    await this.executar(a.id, async () => {
      if (acao === 'aprovar') await this.servico.aprovar(a.id);
      else if (acao === 'homologar') await this.servico.homologar(a.id);
      else await this.servico.cancelar(a.id);
      this.aviso.set(acao === 'aprovar' ? `Ajuste de ${a.colaborador} aprovado.` : acao === 'homologar' ? 'Ajuste homologado.' : 'Pedido cancelado.');
    });
  }

  protected iniciarRejeicao(a: Ajuste): void {
    this.rejeitando.set(a.id);
    this.comentario.set('');
  }

  protected async rejeitar(a: Ajuste): Promise<void> {
    await this.executar(a.id, async () => {
      await this.servico.rejeitar(a.id, this.comentario().trim());
      this.rejeitando.set(null);
      this.aviso.set(`Ajuste de ${a.colaborador} rejeitado.`);
    });
  }

  protected async emLote(): Promise<void> {
    const ids = [...this.selecionados()];
    if (!ids.length) return;
    await this.executar('lote', async () => {
      const r = await this.servico.lote(this.aba() === 'homologar' ? 'homologar' : 'aprovar', ids);
      const ok = r.filter(x => x.ok).length;
      const falhas = r.filter(x => !x.ok);
      this.aviso.set(`${ok} de ${r.length} ${this.aba() === 'homologar' ? 'homologados' : 'aprovados'}.` +
        (falhas.length ? ' Não deu: ' + falhas.map(f => f.erro).join(' · ') : ''));
    });
  }

  protected async anexar(a: Ajuste, evento: Event): Promise<void> {
    const arquivo = (evento.target as HTMLInputElement).files?.[0];
    if (!arquivo) return;
    await this.executar(a.id, async () => {
      await this.servico.anexar(a.id, arquivo);
      this.aviso.set(`Anexo "${arquivo.name}" enviado.`);
    });
  }

  protected abrirAnexo(a: Ajuste): void {
    this.servico.abrirAnexo(a.id).catch(e => this.erro.set(mensagemDeErro(e)));
  }

  protected async alternarDetalhe(a: Ajuste): Promise<void> {
    const atual = { ...this.detalhes() };
    if (atual[a.id]) { delete atual[a.id]; this.detalhes.set(atual); return; }
    try {
      atual[a.id] = await this.servico.obter(a.id);
      this.detalhes.set(atual);
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected marcar(id: string, marcado: boolean): void {
    const s = new Set(this.selecionados());
    if (marcado) s.add(id); else s.delete(id);
    this.selecionados.set(s);
  }

  protected marcarTodos(marcado: boolean): void {
    this.selecionados.set(marcado ? new Set(this.selecionaveis().map(a => a.id)) : new Set());
  }

  private async executar(chave: string, acao: () => Promise<void>): Promise<void> {
    this.ocupado.set(chave);
    this.erro.set(null);
    this.aviso.set(null);
    try {
      await acao();
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.ocupado.set(null);
    }
  }

  // ---------- Motivos ----------

  protected novoMotivo(): void {
    this.motivoEdicao.set({ descricao: '', incluir: true, desconsiderar: false, abonar: false, exigeAnexo: false });
  }

  protected editarMotivo(m: MotivoAjuste): void {
    this.motivoEdicao.set({ id: m.id, descricao: m.descricao, incluir: m.incluir, desconsiderar: m.desconsiderar, abonar: m.abonar, exigeAnexo: m.exigeAnexo });
  }

  protected alterarMotivo<K extends 'descricao' | 'incluir' | 'desconsiderar' | 'abonar' | 'exigeAnexo'>(campo: K, valor: unknown): void {
    const m = this.motivoEdicao();
    if (m) this.motivoEdicao.set({ ...m, [campo]: valor });
  }

  protected async salvarMotivo(): Promise<void> {
    const m = this.motivoEdicao();
    if (!m) return;
    await this.executar('motivo', async () => {
      const { id, ...dados } = m;
      await this.servico.salvarMotivo(dados, id);
      this.motivoEdicao.set(null);
      this.aviso.set('Motivo salvo.');
    });
  }

  protected async ativarMotivo(m: MotivoAjuste): Promise<void> {
    await this.executar(m.id, async () => { await this.servico.ativarMotivo(m.id, !m.ativo); });
  }

  // ---------- Apresentação ----------

  protected dataCurta(iso: string): string {
    const d = new Date(iso + 'T12:00:00');
    return `${String(d.getDate()).padStart(2, '0')}/${String(d.getMonth() + 1).padStart(2, '0')} ${DIAS[d.getDay()]}`;
  }
  protected quando(iso: string): string { return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }); }
  protected competencia(iso: string): string { return iso.slice(0, 7); }
  protected iniciais(nome: string): string { return nome.split(' ').filter(Boolean).slice(0, 2).map(p => p[0]).join('').toUpperCase(); }
  protected tipos(m: MotivoAjuste): string {
    return [m.incluir && 'Incluir', m.desconsiderar && 'Desconsiderar', m.abonar && 'Abonar'].filter(Boolean).join(' · ');
  }
  protected acao(a: string): string {
    return ({ Solicitar: 'Pediu', LancarRh: 'Lançou (RH)', Cancelar: 'Cancelou', Aprovar: 'Aprovou', Rejeitar: 'Rejeitou', Homologar: 'Homologou', Anexar: 'Anexou' } as Record<string, string>)[a] ?? a;
  }
}
