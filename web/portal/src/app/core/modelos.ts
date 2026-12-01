// Tipos espelhando os DTOs da API (/api/v1). Enums trafegam como texto.

export type Perfil = 'Operador' | 'Coordenador' | 'RH' | 'Admin';
export type TipoVinculo = 'CLT' | 'PJ' | 'Cooperado' | 'Estagio';
export type TipoDocumento = 'Cnpj' | 'Cpf' | 'Caepf' | 'Cno';
export type RegimeTributario = 'SimplesNacional' | 'LucroPresumido' | 'LucroReal';

export interface EmpresaResumo { id: string; nome: string; }

export interface Sessao {
  accessToken: string;
  accessExpiraEm: string;
  refreshToken: string | null;
  refreshExpiraEm: string;
  tenantId: string;
  empresas: EmpresaResumo[];
}

export interface Eu {
  usuarioId: string;
  nome: string;
  email: string;
  colaboradorId: string | null;
  empresaAtiva: EmpresaResumo;
  temaEmpresa: { primaria: string | null; destaque: string | null };
  temaPreferido: string | null;
  perfis: Perfil[];
  permissoes: string[];
  empresas: EmpresaResumo[];
}

export interface Empresa {
  id: string; razaoSocial: string; nomeFantasia: string | null; cnpj: string; fusoHorario: string;
  regimeTributario: RegimeTributario; exigeHomologacaoIndividual: boolean;
  temaPrimaria: string | null; temaDestaque: string | null;
}

export interface Estabelecimento {
  id: string; nome: string; tipoDocumento: TipoDocumento; documento: string; endereco: string | null;
  latitude: number | null; longitude: number | null; raioMetros: number; ativo: boolean;
}

export interface Equipe {
  id: string; nome: string; equipePaiId: string | null; gestorColaboradorId: string | null;
  gestorNome: string | null; membros: number; ativo: boolean;
}

export interface Colaborador {
  id: string; nome: string; cpf: string; matricula: string | null; cargo: string | null;
  estabelecimentoId: string; estabelecimento: string; equipeId: string | null; equipe: string | null;
  tipoVinculo: TipoVinculo; dataAdmissao: string; dataDesligamento: string | null;
  usuarioId: string | null; ativo: boolean;
}

export interface UsuarioEmpresa {
  id: string; nome: string; email: string; perfis: Perfil[]; colaboradorId: string | null;
  ativo: boolean; ultimoLoginEm: string | null;
}

/** Corpo de erro da API (RFC 9457) com o código estável do FSK Jornada. */
export interface Problema { title?: string; status?: number; codigo?: string; }

export const Permissao = {
  PontoRegistrar: 'ponto.registrar',
  EspelhoProprio: 'espelho.proprio',
  EspelhoEquipe: 'espelho.equipe',
  AjusteAprovar: 'ajuste.aprovar',
  CadastrosLer: 'cadastros.ler',
  CadastrosGerenciar: 'cadastros.gerenciar',
  UsuariosGerenciar: 'usuarios.gerenciar',
  EmpresaConfigurar: 'empresa.configurar',
  Calculadoras: 'calculadoras',
} as const;
