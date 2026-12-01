import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Eu, Sessao } from './modelos';
import { TemaService } from './tema.service';

const API = '/api/v1/auth';

/**
 * Sessão do portal. O access token (15 min) fica só em memória; o refresh token fica num cookie
 * HttpOnly que o JavaScript não lê (login com usarCookie=true). Ao recarregar a página,
 * restaurar() troca o cookie por um novo access token.
 */
@Injectable({ providedIn: 'root' })
export class SessaoService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly tema = inject(TemaService);

  private readonly token = signal<string | null>(null);
  private renovando: Promise<boolean> | null = null;

  readonly eu = signal<Eu | null>(null);
  readonly autenticado = computed(() => this.eu() !== null);
  readonly permissoes = computed(() => new Set(this.eu()?.permissoes ?? []));

  get accessToken(): string | null { return this.token(); }

  pode(permissao: string): boolean { return this.permissoes().has(permissao); }

  async entrar(email: string, senha: string): Promise<void> {
    const s = await firstValueFrom(this.http.post<Sessao>(`${API}/login`, { email, senha, usarCookie: true }));
    await this.aplicar(s);
  }

  /** Tenta recuperar a sessão pelo cookie. Retorna false se não houver sessão válida. */
  restaurar(): Promise<boolean> {
    this.renovando ??= firstValueFrom(this.http.post<Sessao>(`${API}/refresh`, {}))
      .then(s => this.aplicar(s).then(() => true))
      .catch(() => { this.limpar(); return false; })
      .finally(() => (this.renovando = null));
    return this.renovando;
  }

  async trocarEmpresa(tenantId: string): Promise<void> {
    const s = await firstValueFrom(this.http.post<Sessao>(`${API}/trocar-empresa`, { tenantId }));
    await this.aplicar(s);
    await this.router.navigateByUrl('/');
  }

  async recarregarEu(): Promise<void> {
    const eu = await firstValueFrom(this.http.get<Eu>(`${API}/me`));
    this.eu.set(eu);
    this.tema.aplicarDoUsuario(eu);
  }

  async sair(): Promise<void> {
    try { await firstValueFrom(this.http.post(`${API}/logout`, {})); } catch { /* sessão já pode ter expirado */ }
    this.limpar();
    await this.router.navigateByUrl('/login');
  }

  /** Usado pelo aceite de convite, que já devolve uma sessão pronta. */
  async entrarComSessao(s: Sessao): Promise<void> {
    await this.aplicar(s);
  }

  private async aplicar(s: Sessao): Promise<void> {
    this.token.set(s.accessToken);
    await this.recarregarEu();
  }

  private limpar(): void {
    this.token.set(null);
    this.eu.set(null);
  }
}
