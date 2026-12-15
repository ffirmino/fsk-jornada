import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { mensagemDeErro } from '../../core/erro';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

@Component({
  selector: 'fj-login',
  imports: [ReactiveFormsModule, Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class Login {
  private readonly sessao = inject(SessaoService);
  private readonly router = inject(Router);
  private readonly rota = inject(ActivatedRoute);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    senha: ['', Validators.required],
  });
  protected readonly enviando = signal(false);
  protected readonly verSenha = signal(false);
  protected readonly erro = signal<string | null>(null);
  /** Volta da página de senha nova com ?senha=trocada. */
  protected readonly senhaTrocada = signal(this.rota.snapshot.queryParamMap.get('senha') === 'trocada');

  protected async entrar(): Promise<void> {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    this.enviando.set(true);
    this.erro.set(null);
    try {
      const { email, senha } = this.form.getRawValue();
      await this.sessao.entrar(email, senha);
      await this.router.navigateByUrl(this.rota.snapshot.queryParamMap.get('voltar') ?? '/');
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
