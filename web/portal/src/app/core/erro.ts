import { HttpErrorResponse } from '@angular/common/http';
import { Problema } from './modelos';

/** Mensagem amigável a partir do ProblemDetails da API. */
export function mensagemDeErro(e: unknown): string {
  if (e instanceof HttpErrorResponse) {
    const p = e.error as Problema | null;
    if (p?.title) return p.title;
    if (e.status === 0) return 'Não foi possível falar com o servidor. A API está rodando?';
    if (e.status === 403) return 'Você não tem permissão para esta ação.';
    if (e.status === 429) return 'Muitas tentativas. Aguarde um minuto.';
  }
  return 'Algo deu errado. Tente novamente.';
}
