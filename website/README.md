# GAZE Product Website

Static website for **GAZE** built with **Astro**, **TypeScript**, and vanilla CSS — with zero runtime trackers, zero external fonts, and zero Node dependencies in the `.NET` solution (`GAZE.slnx`).

## Prerequisites

- **Node.js 22+** and **npm 10+**

## Local Commands

Run inside `website/`:

```powershell
npm install
npm run dev
npm run build
npm run preview
```

## Deploying Live (Vercel / Cloudflare Pages / GitHub Pages)

The site outputs purely static files to `website/dist/` and automatically picks up Vercel (`VERCEL_PROJECT_PRODUCTION_URL` / `VERCEL_URL`), Cloudflare Pages (`CF_PAGES_URL`), or an explicit `SITE_URL` for canonical links and `/sitemap.xml`:

- **Vercel (recommended):** Import the GitHub repository in Vercel, set **Root Directory** to `website`, keep **Framework Preset** as `Astro` (`npm run build`, output `dist`), and deploy.
- **Cloudflare Pages:** Connect the GitHub repository, set **Root directory** to `website`, build command `npm run build`, output directory `dist`.

See [DESIGN.md](DESIGN.md) for palette tokens, typography, and layout conventions.
