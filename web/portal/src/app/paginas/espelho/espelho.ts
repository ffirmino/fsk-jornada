import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { combineLatest, firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { AjustesService } from '../../core/ajustes.service';
import { Aceite, AtestadosService } from '../../core/atestados.service';
import { DiaApurado, Espelho, MarcacaoApurada, MotivoAjuste, Ocorrencia, Permissao } from '../../core/modelos';
import { RelatoriosService } from '../../core/relatorios.service';
import { SessaoService } from '../../core/sessao.service';
import { competenciaAtual, hm, hora, nomeCompetencia, somarMeses } from '../../core/tempo';
import { Icone } from '../../layout/icone';
import { GavetaAjuste } from './gaveta-ajuste';

/** Ocorrências que viram chip na linha. HE, atraso e noturno já aparecem nas colunas de números. */
const ROTULOS: Record<string, string> = {
  falta: 'Falta', marcacao_impar: 'Marcação ímpar', intervalo_insuficiente: 'Intervalo curto', sem_intervalo: 'Sem intervalo',
  interjornada: 'Interjornada', dsr_perdido: 'DSR perdido', fora_cerca: 'Fora da cerca', abono: 'Abono',
};

const DIAS = ['dom', 'seg', 'ter', 'qua', 'qui', 'sex', 'sáb'];

@Component({
  selector: 'fj-espelho',
  imports: [RouterLink, Icone, GavetaAjuste],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './espelho.html',
  styleUrl: './espelho.scss',
})
export class EspelhoPagina {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly rota = inject(ActivatedRoute);
  private readonly sessao = inject(SessaoService);
  private readonly ajustes = inject(AjustesService);
  private readonly atestados = inject(AtestadosService);
  private readonly relatorios = inject(RelatoriosService);

  protected readonly hm = hm;
  protected readonly hora = hora;
  protected readonly competencia = signal(competenciaAtual());
  protected readonly colaboradorId = signal<string | null>(null);
  protected readonly espelho = signal<Espelho | null>(null);
  protected readonly carregando = signal(true);
  protected readonly erro = signal<string | null>(null);

  protected readonly nomeMes = computed(() => nomeCompetencia(this.competencia()));
  protected readonly podeAvancar = computed(() => this.competencia() < competenciaAtual());
  protected readonly voltarParaEquipe = computed(() => !!this.colaboradorId() && this.sessao.pode(Permissao.EspelhoEquipe));
  protected readonly t = computed(() => this.espelho()?.totais ?? null);
  protected readonly heTotal = computed(() => (this.t()?.heUtil ?? 0) + (this.t()?.heDescanso ?? 0));
  protected readonly fechado = computed(() => this.espelho()?.periodo.status === 'Fechado');
  /** Espelho de outra pessoa: só o RH lança ajuste (já homologado). */
  protected readonly deOutro = computed(() => {
    const e = this.espelho();
    return !!e && e.colaborador.colaboradorId !== this.sessao.eu()?.colaboradorId;
  });
  protected readonly podePedir = computed(() => {
    const p = this.espelho()?.periodo.status;
    if (!p || p === 'Fechado') return false;
    return this.deOutro() ? this.sessao.pode(Permissao.AjusteHomologar) : this.sessao.pode(Permissao.AjusteSolicitar) && p === 'Aberto';
  });
  protected readonly motivos = signal<MotivoAjuste[]>([]);
  protected readonly diaAjuste = signal<DiaApurado | null>(null);
  protected readonly aviso = signal<string | null>(null);

  /** Aceite do próprio espelho fechado (null = não se aplica). */
  protected readonly aceite = signal<Aceite | null>(null);
  protected readonly contestando = signal(false);
  protected readonly motivoContestacao = signal('');
  protected readonly respondendo = signal(false);

  protected readonly pendencias = computed(() => {
    const t = this.t();
    return t ? t.diasInconsistentes + t.dsrPerdidos + t.alertasCerca : 0;
  });

  constructor() {
    combineLatest([this.rota.paramMap, this.rota.queryParamMap]).pipe(takeUntilDestroyed()).subscribe(([p, q]) => {
      this.colaboradorId.set(p.get('colaboradorId'));
      this.competencia.set(q.get('competencia') ?? competenciaAtual());
      void this.carregar();
    });
  }

  protected mudarMes(n: number): void {
    void this.router.navigate([], { relativeTo: this.rota, queryParams: { competencia: somarMeses(this.competencia(), n) } });
  }

  protected imprimir(): void { window.print(); }

  protected podeAjustar(d: DiaApurado): boolean {
    return this.podePedir() && d.situacao !== 'ForaDoPeriodo';
  }

  protected async abrirAjuste(d: DiaApurado): Promise<void> {
    this.aviso.set(null);
    if (!this.motivos().length) {
      try { this.motivos.set(await this.ajustes.motivos()); } catch (e) { this.erro.set(mensagemDeErro(e)); return; }
    }
    this.diaAjuste.set(d);
  }

  protected async ajusteSalvo(mensagem: string): Promise<void> {
    this.diaAjuste.set(null);
    this.aviso.set(mensagem);
    await this.carregar();
  }

  /** Ajustes do dia ainda com o gestor (não contam no cálculo). */
  protected pendentes(d: DiaApurado) {
    return (this.espelho()?.ajustes ?? []).filter(a => a.data === d.data && a.status === 'PendenteGestor');
  }

  /** Selfie aberta (URL de objeto: a imagem vem com o token e nunca vira um link público). */
  protected readonly selfie = signal<{ hora: string; url: string | null; erro: string | null } | null>(null);

  /** Comprovante de Registro de Ponto da marcação original, em PDF assinado (PAdES). */
  protected baixarComprovante(m: MarcacaoApurada): void {
    this.relatorios.baixar(`/api/v1/marcacoes/${m.id}/comprovante.pdf`, {}, 'comprovante.pdf')
      .catch(e => this.erro.set(mensagemDeErro(e)));
  }

  protected async verSelfie(m: MarcacaoApurada): Promise<void> {
    this.fecharSelfie();
    this.selfie.set({ hora: this.hora(m.local), url: null, erro: null });
    try {
      const blob = await firstValueFrom(this.http.get(`/api/v1/marcacoes/${m.id}/selfie`, { responseType: 'blob' }));
      this.selfie.update(s => (s ? { ...s, url: URL.createObjectURL(blob) } : s));
    } catch (e) {
      this.selfie.update(s => (s ? { ...s, erro: mensagemDeErro(e) } : s));
    }
  }

  protected fecharSelfie(): void {
    const url = this.selfie()?.url;
    if (url) URL.revokeObjectURL(url);
    this.selfie.set(null);
  }

  protected tituloMarcacao(m: MarcacaoApurada): string {
    const partes = [m.nsr ? 'NSR ' + m.nsr : 'Incluída por ajuste'];
    if (m.origem === 'Desconsiderada') partes.push('desconsiderada por ajuste');
    if (m.aguardandoHomologacao) partes.push('aguardando homologação do RH');
    if (m.foraCerca) partes.push('fora da cerca');
    if (m.offline) partes.push('feita sem internet (hora do celular)');
    if (m.gpsSimulado) partes.push('localização possivelmente falsa');
    if (m.selfie) partes.push('com selfie');
    return partes.join(' · ');
  }

  private async carregar(): Promise<void> {
    this.carregando.set(true);
    this.erro.set(null);
    const params: Record<string, string> = { competencia: this.competencia() };
    if (this.colaboradorId()) params['colaboradorId'] = this.colaboradorId()!;
    try {
      const e = await firstValueFrom(this.http.get<Espelho>('/api/v1/espelho', { params }));
      this.espelho.set(e);
      this.contestando.set(false);
      const proprio = e.colaborador.colaboradorId === this.sessao.eu()?.colaboradorId;
      this.aceite.set(proprio && e.periodo.status === 'Fechado' ? await this.atestados.meuAceite(this.competencia()).catch(() => null) : null);
    } catch (e) {
      this.espelho.set(null);
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.carregando.set(false);
    }
  }

  protected async responder(situacao: 'Aceito' | 'Contestado'): Promise<void> {
    this.respondendo.set(true);
    this.erro.set(null);
    try {
      this.aceite.set(await this.atestados.responderAceite(this.competencia(), situacao, situacao === 'Contestado' ? this.motivoContestacao().trim() : null));
      this.contestando.set(false);
      this.aviso.set(situacao === 'Aceito' ? 'Obrigado! Seu aceite ficou registrado.' : 'Contestação enviada ao RH.');
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.respondendo.set(false);
    }
  }

  // ---------- Apresentação ----------

  protected dia(d: DiaApurado): string { return d.data.slice(8, 10); }
  protected semana(d: DiaApurado): string { return DIAS[new Date(d.data + 'T12:00:00').getDay()]; }

  protected previsto(d: DiaApurado): string {
    if (d.feriado) return d.feriado;
    if (d.tipo === 'Dsr') return 'DSR';
    if (d.tipo === 'Folga') return 'Folga';
    const p = d.previsto;
    if (!p) return '';
    return p.saidaIntervalo ? `${p.entrada.slice(0, 5)}–${p.saida.slice(0, 5)} · int. ${p.saidaIntervalo.slice(0, 5)}` : `${p.entrada.slice(0, 5)}–${p.saida.slice(0, 5)}`;
  }

  protected chips(d: DiaApurado): { rotulo: string; descricao: string; grave: boolean }[] {
    const vistos = new Map<string, Ocorrencia[]>();
    for (const o of d.ocorrencias) if (ROTULOS[o.codigo]) vistos.set(o.codigo, [...(vistos.get(o.codigo) ?? []), o]);
    return [...vistos.entries()].map(([codigo, lista]) => ({
      rotulo: ROTULOS[codigo] + (lista.length > 1 ? ` ×${lista.length}` : ''),
      descricao: lista.map(o => o.descricao).join('\n'),
      grave: codigo === 'falta' || lista.some(o => o.inconsistencia),
    }));
  }

  protected classe(d: DiaApurado): string {
    switch (d.situacao) {
      case 'Falta': return 'falta';
      case 'Inconsistente': return 'inconsistente';
      case 'Descanso': return 'descanso';
      case 'ForaDoPeriodo': return 'futuro';
      case 'EmAndamento': return 'andamento';
      case 'Abonado': return 'abonado';
      default: return d.tipo === 'Util' ? '' : 'descanso';
    }
  }

  protected iniciais(nome: string): string { return nome.split(' ').filter(Boolean).slice(0, 2).map(p => p[0]).join('').toUpperCase(); }
  protected cpf(c: string): string { return c.replace(/(\d{3})(\d{3})(\d{3})(\d{2})/, '$1.$2.$3-$4'); }
  protected cnpj(c: string): string { return c.replace(/(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})/, '$1.$2.$3/$4-$5'); }
  protected data(iso: string): string { return new Date(iso.length === 10 ? iso + 'T12:00:00' : iso).toLocaleDateString('pt-BR'); }
  protected geradoEm(iso: string): string { return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }); }
}
