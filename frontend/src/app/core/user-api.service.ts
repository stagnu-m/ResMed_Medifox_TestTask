import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ChangePasswordRequest,
  CreateUserRequest,
  PagedResponse,
  UpdateUserRequest,
  UserQueryParams,
  UserResponse,
} from './models';

@Injectable({ providedIn: 'root' })
export class UserApiService {
  private readonly http = inject(HttpClient);

  getById(id: string): Observable<UserResponse> {
    return this.http.get<UserResponse>(`/api/users/${encodeURIComponent(id)}`);
  }

  list(query: UserQueryParams): Observable<PagedResponse<UserResponse>> {
    let params = new HttpParams()
      .set('page', String(query.page))
      .set('pageSize', String(query.pageSize));

    if (query.search?.trim()) {
      params = params.set('search', query.search.trim());
    }
    if (query.role) {
      params = params.set('role', query.role);
    }
    if (query.isActive === 'true' || query.isActive === 'false') {
      params = params.set('isActive', query.isActive);
    }

    return this.http.get<PagedResponse<UserResponse>>('/api/users', { params });
  }

  create(request: CreateUserRequest): Observable<UserResponse> {
    return this.http.post<UserResponse>('/api/users', request);
  }

  update(id: string, request: UpdateUserRequest): Observable<UserResponse> {
    return this.http.put<UserResponse>(`/api/users/${encodeURIComponent(id)}`, request);
  }

  changePassword(id: string, request: ChangePasswordRequest): Observable<void> {
    return this.http.put<void>(`/api/users/${encodeURIComponent(id)}/password`, request);
  }

  deactivate(id: string): Observable<void> {
    return this.http.delete<void>(`/api/users/${encodeURIComponent(id)}`);
  }
}
