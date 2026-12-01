import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Abrangencia, Estabelecimento, Feriado, Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/feriados';
const MESES = ['Janeiro', 'Fevereiro', 'Março', 'Abril', 'Maio', 'Junho', 'Julho', 'Agosto', 'Setembro', 'Outubro', 'Novembro', 'Dezembro'];

interface Edicao { id: string | null; data: string; descricao: string; abrangencia: Abrangencia; recorrente: boolean; estabelecimentoId: string; }

@Component({
  selector: 'fj-feriados',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './feriados.html',
  styleUrl: './feriados.scss',
})
export class Feriados {
  private readonly http = inject(HttpClient);
  protected readonly podeEditar = inject(SessaoService).pode(Permissao.CadastrosGerenciar);

  protected readonly ano = signal(new Date().getFullYear());
  protected readonly lista = signal<Feriado[] | null>(null);
  protected readonly estabelecimentos = signal<Estabelecimento[]>([]);
  protected readonly edicao = signal<Edicao | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected readonly porMes = computed(() => {
    const grupos = new Map<number, Feriado[]>();
    for (const f of this.lista() ?? []) {
      const m = +f.data.slice(5, 7) - 1;
      grupos.set(m, [...(grupos.get(m) ?? []), f]);
    }
    return [...grupos.entries()].map(([m, itens]) => ({ mes: MESES[m], itens }));
  });
  protected readonly contagem = computed(() => {
    const l = this.lista() ?? [];
    const uteis = l.filter(f => { const d = this.diaSemana(f.data); return d !== 0 && d !== 6; }).length;
    return { total: l.length, uteis, nacionais: l.filter(f => f.abrangencia === 'Nacional').length };
  });

  constructor() {
    void this.carregar();
    this.http.get<Estabelecimento[]>('/api/v1/estabelecimentos').subscribe(e => this.estabelecimentos.set(e.filter(x => x.ativo)));
  }

  protected async carregar(): Promise<void> {
    this.lista.set(null);
    const params = new HttpParams().set('ano', this.ano());
    this.lista.set(await firstValueFrom(this.http.get<Feriado[]>(API, { params })));
  }

  protected mudarAno(delta: number): void {
    this.ano.update(a => a + delta);
    void this.carregar();
  }

  protected abrir(f: Feriado | null): void {
    if (!this.podeEditar || f?.abrangencia === 'Nacional') return;
    this.erro.set(null);
    this.edicao.set(f
      ? { id: f.id, data: f.data, descricao: f.descricao, abrangencia: f.abrangencia, recorrente: f.recorrente, estabelecimentoId: f.estabelecimentoId ?? '' }
      : { id: null, data: `${this.ano()}-01-01`, descricao: '', abrangencia: 'Municipal', recorrente: true, estabelecimentoId: '' });
  }

  protected alterar<K extends keyof Edicao>(k: K, v: Edicao[K]): void {
    this.edicao.update(e => (e ? { ...e, [k]: v } : e));
  }

  protected async salvar(): Promise<void> {
    const e = this.edicao();
    if (!e) return;
    const corpo = { data: e.data, descricao: e.descricao, abrangencia: e.abrangencia, recorrente: e.recorrente, estabelecimentoId: e.estabelecimentoId || null };
    await this.executar(() => (e.id ? this.http.put(`${API}/${e.id}`, corpo) : this.http.post(API, corpo)));
  }

  protected async excluir(): Promise<void> {
    const e = this.edicao();
    if (e?.id) await this.executar(() => this.http.delete(`${API}/${e.id}`));
  }

  protected dia(data: string): string { return data.slice(8, 10); }
  protected diaSemana(data: string): number { return new Date(data + 'T12:00:00').getDay(); }
  protected nomeDiaSemana(data: string): string {
    return new Date(data + 'T12:00:00').toLocaleDateString('pt-BR', { weekday: 'long' });
  }

  private async executar(chamada: () => import('rxjs').Observable<unknown>): Promise<void> {
    this.salvando.set(true);
    this.erro.set(null);
    try {
      await firstValueFrom(chamada());
      this.edicao.set(null);
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.salvando.set(false);
    }
  }
}
