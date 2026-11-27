import { defineConfig } from 'astro/config';

// Set SITE_URL in the deployment environment for canonical URLs and sitemap generation.
const SITE_URL = process.env.SITE_URL || 'https://example.com';

export default defineConfig({
  site: SITE_URL,
  output: 'static',
  build: {
    assets: '_assets'
  }
});
