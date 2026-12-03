import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type SituacaoConciliacao = 'Livre' | 'Conciliado' | 'FaltaLancar' | 'AcimaDoTrabalhado';

export interface Cliente { id: string; nome: string; documento: string | null; ativo: boolean; projetos: number; }
export interface Projeto { id: string; clienteId: string; cliente: string; nome: string; codigo: string | null; faturavel: boolean; ativo: boolean; }
export interface Lancamento {
  id: string; data: string; projetoId: string; projeto: string; codigo: string | null; cliente: string; minutos: number; narrativa: string;
  faturavel: boolean; lancadoEm: string; alteradoEm: string | null; podeEditar: boolean;
}
export interface DiaTimesheet {
  data: string; tipo: string; feriado: string | null; trabalhado: number; lancado: number; situacao: SituacaoConciliacao; lancamentos: Lancamento[];
}
export interface HorasProjeto { projetoId: string; projeto: string; codigo: string | null; cliente: string; minutos: number; minutosFaturaveis: number; }
export interface TimesheetMes {
  competencia: string; de: string; ate: string; colaboradorId: string; colaborador: string; proprio: boolean; periodoFechado: boolean;
  trabalhado: number; lancado: number; faturavel: number; diasFaltaLancar: number; diasAcima: number; conciliado: boolean;
  dias: DiaTimesheet[]; porProjeto: HorasProjeto[];
}
export interface RelatorioHoras {
  competencia: string; de: string; ate: string; trabalhado: number; lancado: number; faturavel: number;
  projetos: { projetoId: string; projeto: string; codigo: string | null; cliente: string; minutos: number; minutosFaturaveis: number;
              pessoas: { colaborador: string; minutos: number }[] }[];
  pessoas: { colaboradorId: string; colaborador: string; equipe: string | null; trabalhado: number; lancado: number; diasFaltaLancar: number; diasAcima: number }[];
}
export interface SalvarLancamento { projetoId: string; data: string; minutos: number; narrativa: string; faturavel: boolean | null; }

@Injectable({ providedIn: 'root' })
export class TimesheetService {
  private readonly http = inject(HttpClient);

  mes(competencia: string, colaboradorId?: string | null): Promise<TimesheetMes> {
    const params: Record<string, string> = { competencia };
    if (colaboradorId) params['colaboradorId'] = colaboradorId;
    return firstValueFrom(this.http.get<TimesheetMes>('/api/v1/timesheet', { params }));
  }
  lancar(l: SalvarLancamento): Promise<Lancamento> { return firstValueFrom(this.http.post<Lancamento>('/api/v1/timesheet/lancamentos', l)); }
  alterar(id: string, l: SalvarLancamento): Promise<Lancamento> { return firstValueFrom(this.http.put<Lancamento>(`/api/v1/timesheet/lancamentos/${id}`, l)); }
  excluir(id: string): Promise<unknown> { return firstValueFrom(this.http.delete(`/api/v1/timesheet/lancamentos/${id}`)); }
  copiarDia(de: string, para: string): Promise<Lancamento[]> {
    return firstValueFrom(this.http.post<Lancamento[]>('/api/v1/timesheet/copiar-dia', { de, para }));
  }

  projetos(ativos = true): Promise<Projeto[]> { return firstValueFrom(this.http.get<Projeto[]>('/api/v1/projetos', { params: { ativos } })); }
  salvarProjeto(id: string | null, p: Omit<Projeto, 'id' | 'cliente'>): Promise<Projeto> {
    return firstValueFrom(id ? this.http.put<Projeto>(`/api/v1/projetos/${id}`, p) : this.http.post<Projeto>('/api/v1/projetos', p));
  }
  clientes(): Promise<Cliente[]> { return firstValueFrom(this.http.get<Cliente[]>('/api/v1/clientes')); }
  salvarCliente(id: string | null, c: { nome: string; documento: string | null; ativo: boolean }): Promise<Cliente> {
    return firstValueFrom(id ? this.http.put<Cliente>(`/api/v1/clientes/${id}`, c) : this.http.post<Cliente>('/api/v1/clientes', c));
  }

  relatorio(competencia: string, clienteId?: string | null): Promise<RelatorioHoras> {
    const params: Record<string, string> = { competencia };
    if (clienteId) params['clienteId'] = clienteId;
    return firstValueFrom(this.http.get<RelatorioHoras>('/api/v1/timesheet/relatorio', { params }));
  }
  async baixarCsv(competencia: string, clienteId?: string | null): Promise<void> {
    const params: Record<string, string> = { competencia };
    if (clienteId) params['clienteId'] = clienteId;
    const blob = await firstValueFrom(this.http.get('/api/v1/timesheet/relatorio.csv', { params, responseType: 'blob' }));
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `timesheet-${competencia}.csv`;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
  }
}

/** "7:30" ou "7h30" ou "7,5" → minutos. */
export function lerHoras(texto: string): number | null {
  const t = texto.trim().toLowerCase().replace('h', ':');
  const hm = /^(\d{1,2}):(\d{1,2})?$/.exec(t);
  if (hm) return +hm[1] * 60 + (hm[2] ? +hm[2] : 0);
  const dec = /^(\d{1,2})(?:[.,](\d+))?$/.exec(t);
  if (dec) return Math.round(parseFloat(`${dec[1]}.${dec[2] ?? 0}`) * 60);
  return null;
}
