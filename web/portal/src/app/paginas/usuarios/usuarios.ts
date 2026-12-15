import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Colaborador, ConvitePendente, Perfil, ResultadoConvite, UsuarioEmpresa } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/usuarios';

@Component({
  selector: 'fj-usuarios',
  imports: [ReactiveFormsModule, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './usuarios.html',
  styles: `.resultado-convite { background: var(--fj-superficie-2); border-radius: 16px; padding: 18px;
      b { font-size: 15px; } p { color: var(--fj-texto-suave); margin: 6px 0 14px; }
      .link { display: flex; gap: 8px; align-items: center; code { flex: 1; font-size: 11px; word-break: break-all; background: var(--fj-superficie); padding: 10px; border-radius: 10px; } } }
    .perfis-escolha { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 14px;
    label { cursor: pointer; } input { display: none; }
    span { display: inline-block; padding: 9px 16px; border-radius: 999px; font-weight: 700; font-size: 12px; background: var(--fj-superficie-2); border: 1.5px solid var(--fj-borda); }
    input:checked + span { background: var(--fj-destaque); color: var(--fj-sobre-destaque); border-color: var(--fj-destaque); } }`,
})
export class Usuarios {
  private readonly http = inject(HttpClient);
  protected readonly euId = inject(SessaoService).eu()?.usuarioId;

  protected readonly lista = signal<UsuarioEmpresa[] | null>(null);
  protected readonly convites = signal<ConvitePendente[]>([]);
  protected readonly resultado = signal<(ResultadoConvite & { email: string }) | null>(null);
  protected readonly copiado = signal(false);
  /** Link de senha nova gerado para a pessoa aberta na gaveta (volta uma vez só, como o do convite). */
  protected readonly linkSenha = signal<{ link: string; expiraEm: string; emailEnviado: boolean } | null>(null);
  protected readonly colaboradores = signal<Colaborador[]>([]);
  protected readonly editando = signal<UsuarioEmpresa | 'novo' | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly perfisDisponiveis: Perfil[] = ['Operador', 'Coordenador', 'RH', 'Admin'];
  protected readonly perfisEscolhidos = signal<Set<Perfil>>(new Set(['Operador']));

  protected readonly form = inject(FormBuilder).nonNullable.group({
    nome: ['', Validators.required],
    email: ['', [Validators.required, Validators.email]],
    colaboradorId: [''],
  });

  protected readonly nomeColaborador = computed(() => new Map(this.colaboradores().map(c => [c.id, c.nome])));

  constructor() {
    void this.carregar();
    this.http.get<Colaborador[]>('/api/v1/colaboradores?ativo=true').subscribe(c => this.colaboradores.set(c));
  }

  protected async carregar(): Promise<void> {
    const [usuarios, convites] = await Promise.all([
      firstValueFrom(this.http.get<UsuarioEmpresa[]>(API)),
      firstValueFrom(this.http.get<ConvitePendente[]>(`${API}/convites`)),
    ]);
    this.lista.set(usuarios);
    this.convites.set(convites);
  }

  protected abrir(u: UsuarioEmpresa | 'novo'): void {
    this.erro.set(null);
    this.resultado.set(null);
    this.linkSenha.set(null);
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

    if (atual === 'novo') {
      this.salvando.set(true);
      this.erro.set(null);
      try {
        const r = await firstValueFrom(this.http.post<ResultadoConvite>(`${API}/convites`,
          { nome: v.nome, email: v.email, perfis, colaboradorId: v.colaboradorId || null }));
        this.resultado.set({ ...r, email: v.email });
        await this.carregar();
      } catch (e) {
        this.erro.set(mensagemDeErro(e));
      } finally {
        this.salvando.set(false);
      }
      return;
    }
    await this.executar(() => this.http.put(`${API}/${atual!.id}/acesso`, { perfis, colaboradorId: v.colaboradorId || null }));
  }

  protected async alternarAtivo(): Promise<void> {
    const atual = this.editando();
    if (!atual || atual === 'novo') return;
    await this.executar(() => this.http.put(`${API}/${atual.id}/ativo`, { ativo: !atual.ativo }));
  }

  /** Para quem esqueceu a senha e o e-mail não chega: gera o link e mostra para copiar. */
  protected async gerarLinkSenha(): Promise<void> {
    const atual = this.editando();
    if (!atual || atual === 'novo') return;
    this.salvando.set(true);
    this.erro.set(null);
    try {
      this.linkSenha.set(await firstValueFrom(this.http.post<{ link: string; expiraEm: string; emailEnviado: boolean }>(
        `${API}/${atual.id}/redefinir-senha`, {})));
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.salvando.set(false);
    }
  }

  protected validade(iso: string): string {
    return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
  }

  protected async reenviar(c: ConvitePendente): Promise<void> {
    try {
      const r = await firstValueFrom(this.http.post<ResultadoConvite>(`${API}/convites/${c.id}/reenviar`, {}));
      this.editando.set('novo');
      this.resultado.set({ ...r, email: c.email });
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  protected async cancelar(c: ConvitePendente): Promise<void> {
    await firstValueFrom(this.http.delete(`${API}/convites/${c.id}`));
    await this.carregar();
  }

  protected async copiar(link: string): Promise<void> {
    await navigator.clipboard.writeText(link);
    this.copiado.set(true);
    setTimeout(() => this.copiado.set(false), 2000);
  }

  protected expira(c: ConvitePendente): string {
    return c.expirado ? 'expirado' : 'vale até ' + new Date(c.expiraEm).toLocaleDateString('pt-BR');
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
