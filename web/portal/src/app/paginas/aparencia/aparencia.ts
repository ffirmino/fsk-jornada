import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { TEMAS, TEMA_PADRAO, Tema, TemaService, contraste, misturar } from '../../core/tema.service';
import { Icone } from '../../layout/icone';

@Component({
  selector: 'fj-aparencia',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './aparencia.html',
  styleUrl: './aparencia.scss',
})
export class Aparencia {
  private readonly http = inject(HttpClient);
  protected readonly sessao = inject(SessaoService);
  private readonly temas = inject(TemaService);

  protected readonly podeConfigurar = this.sessao.pode(Permissao.EmpresaConfigurar);
  protected readonly temaEmpresa = computed(() => { const eu = this.sessao.eu(); return eu ? this.temas.temaDaEmpresa(eu) : null; });
  protected readonly opcoes = computed<Tema[]>(() => [...(this.temaEmpresa() ? [this.temaEmpresa()!] : []), ...TEMAS]);
  /** Tema efetivo: preferência do usuário, ou "empresa" quando ele segue a empresa. */
  protected readonly escolhido = computed(() => this.sessao.eu()?.temaPreferido ?? (this.temaEmpresa() ? 'empresa' : TEMA_PADRAO.id));

  protected readonly primaria = signal(this.sessao.eu()?.temaEmpresa.primaria ?? TEMA_PADRAO.primaria);
  protected readonly destaque = signal(this.sessao.eu()?.temaEmpresa.destaque ?? TEMA_PADRAO.destaque);
  protected readonly textoSobrePrimaria = computed(() => contraste(this.primaria()));
  protected readonly textoSobreDestaque = computed(() => contraste(this.destaque()));
  protected readonly fundoPrevia = computed(() => misturar(this.primaria(), '#ffffff', 0.88));

  protected readonly salvando = signal(false);
  protected readonly mensagem = signal<{ tipo: 'ok' | 'erro'; texto: string } | null>(null);

  /** Salva a preferência pessoal. "empresa" = seguir as cores da empresa (grava nulo). */
  protected async escolher(t: Tema): Promise<void> {
    this.temas.aplicar(t);
    const valor = t.id === 'empresa' ? null : t.id;
    try {
      await firstValueFrom(this.http.put('/api/v1/auth/me/tema', { tema: valor }));
      this.sessao.eu.update(eu => (eu ? { ...eu, temaPreferido: valor } : eu));
    } catch (e) {
      this.mensagem.set({ tipo: 'erro', texto: mensagemDeErro(e) });
    }
  }

  protected previsualizar(): void {
    this.temas.aplicar({ id: 'previa', nome: 'Prévia', primaria: this.primaria(), destaque: this.destaque(), fundo: this.fundoPrevia() });
  }

  protected async salvarEmpresa(restaurar = false): Promise<void> {
    this.salvando.set(true);
    this.mensagem.set(null);
    try {
      const corpo = restaurar ? { primaria: null, destaque: null } : { primaria: this.primaria(), destaque: this.destaque() };
      await firstValueFrom(this.http.put('/api/v1/empresa/tema', corpo));
      await this.sessao.recarregarEu();
      if (restaurar) { this.primaria.set(TEMA_PADRAO.primaria); this.destaque.set(TEMA_PADRAO.destaque); }
      this.mensagem.set({ tipo: 'ok', texto: restaurar ? 'Cores da empresa removidas.' : 'Cores da empresa salvas para todos os usuários.' });
    } catch (e) {
      this.mensagem.set({ tipo: 'erro', texto: mensagemDeErro(e) });
    } finally {
      this.salvando.set(false);
    }
  }
}
