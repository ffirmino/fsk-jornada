import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Ajuste, AjusteDetalhe, CaixaAjustes, MotivoAjuste, ResultadoLote, StatusAjuste, TipoAjuste } from './modelos';

export interface NovoAjuste {
  data: string; tipo: TipoAjuste; motivoId: string; justificativa: string; colaboradorId?: string | null;
  marcacaoId?: string | null; dataHora?: string | null; abonoInicio?: string | null; abonoFim?: string | null;
}

/** Ajustes de ponto: pedido, caixas por perfil, decisões e anexo. */
@Injectable({ providedIn: 'root' })
export class AjustesService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/ajustes';

  listar(caixa: CaixaAjustes, filtros: { status?: StatusAjuste; competencia?: string } = {}): Promise<Ajuste[]> {
    const params: Record<string, string> = { caixa };
    if (filtros.status) params['status'] = filtros.status;
    if (filtros.competencia) params['competencia'] = filtros.competencia;
    return firstValueFrom(this.http.get<Ajuste[]>(this.base, { params }));
  }

  obter(id: string): Promise<AjusteDetalhe> { return firstValueFrom(this.http.get<AjusteDetalhe>(`${this.base}/${id}`)); }
  solicitar(a: NovoAjuste): Promise<Ajuste> { return firstValueFrom(this.http.post<Ajuste>(this.base, a)); }
  cancelar(id: string): Promise<Ajuste> { return firstValueFrom(this.http.post<Ajuste>(`${this.base}/${id}/cancelar`, {})); }
  aprovar(id: string, comentario?: string): Promise<Ajuste> { return firstValueFrom(this.http.post<Ajuste>(`${this.base}/${id}/aprovar`, { comentario })); }
  rejeitar(id: string, comentario: string): Promise<Ajuste> { return firstValueFrom(this.http.post<Ajuste>(`${this.base}/${id}/rejeitar`, { comentario })); }
  homologar(id: string): Promise<Ajuste> { return firstValueFrom(this.http.post<Ajuste>(`${this.base}/${id}/homologar`, {})); }

  lote(acao: 'aprovar' | 'homologar', ids: string[]): Promise<ResultadoLote[]> {
    return firstValueFrom(this.http.post<ResultadoLote[]>(`${this.base}/lote/${acao}`, { ids }));
  }

  anexar(id: string, arquivo: File): Promise<Ajuste> {
    const form = new FormData();
    form.append('arquivo', arquivo, arquivo.name);
    return firstValueFrom(this.http.post<Ajuste>(`${this.base}/${id}/anexo`, form));
  }

  /** Baixa com o token (o link direto não levaria o Authorization) e abre numa aba. */
  async abrirAnexo(id: string): Promise<void> {
    const blob = await firstValueFrom(this.http.get(`${this.base}/${id}/anexo`, { responseType: 'blob' }));
    const url = URL.createObjectURL(blob);
    window.open(url, '_blank', 'noopener');
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  }

  motivos(inativos = false): Promise<MotivoAjuste[]> {
    return firstValueFrom(this.http.get<MotivoAjuste[]>('/api/v1/motivos-ajuste', { params: { inativos } }));
  }
  salvarMotivo(m: Omit<MotivoAjuste, 'id' | 'ativo'>, id?: string): Promise<MotivoAjuste> {
    return firstValueFrom(id ? this.http.put<MotivoAjuste>(`/api/v1/motivos-ajuste/${id}`, m) : this.http.post<MotivoAjuste>('/api/v1/motivos-ajuste', m));
  }
  ativarMotivo(id: string, ativo: boolean): Promise<MotivoAjuste> {
    return firstValueFrom(this.http.put<MotivoAjuste>(`/api/v1/motivos-ajuste/${id}/ativo`, { ativo }));
  }
}

export const ROTULO_STATUS: Record<StatusAjuste, string> = {
  PendenteGestor: 'Com o gestor', Aprovado: 'Aguardando homologação', Homologado: 'Homologado', Rejeitado: 'Rejeitado', Cancelado: 'Cancelado',
};

export const CLASSE_STATUS: Record<StatusAjuste, string> = {
  PendenteGestor: 'destaque', Aprovado: 'destaque', Homologado: 'ok', Rejeitado: 'off', Cancelado: '',
};
