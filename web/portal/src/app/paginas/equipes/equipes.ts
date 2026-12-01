import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Colaborador, Equipe, Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/equipes';

@Component({
  selector: 'fj-equipes',
  imports: [ReactiveFormsModule, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './equipes.html',
  styles: `.equipes { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 18px; }
    .equipe { cursor: pointer; display: flex; flex-direction: column; gap: 12px; transition: transform .15s; &:hover { transform: translateY(-2px); }
      &.inativo { opacity: .55; }
      .topo { display: flex; justify-content: space-between; align-items: flex-start; }
      h3 { font-size: 17px; }
      .superior { font-size: 12px; color: var(--fj-texto-suave); }
      .membros { font-size: 30px; font-weight: 800; color: var(--fj-destaque); line-height: 1; }
      .gestor { display: flex; align-items: center; gap: 10px; padding-top: 12px; border-top: 1.5px dashed var(--fj-borda); } }`,
})
export class Equipes {
  private readonly http = inject(HttpClient);
  protected readonly podeEditar = inject(SessaoService).pode(Permissao.CadastrosGerenciar);

  protected readonly lista = signal<Equipe[] | null>(null);
  protected readonly colaboradores = signal<Colaborador[]>([]);
  protected readonly editando = signal<Equipe | 'novo' | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nome: ['', Validators.required],
    equipePaiId: [''],
    gestorColaboradorId: [''],
  });

  protected readonly nomePorId = computed(() => new Map((this.lista() ?? []).map(e => [e.id, e.nome])));
  protected readonly opcoesSuperior = computed(() => {
    const atual = this.editando();
    return (this.lista() ?? []).filter(e => e.ativo && (atual === 'novo' || e.id !== atual?.id));
  });

  constructor() {
    void this.carregar();
    this.http.get<Colaborador[]>('/api/v1/colaboradores?ativo=true').subscribe(c => this.colaboradores.set(c));
  }

  protected async carregar(): Promise<void> {
    this.lista.set(await firstValueFrom(this.http.get<Equipe[]>(API)));
  }

  protected abrir(e: Equipe | 'novo'): void {
    if (!this.podeEditar) return;
    this.erro.set(null);
    this.editando.set(e);
    this.form.reset(e === 'novo' ? {} : { nome: e.nome, equipePaiId: e.equipePaiId ?? '', gestorColaboradorId: e.gestorColaboradorId ?? '' });
  }

  protected async salvar(): Promise<void> {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const atual = this.editando();
    const v = this.form.getRawValue();
    const corpo = { nome: v.nome, equipePaiId: v.equipePaiId || null, gestorColaboradorId: v.gestorColaboradorId || null };
    await this.executar(() => atual === 'novo' || !atual
      ? this.http.post(API, corpo)
      : this.http.put(`${API}/${atual.id}`, corpo));
  }

  protected async alternarAtiva(): Promise<void> {
    const atual = this.editando();
    if (!atual || atual === 'novo') return;
    await this.executar(() => this.http.put(`${API}/${atual.id}/ativo`, { ativo: !atual.ativo }));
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
