import { ChangeDetectionStrategy, Component, computed, inject, input, OnInit, output, signal } from '@angular/core';
import { AjustesService } from '../../core/ajustes.service';
import { mensagemDeErro } from '../../core/erro';
import { DiaApurado, MotivoAjuste, TipoAjuste } from '../../core/modelos';
import { hora } from '../../core/tempo';
import { Icone } from '../../layout/icone';

const TIPOS: { valor: TipoAjuste; rotulo: string; dica: string }[] = [
  { valor: 'Incluir', rotulo: 'Incluir marcação', dica: 'Esqueceu de marcar ou o relógio falhou' },
  { valor: 'Desconsiderar', rotulo: 'Desconsiderar', dica: 'Marcação indevida ou repetida' },
  { valor: 'Abonar', rotulo: 'Abonar', dica: 'Atestado, declaração, folga concedida' },
];

/** Gaveta para pedir (ou, no caso do RH, lançar) um ajuste num dia do espelho. */
@Component({
  selector: 'fj-gaveta-ajuste',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="veu" (click)="fechar.emit()"></div>
    <form class="gaveta" (submit)="$event.preventDefault(); enviar()">
      <header>
        <div>
          <h3>{{ lancamentoRh() ? 'Lançar ajuste' : 'Pedir ajuste' }}</h3>
          <span class="sub">{{ titulo() }}</span>
        </div>
        <button class="botao secundario icone-so" type="button" (click)="fechar.emit()" aria-label="Fechar"><fj-icone nome="fechar" [tamanho]="16" /></button>
      </header>
      <div class="corpo">
        @if (erro()) { <div class="erro" role="alert">{{ erro() }}</div> }

        <div class="tipos" role="radiogroup" aria-label="Tipo de ajuste">
          @for (t of tipos; track t.valor) {
            <button type="button" role="radio" [attr.aria-checked]="tipo() === t.valor" [class.ativo]="tipo() === t.valor"
                    [disabled]="t.valor === 'Desconsiderar' && !marcacoes().length" (click)="escolher(t.valor)">
              <b>{{ t.rotulo }}</b><small>{{ t.dica }}</small>
            </button>
          }
        </div>

        @switch (tipo()) {
          @case ('Incluir') {
            <div class="linha-campos">
              <div class="campo"><label for="aj-hora">Horário da marcação</label><input id="aj-hora" type="time" [value]="horaIncluir()" (input)="horaIncluir.set($any($event.target).value)" required /></div>
              <label class="checar alinhar"><input type="checkbox" [checked]="diaSeguinte()" (change)="diaSeguinte.set($any($event.target).checked)" /> Madrugada do dia seguinte</label>
            </div>
            @if (dia().marcacoes.length) {
              <p class="dica">Marcações do dia: @for (m of dia().marcacoes; track $index) { <span class="hora" [class.riscada]="m.origem === 'Desconsiderada'">{{ hora(m.local) }}</span> }</p>
            }
          }
          @case ('Desconsiderar') {
            <div class="campo"><label>Qual marcação sai do cálculo</label>
              <div class="escolhas">
                @for (m of marcacoes(); track m.id) {
                  <button type="button" [class.ativo]="marcacaoId() === m.id" (click)="marcacaoId.set(m.id)">{{ hora(m.local) }}<small>NSR {{ m.nsr }}</small></button>
                }
              </div>
              <span class="dica">A marcação original continua guardada; ela só deixa de contar no espelho.</span>
            </div>
          }
          @case ('Abonar') {
            <label class="checar"><input type="checkbox" [checked]="diaInteiro()" (change)="diaInteiro.set($any($event.target).checked)" /> Abonar o dia inteiro</label>
            @if (!diaInteiro()) {
              <div class="linha-campos">
                <div class="campo"><label for="aj-ini">Das</label><input id="aj-ini" type="time" [value]="abonoInicio()" (input)="abonoInicio.set($any($event.target).value)" /></div>
                <div class="campo"><label for="aj-fim">Até</label><input id="aj-fim" type="time" [value]="abonoFim()" (input)="abonoFim.set($any($event.target).value)" /></div>
              </div>
            }
          }
        }

        <div class="campo"><label for="aj-motivo">Motivo</label>
          <select id="aj-motivo" [value]="motivoId()" (change)="motivoId.set($any($event.target).value)">
            <option value="">Escolha…</option>
            @for (m of motivosDoTipo(); track m.id) { <option [value]="m.id">{{ m.descricao }}{{ m.exigeAnexo ? ' (exige anexo)' : '' }}</option> }
          </select>
        </div>
        <div class="campo"><label for="aj-just">Justificativa</label>
          <textarea id="aj-just" rows="3" maxlength="1000" placeholder="Conte o que aconteceu" [value]="justificativa()" (input)="justificativa.set($any($event.target).value)"></textarea>
        </div>
        @if (motivo()?.exigeAnexo || arquivo()) {
          <div class="campo"><label for="aj-anexo">Anexo (PDF, JPG ou PNG, até 5 MB)</label>
            <input id="aj-anexo" type="file" accept=".pdf,.jpg,.jpeg,.png" (change)="arquivo.set($any($event.target).files?.[0] ?? null)" />
            @if (motivo()?.exigeAnexo) { <span class="dica">Sem o anexo o gestor não consegue aprovar. Dá para anexar depois, pela página Ajustes.</span> }
          </div>
        }
        <p class="dica">
          @if (lancamentoRh()) { Lançado pelo RH, o ajuste já entra homologado no espelho. }
          @else { Vai para o seu gestor aprovar; depois de aprovado já conta no espelho. }
        </p>
      </div>
      <footer>
        <button class="botao secundario" type="button" (click)="fechar.emit()">Cancelar</button>
        <button class="botao" type="submit" [disabled]="enviando() || !valido()">{{ enviando() ? 'Enviando…' : (lancamentoRh() ? 'Lançar' : 'Enviar pedido') }}</button>
      </footer>
    </form>
  `,
  styles: `
    .sub { font-size: 12px; color: var(--fj-texto-suave); }
    .tipos { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-bottom: 18px;
      button { border: 1.5px solid var(--fj-borda); background: var(--fj-superficie); border-radius: 14px; padding: 10px; text-align: left; cursor: pointer;
        display: flex; flex-direction: column; gap: 3px; color: var(--fj-texto);
        b { font-size: 12px; } small { font-size: 10px; color: var(--fj-texto-suave); line-height: 1.3; }
        &.ativo { border-color: var(--fj-destaque); box-shadow: 0 0 0 3px color-mix(in srgb, var(--fj-destaque) 25%, transparent); }
        &:disabled { opacity: .45; cursor: not-allowed; } } }
    .escolhas { display: flex; flex-wrap: wrap; gap: 8px;
      button { border: 1.5px solid var(--fj-borda); background: var(--fj-superficie); border-radius: 12px; padding: 8px 12px; cursor: pointer; font-weight: 700;
        display: flex; flex-direction: column; align-items: center; color: var(--fj-texto); small { font-size: 9px; font-weight: 500; color: var(--fj-texto-suave); }
        &.ativo { border-color: var(--fj-perigo); color: var(--fj-perigo); text-decoration: line-through; } } }
    .checar { display: flex; align-items: center; gap: 8px; font-size: 13px; margin-bottom: 14px; &.alinhar { margin-top: 24px; } }
    .dica { font-size: 12px; color: var(--fj-texto-suave); }
    .hora { display: inline-block; padding: 1px 6px; margin: 0 2px; border-radius: 6px; background: var(--fj-superficie-2); font-weight: 700; &.riscada { text-decoration: line-through; opacity: .6; } }
  `,
})
export class GavetaAjuste implements OnInit {
  private readonly ajustes = inject(AjustesService);

  readonly dia = input.required<DiaApurado>();
  /** Preenchido quando o RH lança para outra pessoa. */
  readonly colaboradorId = input<string | null>(null);
  readonly nomeColaborador = input<string>('');
  readonly motivos = input.required<MotivoAjuste[]>();
  readonly fechar = output<void>();
  readonly salvo = output<string>();

  protected readonly tipos = TIPOS;
  protected readonly hora = hora;
  protected readonly tipo = signal<TipoAjuste>('Incluir');
  protected readonly horaIncluir = signal('');
  protected readonly diaSeguinte = signal(false);
  protected readonly marcacaoId = signal<string | null>(null);
  protected readonly diaInteiro = signal(true);
  protected readonly abonoInicio = signal('08:00');
  protected readonly abonoFim = signal('12:00');
  protected readonly motivoId = signal('');
  protected readonly justificativa = signal('');
  protected readonly arquivo = signal<File | null>(null);
  protected readonly enviando = signal(false);
  protected readonly erro = signal<string | null>(null);

  protected readonly lancamentoRh = computed(() => !!this.colaboradorId());
  protected readonly marcacoes = computed(() => this.dia().marcacoes.filter(m => m.origem === 'Original' && m.id));
  protected readonly motivosDoTipo = computed(() => this.motivos().filter(m => m.ativo && (
    this.tipo() === 'Incluir' ? m.incluir : this.tipo() === 'Desconsiderar' ? m.desconsiderar : m.abonar)));
  protected readonly motivo = computed(() => this.motivos().find(m => m.id === this.motivoId()) ?? null);
  protected readonly titulo = computed(() => {
    const d = new Date(this.dia().data + 'T12:00:00').toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: 'long' });
    return this.nomeColaborador() ? `${this.nomeColaborador()} · ${d}` : d;
  });
  protected readonly valido = computed(() => {
    if (!this.motivoId() || this.justificativa().trim().length < 5) return false;
    switch (this.tipo()) {
      case 'Incluir': return !!this.horaIncluir();
      case 'Desconsiderar': return !!this.marcacaoId();
      default: return this.diaInteiro() || (!!this.abonoInicio() && !!this.abonoFim() && this.abonoFim() > this.abonoInicio());
    }
  });

  ngOnInit(): void {
    const d = this.dia();
    // Sugestão inicial pelo que o dia mostra.
    if (d.situacao === 'Falta') this.tipo.set('Abonar');
    else if (d.situacao === 'Inconsistente' && d.previsto) this.horaIncluir.set(this.horarioQueFalta(d) ?? '');
  }

  protected escolher(t: TipoAjuste): void {
    this.tipo.set(t);
    if (!this.motivosDoTipo().some(m => m.id === this.motivoId())) this.motivoId.set('');
  }

  protected async enviar(): Promise<void> {
    if (!this.valido()) return;
    this.enviando.set(true);
    this.erro.set(null);
    const d = this.dia();
    try {
      let dataHora: string | null = null;
      if (this.tipo() === 'Incluir') {
        const base = new Date(d.data + 'T12:00:00');
        if (this.diaSeguinte()) base.setDate(base.getDate() + 1);
        const dia = `${base.getFullYear()}-${String(base.getMonth() + 1).padStart(2, '0')}-${String(base.getDate()).padStart(2, '0')}`;
        dataHora = `${dia}T${this.horaIncluir()}:00`;
      }
      const criado = await this.ajustes.solicitar({
        data: d.data, tipo: this.tipo(), motivoId: this.motivoId(), justificativa: this.justificativa().trim(),
        colaboradorId: this.colaboradorId(),
        marcacaoId: this.tipo() === 'Desconsiderar' ? this.marcacaoId() : null,
        dataHora,
        abonoInicio: this.tipo() === 'Abonar' && !this.diaInteiro() ? this.abonoInicio() : null,
        abonoFim: this.tipo() === 'Abonar' && !this.diaInteiro() ? this.abonoFim() : null,
      });
      const arquivo = this.arquivo();
      if (arquivo) await this.ajustes.anexar(criado.id, arquivo);
      this.salvo.emit(criado.status === 'Homologado' ? 'Ajuste lançado e homologado.' : 'Pedido enviado ao gestor.');
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.enviando.set(false);
    }
  }

  /** No dia ímpar, sugere o primeiro horário previsto que não tem marcação perto (±90 min). */
  private horarioQueFalta(d: DiaApurado): string | null {
    const p = d.previsto!;
    const previstos = [p.entrada, p.saidaIntervalo, p.retornoIntervalo, p.saida].filter((x): x is string => !!x).map(x => x.slice(0, 5));
    const min = (h: string) => +h.slice(0, 2) * 60 + +h.slice(3, 5);
    const feitas = d.marcacoes.filter(m => m.origem !== 'Desconsiderada').map(m => min(hora(m.local)));
    return previstos.find(h => !feitas.some(f => Math.abs(f - min(h)) <= 90)) ?? null;
  }
}
