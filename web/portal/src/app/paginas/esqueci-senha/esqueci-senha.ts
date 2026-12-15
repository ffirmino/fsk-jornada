import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Icone } from '../../layout/icone';

/** "Esqueci minha senha": pede o link por e-mail. A resposta é a mesma exista ou não a conta. */
@Component({
  selector: 'fj-esqueci-senha',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './esqueci-senha.html',
  styleUrl: '../login/login.scss',
})
export class EsqueciSenha {
  private readonly http = inject(HttpClient);

  protected readonly email = signal(inject(ActivatedRoute).snapshot.queryParamMap.get('email') ?? '');
  protected readonly enviando = signal(false);
  protected readonly enviado = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected async enviar(): Promise<void> {
    const email = this.email().trim();
    if (!email.includes('@')) { this.erro.set('Informe o e-mail que você usa para entrar.'); return; }
    this.enviando.set(true);
    this.erro.set(null);
    try {
      await firstValueFrom(this.http.post('/api/v1/auth/esqueci-senha', { email }));
      this.enviado.set(true);
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
