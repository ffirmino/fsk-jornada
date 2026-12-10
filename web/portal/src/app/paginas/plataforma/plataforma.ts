import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { mensagemDeErro } from '../../core/erro';
import { EmpresaPlataforma, EventoAssinatura, NovaEmpresa, PainelPlataforma, PlanoAssinatura, PlataformaService } from '../../core/plataforma.service';
import { Icone } from '../../layout/icone';

type Filtro = 'todas' | 'teste' | 'vencendo' | 'ativas' | 'suspensas' | 'canceladas';
type Acao = 'estender' | 'ativar' | 'suspender' | 'cancelar' | 'teste';

const NOVA: NovaEmpresa = { razaoSocial: '', cnpj: '', nomeFantasia: '', nomeAdmin: '', emailAdmin: '', plano: 'Gestao', diasTeste: 60 };

/** Painel da plataforma (FSK): empresas clientes, teste de 60 dias, ativação, suspensão e cancelamento. */
@Component({
  selector: 'fj-plataforma',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './plataforma.html',
  styleUrl: './plataforma.scss',
})
export class Plataforma {
  private readonly servico = inject(PlataformaService);
  protected readonly painel = signal<PainelPlataforma | null>(null);
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly ocupado = signal<string | null>(null);
  protected readonly filtro = signal<Filtro>('todas');
  protected readonly busca = signal('');
  protected readonly novaAberta = signal(false);
  protected readonly nova = signal<NovaEmpresa>({ ...NOVA });
  protected readonly convite = signal<{ empresa: string; link: string | null; email: boolean } | null>(null);
  protected readonly aberta = signal<string | null>(null);
  protected readonly acao = signal<Acao | null>(null);
  protected readonly dias = signal(30);
  protected readonly plano = signal<PlanoAssinatura>('Gestao');
  protected readonly preco = signal('');
  protected readonly minimo = signal('');
  protected readonly motivo = signal('');
  protected readonly historico = signal<EventoAssinatura[]>([]);

  protected readonly lista = computed(() => {
    const p = this.painel();
    if (!p) return [];
    const termo = this.busca().trim().toLowerCase();
    const dig = termo.replace(/\D/g, '');
    return p.empresas.filter(e => {
      const f = this.filtro();
      const ok = f === 'todas' || (f === 'teste' && e.situacao === 'Teste' && !e.testeVencido)
        || (f === 'vencendo' && e.situacao === 'Teste' && (e.testeVencido || e.diasRestantes <= 7))
        || (f === 'ativas' && (e.situacao === 'Ativa' || e.situacao === null))
        || (f === 'suspensas' && e.situacao === 'Suspensa') || (f === 'canceladas' && e.situacao === 'Cancelada');
      return ok && (!termo || (e.nomeFantasia ?? '').toLowerCase().includes(termo) || e.razaoSocial.toLowerCase().includes(termo) || (!!dig && e.cnpj.includes(dig)));
    });
  });

  constructor() { void this.carregar(); }

  private async carregar(): Promise<void> {
    try { this.painel.set(await this.servico.painel()); } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected campo<K extends keyof NovaEmpresa>(k: K, v: NovaEmpresa[K]): void { this.nova.update(n => ({ ...n, [k]: v })); }

  protected async criar(): Promise<void> {
    await this.executar('nova', async () => {
      const r = await this.servico.criar({ ...this.nova(), nomeFantasia: this.nova().nomeFantasia || null });
      this.convite.set({ empresa: r.empresa.nomeFantasia ?? r.empresa.razaoSocial, link: r.linkConvite, email: r.emailEnviado });
      this.nova.set({ ...NOVA });
      this.novaAberta.set(false);
      await this.carregar();
    });
  }

  protected async gerenciar(e: EmpresaPlataforma): Promise<void> {
    if (this.aberta() === e.id) { this.aberta.set(null); return; }
    this.aberta.set(e.id);
    this.acao.set(null);
    this.historico.set([]);
    this.plano.set(e.plano ?? 'Gestao');
    try { this.historico.set(await this.servico.historico(e.id)); } catch { /* histórico é opcional */ }
  }

  protected escolher(a: Acao): void {
    this.acao.set(this.acao() === a ? null : a);
    this.motivo.set('');
    this.dias.set(a === 'teste' ? 60 : 30);
  }

  protected async aplicar(e: EmpresaPlataforma, a: Acao | 'reativar'): Promise<void> {
    const num = (s: string) => (s.trim() ? Number(s.replace(',', '.')) : null);
    const corpo = a === 'estender' || a === 'teste' ? { dias: this.dias() }
      : a === 'ativar' ? { plano: this.plano(), precoColaborador: num(this.preco()), valorMinimo: num(this.minimo()) }
      : a === 'suspender' || a === 'cancelar' ? { motivo: this.motivo() } : {};
    if (a === 'cancelar' && !confirm(`Cancelar ${e.nomeFantasia ?? e.razaoSocial}? Ninguém da empresa conseguirá entrar (os dados ficam guardados).`)) return;
    await this.executar(e.id, async () => {
      const atual = await this.servico.acao(e.id, a, corpo);
      this.painel.update(p => p && { ...p, empresas: p.empresas.map(x => x.id === e.id ? atual : x) });
      this.acao.set(null);
      this.historico.set(await this.servico.historico(e.id));
      this.aviso.set(`${atual.nomeFantasia ?? atual.razaoSocial}: ${this.situacao(atual)}.`);
      await this.carregar();
    });
  }

  protected situacao(e: EmpresaPlataforma): string {
    switch (e.situacao) {
      case null: return 'Sem controle de assinatura';
      case 'Teste': return e.testeVencido ? `Teste vencido em ${this.data(e.testeFim)}` : `Teste · ${e.diasRestantes} ${e.diasRestantes === 1 ? 'dia' : 'dias'}`;
      case 'Ativa': return `Ativa · ${this.nomePlano(e.plano)}`;
      case 'Suspensa': return 'Suspensa';
      case 'Cancelada': return 'Cancelada';
    }
  }

  protected classe(e: EmpresaPlataforma): string {
    if (e.situacao === 'Teste') return e.testeVencido ? 'vencido' : e.diasRestantes <= 7 ? 'perto' : 'teste';
    return (e.situacao ?? 'livre').toLowerCase();
  }

  protected nomePlano(p: PlanoAssinatura | null): string { return this.painel()?.tabela.find(t => t.plano === p)?.nome ?? '—'; }
  protected real(v: number): string { return v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' }); }
  protected data(iso: string | null): string {
    if (!iso) return '—';
    if (iso.length === 10) { const [a, m, d] = iso.split('-'); return `${d}/${m}/${a}`; }
    return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
  }
  protected cnpj(c: string): string { return c.length === 14 ? `${c.slice(0, 2)}.${c.slice(2, 5)}.${c.slice(5, 8)}/${c.slice(8, 12)}-${c.slice(12)}` : c; }
  protected copiar(t: string): void { void navigator.clipboard?.writeText(t); this.aviso.set('Link copiado.'); }

  private async executar(chave: string, f: () => Promise<void>): Promise<void> {
    this.erro.set(null);
    this.aviso.set(null);
    this.ocupado.set(chave);
    try { await f(); } catch (e) { this.erro.set(mensagemDeErro(e)); } finally { this.ocupado.set(null); }
  }
}
