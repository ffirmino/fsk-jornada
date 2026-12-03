import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { SessaoService } from './sessao.service';

const ROTAS_PUBLICAS = ['/api/v1/auth/login', '/api/v1/auth/refresh', '/api/v1/auth/logout', '/api/v1/convites/', '/api/v1/pacotes'];

/** Anexa o Bearer e, num 401, renova uma vez pelo cookie e repete a chamada. */
export const autenticacaoInterceptor: HttpInterceptorFn = (req, next) => {
  const sessao = inject(SessaoService);
  const publica = ROTAS_PUBLICAS.some(r => req.url.startsWith(r));
  const comToken = (t: string | null) => (t && !publica ? req.clone({ setHeaders: { Authorization: `Bearer ${t}` } }) : req);

  return next(comToken(sessao.accessToken)).pipe(
    catchError((e: unknown) => {
      if (publica || !(e instanceof HttpErrorResponse) || e.status !== 401) return throwError(() => e);
      return from(sessao.restaurar()).pipe(
        switchMap(ok => (ok ? next(comToken(sessao.accessToken)) : (void sessao.sair(), throwError(() => e)))),
      );
    }),
  );
};
