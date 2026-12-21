import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../core/auth.service';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <section class="auth-card card">
      <div class="tabs" role="tablist">
        <button
          type="button"
          class="tab"
          [class.active]="mode() === 'login'"
          (click)="switchMode('login')"
        >
          Sign In
        </button>
        <button
          type="button"
          class="tab"
          [class.active]="mode() === 'register'"
          (click)="switchMode('register')"
        >
          Register
        </button>
      </div>

      @if (mode() === 'login') {
        <header class="card-header">
          <h1>Sign in to User Management</h1>
          <p class="muted">Use seeded demo accounts or a newly registered user.</p>
        </header>

        <div class="demo-bar">
          <span class="muted small">Quick fill:</span>
          <button type="button" class="btn btn-secondary btn-sm" (click)="fillDemo('admin')">
            Demo Admin
          </button>
          <button type="button" class="btn btn-secondary btn-sm" (click)="fillDemo('user')">
            Demo User
          </button>
        </div>

        <form class="form" (ngSubmit)="onLogin()">
          <label class="field">
            <span>Email</span>
            <input
              type="email"
              name="email"
              [(ngModel)]="email"
              required
              autocomplete="email"
              placeholder="admin@medifox.local"
            />
          </label>

          <label class="field">
            <span>Password</span>
            <input
              type="password"
              name="password"
              [(ngModel)]="password"
              required
              autocomplete="current-password"
              placeholder="Enter password"
            />
          </label>

          @if (error()) {
            <div class="alert alert-error" role="alert">{{ error() }}</div>
          }
          @if (notice()) {
            <div class="alert alert-success" role="status">{{ notice() }}</div>
          }

          <button type="submit" class="btn btn-primary" [disabled]="busy()">
            {{ busy() ? 'Signing in…' : 'Sign In' }}
          </button>
        </form>
      } @else {
        <header class="card-header">
          <h1>Create a regular user account</h1>
          <p class="muted">
            Password requires 16–128 characters with uppercase, lowercase, digit, and special character.
          </p>
        </header>

        <form class="form" (ngSubmit)="onRegister()">
          <div class="grid-2">
            <label class="field">
              <span>First name</span>
              <input
                type="text"
                name="firstName"
                [(ngModel)]="firstName"
                required
                placeholder="Jane"
              />
            </label>

            <label class="field">
              <span>Last name</span>
              <input
                type="text"
                name="lastName"
                [(ngModel)]="lastName"
                required
                placeholder="Doe"
              />
            </label>
          </div>

          <label class="field">
            <span>Email</span>
            <input
              type="email"
              name="regEmail"
              [(ngModel)]="email"
              required
              autocomplete="email"
              placeholder="jane.doe@example.com"
            />
          </label>

          <label class="field">
            <span>Password</span>
            <input
              type="password"
              name="regPassword"
              [(ngModel)]="password"
              required
              minlength="16"
              autocomplete="new-password"
              placeholder="At least 16 chars (A-z, 0-9, !@#$)"
            />
          </label>

          @if (error()) {
            <div class="alert alert-error" role="alert">{{ error() }}</div>
          }
          @if (notice()) {
            <div class="alert alert-success" role="status">{{ notice() }}</div>
          }

          <button type="submit" class="btn btn-primary" [disabled]="busy()">
            {{ busy() ? 'Submitting…' : 'Register Account' }}
          </button>
        </form>
      }
    </section>
  `,
})
export class LoginComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly mode = signal<'login' | 'register'>('login');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);

  protected email = '';
  protected password = '';
  protected firstName = '';
  protected lastName = '';

  ngOnInit(): void {
    if (this.route.snapshot.queryParamMap.get('passwordChanged') === '1') {
      this.notice.set('Password updated. Please sign in with your new password.');
    }
  }

  protected switchMode(next: 'login' | 'register'): void {
    this.mode.set(next);
    this.error.set(null);
    this.notice.set(null);
  }

  protected fillDemo(kind: 'admin' | 'user'): void {
    this.error.set(null);
    if (kind === 'admin') {
      this.email = 'admin@medifox.local';
      this.password = 'Admin!Medifox2026#';
    } else {
      this.email = 'user@medifox.local';
      this.password = 'User!Medifox2026#';
    }
  }

  protected onLogin(): void {
    this.error.set(null);
    this.busy.set(true);

    this.auth.login({ email: this.email, password: this.password }).subscribe({
      next: (res) => {
        this.busy.set(false);
        const target = res.user.role === 'Admin' ? '/users' : '/profile';
        void this.router.navigate([target]);
      },
      error: (err: unknown) => {
        this.busy.set(false);
        this.error.set(this.auth.extractErrorMessage(err));
      },
    });
  }

  protected onRegister(): void {
    this.error.set(null);
    this.notice.set(null);
    this.busy.set(true);

    this.auth
      .register({
        email: this.email,
        password: this.password,
        firstName: this.firstName,
        lastName: this.lastName,
      })
      .subscribe({
        next: (res) => {
          this.busy.set(false);
          this.notice.set(res.message);
          this.password = '';
        },
        error: (err: unknown) => {
          this.busy.set(false);
          this.error.set(this.auth.extractErrorMessage(err));
        },
      });
  }
}
