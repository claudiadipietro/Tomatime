import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { RewardShopService } from './reward-shop.service';

describe('RewardShopService', () => {
  let service: RewardShopService;
  let http: HttpTestingController;
  const state = {
    pomoBalance: 5, pendingExtraBreaks: 0, currentTheme: 'pink',
    pinkUnlocked: true, blueUnlocked: false,
  };

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    service = TestBed.inject(RewardShopService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    delete document.documentElement.dataset['theme'];
  });

  it('marks a failed load and applies the theme on a successful retry', () => {
    service.load().subscribe({ error: () => {} });
    http.expectOne('/api/users/rewards').flush('', { status: 500, statusText: 'Error' });
    expect(service.themeError()).toBe(true);
    service.load().subscribe();
    http.expectOne('/api/users/rewards').flush(state);
    expect(document.documentElement.dataset['theme']).toBe('pink');
    expect(service.themeError()).toBe(false);
    service.reset();
    expect(document.documentElement.dataset['theme']).toBeUndefined();
  });

  it('applies the theme returned by activation and purchase', () => {
    service.activate('pink').subscribe();
    const activate = http.expectOne('/api/users/theme');
    expect(activate.request.method).toBe('PUT');
    expect(activate.request.body).toEqual({ theme: 'pink' });
    activate.flush(state);
    expect(document.documentElement.dataset['theme']).toBe('pink');

    service.purchase(-3, 'operation-id').subscribe();
    const purchase = http.expectOne('/api/rewards/-3/redeem');
    expect(purchase.request.body).toEqual({ operationId: 'operation-id' });
    purchase.flush({ ...state, currentTheme: 'default' });
    expect(document.documentElement.dataset['theme']).toBe('default');
  });
});
