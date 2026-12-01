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
    path: 'convite',
    title: 'Convite · FSK Jornada',
    loadComponent: () => import('./paginas/convite/convite').then(m => m.Convite),
  },
  {
    path: '',
    canActivate: [exigeLogin],
    loadComponent: () => import('./layout/shell').then(m => m.Shell),
    children: [
      { path: '', title: 'Meu ponto · FSK Jornada', loadComponent: () => import('./paginas/inicio/inicio').then(m => m.Inicio) },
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
