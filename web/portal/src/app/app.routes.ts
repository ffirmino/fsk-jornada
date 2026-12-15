import { Routes } from '@angular/router';
import { exigeLogin, exigePermissao, somenteAnonimo } from './core/guardas';
import { Permissao } from './core/modelos';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Entrar · FSK Jornada',
    canActivate: [somenteAnonimo],
    loadComponent: () => import('./paginas/login/login').then(m => m.Login),
  },
  {
    path: 'pacote', title: 'Pacote da contabilidade · FSK Jornada',
    loadComponent: () => import('./paginas/pacote/pacote').then(m => m.Pacote),
  },
  {
    path: 'esqueci-senha', title: 'Esqueci minha senha · FSK Jornada',
    loadComponent: () => import('./paginas/esqueci-senha/esqueci-senha').then(m => m.EsqueciSenha),
  },
  {
    path: 'redefinir-senha', title: 'Senha nova · FSK Jornada',
    loadComponent: () => import('./paginas/redefinir-senha/redefinir-senha').then(m => m.RedefinirSenha),
  },
  {
    path: 'convite',
    title: 'Convite · FSK Jornada',
    loadComponent: () => import('./paginas/convite/convite').then(m => m.Convite),
  },
  {
    // Mesma apresentação, aberta ao público: o link que vai para os clientes.
    path: 'apresentacao', title: 'FSK Jornada · Ponto e jornada para a sua empresa', data: { publica: true },
    loadComponent: () => import('./paginas/apresentacao/apresentacao').then(m => m.Apresentacao),
  },
  {
    // Apresentação comercial em tela cheia (fora do menu lateral), só para o administrador da plataforma.
    // A permissão fica no filho: o pai restaura a sessão antes (guardas do mesmo nível rodam juntas).
    path: 'administracao/apresentacao', canActivate: [exigeLogin],
    children: [{
      path: '', title: 'FSK Jornada · Ponto e jornada para a sua empresa',
      canActivate: [exigePermissao], data: { permissao: Permissao.SistemaAdministrar },
      loadComponent: () => import('./paginas/apresentacao/apresentacao').then(m => m.Apresentacao),
    }],
  },
  {
    path: '',
    canActivate: [exigeLogin],
    loadComponent: () => import('./layout/shell').then(m => m.Shell),
    children: [
      { path: '', title: 'Meu ponto · FSK Jornada', loadComponent: () => import('./paginas/inicio/inicio').then(m => m.Inicio) },
      {
        path: 'espelho', title: 'Meu espelho · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.EspelhoProprio },
        loadComponent: () => import('./paginas/espelho/espelho').then(m => m.EspelhoPagina),
      },
      {
        path: 'espelho/:colaboradorId', title: 'Espelho de ponto · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.EspelhoEquipe },
        loadComponent: () => import('./paginas/espelho/espelho').then(m => m.EspelhoPagina),
      },
      {
        path: 'espelhos', title: 'Espelhos da equipe · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.EspelhoEquipe },
        loadComponent: () => import('./paginas/espelhos/espelhos').then(m => m.Espelhos),
      },
      {
        path: 'ajustes', title: 'Ajustes · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.AjusteSolicitar },
        loadComponent: () => import('./paginas/ajustes/ajustes').then(m => m.Ajustes),
      },
      {
        path: 'atestados', title: 'Atestados · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.AjusteSolicitar },
        loadComponent: () => import('./paginas/atestados/atestados').then(m => m.Atestados),
      },
      {
        path: 'timesheet', title: 'Timesheet · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.TimesheetLancar },
        loadComponent: () => import('./paginas/timesheet/timesheet').then(m => m.TimesheetPagina),
      },
      {
        path: 'relatorios', title: 'Relatórios · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.PeriodoFechar },
        loadComponent: () => import('./paginas/relatorios/relatorios').then(m => m.Relatorios),
      },
      {
        path: 'contabilidade', title: 'Contabilidade · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.PeriodoFechar },
        loadComponent: () => import('./paginas/contabilidade/contabilidade').then(m => m.Contabilidade),
      },
      {
        path: 'banco-horas', title: 'Banco de horas · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.EspelhoProprio },
        loadComponent: () => import('./paginas/banco-horas/banco-horas').then(m => m.BancoHoras),
      },
      {
        path: 'fechamento', title: 'Fechamento · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.PeriodoFechar },
        loadComponent: () => import('./paginas/fechamento/fechamento').then(m => m.Fechamento),
      },
      {
        path: 'calculadora', canActivate: [exigePermissao], data: { permissao: Permissao.Calculadoras },
        loadComponent: () => import('./paginas/calculadora/calculadoras').then(m => m.Calculadoras),
        children: [
          { path: '', title: 'Calculadora PJ · FSK Jornada', loadComponent: () => import('./paginas/calculadora/calculadora').then(m => m.Calculadora) },
          { path: 'clt', title: 'Calculadora CLT · FSK Jornada', loadComponent: () => import('./paginas/calculadora/clt').then(m => m.CalculadoraCltPagina) },
          { path: 'cooperado', title: 'Calculadora do cooperado · FSK Jornada', loadComponent: () => import('./paginas/calculadora/cooperado').then(m => m.CalculadoraCooperadoPagina) },
          { path: 'comparativo', title: 'CLT × PJ × Cooperado · FSK Jornada', loadComponent: () => import('./paginas/calculadora/comparativo').then(m => m.ComparativoPagina) },
        ],
      },
      {
        path: 'plataforma', title: 'Empresas · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.SistemaAdministrar },
        loadComponent: () => import('./paginas/plataforma/plataforma').then(m => m.Plataforma),
      },
      {
        path: 'administracao', title: 'Administração · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.SistemaAdministrar },
        loadComponent: () => import('./paginas/administracao/administracao').then(m => m.Administracao),
      },
      {
        path: 'colaboradores', title: 'Colaboradores · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.CadastrosLer },
        loadComponent: () => import('./paginas/colaboradores/colaboradores').then(m => m.Colaboradores),
      },
      {
        path: 'equipes', title: 'Equipes · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.CadastrosLer },
        loadComponent: () => import('./paginas/equipes/equipes').then(m => m.Equipes),
      },
      {
        path: 'estabelecimentos', title: 'Estabelecimentos · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.CadastrosLer },
        loadComponent: () => import('./paginas/estabelecimentos/estabelecimentos').then(m => m.Estabelecimentos),
      },
      {
        path: 'jornadas', title: 'Jornadas · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.CadastrosLer },
        loadComponent: () => import('./paginas/jornadas/jornadas').then(m => m.Jornadas),
      },
      {
        path: 'feriados', title: 'Feriados · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.CadastrosLer },
        loadComponent: () => import('./paginas/feriados/feriados').then(m => m.Feriados),
      },
      {
        path: 'usuarios', title: 'Usuários · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.UsuariosGerenciar },
        loadComponent: () => import('./paginas/usuarios/usuarios').then(m => m.Usuarios),
      },
      {
        path: 'dispositivos', title: 'Meus dispositivos · FSK Jornada', canActivate: [exigePermissao], data: { permissao: Permissao.PontoRegistrar },
        loadComponent: () => import('./paginas/dispositivos/dispositivos').then(m => m.Dispositivos),
      },
      { path: 'aparencia', title: 'Aparência · FSK Jornada', loadComponent: () => import('./paginas/aparencia/aparencia').then(m => m.Aparencia) },
    ],
  },
  { path: '**', redirectTo: '' },
];
