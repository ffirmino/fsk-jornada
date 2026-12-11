import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

interface Plano { nome: string; resumo: string; itens: string[]; porColaborador: number; minimo: number; aPartirDe?: boolean; }

/** Mesma tabela de AssinaturasCasosDeUso (Ponto 6/79, Gestão 9/129, Consultoria 12/199). */
const PLANOS: Plano[] = [
  {
    nome: 'Ponto', resumo: 'Para cumprir a lei sem papel.', porColaborador: 6, minimo: 79,
    itens: ['Marcação pelo app, navegador e extensão', 'Espelho do mês com aceite do colaborador', 'Ajustes com aprovação e fechamento', 'AFD, AEJ e comprovante assinado (Portaria 671)'],
  },
  {
    nome: 'Ponto + Gestão', resumo: 'Para o RH parar de fazer conta em planilha.', porColaborador: 9, minimo: 129,
    itens: ['Tudo do Ponto', 'Banco de horas com vencimento', 'Atestados lidos por IA', 'Timesheet por cliente e projeto', 'Envio do mês para a contabilidade'],
  },
  {
    nome: 'Consultoria', resumo: 'Para quem tem CLT e PJ no mesmo time.', porColaborador: 12, minimo: 199, aPartirDe: true,
    itens: ['Tudo do Gestão', 'Calculadoras CLT, PJ e cooperado', 'Relatórios por cliente', 'Implantação assistida'],
  },
];

/** Contato que aparece no fim da página. Troque aqui quando tiver o e-mail do domínio. */
const CONTATO = { email: 'ffirmino@live.com', assunto: 'Quero testar o FSK Jornada' };

@Component({
  selector: 'fj-apresentacao',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './apresentacao.html',
  styleUrl: './apresentacao.scss',
})
export class Apresentacao {
  /** /apresentacao (pública) mostra "Entrar"; /administracao/apresentacao mostra "Voltar ao sistema". */
  protected readonly publica = !!inject(ActivatedRoute).snapshot.data['publica'];
  protected readonly planos = PLANOS;
  protected readonly contato = CONTATO;
  protected readonly mailto = `mailto:${CONTATO.email}?subject=${encodeURIComponent(CONTATO.assunto)}`;

  /** O cartão do topo: as quatro marcações de um dia comum. */
  protected readonly cartao = [
    { rotulo: 'Entrada', hora: '08:58' },
    { rotulo: 'Saída para o almoço', hora: '12:02' },
    { rotulo: 'Volta do almoço', hora: '13:01' },
    { rotulo: 'Saída', hora: '18:04' },
  ];

  protected readonly colaboradores = signal(25);
  protected readonly valores = computed(() => {
    const n = this.colaboradores();
    return PLANOS.map(p => {
      const bruto = n * p.porColaborador;
      return { nome: p.nome, total: Math.max(bruto, p.minimo), noMinimo: bruto < p.minimo, aPartirDe: !!p.aPartirDe };
    });
  });

  protected moeda(v: number): string {
    return v.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL', maximumFractionDigits: 0 });
  }

  /** Rolagem dentro da página. Um href="#planos" sozinho faria o Angular navegar para a raiz do portal. */
  protected ir(evento: Event, id: string): void {
    evento.preventDefault();
    const reduzir = matchMedia('(prefers-reduced-motion: reduce)').matches;
    document.getElementById(id)?.scrollIntoView({ behavior: reduzir ? 'auto' : 'smooth', block: 'start' });
  }

  protected alterar(valor: string): void {
    const n = Math.round(Number(valor));
    this.colaboradores.set(Number.isFinite(n) ? Math.min(500, Math.max(1, n)) : 1);
  }
}
