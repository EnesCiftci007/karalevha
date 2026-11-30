import { defineConfig, devices } from '@playwright/test';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

/**
 * Uçtan uca testler: gerçek API (ayrı bir e2e veritabanıyla) ve gerçek site, gerçek tarayıcıda.
 *
 * Veritabanı: KARALEVHA_E2E_DB ortam değişkeni (PostgreSQL bağlantı dizesi). Adında "e2e" geçmeli; geliştirme
 * verisine dokunulmasın. Veritabanı yoksa API açılışta kendisi kurar.
 * Tarayıcı: varsayılan Playwright Chromium (`npx playwright install chromium`). Bilgisayardaki Edge ya da
 * Chrome ile çalıştırmak için E2E_CHANNEL=msedge / chrome.
 */
const API_PORT = 5199;
const SITE_PORT = 5179;
const API_URL = `http://localhost:${API_PORT}`;

const db = process.env.KARALEVHA_E2E_DB ?? '';
if (!/database=[^;]*e2e/i.test(db)) {
  throw new Error('KARALEVHA_E2E_DB tanımlı değil ya da veritabanı adında "e2e" geçmiyor (ör. Database=karalevha_e2e).');
}

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  timeout: 30_000,
  expect: { timeout: 8_000 },
  use: {
    baseURL: `http://localhost:${SITE_PORT}`,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'], channel: process.env.E2E_CHANNEL || undefined } },
  ],
  webServer: [
    {
      command: 'dotnet run --project ../Karalevha.API --no-launch-profile',
      url: `${API_URL}/health/hazir`,
      timeout: 180_000,
      reuseExistingServer: false,
      env: {
        // "E2E": geliştiricinin user-secrets'ı (gerçek e-posta anahtarı vb.) yüklenmez
        ASPNETCORE_ENVIRONMENT: 'E2E',
        ASPNETCORE_URLS: API_URL,
        ConnectionStrings__DefaultConnection: db,
        Jwt__Key: 'e2e-test-anahtari-gercek-degil-en-az-otuz-iki-bayt',
        Jwt__Issuer: 'Karalevha.API',
        Jwt__Audience: 'Karalevha.Client',
        Cors__Origins__0: `http://localhost:${SITE_PORT}`,
        RateLimits__Disabled: 'true',
        Storage__Provider: 'local',
        Storage__LocalRoot: join(tmpdir(), 'karalevha-e2e-depo'),
      },
    },
    {
      command: `npx vite --port ${SITE_PORT} --strictPort`,
      url: `http://localhost:${SITE_PORT}`,
      timeout: 60_000,
      reuseExistingServer: false,
      env: { VITE_API_URL: API_URL },
    },
  ],
});
