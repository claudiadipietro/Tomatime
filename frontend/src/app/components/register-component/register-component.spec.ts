import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter, Router } from '@angular/router';
import { provideTranslateService } from '@ngx-translate/core';
import { RegisterComponent } from './register-component';

describe('RegisterComponent', () => {
  let component: RegisterComponent;
  let fixture: ComponentFixture<RegisterComponent>;
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [RegisterComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        provideTranslateService({ fallbackLang: 'en', lang: 'en' }),
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(RegisterComponent);
    component = fixture.componentInstance;
    http = TestBed.inject(HttpTestingController);
    await fixture.whenStable();
  });

  afterEach(() => {
    http.verify();
    sessionStorage.clear();
  });

  it('requires matching passwords before registration', () => {
    component.form.setValue({
      name: 'Jane Doe',
      email: 'jane@example.com',
      password: 'secure-password',
      confirmPassword: 'different-password',
    });

    expect(component.form.invalid).toBe(true);
    expect(component.passwordsDoNotMatch).toBe(false);

    component.form.controls.confirmPassword.markAsTouched();

    expect(component.passwordsDoNotMatch).toBe(true);
  });

  it('does not send an invalid form', () => {
    component.submit();
    expect(component.form.controls.email.touched).toBe(true);
    expect(component.isSubmitting).toBe(false);
    http.expectNone('/api/auth/register');
  });

  it('registers trimmed details and navigates to the home page', () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    component.form.setValue({
      name: ' Jane Doe ', email: 'jane@example.com', password: 'secure-password',
      confirmPassword: 'secure-password',
    });
    component.submit();
    expect(component.isSubmitting).toBe(true);
    const request = http.expectOne('/api/auth/register');
    expect(request.request.body).toEqual({
      name: 'Jane Doe', email: 'jane@example.com', password: 'secure-password',
    });
    request.flush({
      userId: 7, name: 'Jane Doe', email: 'jane@example.com', accessToken: 'token',
      expiresAt: new Date(Date.now() + 60_000).toISOString(),
    });
    expect(component.isSubmitting).toBe(false);
    expect(navigate).toHaveBeenCalledWith(['/home']);
  });

  it.each([
    [409, 'auth.errors.emailExists'],
    [400, 'auth.errors.invalidRegistration'],
    [500, 'auth.errors.generic'],
  ])('shows the corresponding error for registration status %i', (status, errorKey) => {
    component.form.setValue({
      name: 'Jane Doe', email: 'jane@example.com', password: 'secure-password',
      confirmPassword: 'secure-password',
    });
    component.submit();
    http.expectOne('/api/auth/register').flush('', { status, statusText: 'Error' });
    expect(component.errorKey).toBe(errorKey);
    expect(component.isSubmitting).toBe(false);
  });
});
