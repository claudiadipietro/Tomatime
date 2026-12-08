import { TestBed } from '@angular/core/testing';
import { TranslateService, provideTranslateService } from '@ngx-translate/core';
import { LanguageService } from './language.service';

describe('LanguageService', () => {
  beforeEach(() => {
    localStorage.removeItem('tomatime.language');
    TestBed.configureTestingModule({
      providers: [provideTranslateService({ fallbackLang: 'en', lang: 'en' })],
    });
  });

  afterEach(() => {
    localStorage.removeItem('tomatime.language');
    vi.restoreAllMocks();
  });

  it('initializes with the stored supported language instead of the browser language', async () => {
    localStorage.setItem('tomatime.language', 'es');
    vi.spyOn(navigator, 'language', 'get').mockReturnValue('en-US');
    const service = TestBed.inject(LanguageService);
    await service.initialize();
    expect(service.currentLanguage()).toBe('es');
    expect(document.documentElement.lang).toBe('es');
  });

  it.each([
    ['es-ES', 'es'],
    ['fr-FR', 'en'],
  ] as const)('uses browser language %s when stored language is invalid', async (browser, expected) => {
    localStorage.setItem('tomatime.language', 'unsupported');
    vi.spyOn(navigator, 'language', 'get').mockReturnValue(browser);
    const service = TestBed.inject(LanguageService);
    await service.initialize();
    expect(service.currentLanguage()).toBe(expected);
    expect(document.documentElement.lang).toBe(expected);
  });

  it('switches language and updates document metadata', async () => {
    const languageService = TestBed.inject(LanguageService);
    const translate = TestBed.inject(TranslateService);

    translate.setTranslation(
      'en',
      {
        app: {
          title: 'Tomatime | Focus timer',
          description: 'Organize focused work sessions.',
        },
      },
      true,
    );
    translate.setTranslation(
      'es',
      {
        app: {
          title: 'Tomatime | Temporizador',
          description: 'Organiza tus sesiones de concentración.',
        },
      },
      true,
    );

    await languageService.setLanguage('es');

    expect(languageService.currentLanguage()).toBe('es');
    expect(document.documentElement.lang).toBe('es');
    expect(document.title).toBe('Tomatime | Temporizador');
    expect(document.querySelector<HTMLMetaElement>('meta[name="description"]')?.content).toBe(
      'Organiza tus sesiones de concentración.',
    );
    expect(localStorage.getItem('tomatime.language')).toBe('es');
  });
});
