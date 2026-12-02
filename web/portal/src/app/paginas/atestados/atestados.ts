import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  Atestado, AtestadosService, CLASSE_ATESTADO, ConfiguracaoAtestados, NovoAtestado, ROTULO_ATESTADO, ROTULO_IA, TipoAtestado,
} from '../../core/atestados.service';
import { mensagemDeErro } from '../../core/erro';
import { Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

type Aba = 'meus' | 'pendentes' | 'todos';
const CAIXA = { meus: 'Meus', pendentes: 'Pendentes', todos: 'Todos' } as const;

function hojeIso(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

@Component({
  selector: 'fj-atestados',
  imports: [Icone, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './atestados.html',
  styleUrl: './atestados.scss',
})
export class Atestados {
  private readonly servico = inject(AtestadosService);
  private readonly sessao = inject(SessaoService);
  private readonly rota = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly rotuloStatus = ROTULO_ATESTADO;
  protected readonly classeStatus = CLASSE_ATESTADO;
  protected readonly rotuloIa = ROTULO_IA;
  protected readonly ehRh = this.sessao.pode(Permissao.AjusteHomologar);
  protected readonly temColaborador = computed(() => !!this.sessao.eu()?.colaboradorId);

  protected readonly aba = signal<Aba>('meus');
  protected readonly lista = signal<Atestado[] | null>(null);
  protected readonly erro = signal<string | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly ocupado = signal<string | null>(null);
  protected readonly recusando = signal<string | null>(null);
  protected readonly comentario = signal('');
  protected readonly config = signal<ConfiguracaoAtestados | null>(null);

  // Formulário de envio
  protected readonly enviando = signal(false);
  protected readonly form = signal<NovoAtestado>({ tipo: 'Afastamento', inicio: hojeIso(), fim: hojeIso() });
  protected readonly arquivo = signal<File | null>(null);
  protected readonly hoje = hojeIso();
  protected readonly dias = computed(() => {
    const f = this.form();
    if (f.tipo !== 'Afastamento' || !f.inicio || !f.fim) return 0;
    return Math.round((Date.parse(f.fim) - Date.parse(f.inicio)) / 86_400_000) + 1;
  });
  protected readonly podeEnviar = computed(() => {
    const f = this.form();
    if (!this.arquivo() || !f.inicio) return false;
    if (f.tipo === 'Comparecimento') return !!f.horaInicio && !!f.horaFim && f.horaFim > f.horaInicio;
    return !!f.fim && this.dias() >= 1;
  });

  private espera?: ReturnType<typeof setTimeout>;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.espera));
    this.rota.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q => {
      const pedida = (q.get('caixa') ?? (this.ehRh && !this.temColaborador() ? 'pendentes' : 'meus')) as Aba;
      this.aba.set(pedida !== 'meus' && !this.ehRh ? 'meus' : pedida);
      void this.carregar();
    });
    void this.servico.configuracao().then(c => this.config.set(c)).catch(() => undefined);
  }

  protected irPara(aba: Aba): void {
    void this.router.navigate([], { relativeTo: this.rota, queryParams: { caixa: aba } });
  }

  protected async carregar(silencioso = false): Promise<void> {
    clearTimeout(this.espera);
    if (!silencioso) { this.erro.set(null); this.lista.set(null); }
    try {
      const itens = await this.servico.listar(CAIXA[this.aba()]);
      this.lista.set(itens);
      // A IA lê em segundo plano: confere de novo daqui a pouco enquanto houver leitura em andamento.
      if (itens.some(a => a.resultadoIa === 'Avaliando')) this.espera = setTimeout(() => void this.carregar(true), 4000);
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
      this.lista.set([]);
    }
  }

  // ---------- Envio ----------

  protected alterar<K extends keyof NovoAtestado>(campo: K, valor: NovoAtestado[K]): void {
    const f = { ...this.form(), [campo]: valor };
    if (campo === 'tipo' && valor === 'Comparecimento') f.fim = f.inicio;
    if (campo === 'inicio' && (f.tipo === 'Comparecimento' || (f.fim ?? '') < (valor as string))) f.fim = valor as string;
    this.form.set(f);
  }

  protected escolherArquivo(evento: Event): void {
    const a = (evento.target as HTMLInputElement).files?.[0] ?? null;
    if (a && a.size > 5 * 1024 * 1024) { this.erro.set('O arquivo precisa ter até 5 MB.'); return; }
    this.arquivo.set(a);
  }

  protected async enviar(): Promise<void> {
    const arquivo = this.arquivo();
    if (!arquivo || !this.podeEnviar()) return;
    this.enviando.set(true);
    this.erro.set(null);
    try {
      const f = this.form();
      const r = await this.servico.enviar(f.tipo === 'Comparecimento' ? f : { ...f, horaInicio: null, horaFim: null }, arquivo);
      this.form.set({ tipo: 'Afastamento', inicio: hojeIso(), fim: hojeIso() });
      this.arquivo.set(null);
      this.aviso.set(r.resultadoIa === 'Avaliando'
        ? 'Atestado enviado ao RH. A leitura automática já começou.'
        : 'Atestado enviado ao RH. Você recebe um e-mail quando for analisado.');
      if (this.aba() !== 'meus') this.irPara('meus'); else await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.enviando.set(false);
    }
  }

  // ---------- Decisões ----------

  protected async aceitar(a: Atestado): Promise<void> {
    await this.executar(a.id, async () => {
      await this.servico.aceitar(a.id);
      this.aviso.set(`Atestado de ${a.colaborador} aceito: ${a.tipo === 'Afastamento' ? `${a.dias} dia(s) abonado(s)` : 'horas abonadas'} no espelho.`);
    });
  }

  protected iniciarRecusa(a: Atestado): void { this.recusando.set(a.id); this.comentario.set(''); }

  protected async recusar(a: Atestado): Promise<void> {
    await this.executar(a.id, async () => {
      await this.servico.recusar(a.id, this.comentario().trim());
      this.recusando.set(null);
      this.aviso.set(`Atestado de ${a.colaborador} recusado.`);
    });
  }

  protected async cancelar(a: Atestado): Promise<void> {
    await this.executar(a.id, async () => { await this.servico.cancelar(a.id); this.aviso.set('Envio cancelado.'); });
  }

  protected async reavaliar(a: Atestado): Promise<void> {
    await this.executar(a.id, async () => { await this.servico.reavaliar(a.id); });
  }

  protected abrir(a: Atestado): void {
    this.servico.abrirArquivo(a.id).catch(e => this.erro.set(mensagemDeErro(e)));
  }

  protected async alternarIa(): Promise<void> {
    const c = this.config();
    if (!c) return;
    await this.executar('config', async () => {
      this.config.set(await this.servico.configurar(!c.validarComIa));
      this.aviso.set(!c.validarComIa ? 'Leitura por IA ligada para os próximos atestados.' : 'Leitura por IA desligada.');
    });
  }

  private async executar(chave: string, acao: () => Promise<void>): Promise<void> {
    this.ocupado.set(chave);
    this.erro.set(null);
    this.aviso.set(null);
    try {
      await acao();
      await this.carregar(true);
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.ocupado.set(null);
    }
  }

  // ---------- Apresentação ----------

  protected data(iso: string | null): string {
    if (!iso) return '—';
    const [a, m, d] = iso.slice(0, 10).split('-');
    return `${d}/${m}/${a}`;
  }
  protected quando(iso: string): string { return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }); }
  protected hora(h: string | null): string { return h ? h.slice(0, 5) : ''; }
  protected periodo(a: Atestado): string {
    return a.tipo === 'Comparecimento' ? `${this.data(a.inicio)}, ${this.hora(a.horaInicio)} às ${this.hora(a.horaFim)}`
      : a.dias === 1 ? this.data(a.inicio) : `${this.data(a.inicio)} a ${this.data(a.fim)} · ${a.dias} dias`;
  }
  protected classeIa(a: Atestado): string {
    return a.resultadoIa === 'Consistente' ? 'ok' : a.resultadoIa === 'Divergente' || a.resultadoIa === 'Ilegivel' ? 'perigo' : '';
  }
  protected simNao(v: boolean | null): string { return v === null ? '—' : v ? 'sim' : 'não'; }
  protected iniciais(nome: string): string { return nome.split(' ').filter(Boolean).slice(0, 2).map(p => p[0]).join('').toUpperCase(); }
  protected competencia(iso: string): string { return iso.slice(0, 7); }
  protected tipoRotulo(t: TipoAtestado): string { return t === 'Afastamento' ? 'Atestado médico' : 'Declaração de comparecimento'; }
}
