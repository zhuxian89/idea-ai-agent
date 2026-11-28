import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { chromium, expect } from '@playwright/test';

const require = createRequire(import.meta.url);
const { build } = createRequire(require.resolve('vite'))('esbuild');

test('Antigravity quota section collapses, expands, follows selected model pool, refreshes, and stays within menu bounds', async t => {
  const bundle = await build({
    stdin: {
      resolveDir: fileURLToPath(new URL('../', import.meta.url)),
      loader: 'tsx',
      contents: `
        import React, { useState } from 'react';
        import { createRoot } from 'react-dom/client';
        import { ActionBar } from './src/components/ActionBar';
        import { I18nProvider } from './src/i18n';
        import { bootstrapService } from './src/services/bootstrap';
        bootstrapService.canUseProtectedAPI = () => true;
        window.ideaAgent = { locale: 'zh-CN' };
        window.quotaRequests = [];
        const agents = [
          {
            name: 'codex',
            installed: true,
            available: true,
            protocol: 'codex-sdk',
            default_model_id: 'gpt-5',
            models: [{ id: 'gpt-5', name: 'GPT-5', supportEffort: true }],
            efforts: ['low', 'medium', 'high'],
            default_effort: 'high',
          },
          {
            name: 'antigravity',
            installed: true,
            available: true,
            protocol: 'acp',
            default_model_id: 'gemini-4-neon',
            current_model_id: 'gemini-4-neon',
            default_effort: 'high',
            efforts: ['low', 'medium', 'high'],
            models: [
              { id: 'gemini-4-neon', name: 'Gemini 4 Neon', supportEffort: true },
              { id: 'claude-opus-5.5', name: 'Claude Opus 5.5', supportEffort: true },
            ],
            modes: [{ id: 'default', name: 'default' }],
            current_mode_id: 'default',
          },
        ];
        const original = window.fetch;
        window.fetch = async (url, options) => {
          const text = String(url);
          if (text.includes('/api/agents/antigravity/quota')) {
            window.quotaRequests.push(text);
            const isRefresh = text.includes('refresh=1');
            const nowSec = Math.floor(Date.now() / 1000);
            return Response.json({
              agent: 'antigravity',
              fetched_at: isRefresh ? nowSec : nowSec - 180,
              groups: [
                {
                  id: 'gemini',
                  name: 'Gemini Models',
                  short_name: 'Gemini',
                  models: ['Gemini 4 Neon', 'Gemini 3.8 Flash'],
                  five_hour: {
                    id: 'gemini-5h',
                    name: 'Five Hour Limit Remaining',
                    window: '5h',
                    remaining_fraction: isRefresh ? 0.91 : 0.95,
                    remaining_percent: isRefresh ? 91 : 95,
                    reset_at_unix: nowSec + 5400,
                  },
                  weekly: {
                    id: 'gemini-weekly',
                    name: 'Weekly Limit Remaining',
                    window: 'weekly',
                    remaining_fraction: 0.75,
                    remaining_percent: 75,
                    reset_at_unix: nowSec + 4 * 86400,
                  },
                },
                {
                  id: 'claude_gpt',
                  name: 'Claude and GPT models',
                  short_name: 'Claude & GPT',
                  models: ['Claude Opus 5.5', 'Claude Sonnet 5.5', 'GPT-OSS 120B'],
                  five_hour: {
                    id: '3p-5h',
                    name: 'Five Hour Limit Remaining',
                    window: '5h',
                    remaining_fraction: 0.12,
                    remaining_percent: 12,
                    reset_at_unix: nowSec + 3600,
                  },
                  weekly: {
                    id: '3p-weekly',
                    name: 'Weekly Limit Remaining',
                    window: 'weekly',
                    remaining_fraction: 0,
                    remaining_percent: 0,
                    reset_at_unix: nowSec + 2 * 86400,
                  },
                },
              ],
            });
          }
          if (text.includes('/api/agents')) {
            return Response.json({ agents, shells: [] });
          }
          if (text.includes('/api/')) {
            return Response.json([]);
          }
          return original(url, options);
        };
        function App() {
          const [session] = useState({
            key: 's1',
            type: 'chat',
            agent: 'antigravity',
            model: 'gemini-4-neon',
            mode: 'default',
            effort: 'high',
          });
          return (
            <I18nProvider>
              <main className={location.search ? 'idea-workbench' : ''} style={{ padding: 16, paddingTop: 420 }}>
                <ActionBar
                  compactWorkbench={!!location.search}
                  status="connected"
                  currentRootId="root"
                  currentSession={session}
                />
              </main>
            </I18nProvider>
          );
        }
        createRoot(document.getElementById('root')).render(<App />);
      `,
    },
    bundle: true,
    write: false,
    outdir: '/tmp/antigravity-quota-test',
    format: 'iife',
    jsx: 'automatic',
    loader: { '.woff': 'dataurl', '.woff2': 'dataurl', '.ttf': 'dataurl' },
    define: { 'process.env.NODE_ENV': '"production"', 'import.meta.env.VITE_NATIVE_PLATFORM': '""' },
  });

  let browser;
  try {
    browser = await chromium.launch({ headless: true });
  } catch {
    browser = await chromium.launch({ headless: true, channel: 'chrome' });
  }
  t.after(() => browser.close());

  for (const [name, width, compact] of [['remote-phone', 375, false], ['plugin', 420, true], ['remote-desktop', 1280, false]]) {
    await t.test(name, async t => {
      const context = await browser.newContext({ viewport: { width, height: 850 } });
      t.after(() => context.close());
      const page = await context.newPage();
      page.setDefaultTimeout(5000);
      const errors = [];
      page.on('pageerror', err => errors.push(err.message));

      await page.route('http://quota.test/**', route => {
        const pathname = new URL(route.request().url()).pathname;
        if (pathname.startsWith('/assets/agents/')) {
          return route.fulfill({
            contentType: pathname.endsWith('.png') ? 'image/png' : 'image/svg+xml',
            body: readFileSync(new URL('../public' + pathname, import.meta.url)),
          });
        }
        return route.fulfill({
          contentType: 'text/html',
          body: '<!doctype html><html data-theme="dark"><body><div id="root"></div></body></html>',
        });
      });

      await page.goto('http://quota.test/' + (compact ? '?plugin' : ''));
      await page.addStyleTag({
        content: ['index.css', 'ide.css']
          .map(file => readFileSync(new URL('../src/' + file, import.meta.url), 'utf8').replace(/^@(?:import|source)\s[^\n]*$/gm, ''))
          .join('\n'),
      });
      for (const file of bundle.outputFiles.filter(item => item.path.endsWith('.css'))) {
        await page.addStyleTag({ content: file.text });
      }
      await page.addScriptTag({ content: bundle.outputFiles.find(item => item.path.endsWith('.js')).text });

      const trigger = page.locator('[data-onboarding="agent-selector"] > button');
      await trigger.click();

      const menu = page.locator('[data-agent-menu]');
      if (!compact) {
        await menu.locator('[data-agent-row="antigravity"] > button').first().click();
      }

      const quotaHeader = menu.locator('[data-antigravity-quota] .agy-quota-header');
      await expect(quotaHeader).toBeVisible();
      await expect(quotaHeader).toHaveAttribute('aria-expanded', 'false');
      await expect(quotaHeader).toContainText('5h 95%');
      await expect(quotaHeader).toContainText('周 75%');

      // Expand quota section
      await quotaHeader.click();
      await expect(quotaHeader).toHaveAttribute('aria-expanded', 'true');
      await expect(menu.locator('[data-quota-pool="gemini"]')).toHaveAttribute('data-active', 'true');
      await expect(menu.locator('[data-quota-pool="claude_gpt"]')).toHaveAttribute('data-active', 'false');

      // Ensure no horizontal overflow inside menu
      const bounds = await menu.boundingBox();
      assert.ok(bounds.x >= 0 && bounds.x + bounds.width <= width, JSON.stringify(bounds));
      assert.equal(await menu.evaluate(el => el.scrollWidth > el.clientWidth), false);

      // Refresh button updates quota without collapsing section
      await menu.locator('.agy-quota-refresh-btn').click();
      await expect(quotaHeader).toHaveAttribute('aria-expanded', 'true');
      await expect(menu.locator('[data-quota-pool="gemini"]')).toContainText('91%');
      const requests = await page.evaluate(() => window.quotaRequests);
      assert.ok(requests.some(req => req.includes('refresh=1')), JSON.stringify(requests));

      // Switch model to Claude Opus 5.5 -> active pool switches to claude_gpt and collapsed summary reflects it
      await menu.getByRole('button', { name: 'Claude Opus 5.5', exact: true }).click();
      await expect(menu.locator('[data-quota-pool="claude_gpt"]')).toHaveAttribute('data-active', 'true');
      await expect(menu.locator('[data-quota-pool="gemini"]')).toHaveAttribute('data-active', 'false');
      await expect(menu.locator('[data-quota-pool="claude_gpt"]')).toContainText('1h后重置');

      await quotaHeader.locator('.agy-quota-title').click();
      await expect(quotaHeader).toHaveAttribute('aria-expanded', 'false');
      await expect(quotaHeader).toContainText('5h 12%');
      await expect(quotaHeader).toContainText('周 0%');

      // Switching to Codex hides Antigravity quota section
      await menu.locator('[data-agent-row="codex"] > button').first().click();
      await expect(menu.locator('[data-antigravity-quota]')).toHaveCount(0);
      assert.deepEqual(errors, []);
    });
  }
});
