import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { Colaborador, Equipe, Estabelecimento, Permissao } from '../../core/modelos';
import { SessaoService } from '../../core/sessao.service';
import { Icone } from '../../layout/icone';

const maiuscula = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

interface Resumo { colaboradores: number; equipes: number; estabelecimentos: number; }

@Component({
  selector: 'fj-inicio',
  imports: [RouterLink, Icone],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './inicio.html',
  styleUrl: './inicio.scss',
})
export class Inicio {
  protected readonly sessao = inject(SessaoService);
  protected readonly agora = signal(new Date());
  protected readonly resumo = signal<Resumo | null>(null);

  protected readonly primeiroNome = computed(() => this.sessao.eu()?.nome.split(' ')[0] ?? '');
  protected readonly saudacao = computed(() => {
    const h = this.agora().getHours();
    return h < 12 ? 'Bom dia' : h < 18 ? 'Boa tarde' : 'Boa noite';
  });
  protected readonly hora = computed(() => this.agora().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit', second: '2-digit' }));
  protected readonly data = computed(() => maiuscula(this.agora().toLocaleDateString('pt-BR', { weekday: 'long', day: '2-digit', month: 'long' })));
  protected readonly competencia = computed(() => maiuscula(this.agora().toLocaleDateString('pt-BR', { month: 'long', year: 'numeric' })));

  /** Os quatro momentos do dia. As marcações reais entram no bloco 3. */
  protected readonly momentos = ['Entrada', 'Saída almoço', 'Retorno', 'Saída'];

  constructor() {
    const id = setInterval(() => this.agora.set(new Date()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(id));

    if (this.sessao.pode(Permissao.CadastrosLer)) {
      const http = inject(HttpClient);
      forkJoin({
        c: http.get<Colaborador[]>('/api/v1/colaboradores?ativo=true'),
        e: http.get<Equipe[]>('/api/v1/equipes'),
        l: http.get<Estabelecimento[]>('/api/v1/estabelecimentos'),
      }).subscribe(r => this.resumo.set({
        colaboradores: r.c.length,
        equipes: r.e.filter(x => x.ativo).length,
        estabelecimentos: r.l.filter(x => x.ativo).length,
      }));
    }
  }
}
