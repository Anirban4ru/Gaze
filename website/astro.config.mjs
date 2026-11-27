import { defineConfig } from 'astro/config';

const vercelHost = process.env.VERCEL_PROJECT_PRODUCTION_URL || process.env.VERCEL_URL;
const cloudflareUrl = process.env.CF_PAGES_URL;
const SITE_URL =
  process.env.SITE_URL ||
  (vercelHost ? `https://${vercelHost}` : '') ||
  cloudflareUrl ||
  'https://example.com';

export default defineConfig({
  site: SITE_URL,
  output: 'static',
  build: {
    assets: '_assets'
  }
});
