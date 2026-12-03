import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export interface LinhaFolha {
  colaboradorId: string; colaborador: string; cpf: string; matricula: string | null; cargo: string | null; equipe: string | null; vinculo: string;
  trabalhado: number; previsto: number; horaExtra50: number; horaExtra100: number; noturno: number; faltasDias: number; faltasHoras: number;
  atrasos: number; dsrPerdidos: number; abonos: number; bancoCreditoMes: number; bancoPagar: number; bancoDescontar: number; bancoSaldo: number;
  aceite: string | null;
}
export interface Folha { competencia: string; de: string; ate: string; status: string; fechadoEm: string | null; bancoAtivo: boolean; linhas: LinhaFolha[]; totais: LinhaFolha; }
export interface Ocorrencias {
  competencia: string; resumo: { codigo: string; descricao: string; quantidade: number }[];
  itens: { data: string; colaboradorId: string; colaborador: string; equipe: string | null; codigo: string; descricao: string; inconsistencia: boolean }[];
}
export interface ConfiguracaoBanco { ativo: boolean; prazoMeses: number; }
export interface PainelBanco {
  ativo: boolean; prazoMeses: number; competenciaAberta: string; saldoTotal: number; aVencer30Dias: number;
  pessoas: { colaboradorId: string; colaborador: string; equipe: string | null; saldo: number; previaMesAberto: number; aVencer30Dias: number;
             proximoVencimento: string | null; pagoNoMes: number }[];
}
export interface MovimentoBanco {
  id: string; tipo: 'Apuracao' | 'Pagamento' | 'Desconto' | 'Ajuste' | 'Vencimento'; data: string; minutos: number; saldoApos: number; descricao: string;
  competenciaFolha: string | null; vencimento: string | null; lancadoPor: string | null; lancadoEm: string;
}
export interface ExtratoBanco {
  colaboradorId: string; colaborador: string; participa: boolean; saldo: number; previaMesAberto: number; competenciaAberta: string | null;
  aVencer30Dias: number; creditos: { movimentoId: string; origem: string; data: string; vencimento: string | null; restante: number }[];
  movimentos: MovimentoBanco[];
}

@Injectable({ providedIn: 'root' })
export class RelatoriosService {
  private readonly http = inject(HttpClient);

  folha(competencia: string): Promise<Folha> { return firstValueFrom(this.http.get<Folha>('/api/v1/relatorios/folha', { params: { competencia } })); }
  ocorrencias(competencia: string): Promise<Ocorrencias> {
    return firstValueFrom(this.http.get<Ocorrencias>('/api/v1/relatorios/ocorrencias', { params: { competencia } }));
  }
  async csv(caminho: string, competencia: string, nome: string): Promise<void> {
    const blob = await firstValueFrom(this.http.get(caminho, { params: { competencia }, responseType: 'blob' }));
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = nome;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
  }

  configBanco(): Promise<ConfiguracaoBanco> { return firstValueFrom(this.http.get<ConfiguracaoBanco>('/api/v1/banco-horas/configuracao')); }
  configurarBanco(c: ConfiguracaoBanco): Promise<ConfiguracaoBanco> { return firstValueFrom(this.http.put<ConfiguracaoBanco>('/api/v1/banco-horas/configuracao', c)); }
  painelBanco(): Promise<PainelBanco> { return firstValueFrom(this.http.get<PainelBanco>('/api/v1/banco-horas/painel')); }
  extrato(colaboradorId?: string | null): Promise<ExtratoBanco> {
    return firstValueFrom(this.http.get<ExtratoBanco>('/api/v1/banco-horas', { params: colaboradorId ? { colaboradorId } : {} }));
  }
  lancarBanco(l: { colaboradorId: string; tipo: string; minutos: number; competenciaFolha: string | null; motivo: string }): Promise<ExtratoBanco> {
    return firstValueFrom(this.http.post<ExtratoBanco>('/api/v1/banco-horas/lancamentos', l));
  }
}
