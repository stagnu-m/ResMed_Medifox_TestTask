import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="topbar">
      <div class="topbar-inner">
        <a class="brand" routerLink="/">User Management</a>

        @if (auth.isAuthenticated()) {
          <nav class="nav" aria-label="Primary">
            @if (auth.isAdmin()) {
              <a routerLink="/users" routerLinkActive="active">Users</a>
            }
            <a routerLink="/profile" routerLinkActive="active">My Profile</a>
            <span class="badge" [class.badge-admin]="auth.isAdmin()">
              {{ auth.currentRole() }}
            </span>
            <button type="button" class="btn btn-secondary btn-sm" (click)="auth.logout()">
              Sign Out
            </button>
          </nav>
        } @else {
          <a class="muted small" href="http://localhost:5080/swagger" target="_blank" rel="noopener">
            Swagger UI ↗
          </a>
        }
      </div>
    </header>

    <main class="container">
      <router-outlet />
    </main>
  `,
})
export class App {
  protected readonly auth = inject(AuthService);
}
