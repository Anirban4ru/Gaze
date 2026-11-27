'use client';

import { useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Check, ChevronDown, Copy, Download, ExternalLink } from 'lucide-react';
import { CHECKSUM_URL, INSTALLER_URL, REPO_URL, VERSION } from '@/lib/constants';

const HASH_COMMAND = `(Get-FileHash .\\Gaze-${VERSION}.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\\Gaze-${VERSION}.exe.sha256).Split(' ')[0].Trim()`;

const FAQS = [
  {
    q: 'Does GAZE record video or send anything over the internet?',
    a: 'No. Everything runs locally on your PC. Camera frames stay in volatile memory only, nothing is written to disk, and GAZE opens zero network connections.'
  },
  {
    q: 'Which operating systems work today? Is macOS supported?',
    a: 'GAZE works on Windows 11 and Windows 10 (22H2+, x64). macOS and Linux are not currently available.'
  },
  {
    q: 'Does it break Zoom, Teams, or Google Meet screen sharing?',
    a: 'No. GAZE excludes its blur overlay from Windows screen capture so video calls stay uninterrupted. If an app locks the webcam exclusively, you can pause monitoring from the system tray.'
  },
  {
    q: 'Will glancing down at my keyboard or a second monitor trigger it?',
    a: 'During setup, a quick calibration learns your screen edges and keyboard glance so ordinary movement stays uninterrupted.'
  },
  {
    q: 'Why does Windows SmartScreen warn when opening the installer?',
    a: 'New open-source Windows installers downloaded from GitHub start unsigned until broader adoption enables community signing. Verify the SHA-256 checksum first, then click "More info" -> "Run anyway".'
  },
  {
    q: 'How do I uncover right away or uninstall cleanly?',
    a: 'Press Ctrl+Alt+Shift+G anytime to clear protection immediately and pause monitoring. Uninstall anytime via Windows Settings with no leftover background services.'
  }
];

export function DownloadFaq() {
  const [hashOpen, setHashOpen] = useState(false);
  const [copied, setCopied] = useState(false);
  const [openFaq, setOpenFaq] = useState<number | null>(0);

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(HASH_COMMAND);
      setCopied(true);
      setTimeout(() => setCopied(false), 1800);
    } catch {
      setCopied(false);
    }
  };

  return (
    <div className="space-y-20">
      {/* Burnt Sienna Download Card */}
      <section id="download" className="scroll-mt-24">
        <div className="relative overflow-hidden rounded-3xl border border-[#A0522D]/55 bg-gradient-to-br from-[#23140e] via-[#150e0b] to-[#0d0a09] p-8 shadow-[0_24px_80px_rgba(227,83,54,0.16)] sm:p-12">
          <div
            aria-hidden="true"
            className="pointer-events-none absolute -right-24 -top-24 h-72 w-72 rounded-full bg-[#E35336]/20 blur-3xl"
          />

          <div className="relative flex flex-col justify-between gap-8 lg:flex-row lg:items-center">
            <div>
              <span className="inline-flex items-center gap-2 rounded-full border border-[#A0522D]/60 bg-[#A0522D]/25 px-3 py-1 font-mono text-xs font-semibold text-[#F4A460]">
                Windows 11 &amp; 10 (22H2+, x64)
              </span>
              <h2 className="mt-4 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
                Download GAZE for Windows
              </h2>
              <p className="mt-2.5 max-w-md text-sm leading-relaxed text-[#d6cbb9] sm:text-base">
                Free per-user installer ({`v${VERSION}`}). No admin elevation required, self-contained local inference, and instant uninstall.
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-3 lg:shrink-0">
              <a
                href={INSTALLER_URL}
                className="inline-flex min-h-[46px] items-center gap-2 rounded-xl bg-[#E35336] px-6 py-3 text-sm font-bold text-[#0b0908] shadow-[0_0_28px_rgba(227,83,54,0.45)] transition hover:bg-[#F4A460]"
              >
                <Download className="h-4 w-4" />
                Download Gaze-{VERSION}.exe
              </a>
              <a
                href={REPO_URL}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex min-h-[46px] items-center gap-2 rounded-xl border border-[#A0522D]/55 bg-[#1b130f] px-5 py-3 text-sm font-semibold text-[#F5F5DC] transition hover:border-[#F4A460]/60 hover:bg-[#261a14]"
              >
                View on GitHub
                <ExternalLink className="h-4 w-4 text-[#F4A460]" />
              </a>
            </div>
          </div>

          <div className="relative mt-8 border-t border-[#A0522D]/30 pt-5">
            <button
              type="button"
              onClick={() => setHashOpen((v) => !v)}
              aria-expanded={hashOpen}
              className="inline-flex items-center gap-2 text-xs font-semibold text-[#d6cbb9] transition hover:text-[#F5F5DC]"
            >
              <ChevronDown
                className={`h-4 w-4 text-[#F4A460] transition-transform duration-200 ${
                  hashOpen ? 'rotate-180' : ''
                }`}
              />
              Verify SHA-256 checksum &amp; SmartScreen note
            </button>

            <AnimatePresence>
              {hashOpen && (
                <motion.div
                  initial={{ height: 0, opacity: 0 }}
                  animate={{ height: 'auto', opacity: 1 }}
                  exit={{ height: 0, opacity: 0 }}
                  transition={{ duration: 0.2 }}
                  className="overflow-hidden"
                >
                  <div className="mt-4 space-y-3 text-xs leading-relaxed text-[#c7baa8]">
                    <p>
                      Existing <code className="text-[#F5F5DC]">v{VERSION}</code> downloads are{' '}
                      <strong className="text-[#F5F5DC]">unsigned</strong> (free open-source signing via SignPath Foundation awaits broader community adoption). Check the{' '}
                      <a
                        href={CHECKSUM_URL}
                        className="text-[#F4A460] underline hover:text-[#E35336]"
                      >
                        companion <code>.sha256</code> file
                      </a>{' '}
                      before choosing <strong className="text-[#F5F5DC]">More info &rarr; Run anyway</strong> in SmartScreen.
                    </p>

                    <div className="flex items-center justify-between gap-3 rounded-xl border border-[#A0522D]/40 bg-[#0a0706] p-3">
                      <code className="overflow-x-auto whitespace-nowrap font-mono text-[11px] text-[#F4A460]">
                        {HASH_COMMAND}
                      </code>
                      <button
                        type="button"
                        onClick={handleCopy}
                        className="inline-flex shrink-0 items-center gap-1 rounded-lg border border-[#A0522D]/45 bg-[#1b130f] px-2.5 py-1 text-[11px] font-medium text-[#F5F5DC] transition hover:bg-[#2a1c16]"
                      >
                        {copied ? (
                          <>
                            <Check className="h-3.5 w-3.5 text-[#F4A460]" />
                            Copied
                          </>
                        ) : (
                          <>
                            <Copy className="h-3.5 w-3.5 text-[#F4A460]" />
                            Copy
                          </>
                        )}
                      </button>
                    </div>
                  </div>
                </motion.div>
              )}
            </AnimatePresence>
          </div>
        </div>
      </section>

      {/* Smooth Accordion FAQ */}
      <section id="faq" className="scroll-mt-24">
        <div className="mb-10 max-w-2xl">
          <h2 className="text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
            Questions &amp; answers
          </h2>
          <p className="mt-2.5 text-[#c7baa8]">
            Plain answers about compatibility, local processing, and daily use.
          </p>
        </div>

        <div className="max-w-3xl space-y-3">
          {FAQS.map((item, idx) => {
            const open = openFaq === idx;
            return (
              <div key={item.q} className="glass-card overflow-hidden rounded-2xl">
                <button
                  type="button"
                  aria-expanded={open}
                  onClick={() => setOpenFaq(open ? null : idx)}
                  className="flex w-full items-center justify-between gap-4 px-5 py-4 text-left text-sm font-semibold text-[#F5F5DC] transition hover:bg-white/[0.02] sm:text-base"
                >
                  <span>{item.q}</span>
                  <ChevronDown
                    className={`h-4 w-4 shrink-0 text-[#b4a796] transition-transform duration-200 ${
                      open ? 'rotate-180 text-[#E35336]' : ''
                    }`}
                  />
                </button>
                <AnimatePresence initial={false}>
                  {open && (
                    <motion.div
                      initial={{ height: 0, opacity: 0 }}
                      animate={{ height: 'auto', opacity: 1 }}
                      exit={{ height: 0, opacity: 0 }}
                      transition={{ duration: 0.2 }}
                      className="overflow-hidden"
                    >
                      <p className="border-t border-[#A0522D]/25 px-5 pb-4 pt-3 text-sm leading-relaxed text-[#c7baa8]">
                        {item.a}
                      </p>
                    </motion.div>
                  )}
                </AnimatePresence>
              </div>
            );
          })}
        </div>
      </section>
    </div>
  );
}
