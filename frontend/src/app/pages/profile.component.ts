import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { UserResponse } from '../core/models';
import { UserApiService } from '../core/user-api.service';

@Component({
  selector: 'app-profile',
  imports: [DatePipe, FormsModule],
  template: `
    <div class="stack">
      <section class="card">
        <header class="card-header row-between">
          <div>
            <h1>My Profile</h1>
            <p class="muted">
              Loaded from <code>GET /api/users/{{ auth.currentUserId() }}</code> using your JWT
              <code>sub</code> claim.
            </p>
          </div>
          @if (user()) {
            <span class="badge" [class.badge-admin]="user()!.role === 'Admin'">
              {{ user()!.role }}
            </span>
          }
        </header>

        @if (loading()) {
          <p class="muted">Loading profile…</p>
        } @else if (error()) {
          <div class="alert alert-error" role="alert">{{ error() }}</div>
        } @else if (user(); as profile) {
          <dl class="detail-grid">
            <div>
              <dt>Full name</dt>
              <dd>{{ profile.firstName }} {{ profile.lastName }}</dd>
            </div>
            <div>
              <dt>Email</dt>
              <dd>{{ profile.email }}</dd>
            </div>
            <div>
              <dt>Status</dt>
              <dd>
                <span class="status-dot" [class.active]="profile.isActive"></span>
                {{ profile.isActive ? 'Active' : 'Deactivated' }}
              </dd>
            </div>
            <div>
              <dt>Created (UTC)</dt>
              <dd>{{ profile.createdAtUtc | date: 'medium' }}</dd>
            </div>
            <div class="span-2">
              <dt>User ID</dt>
              <dd><code>{{ profile.id }}</code></dd>
            </div>
          </dl>

          @if (!auth.isAdmin()) {
            <div class="danger-zone">
              <div>
                <strong>Deactivate my account</strong>
                <p class="muted small">
                  Soft-deletes your account (<code>DELETE /api/users/{{ profile.id }}</code>) and signs you out.
                </p>
              </div>

              @if (!confirmingDeactivate()) {
                <button
                  type="button"
                  class="btn btn-danger"
                  (click)="confirmingDeactivate.set(true)"
                >
                  Deactivate Account
                </button>
              } @else {
                <div class="btn-group">
                  <button
                    type="button"
                    class="btn btn-danger"
                    [disabled]="deactivating()"
                    (click)="confirmDeactivate()"
                  >
                    {{ deactivating() ? 'Deactivating…' : 'Confirm Deactivate' }}
                  </button>
                  <button
                    type="button"
                    class="btn btn-secondary"
                    [disabled]="deactivating()"
                    (click)="confirmingDeactivate.set(false)"
                  >
                    Cancel
                  </button>
                </div>
              }
            </div>
          }
        }
      </section>

      @if (user()) {
        <div class="grid-2">
          <section class="card">
            <header class="card-header">
              <h2>Update Name</h2>
              <p class="muted small">Calls <code>PUT /api/users/{{ auth.currentUserId() }}</code>.</p>
            </header>

            <form class="form" (ngSubmit)="onUpdateProfile()">
              <label class="field">
                <span>First name</span>
                <input
                  type="text"
                  name="firstName"
                  [(ngModel)]="firstName"
                  required
                  maxlength="100"
                />
              </label>

              <label class="field">
                <span>Last name</span>
                <input
                  type="text"
                  name="lastName"
                  [(ngModel)]="lastName"
                  required
                  maxlength="100"
                />
              </label>

              @if (profileError()) {
                <div class="alert alert-error" role="alert">{{ profileError() }}</div>
              }
              @if (profileSuccess()) {
                <div class="alert alert-success" role="status">{{ profileSuccess() }}</div>
              }

              <button type="submit" class="btn btn-primary" [disabled]="savingProfile()">
                {{ savingProfile() ? 'Saving…' : 'Save Name' }}
              </button>
            </form>
          </section>

          <section class="card">
            <header class="card-header">
              <h2>Change Password</h2>
              <p class="muted small">
                16–128 chars with uppercase, lowercase, digit, and special character.
              </p>
            </header>

            <form class="form" (ngSubmit)="onChangePassword()">
              <label class="field">
                <span>Current password</span>
                <input
                  type="password"
                  name="currentPassword"
                  [(ngModel)]="currentPassword"
                  required
                  autocomplete="current-password"
                  placeholder="Enter current password"
                />
              </label>

              <label class="field">
                <span>New password</span>
                <input
                  type="password"
                  name="newPassword"
                  [(ngModel)]="newPassword"
                  required
                  minlength="16"
                  maxlength="128"
                  autocomplete="new-password"
                  placeholder="At least 16 chars (A-z, 0-9, !@#$)"
                />
              </label>

              <label class="field">
                <span>Confirm new password</span>
                <input
                  type="password"
                  name="confirmPassword"
                  [(ngModel)]="confirmPassword"
                  required
                  minlength="16"
                  maxlength="128"
                  autocomplete="new-password"
                  placeholder="Repeat new password"
                />
              </label>

              @if (passwordError()) {
                <div class="alert alert-error" role="alert">{{ passwordError() }}</div>
              }
              @if (passwordSuccess()) {
                <div class="alert alert-success" role="status">{{ passwordSuccess() }}</div>
              }

              <button type="submit" class="btn btn-primary" [disabled]="savingPassword()">
                {{ savingPassword() ? 'Updating…' : 'Update Password' }}
              </button>
            </form>
          </section>
        </div>
      }
    </div>
  `,
})
export class ProfileComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly userApi = inject(UserApiService);
  private readonly router = inject(Router);

  protected readonly user = signal<UserResponse | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly confirmingDeactivate = signal(false);
  protected readonly deactivating = signal(false);

  protected readonly savingProfile = signal(false);
  protected readonly profileError = signal<string | null>(null);
  protected readonly profileSuccess = signal<string | null>(null);

  protected readonly savingPassword = signal(false);
  protected readonly passwordError = signal<string | null>(null);
  protected readonly passwordSuccess = signal<string | null>(null);

  protected firstName = '';
  protected lastName = '';
  protected currentPassword = '';
  protected newPassword = '';
  protected confirmPassword = '';

  ngOnInit(): void {
    const id = this.auth.currentUserId();
    if (!id) {
      this.auth.logout();
      return;
    }

    this.userApi.getById(id).subscribe({
      next: (profile) => {
        this.user.set(profile);
        this.firstName = profile.firstName;
        this.lastName = profile.lastName;
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(this.auth.extractErrorMessage(err));
        this.loading.set(false);
      },
    });
  }

  protected onUpdateProfile(): void {
    const id = this.auth.currentUserId();
    if (!id) {
      return;
    }

    this.profileError.set(null);
    this.profileSuccess.set(null);
    this.savingProfile.set(true);

    this.userApi
      .update(id, { firstName: this.firstName, lastName: this.lastName })
      .subscribe({
        next: (updated) => {
          this.user.set(updated);
          this.firstName = updated.firstName;
          this.lastName = updated.lastName;
          this.savingProfile.set(false);
          this.profileSuccess.set('Profile name updated.');
        },
        error: (err: unknown) => {
          this.savingProfile.set(false);
          this.profileError.set(this.auth.extractErrorMessage(err));
        },
      });
  }

  protected onChangePassword(): void {
    const id = this.auth.currentUserId();
    if (!id) {
      return;
    }

    this.passwordError.set(null);
    this.passwordSuccess.set(null);

    if (this.newPassword !== this.confirmPassword) {
      this.passwordError.set('New password and confirmation do not match.');
      return;
    }

    this.savingPassword.set(true);

    this.userApi
      .changePassword(id, {
        currentPassword: this.currentPassword,
        newPassword: this.newPassword,
      })
      .subscribe({
        next: () => {
          this.savingPassword.set(false);
          this.currentPassword = '';
          this.newPassword = '';
          this.confirmPassword = '';
          this.auth.clearSession();
          void this.router.navigate(['/login'], { queryParams: { passwordChanged: '1' } });
        },
        error: (err: unknown) => {
          this.savingPassword.set(false);
          this.passwordError.set(this.auth.extractErrorMessage(err));
        },
      });
  }

  protected confirmDeactivate(): void {
    const id = this.auth.currentUserId();
    if (!id) {
      return;
    }

    this.deactivating.set(true);
    this.error.set(null);

    this.userApi.deactivate(id).subscribe({
      next: () => {
        this.deactivating.set(false);
        this.auth.logout();
      },
      error: (err: unknown) => {
        this.deactivating.set(false);
        this.confirmingDeactivate.set(false);
        this.error.set(this.auth.extractErrorMessage(err));
      },
    });
  }
}
