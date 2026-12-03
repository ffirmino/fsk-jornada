import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { ContabilidadeService, PacotePublico, tamanho } from '../../core/contabilidade.service';
import { mensagemDeErro } from '../../core/erro';
import { nomeCompetencia } from '../../core/tempo';
import { Icone } from '../../layout/icone';

/** Página pública do escritório de contabilidade: o que tem no pacote, baixar e confirmar o recebimento. */
@Component({
  selector: 'fj-pacote',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pacote.html',
  styleUrls: ['../login/login.scss', './pacote.scss'],
})
export class Pacote {
  private readonly servico = inject(ContabilidadeService);
  protected readonly token = inject(ActivatedRoute).snapshot.queryParamMap.get('token') ?? '';
  protected readonly pacote = signal<PacotePublico | null>(null);
  protected readonly invalido = signal<string | null>(null);
  protected readonly erro = signal<string | null>(null);
  protected readonly nome = signal('');
  protected readonly confirmando = signal(false);
  protected readonly baixou = signal(false);
  protected readonly tamanho = tamanho;
  protected readonly mes = nomeCompetencia;

  constructor() {
    this.servico.publico(this.token).then(p => this.pacote.set(p)).catch(e => this.invalido.set(mensagemDeErro(e)));
  }

  protected get linkDownload(): string { return `/api/v1/pacotes/download?token=${encodeURIComponent(this.token)}`; }

  protected async confirmar(): Promise<void> {
    this.confirmando.set(true);
    this.erro.set(null);
    try { this.pacote.set(await this.servico.confirmar(this.token, this.nome())); }
    catch (e) { this.erro.set(mensagemDeErro(e)); }
    finally { this.confirmando.set(false); }
  }

  protected data(iso: string): string { return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }); }
}
