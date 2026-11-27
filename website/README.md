# GAZE Product Website

Official web showcase for **GAZE**, built with **Next.js (App Router)**, **React**, **TypeScript**, **Tailwind CSS**, and **Framer Motion** — with self-hosted fonts, zero third-party analytics, and zero dependencies on the `.NET` solution (`GAZE.slnx`).

## Prerequisites

- **Node.js 22+** and **npm 10+**

## Local Commands

Run inside `website/`:

```powershell
npm install
npm run dev
npm run build
npm run start
```

## Deploying Live (Vercel)

1. Import this GitHub repository on [Vercel](https://vercel.com/).
2. Set **Root Directory** to `website`.
3. Keep the auto-detected **Next.js** preset (`npm run build`).
4. Deploy.

Canonical metadata and `/sitemap.xml` automatically resolve from `SITE_URL` or Vercel's `VERCEL_PROJECT_PRODUCTION_URL` / `VERCEL_URL` environment variables.

See [DESIGN.md](DESIGN.md) for theme palette, glassmorphism hierarchy, and typography guidelines.
