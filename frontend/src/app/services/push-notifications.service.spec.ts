import { DOCUMENT } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { SwPush } from '@angular/service-worker';
import { of, throwError } from 'rxjs';
import { PushNotificationsService } from './push-notifications.service';

describe('PushNotificationsService', () => {
  const endpoint = 'https://push.example.test/device';
  const publicKey = 'AQID';
  let service: PushNotificationsService;
  let subscription: ReturnType<typeof createSubscription> | null;
  let http: {
    get: ReturnType<typeof vi.fn>;
    post: ReturnType<typeof vi.fn>;
    put: ReturnType<typeof vi.fn>;
  };
  let push: { isEnabled: boolean; requestSubscription: ReturnType<typeof vi.fn> };
  let permission: { permission: string; requestPermission: ReturnType<typeof vi.fn> };
  let getRegistration: ReturnType<typeof vi.fn>;

  function createSubscription(key: number[] = [1, 2, 3]) {
    return {
      endpoint,
      options: { applicationServerKey: new Uint8Array(key).buffer },
      toJSON: () => ({ endpoint, keys: { p256dh: 'public', auth: 'secret' } }),
      unsubscribe: vi.fn().mockResolvedValue(true),
    };
  }

  beforeEach(() => {
    subscription = null;
    http = {
      get: vi.fn().mockReturnValue(of({ publicKey })),
      post: vi.fn().mockReturnValue(of({ registered: true })),
      put: vi.fn().mockReturnValue(of(undefined)),
    };
    push = { isEnabled: true, requestSubscription: vi.fn() };
    permission = { permission: 'granted', requestPermission: vi.fn().mockResolvedValue('granted') };
    getRegistration = vi.fn().mockImplementation(async () => ({
      pushManager: { getSubscription: async () => subscription },
    }));
    TestBed.configureTestingModule({
      providers: [
        { provide: HttpClient, useValue: http },
        { provide: SwPush, useValue: push },
        { provide: DOCUMENT, useValue: {
          defaultView: { Notification: permission, PushManager: {}, navigator: { serviceWorker: { getRegistration } } },
          documentElement: { lang: 'es' },
        } },
      ],
    });
    service = TestBed.inject(PushNotificationsService);
  });

  it('reports unsupported devices and does not request permission', async () => {
    push.isEnabled = false;
    expect(service.supported).toBe(false);
    await expect(service.subscribe()).rejects.toThrow('not supported');
    expect(permission.requestPermission).not.toHaveBeenCalled();
  });

  it('only reports registered when the server and notification permission agree', async () => {
    expect(await service.registered()).toBe(false);
    expect(http.post).not.toHaveBeenCalled();
    subscription = createSubscription();
    http.post.mockReturnValueOnce(of({ registered: false }));
    expect(await service.registered()).toBe(false);
    permission.permission = 'denied';
    expect(await service.registered()).toBe(false);
    permission.permission = 'granted';
    expect(await service.registered()).toBe(true);
    expect(http.post).toHaveBeenCalledWith('/api/push/status', { endpoint });
    expect(http.get).toHaveBeenCalledWith('/api/push/key');
  });

  it('rejects denied permission without registering a subscription', async () => {
    permission.requestPermission.mockResolvedValue('denied');
    await expect(service.subscribe()).rejects.toMatchObject({ name: 'NotAllowedError' });
    expect(http.get).not.toHaveBeenCalled();
    expect(push.requestSubscription).not.toHaveBeenCalled();
  });

  it('registers a new subscription with its keys and language', async () => {
    push.requestSubscription.mockResolvedValue(createSubscription());
    await service.subscribe();
    expect(push.requestSubscription).toHaveBeenCalledWith({ serverPublicKey: publicKey });
    expect(http.put).toHaveBeenCalledWith('/api/push/subscription', {
      endpoint, p256dh: 'public', auth: 'secret', language: 'es',
    });
  });

  it('reuses a subscription with the current key', async () => {
    subscription = createSubscription();
    await service.subscribe();
    expect(push.requestSubscription).not.toHaveBeenCalled();
    expect(http.post).not.toHaveBeenCalled();
    expect(http.put).toHaveBeenCalledOnce();
  });

  it('replaces a subscription when the server key has changed', async () => {
    const old = createSubscription([4, 5, 6]);
    subscription = old;
    push.requestSubscription.mockResolvedValue(createSubscription());
    await service.subscribe();
    expect(http.post).toHaveBeenCalledWith('/api/push/unsubscribe', { endpoint });
    expect(old.unsubscribe).toHaveBeenCalledOnce();
    expect(push.requestSubscription).toHaveBeenCalledWith({ serverPublicKey: publicKey });
    expect(http.put).toHaveBeenCalledOnce();
  });

  it('does not unsubscribe locally if the server removal fails', async () => {
    subscription = createSubscription();
    http.post.mockReturnValue(throwError(() => new Error('network error')));
    await expect(service.unsubscribe()).rejects.toThrow('network error');
    expect(subscription.unsubscribe).not.toHaveBeenCalled();
  });

  it('reports local unsubscribe failures and does nothing without a subscription', async () => {
    await service.unsubscribe();
    expect(http.post).not.toHaveBeenCalled();
    subscription = createSubscription();
    subscription.unsubscribe.mockResolvedValue(false);
    await expect(service.unsubscribe()).rejects.toThrow('Failed to unsubscribe');
  });

  it('rejects incomplete subscription data rather than sending it', async () => {
    push.requestSubscription.mockResolvedValue({ toJSON: () => ({ endpoint, keys: {} }) });
    await expect(service.subscribe()).rejects.toThrow('Invalid push subscription');
    expect(http.put).not.toHaveBeenCalled();
  });
});
