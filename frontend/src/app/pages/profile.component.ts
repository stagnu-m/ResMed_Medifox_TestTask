import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { AuthService } from '../core/auth.service';
import { UserResponse } from '../core/models';
import { UserApiService } from '../core/user-api.service';

@Component({
  selector: 'app-profile',
  imports: [DatePipe],
  template: `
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
  `,
})
export class ProfileComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly userApi = inject(UserApiService);

  protected readonly user = signal<UserResponse | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly confirmingDeactivate = signal(false);
  protected readonly deactivating = signal(false);

  ngOnInit(): void {
    const id = this.auth.currentUserId();
    if (!id) {
      this.auth.logout();
      return;
    }

    this.userApi.getById(id).subscribe({
      next: (profile) => {
        this.user.set(profile);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(this.auth.extractErrorMessage(err));
        this.loading.set(false);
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
