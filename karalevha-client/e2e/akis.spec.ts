import { test, expect } from '@playwright/test';
import { createAccount, login } from './yardimci';

test('gönderi paylaşılır ve akışta görünür', async ({ page }) => {
  await login(page, await createAccount());
  await page.goto('/akis');
  const text = `Uçtan uca deneme ${Date.now()}`;
  await page.getByLabel('Yeni gönderi').fill(text);
  await page.getByRole('button', { name: 'Paylaş' }).click();
  await expect(page.getByText(text)).toBeVisible();

  await page.reload(); // kaydedildi mi
  await expect(page.getByText(text)).toBeVisible();
});

test('girişsiz ziyaretçi akışı okur ama yazamaz', async ({ page }) => {
  await page.goto('/akis');
  await expect(page.getByRole('heading').first()).toBeVisible();
  await expect(page.getByLabel('Yeni gönderi')).toHaveCount(0);
});
