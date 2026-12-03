import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type SistemaFolha = 'Generico' | 'Dominio';
export type EventoFolha = 'HoraExtra50' | 'HoraExtra100' | 'AdicionalNoturno' | 'FaltasDias' | 'FaltasHoras' | 'Atrasos' | 'DsrPerdidos' | 'BancoPagar' | 'BancoDescontar';

export const EVENTOS_FOLHA: { evento: EventoFolha; nome: string }[] = [
  { evento: 'HoraExtra50', nome: 'Horas extras 50%' }, { evento: 'HoraExtra100', nome: 'Horas extras 100%' },
  { evento: 'AdicionalNoturno', nome: 'Adicional noturno' }, { evento: 'FaltasDias', nome: 'Faltas (dias)' },
  { evento: 'FaltasHoras', nome: 'Faltas (horas)' }, { evento: 'Atrasos', nome: 'Atrasos' }, { evento: 'DsrPerdidos', nome: 'DSR perdido (dias)' },
  { evento: 'BancoPagar', nome: 'Banco: pagar' }, { evento: 'BancoDescontar', nome: 'Banco: descontar' },
];

export interface ConfiguracaoContabilidade {
  configurada?: boolean; escritorio: string; emails: string[]; sistema: SistemaFolha; formatoHoras: 'HorasMinutos' | 'Decimal';
  codigoEmpresa: string | null; rubricas: Partial<Record<EventoFolha, string>>; enviarAoFechar: boolean; validadeLinkDias: number; incluirAtestados: boolean;
}
export interface ArquivoPacote { nome: string; tamanho: number; descricao: string; }
export interface Envio {
  id: string; competencia: string; numeroFechamento: number; status: 'Gerando' | 'Enviado' | 'Falhou' | 'Revogado'; automatico: boolean;
  escritorio: string; destinatarios: string[]; criadoEm: string; enviadoEm: string | null; expiraEm: string; expirado: boolean; tamanho: number;
  arquivos: ArquivoPacote[]; downloads: number; ultimoDownloadEm: string | null; confirmadoEm: string | null; confirmadoPor: string | null;
  erro: string | null; link: string | null; emailEnviado: boolean;
}
export interface PacotePublico {
  empresa: string; escritorio: string; competencia: string; numeroFechamento: number; geradoEm: string; expiraEm: string; tamanho: number;
  hash: string | null; arquivos: ArquivoPacote[]; confirmadoEm: string | null; confirmadoPor: string | null;
}

@Injectable({ providedIn: 'root' })
export class ContabilidadeService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/contabilidade';

  configuracao(): Promise<ConfiguracaoContabilidade> { return firstValueFrom(this.http.get<ConfiguracaoContabilidade>(`${this.base}/configuracao`)); }
  salvar(c: ConfiguracaoContabilidade): Promise<ConfiguracaoContabilidade> { return firstValueFrom(this.http.put<ConfiguracaoContabilidade>(`${this.base}/configuracao`, c)); }
  envios(): Promise<Envio[]> { return firstValueFrom(this.http.get<Envio[]>(`${this.base}/envios`)); }
  enviar(competencia: string): Promise<Envio> { return firstValueFrom(this.http.post<Envio>(`${this.base}/envios`, { competencia })); }
  reenviar(id: string): Promise<Envio> { return firstValueFrom(this.http.post<Envio>(`${this.base}/envios/${id}/reenviar`, {})); }
  revogar(id: string): Promise<Envio> { return firstValueFrom(this.http.post<Envio>(`${this.base}/envios/${id}/revogar`, {})); }
  downloads(id: string): Promise<{ em: string; ip: string | null; userAgent: string | null }[]> {
    return firstValueFrom(this.http.get<{ em: string; ip: string | null; userAgent: string | null }[]>(`${this.base}/envios/${id}/downloads`));
  }

  publico(token: string): Promise<PacotePublico> { return firstValueFrom(this.http.get<PacotePublico>('/api/v1/pacotes', { params: { token } })); }
  confirmar(token: string, nome: string): Promise<PacotePublico> {
    return firstValueFrom(this.http.post<PacotePublico>('/api/v1/pacotes/confirmar', { token, nome }));
  }
}

export function tamanho(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1).replace('.', ',')} MB`;
}
