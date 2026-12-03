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
  usuarioId: string | null; ativo: boolean; jornadaId: string | null; jornada: string | null;
}

export type DiaSemana = 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday' | 'Sunday';
export type ModoHoraExtra = 'AposHorario' | 'ExcedenteCarga';
export type Abrangencia = 'Nacional' | 'Estadual' | 'Municipal' | 'Empresa';

export interface JornadaDia {
  diaSemana: DiaSemana; entrada: string | null; saidaAlmoco: string | null; retornoAlmoco: string | null;
  saida: string | null; dsr: boolean; minutosPrevistos?: number;
}

export interface ParametrosJornada {
  toleranciaMarcacaoMin: number; toleranciaDiariaMin: number; modoHoraExtra: ModoHoraExtra; horaExtraApos: string | null;
  percHeUtil: number; percHeDomingoFeriado: number; noturnoInicio: string | null; noturnoFim: string | null;
  percNoturno: number; usaBancoHoras: boolean;
}

export interface Jornada {
  id: string; nome: string; dias: JornadaDia[]; cargaSemanalMin: number; parametros: ParametrosJornada;
  colaboradores: number; ativo: boolean;
}

export interface Feriado {
  id: string | null; data: string; descricao: string; abrangencia: Abrangencia; recorrente: boolean;
  estabelecimentoId: string | null; estabelecimento: string | null;
}

export interface ConvitePendente { id: string; nome: string; email: string; perfis: Perfil[]; expiraEm: string; expirado: boolean; }
export interface ResultadoConvite { tipo: 'Convite' | 'AcessoLiberado'; conviteId: string | null; link: string | null; emailEnviado: boolean; }
export interface ConvitePublico { nome: string; email: string; empresa: string; expiraEm: string; }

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
  EspelhoTodos: 'espelho.todos',
  AjusteSolicitar: 'ajuste.solicitar',
  AjusteAprovar: 'ajuste.aprovar',
  AjusteHomologar: 'ajuste.homologar',
  PeriodoFechar: 'periodo.fechar',
  CadastrosLer: 'cadastros.ler',
  CadastrosGerenciar: 'cadastros.gerenciar',
  UsuariosGerenciar: 'usuarios.gerenciar',
  EmpresaConfigurar: 'empresa.configurar',
  Calculadoras: 'calculadoras',
  TimesheetLancar: 'timesheet.lancar',
  ProjetosGerenciar: 'projetos.gerenciar',
  SistemaAdministrar: 'sistema.administrar',
} as const;

export type Origem = 'Extensao' | 'Android' | 'Portal';

export interface Comprovante {
  id: string; nsr: number; dataHora: string; fuso: string; tipo: string; hash: string; origem: Origem;
  foraCerca: boolean | null; distanciaM: number | null; estabelecimento: string | null; empresa: string; colaborador: string;
}

export interface MarcacaoDoDia { id: string; nsr: number; hora: string; tipo: string; origem: Origem; foraCerca: boolean | null; distanciaM: number | null; offline: boolean; gpsSimulado: boolean | null; selfie?: boolean; }

export interface MarcacoesDeHoje {
  data: string; jornada: string | null; horarioPrevisto: string | null; minutosPrevistos: number;
  marcacoes: MarcacaoDoDia[]; proximoTipo: string; temColaborador: boolean;
}

export interface Dispositivo { id: string; nome: string; tipo: Origem; criadoEm: string; ultimoUsoEm: string | null; ativo: boolean; }

// ---------- Espelho de ponto ----------

export type TipoDia = 'Util' | 'Folga' | 'Dsr' | 'Feriado';
export type SituacaoDia = 'Normal' | 'Falta' | 'Inconsistente' | 'Descanso' | 'EmAndamento' | 'ForaDoPeriodo' | 'Abonado';
export type OrigemMarcacao = 'Original' | 'Incluida' | 'Desconsiderada';

export interface MarcacaoApurada {
  local: string; nsr: number; foraCerca: boolean | null; distanciaM: number | null;
  origem: OrigemMarcacao; id: string | null; ajusteId: string | null; aguardandoHomologacao: boolean;
  offline: boolean; gpsSimulado: boolean | null; selfie?: boolean;
}
export interface Ocorrencia { codigo: string; descricao: string; inconsistencia: boolean; }
export interface HorarioPrevisto { entrada: string; saidaIntervalo: string | null; retornoIntervalo: string | null; saida: string; }

export interface DiaApurado {
  data: string; tipo: TipoDia; feriado: string | null; situacao: SituacaoDia; previsto: HorarioPrevisto | null;
  marcacoes: MarcacaoApurada[]; minutosPrevistos: number; minutosTrabalhados: number; heUtil: number; heDescanso: number;
  noturno: number; noturnoFicto: number; atraso: number; falta: number; saldo: number; abonado: number; intervalo: number | null;
  intervaloSuprimido: number; toleranciaAplicada: boolean; ocorrencias: Ocorrencia[];
}

export interface TotaisApuracao {
  minutosPrevistos: number; minutosTrabalhados: number; heUtil: number; heDescanso: number; noturno: number; noturnoFicto: number;
  atrasos: number; faltasDias: number; faltasMinutos: number; saldo: number; abonos: number; intervaloSuprimido: number; dsrPerdidos: number;
  diasTrabalhados: number; diasInconsistentes: number; alertasCerca: number; percHeUtil: number; percHeDescanso: number; percNoturno: number;
}

export interface CabecalhoEspelho {
  colaboradorId: string; nome: string; matricula: string | null; cargo: string | null; equipe: string | null; estabelecimento: string;
  empresa: string; cnpj: string; cpf: string; admissao: string; jornada: string | null; fuso: string;
}

export interface Espelho {
  competencia: string; de: string; ate: string; colaborador: CabecalhoEspelho; semJornada: boolean;
  dias: DiaApurado[]; totais: TotaisApuracao | null; geradoEm: string; periodo: PeriodoInfo; ajustes: AjusteNoDia[];
}

export interface ResumoEspelho { colaboradorId: string; nome: string; cargo: string | null; equipe: string | null; semJornada: boolean; totais: TotaisApuracao | null; }
export interface EspelhoEquipe { competencia: string; de: string; ate: string; periodo: PeriodoInfo; colaboradores: ResumoEspelho[]; }

// ---------- Ajustes e fechamento ----------

export type TipoAjuste = 'Incluir' | 'Desconsiderar' | 'Abonar';
export type StatusAjuste = 'PendenteGestor' | 'Aprovado' | 'Homologado' | 'Rejeitado' | 'Cancelado';
export type StatusPeriodo = 'Aberto' | 'EmFechamento' | 'Fechado';
export type CaixaAjustes = 'Meus' | 'Aprovar' | 'Homologar' | 'Todos';

export interface PeriodoInfo { status: StatusPeriodo; fechadoEm: string | null; hashFechamento: string | null; numeroFechamento: number; }
export interface AjusteNoDia { id: string; data: string; tipo: TipoAjuste; status: StatusAjuste; detalhe: string; motivo: string; }

export interface Ajuste {
  id: string; colaboradorId: string; colaborador: string; equipe: string | null; data: string; tipo: TipoAjuste; detalhe: string;
  marcacaoId: string | null; dataHora: string | null; abonoInicio: string | null; abonoFim: string | null;
  motivoId: string; motivo: string; motivoExigeAnexo: boolean; justificativa: string; status: StatusAjuste;
  solicitadoPor: string; solicitadoEm: string; decididoPor: string | null; decididoEm: string | null; comentario: string | null;
  homologadoEm: string | null; anexo: { nome: string; tipo: string; tamanho: number } | null;
  podeCancelar: boolean; podeAprovar: boolean; podeHomologar: boolean; podeAnexar: boolean;
}
export interface EventoAjuste { acao: string; de: StatusAjuste | null; para: StatusAjuste; usuario: string; perfil: string; comentario: string | null; em: string; }
export interface AjusteDetalhe { ajuste: Ajuste; historico: EventoAjuste[]; }
export interface ResultadoLote { id: string; ok: boolean; erro: string | null; codigo: string | null; }
export interface MotivoAjuste { id: string; descricao: string; incluir: boolean; desconsiderar: boolean; abonar: boolean; exigeAnexo: boolean; ativo: boolean; }

export interface Periodo {
  competencia: string; inicio: string; fim: string; status: StatusPeriodo; emCurso: boolean; fechadoEm: string | null; fechadoPor: string | null;
  hashFechamento: string | null; numeroFechamento: number; motivoReabertura: string | null; ajustesPendentes: number; ajustesAguardandoHomologacao: number;
}
export interface ConfiguracaoApuracao { diaInicioPeriodo: number; exigeHomologacaoIndividual: boolean; podeMudarDiaInicio: boolean; }
export interface PendenciasPeriodo {
  periodo: Periodo; ajustes: Ajuste[]; inconsistencias: { colaboradorId: string; nome: string; dias: string[] }[];
  semJornada: string[]; bloqueios: string[]; podeFechar: boolean;
}

// ---------- Calculadora PJ ----------

export type ModoAnexo = 'FatorR' | 'AnexoIII' | 'AnexoV';
export interface EntradaPj {
  faturamentoMensal: number; proLabore: number | null; modo: ModoAnexo; rbt12: number | null;
  folhaFuncionariosMensal: number; outrasDespesasMensais: number; dependentes: number;
}
export interface LinhaMemoria { grupo: string; descricao: string; conta: string; valor: number; }
export interface CenarioPj {
  nome: string; proLabore: number; anexo: string; fatorR: number; faixa: number; aliquotaNominal: number; parcelaDeduzir: number;
  aliquotaEfetiva: number; das: number; inssSocio: number; deducoesIrrf: number; usouSimplificado: boolean; baseIrrf: number;
  irrfTabela: number; redutorIrrf: number; irrf: number; proLaboreLiquido: number; despesas: number; lucro: number;
  irDividendos: number; lucroLiquido: number; liquidoTotal: number; impostosTotais: number; cargaTotal: number; memoria: LinhaMemoria[];
}
export interface SimulacaoPj {
  resultado: { escolhido: CenarioPj; ideal: CenarioPj; comparacao: CenarioPj[]; proLaboreFatorR: number; avisos: string[] };
  tabelas: { referencia: string; tabelas: { tipo: string; vigenciaInicio: string; fonte: string }[] };
}

// ---------- Calculadoras CLT, Cooperado e Comparativo ----------

export interface TabelasUsadas { referencia: string; tabelas: { tipo: string; vigenciaInicio: string; fonte: string }[] }
export type RegimeEmpregador = 'Simples' | 'SimplesAnexoIV' | 'LucroPresumidoOuReal';
export interface EntradaClt {
  salario: number; dependentes: number; horasExtras50: number; horasExtras100: number; horasNoturnas: number;
  divisorHoras: number; diasUteis: number; diasDescanso: number; valeTransporteCusto: number; beneficiosEmpresa: number;
  outrosDescontos: number; regime: RegimeEmpregador; rat: number | null; fap: number | null; terceiros: number | null;
}
export interface MensalClt {
  salario: number; horasExtras: number; adicionalNoturno: number; dsr: number; bruto: number; inss: number; irrf: number; redutorIrrf: number;
  descontoValeTransporte: number; outrosDescontos: number; liquido: number; fgts: number; aliquotaPatronal: number; encargosPatronais: number;
  provisao13: number; provisaoFerias: number; encargosProvisoes: number; valeTransporteEmpresa: number; beneficios: number; custoEmpresa: number;
}
export interface AnualClt {
  salarios: number; liquidoSalarios: number; feriasBruto: number; feriasInss: number; feriasIrrf: number; feriasLiquido: number;
  decimoBruto: number; decimoInss: number; decimoIrrf: number; decimoLiquido: number; fgts: number; beneficios: number;
  liquidoTotal: number; pacoteTotal: number; impostosEmpregado: number; custoEmpresa: number; encargosEmpresa: number;
}
export interface ResultadoClt { mensal: MensalClt; anual: AnualClt; memoria: LinhaMemoria[]; avisos: string[] }
export interface SimulacaoClt { resultado: ResultadoClt; tabelas: TabelasUsadas }

export interface EntradaCooperado { producao: number; taxaAdministrativa: number; fundos: number; dependentes: number; outrosDescontos: number; mesesNoAno: number }
export interface ResultadoCooperado {
  producao: number; taxaAdministrativa: number; fundos: number; remuneracao: number; inss: number; irrf: number; redutorIrrf: number;
  outrosDescontos: number; liquido: number; liquidoAnual: number; custoAnualContratante: number; impostosAnuais: number; cargaTotal: number;
  memoria: LinhaMemoria[]; avisos: string[];
}
export interface SimulacaoCooperado { resultado: ResultadoCooperado; tabelas: TabelasUsadas }

export interface EntradaComparativo {
  clt: EntradaClt; faturamentoPj: number | null; modoPj: ModoAnexo; despesasPj: number; mesesPj: number;
  producaoCooperado: number | null; taxaCooperativa: number; mesesCooperado: number;
}
export interface ColunaComparativo {
  modalidade: 'CLT' | 'PJ' | 'Cooperado'; valorMensal: number; rotuloValor: string; custoAnualContratante: number; liquidoAnual: number;
  fgts: number; beneficios: number; totalAnual: number; mediaMensal: number; impostos: number; outrosCustos: number; carga: number; observacao: string;
}
export interface SimulacaoComparativo {
  resultado: { colunas: ColunaComparativo[]; pjEquivalente: number; cooperadoEquivalente: number; avisos: string[] };
  tabelas: TabelasUsadas;
}

export type TipoSimulacao = 'Pj' | 'Clt' | 'Cooperado' | 'Comparativo';
export interface SimulacaoSalva { id: string; tipo: TipoSimulacao; nome: string; entrada: unknown; criadoEm: string; atualizadoEm: string | null }

// ---------- Administração do sistema ----------

export type TipoTabelaLegal = 'Inss' | 'Irrf' | 'SimplesAnexoIII' | 'SimplesAnexoV' | 'ParametrosPj' | 'ParametrosTrabalho';
export interface TabelaLegal { id: string; tipo: TipoTabelaLegal; vigenciaInicio: string; fonte: string; dados: unknown; criadoEm: string; }
export interface PropostaTabela {
  id: string; tipo: TipoTabelaLegal; vigenciaInicio: string; fonte: string; origem: string; diferencas: string | null;
  status: 'Pendente' | 'Aplicada' | 'Descartada'; dados: unknown; criadaEm: string; decididaEm: string | null; motivo: string | null;
}
export interface PainelTabelas { vigencias: TabelaLegal[]; propostas: PropostaTabela[]; alertas: string[]; fonteExterna: string | null; }
export interface CasoConferencia { caso: string; atual: number | null; proposto: number; }
export interface Rotina { id: string; nome: string; cron: string; ultimaExecucao: string | null; ultimoEstado: string | null; proxima: string | null; }
export interface Integridade { verificadaEm: string | null; colaboradores: number; marcacoes: number; falhas: number; detalhes: unknown; }
