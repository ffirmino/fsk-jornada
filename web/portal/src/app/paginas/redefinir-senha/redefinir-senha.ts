import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Icone } from '../../layout/icone';

interface RedefinicaoPublica { nome: string; emailMascarado: string; expiraEm: string; }

/** Página do link do e-mail: a pessoa cria a senha nova e volta para o login. */
@Component({
  selector: 'fj-redefinir-senha',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './redefinir-senha.html',
  styleUrl: '../login/login.scss',
})
export class RedefinirSenha {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token') ?? '';

  protected readonly dados = signal<RedefinicaoPublica | null>(null);
  protected readonly invalido = signal<string | null>(null);
  protected readonly senha = signal('');
  protected readonly confirmacao = signal('');
  protected readonly verSenha = signal(false);
  protected readonly enviando = signal(false);
  protected readonly erro = signal<string | null>(null);

  constructor() {
    firstValueFrom(this.http.get<RedefinicaoPublica>(`/api/v1/auth/redefinir-senha/${encodeURIComponent(this.token)}`))
      .then(d => this.dados.set(d))
      .catch(e => this.invalido.set(mensagemDeErro(e)));
  }

  protected async salvar(): Promise<void> {
    if (this.senha() !== this.confirmacao()) { this.erro.set('As senhas não conferem.'); return; }
    this.enviando.set(true);
    this.erro.set(null);
    try {
      await firstValueFrom(this.http.post(`/api/v1/auth/redefinir-senha/${encodeURIComponent(this.token)}`, { senha: this.senha() }));
      await this.router.navigate(['/login'], { queryParams: { senha: 'trocada' } });
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
