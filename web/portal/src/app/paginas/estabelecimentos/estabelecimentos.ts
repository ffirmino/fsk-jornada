import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { mensagemDeErro } from '../../core/erro';
import { Estabelecimento, Permissao, TipoDocumento } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const API = '/api/v1/estabelecimentos';

@Component({
  selector: 'fj-estabelecimentos',
  imports: [ReactiveFormsModule, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './estabelecimentos.html',
})
export class Estabelecimentos {
  private readonly http = inject(HttpClient);
  protected readonly podeEditar = inject(SessaoService).pode(Permissao.CadastrosGerenciar);

  protected readonly lista = signal<Estabelecimento[] | null>(null);
  protected readonly editando = signal<Estabelecimento | 'novo' | null>(null);
  protected readonly salvando = signal(false);
  protected readonly erro = signal<string | null>(null);
  protected readonly tipos: TipoDocumento[] = ['Cnpj', 'Cpf', 'Caepf', 'Cno'];

  protected readonly form = inject(FormBuilder).group({
    nome: ['', Validators.required],
    tipoDocumento: ['Cnpj' as TipoDocumento],
    documento: ['', Validators.required],
    endereco: [''],
    latitude: [null as number | null],
    longitude: [null as number | null],
    raioMetros: [200 as number | null],
  });

  constructor() { void this.carregar(); }

  protected async carregar(): Promise<void> {
    this.lista.set(await firstValueFrom(this.http.get<Estabelecimento[]>(API)));
  }

  protected abrir(e: Estabelecimento | 'novo'): void {
    if (!this.podeEditar) return;
    this.erro.set(null);
    this.editando.set(e);
    if (e === 'novo') {
      this.form.reset({ tipoDocumento: 'Cnpj', raioMetros: 200 });
      this.form.controls.documento.enable();
      this.form.controls.tipoDocumento.enable();
    } else {
      this.form.reset({ ...e, endereco: e.endereco ?? '' });
      this.form.controls.documento.disable();
      this.form.controls.tipoDocumento.disable();
    }
  }

  /** Usa a localização do navegador para preencher o centro da cerca. */
  protected usarMinhaLocalizacao(): void {
    navigator.geolocation?.getCurrentPosition(
      p => this.form.patchValue({ latitude: +p.coords.latitude.toFixed(6), longitude: +p.coords.longitude.toFixed(6) }),
      () => this.erro.set('Não foi possível obter a localização deste navegador.'));
  }

  protected async salvar(): Promise<void> {
    if (this.form.invalid) { this.form.markAllAsTouched(); return; }
    const atual = this.editando();
    const v = this.form.getRawValue();
    const corpo = { ...v, endereco: v.endereco || null };
    this.salvando.set(true);
    this.erro.set(null);
    try {
      await firstValueFrom(atual === 'novo' || !atual ? this.http.post(API, corpo) : this.http.put(`${API}/${atual.id}`, corpo));
      this.editando.set(null);
      await this.carregar();
    } catch (e) {
      this.erro.set(mensagemDeErro(e));
    } finally {
      this.salvando.set(false);
    }
  }

  protected documentoFormatado(e: Estabelecimento): string {
    return e.tipoDocumento === 'Cnpj'
      ? e.documento.replace(/(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})/, '$1.$2.$3/$4-$5')
      : e.documento;
  }
}
