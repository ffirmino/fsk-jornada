import { RouterLink } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { CasoConferencia, PainelTabelas, PropostaTabela, Rotina, TabelaLegal, TipoTabelaLegal } from '../../core/modelos';
import { Icone } from '../../layout/icone';

const NOMES: Record<TipoTabelaLegal, string> = {
  Inss: 'INSS e salário mínimo', Irrf: 'IRRF mensal', SimplesAnexoIII: 'Simples — Anexo III', SimplesAnexoV: 'Simples — Anexo V', ParametrosPj: 'Parâmetros PJ', ParametrosTrabalho: 'Encargos do trabalho (CLT e cooperado)',
};
const DIAS: Record<string, string> = { '*': 'todo dia', '1-5': 'dias úteis', '1-6': 'seg. a sáb.' };

/** "30 6 * * 1-5" → "dias úteis às 6h30". Fora desses formatos mostra a expressão como está. */
function descreverCron(cron: string): string {
  if (cron === 'externo') return 'agendador externo';
  const m = /^(\d{1,2}) (\d{1,2}) \* \* (\*|1-5|1-6)$/.exec(cron);
  if (!m) return cron;
  const min = Number(m[1]);
  return `${DIAS[m[3]]} às ${Number(m[2])}h${min ? String(min).padStart(2, '0') : ''}`;
}

interface Edicao { tipo: TipoTabelaLegal; vigenciaInicio: string; fonte: string; dados: string; }

/** Administrador do sistema (FSK): rotinas agendadas e tabelas legais com propostas conferidas. */
@Component({
  selector: 'fj-administracao',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './administracao.html',
  styleUrl: './administracao.scss',
})
export class Administracao {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/admin';

  protected readonly nomes = NOMES;
  protected readonly tipos = Object.keys(NOMES) as TipoTabelaLegal[];
  protected readonly painel = signal<PainelTabelas | null>(null);
  protected readonly rotinas = signal<Rotina[]>([]);
  protected readonly conferencias = signal<Record<string, CasoConferencia[]>>({});
  protected readonly dadosAbertos = signal<string | null>(null);
  protected readonly edicao = signal<Edicao | null>(null);
  protected readonly descartando = signal<string | null>(null);
  protected readonly motivo = signal('');
  protected readonly ocupado = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);

  protected readonly pendentes = computed(() => (this.painel()?.propostas ?? []).filter(p => p.status === 'Pendente'));
  protected readonly decididas = computed(() => (this.painel()?.propostas ?? []).filter(p => p.status !== 'Pendente').slice(0, 10));
  protected readonly porTipo = computed(() => this.tipos.map(t => ({ tipo: t, lista: (this.painel()?.vigencias ?? []).filter(v => v.tipo === t) })));

  constructor() { void this.carregar(); }

  private async carregar(): Promise<void> {
    try {
      const [p, r] = await Promise.all([
        firstValueFrom(this.http.get<PainelTabelas>(`${this.base}/tabelas`)),
        firstValueFrom(this.http.get<Rotina[]>(`${this.base}/rotinas`)),
      ]);
      this.painel.set(p);
      this.rotinas.set(r);
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected async executarRotina(r: Rotina): Promise<void> {
    await this.executar(async () => {
      await firstValueFrom(this.http.post(`${this.base}/rotinas/${r.id}/executar`, {}));
      this.aviso.set(`"${r.nome}" foi para a fila; o resultado aparece em instantes.`);
      setTimeout(() => void this.carregar(), 4000);
    });
  }

  protected async buscarFonte(): Promise<void> {
    await this.executar(async () => {
      const r = await firstValueFrom(this.http.post<{ criadas: number; erros: string[] }>(`${this.base}/tabelas/buscar-fonte`, {}));
      this.aviso.set(r.erros.length ? `Fonte lida com problemas: ${r.erros.join(' · ')}` : `${r.criadas} ${r.criadas === 1 ? 'proposta nova' : 'propostas novas'}.`);
    });
  }

  protected async exportar(): Promise<void> {
    try {
      const arquivo = await firstValueFrom(this.http.get(`${this.base}/tabelas/exportar`));
      const url = URL.createObjectURL(new Blob([JSON.stringify(arquivo, null, 2)], { type: 'application/json' }));
      const a = document.createElement('a');
      a.href = url; a.download = 'tabelas-legais.json'; a.click();
      URL.revokeObjectURL(url);
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected async conferir(p: PropostaTabela): Promise<void> {
    const atual = { ...this.conferencias() };
    if (atual[p.id]) { delete atual[p.id]; this.conferencias.set(atual); return; }
    try {
      atual[p.id] = await firstValueFrom(this.http.get<CasoConferencia[]>(`${this.base}/tabelas/propostas/${p.id}/conferencia`));
      this.conferencias.set(atual);
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected async aplicar(p: PropostaTabela): Promise<void> {
    await this.executar(async () => {
      await firstValueFrom(this.http.post(`${this.base}/tabelas/propostas/${p.id}/aplicar`, {}));
      this.aviso.set(`${NOMES[p.tipo]} de ${this.data(p.vigenciaInicio)} aplicada: vale para os cálculos a partir dessa data.`);
    });
  }

  protected async descartar(p: PropostaTabela): Promise<void> {
    await this.executar(async () => {
      await firstValueFrom(this.http.post(`${this.base}/tabelas/propostas/${p.id}/descartar`, { motivo: this.motivo().trim() || null }));
      this.descartando.set(null);
      this.aviso.set('Proposta descartada.');
    });
  }

  protected novaAPartirDe(t: TabelaLegal): void {
    const ano = new Date().getFullYear() + (t.vigenciaInicio.startsWith(String(new Date().getFullYear())) ? 1 : 0);
    this.edicao.set({ tipo: t.tipo, vigenciaInicio: `${ano}-01-01`, fonte: '', dados: JSON.stringify(t.dados, null, 2) });
  }

  protected alterar<K extends keyof Edicao>(campo: K, valor: Edicao[K]): void {
    const e = this.edicao();
    if (e) this.edicao.set({ ...e, [campo]: valor });
  }

  protected async propor(): Promise<void> {
    const e = this.edicao();
    if (!e) return;
    let dados: unknown;
    try { dados = JSON.parse(e.dados); } catch { this.erro.set('Os dados não são um JSON válido.'); return; }
    await this.executar(async () => {
      await firstValueFrom(this.http.post(`${this.base}/tabelas/propostas`, { ...e, dados }));
      this.edicao.set(null);
      this.aviso.set('Proposta criada. Confira os casos antes de aplicar.');
    });
  }

  private async executar(acao: () => Promise<void>): Promise<void> {
    this.ocupado.set(true);
    this.erro.set(null);
    this.aviso.set(null);
    try {
      await acao();
      await this.carregar();
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
    finally { this.ocupado.set(false); }
  }

  protected agenda(cron: string): string { return descreverCron(cron); }
  protected data(iso: string): string { return new Date(iso.length === 10 ? iso + 'T12:00:00' : iso).toLocaleDateString('pt-BR'); }
  protected quando(iso: string | null): string { return iso ? new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : '—'; }
  protected json(v: unknown): string { return JSON.stringify(v, null, 2); }
  protected linhas(d: string | null): string[] { return (d ?? '').split('; ').filter(Boolean); }
  protected num(v: number | null): string { return v === null ? '—' : v.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
  protected estado(s: string | null): string {
    return ({ Succeeded: 'ok', Failed: 'falhou', Processing: 'rodando', Enqueued: 'na fila' } as Record<string, string>)[s ?? ''] ?? (s ?? 'nunca rodou');
  }
}
