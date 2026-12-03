import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ConfiguracaoContabilidade, ContabilidadeService, EVENTOS_FOLHA, Envio, EventoFolha, tamanho } from '../../core/contabilidade.service';
import { mensagemDeErro } from '../../core/erro';
import { RelatoriosService } from '../../core/relatorios.service';
import { nomeCompetencia } from '../../core/tempo';
import { Icone } from '../../layout/icone';

interface PeriodoResumo { competencia: string; status: string; }

const STATUS: Record<Envio['status'], string> = { Gerando: 'Gerando…', Enviado: 'Enviado', Falhou: 'Falhou', Revogado: 'Revogado' };

/** Envio do fechamento para a contabilidade: configuração do escritório, envio do mês e histórico com downloads. */
@Component({
  selector: 'fj-contabilidade',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './contabilidade.html',
  styleUrl: './contabilidade.scss',
})
export class Contabilidade {
  private readonly servico = inject(ContabilidadeService);
  private readonly relatorios = inject(RelatoriosService);
  private readonly http = inject(HttpClient);
  protected readonly eventos = EVENTOS_FOLHA;
  protected readonly status = STATUS;
  protected readonly tamanho = tamanho;
  protected readonly mes = nomeCompetencia;

  protected readonly config = signal<ConfiguracaoContabilidade | null>(null);
  protected readonly emailsTexto = signal('');
  protected readonly envios = signal<Envio[]>([]);
  protected readonly fechados = signal<PeriodoResumo[]>([]);
  protected readonly competencia = signal('');
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly ocupado = signal<string | null>(null);
  protected readonly aberto = signal<string | null>(null);
  protected readonly downloads = signal<{ em: string; ip: string | null; userAgent: string | null }[]>([]);
  protected readonly linkGerado = signal<{ id: string; link: string } | null>(null);
  protected readonly jaEnviado = computed(() => this.envios().some(e => e.competencia === this.competencia() && e.status !== 'Revogado'));

  constructor() { void this.carregar(); }

  private async carregar(): Promise<void> {
    try {
      const [c, e, p] = await Promise.all([
        this.servico.configuracao(), this.servico.envios(),
        firstValueFrom(this.http.get<PeriodoResumo[]>('/api/v1/periodos')),
      ]);
      this.config.set(c);
      this.emailsTexto.set(c.emails.join('; '));
      this.envios.set(e);
      const f = p.filter(x => x.status === 'Fechado');
      this.fechados.set(f);
      if (!this.competencia() && f.length) this.competencia.set(f[0].competencia);
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected alterar<K extends keyof ConfiguracaoContabilidade>(k: K, v: ConfiguracaoContabilidade[K]): void {
    this.config.update(c => c ? { ...c, [k]: v } : c);
  }

  protected rubrica(e: EventoFolha, v: string): void {
    this.config.update(c => c ? { ...c, rubricas: { ...c.rubricas, [e]: v } } : c);
  }

  protected async salvar(): Promise<void> {
    const c = this.config();
    if (!c) return;
    await this.executar('salvar', async () => {
      const emails = this.emailsTexto().split(/[;,\s]+/).map(x => x.trim()).filter(Boolean);
      this.config.set(await this.servico.salvar({ ...c, emails }));
      this.aviso.set('Configuração salva.');
    });
  }

  protected async enviar(): Promise<void> {
    await this.executar('enviar', async () => {
      const e = await this.servico.enviar(this.competencia());
      this.aviso.set(e.status === 'Gerando' ? 'Gerando o pacote: o e-mail sai assim que ele ficar pronto.'
        : e.status === 'Enviado' ? `Pacote de ${this.mes(e.competencia)} enviado para ${e.destinatarios.join(', ')}.` : 'O pacote não foi gerado: veja o erro no histórico.');
      this.envios.set(await this.servico.envios());
    });
  }

  protected async reenviar(e: Envio): Promise<void> {
    await this.executar(e.id, async () => {
      const r = await this.servico.reenviar(e.id);
      this.linkGerado.set(r.link ? { id: e.id, link: r.link } : null);
      this.aviso.set(r.emailEnviado ? 'Novo link enviado por e-mail (o anterior parou de valer).' : 'Novo link gerado, mas o e-mail não saiu: copie o link abaixo.');
      this.envios.set(await this.servico.envios());
    });
  }

  protected async revogar(e: Envio): Promise<void> {
    if (!confirm(`Revogar o link de ${this.mes(e.competencia)}? O escritório não conseguirá mais baixar.`)) return;
    await this.executar(e.id, async () => { await this.servico.revogar(e.id); this.envios.set(await this.servico.envios()); });
  }

  protected baixar(e: Envio): void {
    this.relatorios.baixar(`/api/v1/contabilidade/envios/${e.id}/pacote`, {}, `ponto-${e.competencia}.zip`).catch(x => this.erro.set(mensagemDeErro(x)));
  }

  protected async alternar(e: Envio): Promise<void> {
    if (this.aberto() === e.id) { this.aberto.set(null); return; }
    this.aberto.set(e.id);
    this.downloads.set([]);
    try { this.downloads.set(await this.servico.downloads(e.id)); } catch (x) { this.erro.set(mensagemDeErro(x)); }
  }

  protected copiar(texto: string): void { void navigator.clipboard?.writeText(texto); this.aviso.set('Link copiado.'); }

  protected data(iso: string | null): string { return iso ? new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }) : '—'; }

  private async executar(chave: string, f: () => Promise<void>): Promise<void> {
    this.erro.set(null);
    this.aviso.set(null);
    this.ocupado.set(chave);
    try { await f(); } catch (e) { this.erro.set(mensagemDeErro(e)); } finally { this.ocupado.set(null); }
  }
}
