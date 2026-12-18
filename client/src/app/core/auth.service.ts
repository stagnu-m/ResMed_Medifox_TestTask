import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import {
  AuthResponse,
  CreateUserAcceptedResponse,
  CreateUserRequest,
  LoginRequest,
  ProblemDetails,
  SessionInfo,
  UserRole,
} from './models';

const STORAGE_KEY = 'um_access_token';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly _session = signal<SessionInfo | null>(this.readStoredSession());

  readonly session = this._session.asReadonly();
  readonly isAuthenticated = computed(() => {
    const current = this._session();
    return current !== null && current.expiresAtMs > Date.now();
  });
  readonly isAdmin = computed(() => this.isAuthenticated() && this._session()?.role === 'Admin');
  readonly currentUserId = computed(() => (this.isAuthenticated() ? this._session()!.userId : null));
  readonly currentRole = computed(() => (this.isAuthenticated() ? this._session()!.role : null));

  getToken(): string | null {
    const current = this._session();
    if (!current || current.expiresAtMs <= Date.now()) {
      if (current) {
        this.clearSession();
      }
      return null;
    }
    return current.token;
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/login', request).pipe(
      tap((response) => {
        const parsed = this.decodeJwt(response.accessToken);
        if (parsed) {
          sessionStorage.setItem(STORAGE_KEY, response.accessToken);
          this._session.set(parsed);
        }
      }),
    );
  }

  register(request: CreateUserRequest): Observable<CreateUserAcceptedResponse> {
    return this.http.post<CreateUserAcceptedResponse>('/api/users', {
      email: request.email,
      password: request.password,
      firstName: request.firstName,
      lastName: request.lastName,
    });
  }

  logout(): void {
    this.clearSession();
    void this.router.navigate(['/login']);
  }

  clearSession(): void {
    sessionStorage.removeItem(STORAGE_KEY);
    this._session.set(null);
  }

  extractErrorMessage(err: unknown): string {
    if (err instanceof HttpErrorResponse) {
      const problem = err.error as ProblemDetails | null;
      if (problem?.errors) {
        const messages = Object.values(problem.errors).flat();
        if (messages.length > 0) {
          return messages.join(' ');
        }
      }
      if (problem?.detail) {
        return problem.detail;
      }
      if (problem?.title) {
        return problem.title;
      }
      if (err.status === 0) {
        return 'Cannot reach the API server. Ensure the backend is running on http://localhost:5080.';
      }
      return `Request failed (HTTP ${err.status}).`;
    }
    return 'An unexpected error occurred.';
  }

  private readStoredSession(): SessionInfo | null {
    const token = sessionStorage.getItem(STORAGE_KEY);
    if (!token) {
      return null;
    }
    const parsed = this.decodeJwt(token);
    if (!parsed || parsed.expiresAtMs <= Date.now()) {
      sessionStorage.removeItem(STORAGE_KEY);
      return null;
    }
    return parsed;
  }

  private decodeJwt(token: string): SessionInfo | null {
    try {
      const parts = token.split('.');
      if (parts.length !== 3) {
        return null;
      }
      const base64 = parts[1].replace(/-/g, '+').replace(/_/g, '/');
      const padded = base64.padEnd(Math.ceil(base64.length / 4) * 4, '=');
      const payload = JSON.parse(atob(padded)) as {
        sub?: string;
        role?: string;
        exp?: number;
      };

      if (!payload.sub || !payload.exp || (payload.role !== 'Admin' && payload.role !== 'User')) {
        return null;
      }

      return {
        token,
        userId: payload.sub,
        role: payload.role as UserRole,
        expiresAtMs: payload.exp * 1000,
      };
    } catch {
      return null;
    }
  }
}
