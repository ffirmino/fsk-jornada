import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { SimulacaoSalva, TipoSimulacao } from '../../core/modelos';

/**
 * Barra de simulações salvas de uma calculadora: salvar a entrada atual (nova ou por cima da aberta),
 * listar as da pessoa, abrir e apagar. O resultado é sempre recalculado com as tabelas vigentes.
 */
@Component({
  selector: 'fj-simulacoes-salvas',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="barra">
      @if (aberta(); as a) { <span class="atual">Simulação: <b>{{ a.nome }}</b></span> }
      <span class="espaco"></span>
      <button class="botao secundario pequeno" type="button" (click)="alternarLista()" [attr.aria-expanded]="listaAberta()">
        Minhas simulações{{ lista().length ? ' (' + lista().length + ')' : '' }}</button>
      <button class="botao pequeno" type="button" (click)="comecarSalvar()">Salvar</button>
    </div>

    @if (salvando()) {
      <form class="salvar" (submit)="$event.preventDefault(); salvar(false)">
        <input aria-label="Nome da simulação" maxlength="120" placeholder="Ex.: Proposta empresa X" [value]="nome()" (input)="nome.set($any($event.target).value)" />
        <button class="botao secundario pequeno" type="button" (click)="salvando.set(false)">Cancelar</button>
        @if (aberta()) {
          <button class="botao secundario pequeno" type="button" [disabled]="!nome().trim()" (click)="salvar(true)">Salvar como nova</button>
          <button class="botao pequeno" type="submit" [disabled]="!nome().trim()">Atualizar "{{ aberta()!.nome }}"</button>
        } @else {
          <button class="botao pequeno" type="submit" [disabled]="!nome().trim()">Salvar</button>
        }
      </form>
    }

    @if (erro()) { <div class="erro" role="alert">{{ erro() }}</div> }

    @if (listaAberta()) {
      <ul class="lista">
        @for (s of lista(); track s.id) {
          <li [class.ativa]="aberta()?.id === s.id">
            <button class="link" type="button" (click)="abrirSimulacao(s)">{{ s.nome }}</button>
            <small>{{ quando(s.atualizadoEm ?? s.criadoEm) }}</small>
            @if (confirmando() === s.id) {
              <span class="confirma">Apagar? <button class="link perigo" type="button" (click)="apagar(s)">sim</button> · <button class="link" type="button" (click)="confirmando.set(null)">não</button></span>
            } @else {
              <button class="link suave" type="button" [attr.aria-label]="'Apagar ' + s.nome" (click)="confirmando.set(s.id)">apagar</button>
            }
          </li>
        } @empty { <li class="vazio">Nenhuma simulação salva aqui ainda.</li> }
      </ul>
    }
  `,
  styles: `
    :host { display: block; margin-bottom: 14px; }
    .barra { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; font-size: 13px; .espaco { flex: 1; } .atual b { font-weight: 700; } }
    .salvar { display: flex; gap: 8px; margin-top: 10px; flex-wrap: wrap;
      input { flex: 1; min-width: 200px; border: 1.5px solid var(--fj-borda); border-radius: var(--raio-p); padding: 8px 12px; background: var(--fj-superficie); color: var(--fj-texto); } }
    .erro { margin-top: 10px; }
    .lista { list-style: none; margin: 10px 0 0; padding: 6px 14px; border: 1.5px solid var(--fj-borda); border-radius: var(--raio-p); background: var(--fj-superficie);
      li { display: flex; align-items: center; gap: 10px; padding: 8px 0; font-size: 13px; border-bottom: 1px dashed var(--fj-borda);
        &:last-child { border-bottom: 0; } &.ativa .link:first-child { color: var(--fj-destaque-forte); }
        small { color: var(--fj-texto-suave); margin-right: auto; } &.vazio { color: var(--fj-texto-suave); } } }
    .link { border: 0; background: none; padding: 0; font-weight: 700; cursor: pointer; color: var(--fj-texto); text-align: left;
      &.suave { font-weight: 600; font-size: 12px; text-decoration: underline; color: var(--fj-texto-suave); }
      &.perigo { color: var(--fj-perigo); text-decoration: underline; } }
    .confirma { font-size: 12px; }
  `,
})
export class SimulacoesSalvas {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/calculadoras/simulacoes';

  readonly tipo = input.required<TipoSimulacao>();
  /** Entrada atual da calculadora, enviada como está ao salvar. */
  readonly entrada = input.required<unknown>();
  readonly sugestaoNome = input('');
  readonly abrir = output<unknown>();

  protected readonly lista = signal<SimulacaoSalva[]>([]);
  protected readonly listaAberta = signal(false);
  protected readonly aberta = signal<SimulacaoSalva | null>(null);
  protected readonly salvando = signal(false);
  protected readonly nome = signal('');
  protected readonly confirmando = signal<string | null>(null);
  protected readonly erro = signal<string | null>(null);

  constructor() { queueMicrotask(() => void this.carregar()); }

  private async carregar(): Promise<void> {
    try {
      this.lista.set(await firstValueFrom(this.http.get<SimulacaoSalva[]>(this.base, { params: { tipo: this.tipo() } })));
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected alternarLista(): void { this.listaAberta.set(!this.listaAberta()); this.salvando.set(false); }

  protected comecarSalvar(): void {
    this.nome.set(this.aberta()?.nome ?? this.sugestaoNome());
    this.salvando.set(true);
    this.listaAberta.set(false);
  }

  protected async salvar(comoNova: boolean): Promise<void> {
    const corpo = { tipo: this.tipo(), nome: this.nome().trim(), entrada: this.entrada() };
    const atual = comoNova ? null : this.aberta();
    try {
      const s = await firstValueFrom(atual
        ? this.http.put<SimulacaoSalva>(`${this.base}/${atual.id}`, corpo)
        : this.http.post<SimulacaoSalva>(this.base, corpo));
      this.aberta.set(s);
      this.salvando.set(false);
      this.erro.set(null);
      await this.carregar();
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected abrirSimulacao(s: SimulacaoSalva): void {
    this.aberta.set(s);
    this.listaAberta.set(false);
    this.abrir.emit(s.entrada);
  }

  protected async apagar(s: SimulacaoSalva): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${this.base}/${s.id}`));
      if (this.aberta()?.id === s.id) this.aberta.set(null);
      this.confirmando.set(null);
      await this.carregar();
    } catch (e) { this.erro.set(mensagemDeErro(e)); }
  }

  protected quando(iso: string): string { return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' }); }
}
