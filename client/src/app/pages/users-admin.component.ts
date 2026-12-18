import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { PagedResponse, UserResponse, UserRole } from '../core/models';
import { UserApiService } from '../core/user-api.service';

@Component({
  selector: 'app-users-admin',
  imports: [FormsModule, DatePipe],
  template: `
    <section class="stack">
      <div class="card">
        <header class="card-header row-between">
          <div>
            <h1>Users Overview</h1>
            <p class="muted">Admin directory with pagination, search, role/status filters, and soft delete.</p>
          </div>
          <button
            type="button"
            class="btn btn-primary"
            (click)="showCreate.set(!showCreate())"
          >
            {{ showCreate() ? 'Close Form' : '+ Create User' }}
          </button>
        </header>

        @if (showCreate()) {
          <form class="create-panel form" (ngSubmit)="onCreateUser()">
            <h2>Create User Account</h2>
            <div class="grid-2">
              <label class="field">
                <span>First name</span>
                <input type="text" name="cFirst" [(ngModel)]="newFirstName" required placeholder="Jane" />
              </label>
              <label class="field">
                <span>Last name</span>
                <input type="text" name="cLast" [(ngModel)]="newLastName" required placeholder="Doe" />
              </label>
            </div>

            <div class="grid-3">
              <label class="field">
                <span>Email</span>
                <input type="email" name="cEmail" [(ngModel)]="newEmail" required placeholder="jane@medifox.local" />
              </label>
              <label class="field">
                <span>Password (16+ chars, A-z, 0-9, symbol)</span>
                <input
                  type="password"
                  name="cPassword"
                  [(ngModel)]="newPassword"
                  required
                  minlength="16"
                  placeholder="Strong!Password2026#"
                />
              </label>
              <label class="field">
                <span>Role</span>
                <select name="cRole" [(ngModel)]="newRole">
                  <option value="User">User</option>
                  <option value="Admin">Admin</option>
                </select>
              </label>
            </div>

            @if (createError()) {
              <div class="alert alert-error" role="alert">{{ createError() }}</div>
            }

            <div class="btn-group">
              <button type="submit" class="btn btn-primary" [disabled]="creating()">
                {{ creating() ? 'Creating…' : 'Create User' }}
              </button>
            </div>
          </form>
        }

        <form class="filters" (ngSubmit)="applyFilters()">
          <input
            type="search"
            name="search"
            [(ngModel)]="search"
            placeholder="Search name or email…"
            aria-label="Search users"
          />

          <select name="roleFilter" [(ngModel)]="roleFilter" (ngModelChange)="applyFilters()" aria-label="Filter by role">
            <option value="">All roles</option>
            <option value="Admin">Admin</option>
            <option value="User">User</option>
          </select>

          <select name="statusFilter" [(ngModel)]="statusFilter" (ngModelChange)="applyFilters()" aria-label="Filter by status">
            <option value="">All statuses</option>
            <option value="true">Active</option>
            <option value="false">Deactivated</option>
          </select>

          <select name="pageSize" [(ngModel)]="pageSize" (ngModelChange)="applyFilters()" aria-label="Page size">
            <option [ngValue]="5">5 / page</option>
            <option [ngValue]="10">10 / page</option>
            <option [ngValue]="25">25 / page</option>
          </select>

          <button type="submit" class="btn btn-secondary">Search</button>
        </form>

        @if (error()) {
          <div class="alert alert-error" role="alert">{{ error() }}</div>
        }
        @if (notice()) {
          <div class="alert alert-success" role="status">{{ notice() }}</div>
        }

        @if (loading()) {
          <p class="muted">Loading users…</p>
        } @else if (paged(); as data) {
          @if (data.items.length === 0) {
            <p class="muted empty-state">No users matched the current filters.</p>
          } @else {
            <div class="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Name</th>
                    <th>Email</th>
                    <th>Role</th>
                    <th>Status</th>
                    <th>Created</th>
                    <th class="align-right">Action</th>
                  </tr>
                </thead>
                <tbody>
                  @for (u of data.items; track u.id) {
                    <tr>
                      <td><strong>{{ u.firstName }} {{ u.lastName }}</strong></td>
                      <td>{{ u.email }}</td>
                      <td>
                        <span class="badge" [class.badge-admin]="u.role === 'Admin'">
                          {{ u.role }}
                        </span>
                      </td>
                      <td>
                        <span class="status-dot" [class.active]="u.isActive"></span>
                        {{ u.isActive ? 'Active' : 'Inactive' }}
                      </td>
                      <td class="muted small">{{ u.createdAtUtc | date: 'short' }}</td>
                      <td class="align-right">
                        @if (!u.isActive) {
                          <span class="muted small">Deactivated</span>
                        } @else if (u.id === auth.currentUserId()) {
                          <span class="muted small" title="Admins cannot deactivate themselves">Current Admin</span>
                        } @else {
                          <button
                            type="button"
                            class="btn btn-danger btn-sm"
                            [disabled]="busyUserId() === u.id"
                            (click)="onDeactivate(u)"
                          >
                            {{ busyUserId() === u.id ? 'Working…' : 'Deactivate' }}
                          </button>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }

          <footer class="pagination">
            <span class="muted small">
              Showing page {{ data.totalPages === 0 ? 0 : data.page }} of {{ data.totalPages }}
              ({{ data.totalCount }} {{ data.totalCount === 1 ? 'user' : 'users' }})
            </span>
            <div class="btn-group">
              <button
                type="button"
                class="btn btn-secondary btn-sm"
                [disabled]="page <= 1 || loading()"
                (click)="goToPage(page - 1)"
              >
                Previous
              </button>
              <button
                type="button"
                class="btn btn-secondary btn-sm"
                [disabled]="page >= data.totalPages || loading()"
                (click)="goToPage(page + 1)"
              >
                Next
              </button>
            </div>
          </footer>
        }
      </div>
    </section>
  `,
})
export class UsersAdminComponent implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly userApi = inject(UserApiService);

  protected readonly paged = signal<PagedResponse<UserResponse> | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly busyUserId = signal<string | null>(null);

  protected readonly showCreate = signal(false);
  protected readonly creating = signal(false);
  protected readonly createError = signal<string | null>(null);

  protected page = 1;
  protected pageSize = 10;
  protected search = '';
  protected roleFilter: UserRole | '' = '';
  protected statusFilter: '' | 'true' | 'false' = '';

  protected newFirstName = '';
  protected newLastName = '';
  protected newEmail = '';
  protected newPassword = '';
  protected newRole: UserRole = 'User';

  ngOnInit(): void {
    this.loadUsers();
  }

  protected applyFilters(): void {
    this.page = 1;
    this.loadUsers();
  }

  protected goToPage(next: number): void {
    this.page = next;
    this.loadUsers();
  }

  protected onCreateUser(): void {
    this.createError.set(null);
    this.notice.set(null);
    this.creating.set(true);

    this.userApi
      .create({
        email: this.newEmail,
        password: this.newPassword,
        firstName: this.newFirstName,
        lastName: this.newLastName,
        role: this.newRole,
      })
      .subscribe({
        next: (created) => {
          this.creating.set(false);
          this.newFirstName = '';
          this.newLastName = '';
          this.newEmail = '';
          this.newPassword = '';
          this.newRole = 'User';
          this.showCreate.set(false);
          this.notice.set(`Created ${created.role} account for ${created.email}.`);
          this.page = 1;
          this.loadUsers();
        },
        error: (err: unknown) => {
          this.creating.set(false);
          this.createError.set(this.auth.extractErrorMessage(err));
        },
      });
  }

  protected onDeactivate(user: UserResponse): void {
    this.error.set(null);
    this.notice.set(null);
    this.busyUserId.set(user.id);

    this.userApi.deactivate(user.id).subscribe({
      next: () => {
        this.busyUserId.set(null);
        this.notice.set(`Deactivated ${user.email}.`);
        this.loadUsers();
      },
      error: (err: unknown) => {
        this.busyUserId.set(null);
        this.error.set(this.auth.extractErrorMessage(err));
      },
    });
  }

  private loadUsers(): void {
    this.loading.set(true);
    this.error.set(null);

    this.userApi
      .list({
        page: this.page,
        pageSize: this.pageSize,
        search: this.search,
        role: this.roleFilter,
        isActive: this.statusFilter,
      })
      .subscribe({
        next: (data) => {
          this.paged.set(data);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.error.set(this.auth.extractErrorMessage(err));
          this.loading.set(false);
        },
      });
  }
}
