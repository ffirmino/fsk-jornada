/** Minutos → "8h48". Com sinal: "+0h12" / "−0h23" (zero vira "0h00"). */
export function hm(minutos: number | null | undefined, sinal = false): string {
  const m = minutos ?? 0;
  const abs = Math.abs(m);
  const texto = `${Math.floor(abs / 60)}h${String(abs % 60).padStart(2, '0')}`;
  if (!sinal || m === 0) return m < 0 ? `−${texto}` : texto;
  return m > 0 ? `+${texto}` : `−${texto}`;
}

const maiuscula = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

/** "2026-11" → "Novembro de 2026". */
export function nomeCompetencia(competencia: string): string {
  const [a, m] = competencia.split('-').map(Number);
  return maiuscula(new Date(a, m - 1, 1).toLocaleDateString('pt-BR', { month: 'long', year: 'numeric' }));
}

/** Soma meses a uma competência AAAA-MM. */
export function somarMeses(competencia: string, n: number): string {
  const [a, m] = competencia.split('-').map(Number);
  const d = new Date(a, m - 1 + n, 1);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`;
}

export function competenciaAtual(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`;
}

/** "2026-11-09T07:58:00" → "07:58" (a API já manda a hora local da empresa). */
export const hora = (local: string) => local.slice(11, 16);
