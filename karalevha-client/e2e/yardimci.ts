import { expect, request, type Page } from '@playwright/test';

export const API = 'http://localhost:5199';
export const PASSWORD = 'E2e-Test-Sifre-2026';

export const uniqueName = (prefix = 'e2e') => `${prefix}_${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;

/** API üzerinden hesap açar (arayüzden kayıt ayrı bir testte sınanıyor) */
export async function createAccount(username = uniqueName()) {
  const ctx = await request.newContext({ baseURL: API, extraHTTPHeaders: { 'X-KaraLevha': '1' } });
  const res = await ctx.post('/api/auth/register', { data: { username, email: `${username}@example.test`, password: PASSWORD } });
  expect(res.ok(), await res.text()).toBeTruthy();
  await ctx.dispose();
  return username;
}

/** Arayüzden giriş yapar ve oturumun açıldığını bekler */
export async function login(page: Page, username: string, password = PASSWORD) {
  await page.goto('/auth');
  await page.getByLabel('E-posta ya da kullanıcı adı').fill(username);
  await page.getByLabel('Şifre', { exact: true }).fill(password);
  await page.locator('form').getByRole('button', { name: 'Giriş yap' }).click();
  await expect(page.getByRole('button', { name: 'Çıkış yap' })).toBeVisible();
}

/** Giriş yapmış kişinin oturumuyla API isteği (test verisi kurmak için) */
export async function apiAs(page: Page, method: 'POST' | 'PUT', path: string, data: unknown) {
  const res = await page.request.fetch(`${API}${path}`, { method, data, headers: { 'X-KaraLevha': '1' } });
  expect(res.ok(), await res.text()).toBeTruthy();
  return res.json();
}
