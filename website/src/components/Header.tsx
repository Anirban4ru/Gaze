'use client';

import { useState, useEffect } from 'react';
import Link from 'next/link';
import { AnimatePresence, motion } from 'framer-motion';
import { Download, Menu, X } from 'lucide-react';
import { REPO_URL, VERSION } from '@/lib/constants';

const navLinks = [
  { href: '/#how-it-works', label: 'How it works' },
  { href: '/#showcase', label: 'Showcase' },
  { href: '/#privacy', label: 'Privacy' },
  { href: '/#faq', label: 'FAQ' }
];

export function Header() {
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false);
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  return (
    <header className="sticky top-0 z-50 border-b border-[#A0522D]/25 bg-[#0b0908]/85 backdrop-blur-xl">
      <div className="mx-auto flex h-16 max-w-6xl items-center justify-between px-4 sm:px-6 lg:px-8">
        <Link
          href="/"
          className="inline-flex items-center gap-2.5 text-[#F5F5DC] transition hover:opacity-90"
          aria-label="GAZE home"
        >
          <img
            src="/favicon.svg"
            alt=""
            width={30}
            height={30}
            className="rounded-lg ring-1 ring-[#F4A460]/30"
          />
          <span className="text-base font-bold tracking-tight text-[#F5F5DC]">GAZE</span>
          <span className="hidden rounded-full border border-[#A0522D]/45 bg-[#A0522D]/20 px-2 py-0.5 font-mono text-[11px] font-medium text-[#F4A460] sm:inline-block">
            v{VERSION}
          </span>
        </Link>

        <nav className="hidden items-center gap-7 md:flex" aria-label="Primary navigation">
          {navLinks.map((item) => (
            <a
              key={item.href}
              href={item.href}
              className="text-sm font-medium text-[#c7baa8] transition-colors hover:text-[#F5F5DC]"
            >
              {item.label}
            </a>
          ))}
        </nav>

        <div className="flex items-center gap-3">
          <a
            href={REPO_URL}
            target="_blank"
            rel="noopener noreferrer"
            className="hidden items-center gap-1.5 rounded-lg border border-[#A0522D]/45 bg-[#161210] px-3 py-1.5 text-sm font-medium text-[#F5F5DC] transition hover:border-[#F4A460]/50 hover:bg-[#221a16] md:inline-flex"
          >
            <svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
              <path d="M12 0C5.37 0 0 5.37 0 12c0 5.31 3.435 9.795 8.205 11.385.6.105.825-.255.825-.57 0-.285-.015-1.23-.015-2.235-3.015.555-3.795-.735-4.035-1.41-.135-.345-.72-1.41-1.23-1.695-.42-.225-1.02-.78-.015-.795.945-.015 1.62.87 1.845 1.23 1.08 1.815 2.805 1.305 3.495.99.105-.78.42-1.305.765-1.605-2.67-.3-5.46-1.335-5.46-5.925 0-1.305.465-2.385 1.23-3.225-.12-.3-.54-1.53.12-3.18 0 0 1.005-.315 3.3 1.23.96-.27 1.98-.405 3-.405s2.04.135 3 .405c2.295-1.56 3.3-1.23 3.3-1.23.66 1.65.24 2.88.12 3.18.765.84 1.23 1.905 1.23 3.225 0 4.605-2.805 5.625-5.475 5.925.435.375.81 1.095.81 2.22 0 1.605-.015 2.895-.015 3.3 0 .315.225.69.825.57A12.02 12.02 0 0 0 24 12c0-6.63-5.37-12-12-12Z" />
            </svg>
            <span>GitHub</span>
          </a>

          <a
            href="/#download"
            className="hidden items-center gap-1.5 rounded-lg bg-[#E35336] px-3.5 py-1.5 text-sm font-bold text-[#0b0908] shadow-[0_0_24px_rgba(227,83,54,0.38)] transition hover:bg-[#F4A460] md:inline-flex"
          >
            <Download className="h-4 w-4" />
            <span>Download</span>
          </a>

          <button
            type="button"
            id="mobile-menu-btn"
            onClick={() => setOpen((v) => !v)}
            aria-expanded={open}
            aria-controls="mobile-nav"
            aria-label="Toggle navigation menu"
            className="inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#A0522D]/45 bg-[#161210] text-[#F5F5DC] transition hover:bg-[#221a16] md:hidden"
          >
            {open ? <X className="h-5 w-5" /> : <Menu className="h-5 w-5" />}
          </button>
        </div>
      </div>

      <AnimatePresence>
        {open && (
          <motion.nav
            id="mobile-nav"
            aria-label="Mobile navigation"
            initial={{ height: 0, opacity: 0 }}
            animate={{ height: 'auto', opacity: 1 }}
            exit={{ height: 0, opacity: 0 }}
            transition={{ duration: 0.2, ease: 'easeOut' }}
            className="overflow-hidden border-t border-[#A0522D]/25 bg-[#120d0b] md:hidden"
          >
            <div className="flex flex-col gap-3 px-4 py-4">
              {navLinks.map((item) => (
                <a
                  key={item.href}
                  href={item.href}
                  onClick={() => setOpen(false)}
                  className="rounded-lg px-2 py-1.5 text-sm font-medium text-[#d6cbb9] transition hover:bg-white/[0.05] hover:text-[#F5F5DC]"
                >
                  {item.label}
                </a>
              ))}
              <a
                href={REPO_URL}
                target="_blank"
                rel="noopener noreferrer"
                onClick={() => setOpen(false)}
                className="rounded-lg px-2 py-1.5 text-sm font-medium text-[#d6cbb9] transition hover:bg-white/[0.05] hover:text-[#F5F5DC]"
              >
                GitHub
              </a>
              <a
                href="/#download"
                onClick={() => setOpen(false)}
                className="mt-1 inline-flex items-center justify-center gap-2 rounded-lg bg-[#E35336] px-4 py-2.5 text-sm font-bold text-[#0b0908] transition hover:bg-[#F4A460]"
              >
                <Download className="h-4 w-4" />
                Download for Windows
              </a>
            </div>
          </motion.nav>
        )}
      </AnimatePresence>
    </header>
  );
}
