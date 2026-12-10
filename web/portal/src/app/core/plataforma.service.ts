import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

export type PlanoAssinatura = 'Ponto' | 'Gestao' | 'Consultoria';
export type SituacaoAssinatura = 'Teste' | 'Ativa' | 'Suspensa' | 'Cancelada';

export interface EmpresaPlataforma {
  id: string; razaoSocial: string; nomeFantasia: string | null; cnpj: string; ativa: boolean; criadaEm: string;
  situacao: SituacaoAssinatura | null; plano: PlanoAssinatura | null; testeInicio: string | null; testeFim: string | null;
  diasRestantes: number; testeVencido: boolean; bloqueada: boolean; motivo: string | null;
  precoColaborador: number | null; valorMinimo: number | null; valorMensal: number;
  colaboradoresAtivos: number; usuarios: number; ultimoAcesso: string | null;
}
export interface PrecoPlano { plano: PlanoAssinatura; nome: string; precoColaborador: number; valorMinimo: number; }
export interface PainelPlataforma {
  empresas: EmpresaPlataforma[]; emTeste: number; testeVencendo: number; ativas: number; suspensas: number; canceladas: number;
  colaboradoresAtivos: number; receitaMensal: number; tabela: PrecoPlano[];
}
export interface NovaEmpresa {
  razaoSocial: string; cnpj: string; nomeFantasia: string | null; nomeAdmin: string; emailAdmin: string; plano: PlanoAssinatura; diasTeste: number | null;
}
export interface EventoAssinatura { em: string; tipo: string; descricao: string; por: string | null; }
export interface MinhaAssinatura {
  controlada: boolean; situacao: SituacaoAssinatura | null; plano: PlanoAssinatura | null; nomePlano: string | null;
  testeFim: string | null; diasRestantes: number; bloqueada: boolean; motivo: string | null;
}

@Injectable({ providedIn: 'root' })
export class PlataformaService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/plataforma/empresas';

  painel(): Promise<PainelPlataforma> { return firstValueFrom(this.http.get<PainelPlataforma>(this.base)); }
  criar(e: NovaEmpresa): Promise<{ empresa: EmpresaPlataforma; linkConvite: string | null; emailEnviado: boolean }> {
    return firstValueFrom(this.http.post<{ empresa: EmpresaPlataforma; linkConvite: string | null; emailEnviado: boolean }>(this.base, e));
  }
  historico(id: string): Promise<EventoAssinatura[]> { return firstValueFrom(this.http.get<EventoAssinatura[]>(`${this.base}/${id}/historico`)); }
  acao(id: string, acao: 'teste' | 'estender' | 'ativar' | 'suspender' | 'reativar' | 'cancelar', corpo: object = {}): Promise<EmpresaPlataforma> {
    return firstValueFrom(this.http.post<EmpresaPlataforma>(`${this.base}/${id}/${acao}`, corpo));
  }
  minha(): Promise<MinhaAssinatura> { return firstValueFrom(this.http.get<MinhaAssinatura>('/api/v1/assinatura')); }
}
