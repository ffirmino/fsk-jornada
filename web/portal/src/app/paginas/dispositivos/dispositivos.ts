import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Dispositivo } from '../../core/modelos';
import { Icone } from '../../layout/icone';

@Component({
  selector: 'fj-dispositivos',
  imports: [Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="cabecalho-pagina"><h2>Resultado <span>({{ lista()?.length ?? 0 }})</span></h2></div>
    <p style="color: var(--fj-texto-suave); margin: -8px 0 18px; max-width: 75ch">
      Cada navegador, extensão ou celular em que você registra ponto aparece aqui. Revogue o que não reconhecer ou não usar mais:
      ele para de marcar na hora.</p>
    @if (erro()) { <div class="erro">{{ erro() }}</div> }
    @if (lista(); as itens) {
      <div class="lista">
        @for (d of itens; track d.id) {
          <div class="item" [class.inativo]="!d.ativo" style="grid-template-columns: 44px 1.5fr 1fr 1fr auto; cursor: default">
            <div class="avatar"><fj-icone [nome]="d.tipo === 'Extensao' ? 'dedo' : d.tipo === 'Android' ? 'local' : 'relogio'" [tamanho]="18" /></div>
            <div><div class="principal">{{ d.nome }}</div><div class="secundario">{{ d.tipo === 'Extensao' ? 'Extensão do Chrome' : d.tipo === 'Android' ? 'App Android' : 'Portal' }}</div></div>
            <div><div class="rotulo">Autorizado em</div>{{ dataHora(d.criadoEm) }}</div>
            <div><div class="rotulo">Último uso</div>{{ d.ultimoUsoEm ? dataHora(d.ultimoUsoEm) : '—' }}</div>
            <div>
              @if (d.ativo) { <button class="botao perigo pequeno" type="button" (click)="revogar(d)">Revogar</button> }
              @else { <span class="chip off">revogado</span> }
            </div>
          </div>
        } @empty {
          <div class="vazio">Nenhum dispositivo ainda. Ele aparece aqui na primeira marcação.</div>
        }
      </div>
    } @else { <div class="carregando">Carregando…</div> }
  `,
})
export class Dispositivos {
  private readonly http = inject(HttpClient);
  protected readonly lista = signal<Dispositivo[] | null>(null);
  protected readonly erro = signal<string | null>(null);

  constructor() { void this.carregar(); }

  protected async carregar(): Promise<void> {
    this.lista.set(await firstValueFrom(this.http.get<Dispositivo[]>('/api/v1/dispositivos')));
  }

  protected async revogar(d: Dispositivo): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`/api/v1/dispositivos/${d.id}`));
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    }
  }

  protected dataHora(iso: string): string {
    return new Date(iso).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
  }
}
