import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { SessaoService } from './sessao.service';

export const exigeLogin: CanActivateFn = async (_, state) => {
  const sessao = inject(SessaoService);
  const router = inject(Router);
  if (sessao.autenticado() || (await sessao.restaurar())) return true;
  return router.createUrlTree(['/login'], { queryParams: state.url !== '/' ? { voltar: state.url } : {} });
};

/** Use em data: { permissao: 'cadastros.ler' } na rota. */
export const exigePermissao: CanActivateFn = route => {
  const sessao = inject(SessaoService);
  const permissao = route.data['permissao'] as string | undefined;
  return !permissao || sessao.pode(permissao) ? true : inject(Router).createUrlTree(['/']);
};

export const somenteAnonimo: CanActivateFn = async () => {
  const sessao = inject(SessaoService);
  if (sessao.autenticado() || (await sessao.restaurar())) return inject(Router).createUrlTree(['/']);
  return true;
};
