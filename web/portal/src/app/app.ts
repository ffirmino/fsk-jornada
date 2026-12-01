import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { TEMA_PADRAO, TemaService } from './core/tema.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: '<router-outlet />',
})
export class App {
  constructor() {
    // Tema padrão até a sessão carregar as preferências do usuário/empresa.
    inject(TemaService).aplicar(TEMA_PADRAO);
  }
}
