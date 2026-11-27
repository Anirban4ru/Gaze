# GAZE Product Website

Static website for **GAZE** built with **Astro**, **TypeScript**, and vanilla CSS — with zero runtime trackers, zero external fonts, zero remote APIs, and zero Node dependencies in the `.NET` solution (`GAZE.slnx`).

## Prerequisites

- **Node.js 22+** and **npm 10+**

## Commands

Run inside `website/`:

```powershell
npm install
npm run dev
npm run build
npm run preview
```

Set `SITE_URL` before production builds to populate `<link rel="canonical">` and `/sitemap.xml`:

```powershell
$env:SITE_URL = "https://your-domain.example"
npm run build
```

See [DESIGN.md](DESIGN.md) for palette tokens, typography, and layout conventions.
