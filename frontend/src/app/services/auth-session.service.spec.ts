import { TestBed } from '@angular/core/testing';
import { AuthSessionService } from './auth-session.service';

describe('AuthSessionService', () => {
  const key = 'tomatime.auth';
  const response = {
    userId: 7, name: 'Jane', email: 'jane@example.com', accessToken: 'token',
    expiresAt: '2027-01-01T00:00:00.000Z',
  };

  beforeEach(() => {
    sessionStorage.clear();
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-01-01T00:00:00Z'));
    TestBed.configureTestingModule({});
  });

  afterEach(() => {
    sessionStorage.clear();
    vi.useRealTimers();
  });

  it('restores a valid stored session', () => {
    sessionStorage.setItem(key, JSON.stringify({
      user: { id: 7, name: 'Jane', email: 'jane@example.com' },
      accessToken: response.accessToken, expiresAt: response.expiresAt,
    }));
    const service = TestBed.inject(AuthSessionService);
    expect(service.accessToken).toBe('token');
    expect(service.currentUser()?.id).toBe(7);
  });

  it.each([
    '{invalid json',
    JSON.stringify({ user: { id: 7 }, accessToken: 'token', expiresAt: 'invalid' }),
    JSON.stringify({ user: { id: 7 }, accessToken: 'token', expiresAt: '2025-01-01T00:00:00Z' }),
    JSON.stringify({ accessToken: 'token', expiresAt: '2027-01-01T00:00:00Z' }),
  ])('discards an invalid or expired stored session', (stored) => {
    sessionStorage.setItem(key, stored);
    const service = TestBed.inject(AuthSessionService);
    expect(service.accessToken).toBeNull();
    expect(service.currentUser()).toBeNull();
    expect(sessionStorage.getItem(key)).toBeNull();
  });

  it('clears a session when its token expires', () => {
    const service = TestBed.inject(AuthSessionService);
    service.save(response);
    vi.setSystemTime(new Date(response.expiresAt));
    expect(service.accessToken).toBeNull();
    expect(service.currentUser()).toBeNull();
    expect(sessionStorage.getItem(key)).toBeNull();
  });
});
