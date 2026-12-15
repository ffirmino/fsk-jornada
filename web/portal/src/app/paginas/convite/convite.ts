import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { ConvitePublico, Sessao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

/** Página pública do link do e-mail: a pessoa cria a senha e já entra. */
@Component({
  selector: 'fj-convite',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './convite.html',
  styleUrl: '../login/login.scss',
})
export class Convite {
  private readonly http = inject(HttpClient);
  private readonly sessao = inject(SessaoService);
  private readonly router = inject(Router);
  private readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token') ?? '';

  protected readonly convite = signal<ConvitePublico | null>(null);
  protected readonly invalido = signal<string | null>(null);
  protected readonly senha = signal('');
  protected readonly verSenha = signal(false);
  protected readonly confirmacao = signal('');
  protected readonly enviando = signal(false);
  protected readonly erro = signal<string | null>(null);

  constructor() {
    firstValueFrom(this.http.get<ConvitePublico>(`/api/v1/convites/${encodeURIComponent(this.token)}`))
      .then(c => this.convite.set(c))
      .catch(e => this.invalido.set(mensagemDeErro(e)));
  }

  protected async aceitar(): Promise<void> {
    if (this.senha() !== this.confirmacao()) { this.erro.set('As senhas não conferem.'); return; }
    this.enviando.set(true);
    this.erro.set(null);
    try {
      const s = await firstValueFrom(this.http.post<Sessao>(`/api/v1/convites/${encodeURIComponent(this.token)}/aceitar`,
        { senha: this.senha(), usarCookie: true }));
      await this.sessao.entrarComSessao(s);
      await this.router.navigateByUrl('/');
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
