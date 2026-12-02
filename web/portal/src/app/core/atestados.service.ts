import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type TipoAtestado = 'Afastamento' | 'Comparecimento';
export type StatusAtestado = 'Pendente' | 'Aceito' | 'Recusado' | 'Cancelado';
export type ResultadoIa = 'NaoAvaliado' | 'Avaliando' | 'Consistente' | 'Divergente' | 'Ilegivel' | 'Indisponivel';
export type CaixaAtestados = 'Meus' | 'Pendentes' | 'Todos';
export type SituacaoAceite = 'Aceito' | 'Contestado';

export interface AlertaAtestado { codigo: string; mensagem: string; grave: boolean; }
export interface LidoAtestado {
  legivel: boolean; pareceAtestado: boolean; pacienteNome: string | null; dataEmissao: string | null; inicio: string | null; fim: string | null;
  dias: number | null; horaInicio: string | null; horaFim: string | null; medicoNome: string | null; crm: string | null; crmUf: string | null;
  temAssinatura: boolean | null; temCarimbo: boolean | null; sinaisDeAdulteracao: string[]; observacoes: string | null;
}
export interface AnaliseIa { lido: LidoAtestado | null; alertas: AlertaAtestado[]; resumo: string; erro: string | null; }

export interface Atestado {
  id: string; colaboradorId: string; colaborador: string; tipo: TipoAtestado; inicio: string; fim: string; dias: number;
  horaInicio: string | null; horaFim: string | null; medicoNome: string | null; crm: string | null; observacao: string | null;
  arquivo: { nome: string; tipo: string; tamanho: number }; status: StatusAtestado; enviadoPor: string; enviadoEm: string;
  decididoPor: string | null; decididoEm: string | null; motivoDecisao: string | null;
  resultadoIa: ResultadoIa; analise: AnaliseIa | null; modeloIa: string | null; avaliadoEm: string | null;
  podeCancelar: boolean; podeDecidir: boolean;
}

export interface ConfiguracaoAtestados { validarComIa: boolean; iaDisponivel: boolean; modelo: string | null; }

export interface NovoAtestado {
  tipo: TipoAtestado; inicio: string; fim: string; horaInicio?: string | null; horaFim?: string | null;
  medicoNome?: string | null; crm?: string | null; observacao?: string | null; colaboradorId?: string | null;
}

export interface Aceite {
  periodoId: string; competencia: string; inicio: string; fim: string; numeroFechamento: number; fechadoEm: string | null;
  hashEspelho: string; situacao: SituacaoAceite | null; motivo: string | null; respondidoEm: string | null; origem: string | null; podeResponder: boolean;
}
export interface AceiteColaborador {
  colaboradorId: string; colaborador: string; equipe: string | null; situacao: SituacaoAceite | null; motivo: string | null;
  respondidoEm: string | null; origem: string | null;
}
export interface AceitesPeriodo {
  competencia: string; numeroFechamento: number; total: number; aceitos: number; contestados: number; pendentes: number; itens: AceiteColaborador[];
}

/** Atestados (envio, fila do RH, leitura por IA) e aceite do espelho fechado. */
@Injectable({ providedIn: 'root' })
export class AtestadosService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/atestados';

  listar(caixa: CaixaAtestados): Promise<Atestado[]> {
    return firstValueFrom(this.http.get<Atestado[]>(this.base, { params: { caixa } }));
  }

  enviar(a: NovoAtestado, arquivo: File): Promise<Atestado> {
    const form = new FormData();
    for (const [k, v] of Object.entries(a)) if (v !== null && v !== undefined && v !== '') form.append(k, String(v));
    form.append('arquivo', arquivo, arquivo.name);
    return firstValueFrom(this.http.post<Atestado>(this.base, form));
  }

  obter(id: string): Promise<Atestado> { return firstValueFrom(this.http.get<Atestado>(`${this.base}/${id}`)); }
  cancelar(id: string): Promise<Atestado> { return firstValueFrom(this.http.post<Atestado>(`${this.base}/${id}/cancelar`, {})); }
  aceitar(id: string, comentario?: string): Promise<Atestado> { return firstValueFrom(this.http.post<Atestado>(`${this.base}/${id}/aceitar`, { comentario })); }
  recusar(id: string, comentario: string): Promise<Atestado> { return firstValueFrom(this.http.post<Atestado>(`${this.base}/${id}/recusar`, { comentario })); }
  reavaliar(id: string): Promise<Atestado> { return firstValueFrom(this.http.post<Atestado>(`${this.base}/${id}/reavaliar`, {})); }

  configuracao(): Promise<ConfiguracaoAtestados> { return firstValueFrom(this.http.get<ConfiguracaoAtestados>(`${this.base}/configuracao`)); }
  configurar(validarComIa: boolean): Promise<ConfiguracaoAtestados> {
    return firstValueFrom(this.http.put<ConfiguracaoAtestados>(`${this.base}/configuracao`, { validarComIa }));
  }

  /** Baixa com o token e abre numa aba. */
  async abrirArquivo(id: string): Promise<void> {
    const blob = await firstValueFrom(this.http.get(`${this.base}/${id}/arquivo`, { responseType: 'blob' }));
    const url = URL.createObjectURL(blob);
    window.open(url, '_blank', 'noopener');
    setTimeout(() => URL.revokeObjectURL(url), 60_000);
  }

  // ---------- Aceite do espelho ----------

  aceitesPendentes(): Promise<Aceite[]> { return firstValueFrom(this.http.get<Aceite[]>('/api/v1/aceites/pendentes')); }
  meuAceite(competencia: string): Promise<Aceite | null> {
    return firstValueFrom(this.http.get<Aceite | null>(`/api/v1/aceites/${competencia}`));
  }
  responderAceite(competencia: string, situacao: SituacaoAceite, motivo?: string | null): Promise<Aceite> {
    return firstValueFrom(this.http.post<Aceite>(`/api/v1/aceites/${competencia}`, { situacao, motivo, origem: 'Portal' }));
  }
  aceitesDoPeriodo(competencia: string): Promise<AceitesPeriodo> {
    return firstValueFrom(this.http.get<AceitesPeriodo>(`/api/v1/periodos/${competencia}/aceites`));
  }
}

export const ROTULO_ATESTADO: Record<StatusAtestado, string> = { Pendente: 'Com o RH', Aceito: 'Aceito', Recusado: 'Recusado', Cancelado: 'Cancelado' };
export const CLASSE_ATESTADO: Record<StatusAtestado, string> = { Pendente: 'destaque', Aceito: 'ok', Recusado: 'off', Cancelado: '' };
export const ROTULO_IA: Record<ResultadoIa, string> = {
  NaoAvaliado: 'Sem leitura da IA', Avaliando: 'IA lendo…', Consistente: 'IA: confere', Divergente: 'IA: pontos a conferir',
  Ilegivel: 'IA: ilegível', Indisponivel: 'IA indisponível',
};
