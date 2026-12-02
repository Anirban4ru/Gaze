import type { Metadata } from 'next';
import type { ReactNode } from 'react';
import '@fontsource-variable/plus-jakarta-sans';
import '@fontsource-variable/jetbrains-mono';
import './globals.css';
import { getSiteUrl } from '@/lib/constants';
import { MotionProvider } from '@/components/MotionProvider';
import { Analytics } from '@vercel/analytics/next';
import { Header } from '@/components/Header';
import { Footer } from '@/components/Footer';
import { Analytics } from '@vercel/analytics/next';

const siteUrl = getSiteUrl();

export const metadata: Metadata = {
  metadataBase: new URL(siteUrl),
  title: 'GAZE — Automatic Screen Privacy for Windows',
  description:
    'GAZE blurs your Windows screen the moment you look away or someone steps behind you. 100% offline, open source, and free.',
  icons: {
    icon: '/favicon.svg'
  },
  openGraph: {
    type: 'website',
    title: 'GAZE — Automatic Screen Privacy for Windows',
    description:
      'GAZE blurs your Windows screen the moment you look away or someone steps behind you. 100% offline, open source, and free.',
    images: [{ url: '/og-image.png', width: 1280, height: 640 }]
  },
  twitter: {
    card: 'summary_large_image',
    title: 'GAZE — Automatic Screen Privacy for Windows',
    description:
      'GAZE blurs your Windows screen the moment you look away or someone steps behind you. 100% offline, open source, and free.',
    images: ['/og-image.png']
  }
};

export default function RootLayout({ children }: { children: ReactNode }) {
  return (
    <html lang="en" className="dark">
      <body className="flex min-h-screen flex-col bg-[#161719] text-[#FFFFE3] antialiased selection:bg-[#6D8196]/40 selection:text-[#FFFFE3]">
        <a
          href="#main-content"
          className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-50 focus:rounded-lg focus:bg-[#FFFFE3] focus:px-4 focus:py-2 focus:text-sm focus:font-bold focus:text-[#161719]"
        >
          Skip to content
        </a>
        <MotionProvider>
          <Header />
          <main id="main-content" className="flex-1">
            {children}
          </main>
          <Footer />
        </MotionProvider>
        <Analytics />
      </body>
    </html>
  );
}
