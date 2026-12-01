import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Comprovante, Problema } from './modelos';
import { SessaoService } from './sessao.service';

interface Coordenadas { latitude: number | null; longitude: number | null; precisaoM: number | null; }

/**
 * Marcação pelo portal. Este navegador vira um "dispositivo" do colaborador na primeira marcação;
 * o token fica no localStorage e sozinho não marca nada (a API exige também o login).
 */
@Injectable({ providedIn: 'root' })
export class PontoService {
  private readonly http = inject(HttpClient);
  private readonly sessao = inject(SessaoService);

  async registrar(): Promise<Comprovante> {
    const coords = await this.localizacao();
    const chave = crypto.randomUUID(); // mesma chave em caso de reenvio = mesmo registro
    try {
      return await this.enviar(await this.tokenDispositivo(), chave, coords);
    } catch (e) {
      // Dispositivo revogado ou token perdido: registra de novo e tenta uma vez.
      if (e instanceof HttpErrorResponse && (e.error as Problema)?.codigo === 'dispositivo_nao_autorizado') {
        localStorage.removeItem(this.chaveStorage());
        return await this.enviar(await this.tokenDispositivo(), chave, coords);
      }
      throw e;
    }
  }

  private enviar(token: string, chave: string, c: Coordenadas): Promise<Comprovante> {
    return firstValueFrom(this.http.post<Comprovante>('/api/v1/marcacoes',
      { ...c, horaDispositivo: new Date().toISOString() },
      { headers: { 'X-Dispositivo-Token': token, 'Idempotency-Key': chave } }));
  }

  private async tokenDispositivo(): Promise<string> {
    const salvo = localStorage.getItem(this.chaveStorage());
    if (salvo) return salvo;
    const r = await firstValueFrom(this.http.post<{ id: string; token: string }>('/api/v1/dispositivos',
      { nome: `Portal · ${this.navegador()}`, tipo: 'Portal' }));
    localStorage.setItem(this.chaveStorage(), r.token);
    return r.token;
  }

  /** Localização com até 10 s de espera. Sem permissão, marca assim mesmo (sem coordenadas). */
  private localizacao(): Promise<Coordenadas> {
    const vazio: Coordenadas = { latitude: null, longitude: null, precisaoM: null };
    if (!navigator.geolocation) return Promise.resolve(vazio);
    return new Promise(resolve => navigator.geolocation.getCurrentPosition(
      p => resolve({ latitude: +p.coords.latitude.toFixed(6), longitude: +p.coords.longitude.toFixed(6), precisaoM: Math.round(p.coords.accuracy) }),
      () => resolve(vazio),
      { enableHighAccuracy: true, timeout: 10000, maximumAge: 30000 }));
  }

  private chaveStorage(): string {
    const eu = this.sessao.eu();
    return `fsk_dispositivo_${eu?.usuarioId}_${eu?.empresaAtiva.id}`;
  }

  private navegador(): string {
    const ua = navigator.userAgent;
    const nome = /Edg\//.test(ua) ? 'Edge' : /Chrome\//.test(ua) ? 'Chrome' : /Firefox\//.test(ua) ? 'Firefox' : /Safari\//.test(ua) ? 'Safari' : 'Navegador';
    const so = /Windows/.test(ua) ? 'Windows' : /Android/.test(ua) ? 'Android' : /iPhone|iPad/.test(ua) ? 'iOS' : /Mac/.test(ua) ? 'macOS' : /Linux/.test(ua) ? 'Linux' : '';
    return so ? `${nome} no ${so}` : nome;
  }
}
