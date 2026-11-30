import { test, expect } from '@playwright/test';
import { createAccount, login, uniqueName, PASSWORD } from './yardimci';

test('kayıt olup giriş yapılır ve çıkılır', async ({ page }) => {
  const username = uniqueName('kayit');
  await page.goto('/auth');
  await page.getByRole('tab', { name: 'Kayıt ol' }).click();
  await page.getByLabel('Kullanıcı adı').fill(username);
  await page.getByLabel('E-posta').fill(`${username}@example.test`);
  await page.getByLabel('Şifre', { exact: true }).fill(PASSWORD);
  await page.getByLabel('Şifre (tekrar)').fill(PASSWORD);
  await page.getByRole('button', { name: 'Hesap oluştur' }).click();
  await expect(page.getByText(/Kayıt başarılı/)).toBeVisible();

  await login(page, username);
  await page.goto('/u/' + username);
  await expect(page.getByRole('heading', { name: username })).toBeVisible();

  await page.getByRole('button', { name: 'Çıkış yap' }).click();
  await expect(page.getByRole('button', { name: 'Çıkış yap' })).toHaveCount(0);
});

test('yanlış şifreyle girilemez', async ({ page }) => {
  const username = await createAccount();
  await page.goto('/auth');
  await page.getByLabel('E-posta ya da kullanıcı adı').fill(username);
  await page.getByLabel('Şifre', { exact: true }).fill('yanlis-sifre');
  await page.locator('form').getByRole('button', { name: 'Giriş yap' }).click();
  await expect(page.getByText('Hatalı kullanıcı adı veya şifre.')).toBeVisible();
});

test('şifre değişince eski şifre geçmez, diğer cihaz çıkar', async ({ page, browser }) => {
  const username = await createAccount();
  const other = await browser.newPage(); // başka bir cihaz (ayrı çerezler)
  await login(other, username);
  await login(page, username);

  await page.goto(`/u/${username}`);
  await page.getByRole('button', { name: 'Şifremi değiştir' }).click();
  await page.getByLabel('Mevcut şifren').fill(PASSWORD);
  await page.getByLabel('Yeni şifre (en az 6 karakter)').fill('Yeni-E2e-Sifre-1');
  await page.getByLabel('Yeni şifre (tekrar)').fill('Yeni-E2e-Sifre-1');
  await page.getByRole('button', { name: 'Şifreyi değiştir' }).click();
  await expect(page.getByText(/Şifren değişti/)).toBeVisible();

  // Bu cihaz açık kalır; öbür cihaz sayfayı yenileyince çıkmış olur
  await page.reload();
  await expect(page.getByRole('button', { name: 'Çıkış yap' })).toBeVisible();
  await other.reload();
  await expect(other.getByRole('button', { name: 'Çıkış yap' })).toHaveCount(0);

  await page.getByRole('button', { name: 'Çıkış yap' }).click();
  await login(page, username, 'Yeni-E2e-Sifre-1');
  await other.close();
});
