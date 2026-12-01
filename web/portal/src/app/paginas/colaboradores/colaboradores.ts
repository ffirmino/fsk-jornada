import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Colaborador, Equipe, Estabelecimento, Jornada, Permissao, TipoVinculo } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/colaboradores';

@Component({
  selector: 'fj-colaboradores',
  imports: [ReactiveFormsModule, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './colaboradores.html',
})
export class Colaboradores {
  private readonly http = inject(HttpClient);
  protected readonly podeEditar = inject(SessaoService).pode(Permissao.CadastrosGerenciar);

  protected readonly lista = signal<Colaborador[] | null>(null);
  protected readonly equipes = signal<Equipe[]>([]);
  protected readonly estabelecimentos = signal<Estabelecimento[]>([]);
  protected readonly jornadas = signal<Jornada[]>([]);
  protected readonly busca = signal('');
  protected readonly filtroEquipe = signal('');
  protected readonly mostrarInativos = signal(false);

  protected readonly editando = signal<Colaborador | 'novo' | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly vinculos: TipoVinculo[] = ['CLT', 'PJ', 'Cooperado', 'Estagio'];

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nome: ['', Validators.required],
    cpf: ['', Validators.required],
    matricula: [''],
    cargo: [''],
    estabelecimentoId: ['', Validators.required],
    equipeId: [''],
    tipoVinculo: ['CLT' as TipoVinculo],
    dataAdmissao: ['', Validators.required],
    jornadaId: [''],
  });
  protected readonly dataDesligamento = signal(new Date().toISOString().slice(0, 10));

  protected readonly total = computed(() => this.lista()?.length ?? 0);

  constructor() {
    void this.carregar();
    this.http.get<Equipe[]>('/api/v1/equipes').subscribe(e => this.equipes.set(e.filter(x => x.ativo)));
    this.http.get<Estabelecimento[]>('/api/v1/estabelecimentos').subscribe(e => this.estabelecimentos.set(e.filter(x => x.ativo)));
    this.http.get<Jornada[]>('/api/v1/jornadas').subscribe(j => this.jornadas.set(j.filter(x => x.ativo)));
  }

  protected async carregar(): Promise<void> {
    let p = new HttpParams();
    if (this.busca().trim()) p = p.set('busca', this.busca().trim());
    if (this.filtroEquipe()) p = p.set('equipeId', this.filtroEquipe());
    if (!this.mostrarInativos()) p = p.set('ativo', true);
    this.lista.set(await firstValueFrom(this.http.get<Colaborador[]>(API, { params: p })));
  }

  protected filtrar(campo: 'busca' | 'equipe', valor: string): void {
    (campo === 'busca' ? this.busca : this.filtroEquipe).set(valor);
    void this.carregar();
  }

  protected alternarInativos(): void {
    this.mostrarInativos.update(v => !v);
    void this.carregar();
  }

  protected abrir(c: Colaborador | 'novo'): void {
    if (!this.podeEditar) return;
    this.erro.set(null);
    this.editando.set(c);
    if (c === 'novo') {
      this.form.reset({ tipoVinculo: 'CLT', estabelecimentoId: this.estabelecimentos()[0]?.id ?? '', jornadaId: this.jornadas()[0]?.id ?? '' });
      this.form.controls.cpf.enable();
    } else {
      this.form.reset({ ...c, matricula: c.matricula ?? '', cargo: c.cargo ?? '', equipeId: c.equipeId ?? '', jornadaId: c.jornadaId ?? '' });
      this.form.controls.cpf.disable();
    }
  }

  protected async salvar(): Promise<void> {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const atual = this.editando();
    const v = this.form.getRawValue();
    const corpo = { ...v, equipeId: v.equipeId || null, jornadaId: v.jornadaId || null, matricula: v.matricula || null, cargo: v.cargo || null };
    await this.executar(() => atual === 'novo' || !atual
      ? this.http.post<Colaborador>(API, corpo)
      : this.http.put<Colaborador>(`${API}/${atual.id}`, corpo));
  }

  protected async desligar(): Promise<void> {
    const atual = this.editando();
    if (!atual || atual === 'novo') return;
    await this.executar(() => this.http.post<Colaborador>(`${API}/${atual.id}/desligar`, { data: this.dataDesligamento() }));
  }

  protected cpfFormatado(cpf: string): string {
    return cpf.replace(/(\d{3})(\d{3})(\d{3})(\d{2})/, '$1.$2.$3-$4');
  }

  protected data(iso: string): string {
    return new Date(iso + 'T00:00:00').toLocaleDateString('pt-BR');
  }

  private async executar(chamada: () => import('rxjs').Observable<unknown>): Promise<void> {
    this.salvando.set(true);
    this.erro.set(null);
    try {
      await firstValueFrom(chamada());
      this.editando.set(null);
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.salvando.set(false);
    }
  }
}
