import { test, expect } from '@playwright/test';
import { apiAs, createAccount, login } from './yardimci';

test('obada yazılan mesaj öbür kişide sayfa yenilenmeden görünür', async ({ page, browser }) => {
  const kurucu = await createAccount();
  const uye = await createAccount();
  await login(page, kurucu);
  const oba = await apiAs(page, 'POST', '/api/obalar', { name: `E2E obası ${Date.now()}`, description: 'deneme' });

  const other = await browser.newPage();
  await login(other, uye);
  await apiAs(other, 'POST', `/api/obalar/${oba.id}/join`, {});

  await page.goto(`/e-oba/${oba.id}`);
  await other.goto(`/e-oba/${oba.id}`);
  const input = page.getByPlaceholder(/kanalına yaz/);
  await expect(input).toBeVisible();
  await expect(other.getByPlaceholder(/kanalına yaz/)).toBeVisible();

  const text = `canlı mesaj ${Date.now()}`;
  await input.fill(text);
  await page.getByRole('button', { name: 'Gönder' }).click();

  await expect(page.getByText(text)).toBeVisible();
  await expect(other.getByText(text)).toBeVisible(); // SignalR ile, yenilemeden
  await other.close();
});
