import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Colaborador, Perfil, UsuarioEmpresa } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/usuarios';

@Component({
  selector: 'fj-usuarios',
  imports: [ReactiveFormsModule, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './usuarios.html',
  styles: `.perfis-escolha { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 14px;
    label { cursor: pointer; } input { display: none; }
    span { display: inline-block; padding: 9px 16px; border-radius: 999px; font-weight: 700; font-size: 12px; background: var(--fj-superficie-2); border: 1.5px solid var(--fj-borda); }
    input:checked + span { background: var(--fj-destaque); color: var(--fj-sobre-destaque); border-color: var(--fj-destaque); } }`,
})
export class Usuarios {
  private readonly http = inject(HttpClient);
  protected readonly euId = inject(SessaoService).eu()?.usuarioId;

  protected readonly lista = signal<UsuarioEmpresa[] | null>(null);
  protected readonly colaboradores = signal<Colaborador[]>([]);
  protected readonly editando = signal<UsuarioEmpresa | 'novo' | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly perfisDisponiveis: Perfil[] = ['Operador', 'Coordenador', 'RH', 'Admin'];
  protected readonly perfisEscolhidos = signal<Set<Perfil>>(new Set(['Operador']));

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nome: ['', Validators.required],
    email: ['', [Validators.required, Validators.email]],
    senhaInicial: [''],
    colaboradorId: [''],
  });

  protected readonly nomeColaborador = computed(() => new Map(this.colaboradores().map(c => [c.id, c.nome])));

  constructor() {
    void this.carregar();
    this.http.get<Colaborador[]>('/api/v1/colaboradores?ativo=true').subscribe(c => this.colaboradores.set(c));
  }

  protected async carregar(): Promise<void> {
    this.lista.set(await firstValueFrom(this.http.get<UsuarioEmpresa[]>(API)));
  }

  protected abrir(u: UsuarioEmpresa | 'novo'): void {
    this.erro.set(null);
    this.editando.set(u);
    if (u === 'novo') {
      this.form.reset();
      this.form.controls.nome.enable(); this.form.controls.email.enable();
      this.perfisEscolhidos.set(new Set(['Operador']));
    } else {
      this.form.reset({ nome: u.nome, email: u.email, colaboradorId: u.colaboradorId ?? '' });
      this.form.controls.nome.disable(); this.form.controls.email.disable();
      this.perfisEscolhidos.set(new Set(u.perfis));
    }
  }

  protected alternarPerfil(p: Perfil): void {
    this.perfisEscolhidos.update(s => { const n = new Set(s); n.has(p) ? n.delete(p) : n.add(p); return n; });
  }

  protected async salvar(): Promise<void> {
    const atual = this.editando();
    const v = this.form.getRawValue();
    const perfis = [...this.perfisEscolhidos()];
    if (perfis.length === 0) { this.erro.set('Escolha ao menos um perfil.'); return; }
    if (atual === 'novo' && this.form.invalid) { this.form.markAllAsTouched(); return; }

    await this.executar(() => atual === 'novo' || !atual
      ? this.http.post(API, { nome: v.nome, email: v.email, senhaInicial: v.senhaInicial || null, perfis, colaboradorId: v.colaboradorId || null })
      : this.http.put(`${API}/${atual.id}/acesso`, { perfis, colaboradorId: v.colaboradorId || null }));
  }

  protected async alternarAtivo(): Promise<void> {
    const atual = this.editando();
    if (!atual || atual === 'novo') return;
    await this.executar(() => this.http.put(`${API}/${atual.id}/ativo`, { ativo: !atual.ativo }));
  }

  protected ultimoLogin(u: UsuarioEmpresa): string {
    return u.ultimoLoginEm ? new Date(u.ultimoLoginEm).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : 'nunca entrou';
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
