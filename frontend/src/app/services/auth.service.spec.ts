import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { AuthService } from './auth.service';
import { AuthSessionService } from './auth-session.service';
import { AuthResponse } from '../models/auth.models';

describe('AuthService', () => {
  let authService: AuthService;
  let authSession: AuthSessionService;
  let httpTestingController: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });

    authService = TestBed.inject(AuthService);
    authSession = TestBed.inject(AuthSessionService);
    httpTestingController = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpTestingController.verify());

  it('sends the backend registration payload and stores the returned session', () => {
    const request = {
      name: 'Jane Doe',
      email: 'jane@example.com',
      password: 'secure-password',
    };
    const response: AuthResponse = {
      userId: 7,
      name: request.name,
      email: request.email,
      accessToken: 'jwt-token',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    };

    authService.register(request).subscribe();

    const httpRequest = httpTestingController.expectOne('/api/auth/register');
    expect(httpRequest.request.method).toBe('POST');
    expect(httpRequest.request.body).toEqual(request);
    httpRequest.flush(response);

    expect(authSession.currentUser()).toEqual({
      id: 7,
      name: 'Jane Doe',
      email: 'jane@example.com',
    });
    expect(authSession.accessToken).toBe('jwt-token');
    expect(JSON.parse(sessionStorage.getItem('tomatime.auth') ?? '{}').accessToken).toBe(
      'jwt-token',
    );
  });

  it('sends the backend login payload', () => {
    const request = { email: 'jane@example.com', password: 'secure-password' };

    authService.login(request).subscribe();

    const httpRequest = httpTestingController.expectOne('/api/auth/login');
    expect(httpRequest.request.method).toBe('POST');
    expect(httpRequest.request.body).toEqual(request);
    expect(httpRequest.request.withCredentials).toBe(true);
    httpRequest.flush({
      userId: 7,
      name: 'Jane Doe',
      email: request.email,
      accessToken: 'jwt-token',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    });
  });

  it('restores a closed PWA session through the refresh cookie', () => {
    authService.restoreSession().subscribe();

    const request = httpTestingController.expectOne('/api/auth/refresh');
    expect(request.request.withCredentials).toBe(true);
    request.flush({
      userId: 7,
      name: 'Jane Doe',
      email: 'jane@example.com',
      accessToken: 'renewed-jwt',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    });

    expect(authSession.accessToken).toBe('renewed-jwt');
  });

  it('shares an in-flight refresh and permits a later refresh', () => {
    const tokens: string[] = [];
    authService.refreshSession().subscribe((response) => tokens.push(response.accessToken));
    authService.refreshSession().subscribe((response) => tokens.push(response.accessToken));
    const refresh = httpTestingController.expectOne('/api/auth/refresh');
    expect(refresh.request.headers.get('X-Tomatime-Refresh')).toBe('1');
    refresh.flush({
      userId: 7, name: 'Jane', email: 'jane@example.com', accessToken: 'renewed',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    });
    expect(tokens).toEqual(['renewed', 'renewed']);
    authService.refreshSession().subscribe();
    httpTestingController.expectOne('/api/auth/refresh').flush({
      userId: 7, name: 'Jane', email: 'jane@example.com', accessToken: 'next',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    });
  });

  it('clears local state when logout fails', () => {
    authSession.save({
      userId: 7, name: 'Jane', email: 'jane@example.com', accessToken: 'token',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    });
    authService.logout().subscribe({ error: () => {} });
    const request = httpTestingController.expectOne('/api/auth/logout');
    expect(request.request.withCredentials).toBe(true);
    request.flush('', { status: 500, statusText: 'Server Error' });
    expect(authSession.accessToken).toBeNull();
    expect(authSession.currentUser()).toBeNull();
  });

  it('clears the session when restoration fails', () => {
    let completed = false;
    authService.restoreSession().subscribe({ complete: () => completed = true });
    httpTestingController.expectOne('/api/auth/refresh').flush('', {
      status: 401, statusText: 'Unauthorized',
    });
    expect(completed).toBe(true);
    expect(authSession.currentUser()).toBeNull();
  });
});
