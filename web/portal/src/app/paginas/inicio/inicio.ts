import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom, forkJoin } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Colaborador, Comprovante, Equipe, Espelho, Estabelecimento, MarcacoesDeHoje, Permissao, TotaisApuracao } from '../../core/modelos';
import { hm, nomeCompetencia } from '../../core/tempo';
import { PontoService } from '../../core/ponto.service';
import { Aceite, AtestadosService } from '../../core/atestados.service';
import { SessaoService } from '../../core/sessao.service';
import { ExtratoBanco, RelatoriosService } from '../../core/relatorios.service';
import { Icone } from '../../layout/icone';

const maiuscula = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

interface Resumo { colaboradores: number; equipes: number; estabelecimentos: number; }

@Component({
  selector: 'fj-inicio',
  imports: [RouterLink, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './inicio.html',
  styleUrl: './inicio.scss',
})
export class Inicio {
  private readonly http = inject(HttpClient);
  private readonly ponto = inject(PontoService);
  protected readonly sessao = inject(SessaoService);
  protected readonly agora = signal(new Date());
  protected readonly resumo = signal<Resumo | null>(null);
  protected readonly hoje = signal<MarcacoesDeHoje | null>(null);
  protected readonly registrando = signal(false);
  protected readonly comprovante = signal<Comprovante | null>(null);
  protected readonly erro = signal<string | null>(null);
  /** Totais do mês corrente (espelho calculado na hora). */
  protected readonly mes = signal<TotaisApuracao | null>(null);
  protected readonly hm = hm;
  protected readonly nomeCompetencia = nomeCompetencia;
  /** Espelhos fechados esperando o meu aceite. */
  protected readonly aceites = signal<Aceite[]>([]);
  private readonly atestados = inject(AtestadosService);
  private readonly relatorios = inject(RelatoriosService);
  protected baixarComprovante(id: string): void {
    this.relatorios.baixar(`/api/v1/marcacoes/${id}/comprovante.pdf`, {}, 'comprovante.pdf').catch(e => this.erro.set(mensagemDeErro(e)));
  }
  /** Banco de horas: só aparece se o colaborador participa. */
  protected readonly banco = signal<ExtratoBanco | null>(null);

  protected readonly podeMarcar = this.sessao.pode(Permissao.PontoRegistrar);
  protected readonly primeiroNome = computed(() => this.sessao.eu()?.nome.split(' ')[0] ?? '');
  protected readonly saudacao = computed(() => {
    const h = this.agora().getHours();
    return h < 12 ? 'Bom dia' : h < 18 ? 'Boa tarde' : 'Boa noite';
  });
  protected readonly hora = computed(() => this.agora().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', second: '2-digit' }));
  protected readonly data = computed(() => maiuscula(this.agora().toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: 'long' })));
  protected readonly competencia = computed(() => maiuscula(this.agora().toLocaleDateString('pt-BR', { month: 'long', year: 'numeric' })));

  /** Os 4 momentos previstos, preenchidos com as marcações reais; extras aparecem depois. */
  protected readonly linhas = computed(() => {
    const h = this.hoje();
    const reais = h?.marcacoes ?? [];
    const base = (h?.horarioPrevisto && !h.horarioPrevisto.includes('·')) ? ['Entrada', 'Saída'] : ['Entrada', 'Saída intervalo', 'Retorno', 'Saída'];
    const total = Math.max(base.length, reais.length);
    return Array.from({ length: total }, (_, i) => ({ tipo: reais[i]?.tipo ?? base[i], marcacao: reais[i] ?? null }));
  });

  constructor() {
    const id = setInterval(() => this.agora.set(new Date()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(id));
    if (this.podeMarcar) void this.carregarHoje();
    if (this.sessao.pode(Permissao.EspelhoProprio)) {
      void this.carregarMes();
      this.atestados.aceitesPendentes().then(a => this.aceites.set(a)).catch(() => undefined);
      this.relatorios.extrato(null).then(b => this.banco.set(b.participa ? b : null)).catch(() => undefined);
    }

    if (this.sessao.pode(Permissao.CadastrosLer)) {
      forkJoin({
        c: this.http.get<Colaborador[]>('/api/v1/colaboradores?ativo=true'),
        e: this.http.get<Equipe[]>('/api/v1/equipes'),
        l: this.http.get<Estabelecimento[]>('/api/v1/estabelecimentos'),
      }).subscribe(r => this.resumo.set({
        colaboradores: r.c.length,
        equipes: r.e.filter(x => x.ativo).length,
        estabelecimentos: r.l.filter(x => x.ativo).length,
      }));
    }
  }

  protected async carregarHoje(): Promise<void> {
    this.hoje.set(await firstValueFrom(this.http.get<MarcacoesDeHoje>('/api/v1/marcacoes/hoje')));
  }

  protected async carregarMes(): Promise<void> {
    try {
      const e = await firstValueFrom(this.http.get<Espelho>('/api/v1/espelho'));
      this.mes.set(e.totais);
    } catch {
      this.mes.set(null); // sem colaborador vinculado: o cartão fica com traços
    }
  }

  protected async registrar(): Promise<void> {
    this.registrando.set(true);
    this.erro.set(null);
    this.comprovante.set(null);
    try {
      this.comprovante.set(await this.ponto.registrar());
      await Promise.all([this.carregarHoje(), this.carregarMes()]);
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.registrando.set(false);
    }
  }

  protected horaComprovante(c: Comprovante): string {
    return new Date(c.dataHora).toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
  }
}
