import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { DiaSemana, Jornada, JornadaDia, ParametrosJornada, Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/jornadas';
const LIMITE_SEMANAL = 44 * 60;

export const DIAS: { id: DiaSemana; nome: string; curto: string }[] = [
  { id: 'Monday', nome: 'Segunda', curto: 'Seg' }, { id: 'Tuesday', nome: 'Terça', curto: 'Ter' },
  { id: 'Wednesday', nome: 'Quarta', curto: 'Qua' }, { id: 'Thursday', nome: 'Quinta', curto: 'Qui' },
  { id: 'Friday', nome: 'Sexta', curto: 'Sex' }, { id: 'Saturday', nome: 'Sábado', curto: 'Sáb' },
  { id: 'Sunday', nome: 'Domingo', curto: 'Dom' },
];

const PARAMETROS_PADRAO: ParametrosJornada = {
  toleranciaMarcacaoMin: 5, toleranciaDiariaMin: 10, modoHoraExtra: 'AposHorario', horaExtraApos: '18:00',
  percHeUtil: 50, percHeDomingoFeriado: 100, noturnoInicio: '22:00', noturnoFim: '05:00', percNoturno: 20, usaBancoHoras: false,
};

/** Minutos de a até b no relógio circular (23:00 → 02:00 = 180). */
const minutos = (h: string) => +h.slice(0, 2) * 60 + +h.slice(3, 5);
const entre = (a: string, b: string) => (((minutos(b) - minutos(a)) % 1440) + 1440) % 1440;
export const previsto = (d: JornadaDia) => !d.entrada || !d.saida ? 0
  : d.saidaAlmoco && d.retornoAlmoco ? entre(d.entrada, d.saidaAlmoco) + entre(d.retornoAlmoco, d.saida) : entre(d.entrada, d.saida);
export const horas = (m: number) => `${Math.floor(m / 60)}h${String(m % 60).padStart(2, '0')}`;
const hhmm = (t: string | null) => (t ? t.slice(0, 5) : null);

type Modelo = { nome: string; descricao: string; dia: (d: DiaSemana) => JornadaDia };
const util = (d: DiaSemana, e: string, sa: string | null, ra: string | null, s: string): JornadaDia =>
  ({ diaSemana: d, entrada: e, saidaAlmoco: sa, retornoAlmoco: ra, saida: s, dsr: false });
const folga = (d: DiaSemana): JornadaDia =>
  ({ diaSemana: d, entrada: null, saidaAlmoco: null, retornoAlmoco: null, saida: null, dsr: d === 'Sunday' });
const semana = (d: DiaSemana) => !['Saturday', 'Sunday'].includes(d);

const MODELOS: Modelo[] = [
  { nome: 'Comercial 44h', descricao: 'Seg a sex, 8h às 17h48', dia: d => (semana(d) ? util(d, '08:00', '12:00', '13:00', '17:48') : folga(d)) },
  { nome: '44h com sábado', descricao: 'Seg a sex 8h, sáb 4h', dia: d => (semana(d) ? util(d, '08:00', '12:00', '13:00', '17:00') : d === 'Saturday' ? util(d, '08:00', null, null, '12:00') : folga(d)) },
  { nome: '6h corridas', descricao: 'Seg a sex, 8h às 14h', dia: d => (semana(d) ? util(d, '08:00', null, null, '14:00') : folga(d)) },
  { nome: 'Meio período', descricao: 'Seg a sex, 8h às 12h', dia: d => (semana(d) ? util(d, '08:00', null, null, '12:00') : folga(d)) },
];

@Component({
  selector: 'fj-jornadas',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './jornadas.html',
  styleUrl: './jornadas.scss',
})
export class Jornadas {
  private readonly http = inject(HttpClient);
  protected readonly podeEditar = inject(SessaoService).pode(Permissao.CadastrosGerenciar);
  protected readonly DIAS = DIAS;
  protected readonly MODELOS = MODELOS;
  protected readonly horas = horas;
  protected readonly previsto = previsto;

  protected readonly lista = signal<Jornada[] | null>(null);
  protected readonly editando = signal<Jornada | 'nova' | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);

  // Estado do editor
  protected readonly nome = signal('');
  protected readonly dias = signal<JornadaDia[]>([]);
  protected readonly parametros = signal<ParametrosJornada>(PARAMETROS_PADRAO);

  protected readonly totalSemanal = computed(() => this.dias().reduce((s, d) => s + previsto(d), 0));
  protected readonly percentualDoLimite = computed(() => Math.min(100, (this.totalSemanal() / LIMITE_SEMANAL) * 100));
  protected readonly excedeLimite = computed(() => this.totalSemanal() > LIMITE_SEMANAL);

  constructor() { void this.carregar(); }

  protected async carregar(): Promise<void> {
    this.lista.set(await firstValueFrom(this.http.get<Jornada[]>(API)));
  }

  protected abrir(j: Jornada | 'nova'): void {
    if (!this.podeEditar) return;
    this.erro.set(null);
    this.editando.set(j);
    if (j === 'nova') {
      this.aplicarModelo(MODELOS[0]);
      this.nome.set('');
      this.parametros.set(PARAMETROS_PADRAO);
    } else {
      this.nome.set(j.nome);
      this.dias.set(DIAS.map(d => {
        const x = j.dias.find(y => y.diaSemana === d.id)!;
        return { ...x, entrada: hhmm(x.entrada), saidaAlmoco: hhmm(x.saidaAlmoco), retornoAlmoco: hhmm(x.retornoAlmoco), saida: hhmm(x.saida) };
      }));
      const p = j.parametros;
      this.parametros.set({ ...p, horaExtraApos: hhmm(p.horaExtraApos), noturnoInicio: hhmm(p.noturnoInicio), noturnoFim: hhmm(p.noturnoFim) });
    }
  }

  protected aplicarModelo(m: Modelo): void {
    this.dias.set(DIAS.map(d => m.dia(d.id)));
    if (!this.nome()) this.nome.set(m.nome);
  }

  protected dia(id: DiaSemana): JornadaDia { return this.dias().find(d => d.diaSemana === id)!; }

  protected alterarDia(id: DiaSemana, campo: keyof JornadaDia, valor: string | boolean | null): void {
    this.dias.update(ds => ds.map(d => (d.diaSemana === id ? { ...d, [campo]: valor === '' ? null : valor } : d)));
  }

  protected alternarTrabalho(id: DiaSemana, trabalha: boolean): void {
    this.dias.update(ds => ds.map(d => d.diaSemana !== id ? d
      : trabalha ? { ...d, entrada: '08:00', saidaAlmoco: '12:00', retornoAlmoco: '13:00', saida: '17:00', dsr: false }
      : { ...d, entrada: null, saidaAlmoco: null, retornoAlmoco: null, saida: null }));
  }

  protected definirDsr(id: DiaSemana): void {
    this.dias.update(ds => ds.map(d => ({ ...d, dsr: d.diaSemana === id && !d.entrada })));
  }

  protected param<K extends keyof ParametrosJornada>(k: K, v: ParametrosJornada[K]): void {
    this.parametros.update(p => ({ ...p, [k]: v }));
  }

  protected async salvar(): Promise<void> {
    const atual = this.editando();
    const corpo = { nome: this.nome(), dias: this.dias(), parametros: this.parametros() };
    await this.executar(() => atual === 'nova' || !atual ? this.http.post(API, corpo) : this.http.put(`${API}/${atual.id}`, corpo));
  }

  protected async alternarAtiva(): Promise<void> {
    const atual = this.editando();
    if (!atual || atual === 'nova') return;
    await this.executar(() => this.http.put(`${API}/${atual.id}/ativo`, { ativo: !atual.ativo }));
  }

  protected resumoDia(j: Jornada, id: DiaSemana): string {
    const d = j.dias.find(x => x.diaSemana === id)!;
    return d.entrada ? horas(d.minutosPrevistos ?? previsto(d)) : d.dsr ? 'DSR' : 'folga';
  }

  private async executar(chamada: () => import('rxjs').Observable<unknown>): Promise<void> {
    this.salvando.set(true);
    this.erro.set(null);
    try {
      await firstValueFrom(chamada());
      this.editando.set(null);
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.salvando.set(false);
    }
  }
}
