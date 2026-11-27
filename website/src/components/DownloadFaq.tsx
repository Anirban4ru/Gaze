'use client';

import { useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  ArrowUpRight,
  Check,
  ChevronDown,
  Copy,
  Download,
  ExternalLink
} from 'lucide-react';
import { REPO_URL } from '@/lib/constants';
import type { ReleaseInfo } from '@/lib/release';

interface FaqItem {
  id: string;
  q: string;
  a: string;
}

const FAQ_GROUPS: { group: string; items: FaqItem[] }[] = [
  {
    group: 'Privacy & Camera',
    items: [
      {
        id: 'privacy-network',
        q: 'Does GAZE record video or send anything over the internet?',
        a: 'No. Everything runs locally on your PC. Camera frames stay in volatile RAM only, nothing is saved to disk, and GAZE opens zero network sockets.'
      },
      {
        id: 'privacy-consent',
        q: 'When does camera monitoring start, and is Face ID data stored?',
        a: 'GAZE only accesses your webcam after you explicitly opt in during onboarding or turn protection on. It measures only relative head orientation in memory and stores zero facial recognition templates.'
      },
      {
        id: 'privacy-meetings',
        q: 'Does it break Zoom, Teams, or Google Meet screen sharing?',
        a: 'No. GAZE excludes its blur overlay from Windows capture APIs so calls keep running smoothly. You can also pause monitoring from the system tray anytime.'
      }
    ]
  },
  {
    group: 'Windows & Setup',
    items: [
      {
        id: 'setup-os',
        q: 'Which Windows versions work today? Is macOS supported?',
        a: 'GAZE supports Windows 11 and Windows 10 (22H2+, x64). macOS and Linux builds are not available today.'
      },
      {
        id: 'setup-calibration',
        q: 'Will glancing down at my keyboard or a second monitor trigger it?',
        a: 'During setup, a quick 6-pose calibration maps your screen corners and keyboard angle so normal desk movement stays uninterrupted.'
      },
      {
        id: 'setup-smartscreen',
        q: 'Why does Windows SmartScreen warn when opening the installer?',
        a: 'New open-source Windows binaries downloaded from GitHub start unsigned until broader adoption enables community signing. Verify the SHA-256 hash above, then select "More info" -> "Run anyway". Press Ctrl+Alt+Shift+G anytime for instant reveal, or uninstall cleanly via Windows Settings.'
      }
    ]
  }
];

export function DownloadFaq({ release }: { release: ReleaseInfo }) {
  const [hashOpen, setHashOpen] = useState(false);
  const [copied, setCopied] = useState(false);
  const [openId, setOpenId] = useState<string | null>('privacy-network');

  const hashCommand = `(Get-FileHash .\\${release.installerName} -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\\${release.installerName}.sha256).Split(' ')[0].Trim()`;

  const handleCopy = async () => {
    try {
      await navigator.clipboard.writeText(hashCommand);
      setCopied(true);
      setTimeout(() => setCopied(false), 1800);
    } catch {
      setCopied(false);
    }
  };

  return (
    <div className="space-y-24">
      {/* Matte Download Banner */}
      <section id="download" className="scroll-mt-24">
        <div className="matte-card rounded-2xl p-8 sm:p-10 lg:p-12">
          <div className="flex flex-col justify-between gap-8 lg:flex-row lg:items-center">
            <div>
              <span className="inline-flex items-center rounded-md border border-[#4A4A4A] bg-[#161719] px-2.5 py-1 font-mono text-xs font-semibold text-[#90A4B8]">
                Windows 11 &amp; 10 (22H2+, x64)
              </span>
              <h2 className="mt-4 text-3xl font-bold tracking-tight text-[#FFFFE3] sm:text-4xl">
                Download GAZE for Windows
              </h2>
              <p className="mt-2.5 max-w-md text-sm leading-relaxed text-[#CBCBCB] sm:text-base">
                Free per-user installer ({`v${release.version}`} &middot; {release.sizeMb}). No admin elevation required, self-contained local inference, and clean uninstall.
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-3 lg:shrink-0">
              <a
                href={release.installerUrl}
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg bg-[#FFFFE3] px-5 py-2.5 text-sm font-bold text-[#161719] transition hover:bg-[#CBCBCB]"
              >
                <Download className="h-4 w-4" />
                Download {release.installerName}
              </a>
              <a
                href={REPO_URL}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg border border-[#4A4A4A] bg-[#161719] px-5 py-2.5 text-sm font-semibold text-[#FFFFE3] transition hover:border-[#6D8196]"
              >
                View on GitHub
                <ExternalLink className="h-4 w-4 text-[#90A4B8]" />
              </a>
            </div>
          </div>

          <div className="mt-8 border-t border-[#35373B] pt-5">
            <button
              type="button"
              onClick={() => setHashOpen((v) => !v)}
              aria-expanded={hashOpen}
              className="inline-flex items-center gap-2 text-xs font-semibold text-[#CBCBCB] transition hover:text-[#FFFFE3]"
            >
              <ChevronDown
                className={`h-4 w-4 text-[#90A4B8] transition-transform duration-200 ${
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
                  transition={{ duration: 0.18 }}
                  className="overflow-hidden"
                >
                  <div className="mt-4 space-y-3 text-xs leading-relaxed text-[#CBCBCB]">
                    <p>
                      Existing <code className="text-[#FFFFE3]">v{release.version}</code> downloads are{' '}
                      <strong className="text-[#FFFFE3]">unsigned</strong> (free open-source signing via SignPath Foundation awaits broader community adoption). Verify the{' '}
                      <a
                        href={release.checksumUrl}
                        className="text-[#90A4B8] underline hover:text-[#FFFFE3]"
                      >
                        companion <code>.sha256</code> file
                      </a>{' '}
                      before selecting <strong className="text-[#FFFFE3]">More info &rarr; Run anyway</strong> in SmartScreen.
                    </p>

                    <div className="flex items-center justify-between gap-3 rounded-lg border border-[#35373B] bg-[#161719] p-3">
                      <code className="overflow-x-auto whitespace-nowrap font-mono text-[11px] text-[#90A4B8]">
                        {hashCommand}
                      </code>
                      <button
                        type="button"
                        onClick={handleCopy}
                        className="inline-flex shrink-0 items-center gap-1 rounded-md border border-[#4A4A4A] bg-[#212326] px-2.5 py-1 text-[11px] font-medium text-[#FFFFE3] transition hover:border-[#6D8196]"
                      >
                        {copied ? (
                          <>
                            <Check className="h-3.5 w-3.5 text-[#90A4B8]" />
                            Copied
                          </>
                        ) : (
                          <>
                            <Copy className="h-3.5 w-3.5 text-[#90A4B8]" />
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

      {/* Organized Two-Column FAQ */}
      <section id="faq" className="scroll-mt-24">
        <div className="grid grid-cols-1 gap-10 lg:grid-cols-12 lg:gap-12">
          {/* Sticky left index & documentation card */}
          <div className="lg:col-span-4">
            <div className="lg:sticky lg:top-24">
              <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#90A4B8]">
                FAQ
              </span>
              <h2 className="mt-2.5 text-3xl font-bold tracking-tight text-[#FFFFE3]">
                Questions &amp; answers
              </h2>
              <p className="mt-3 text-sm leading-relaxed text-[#CBCBCB]">
                Everything you need to know about privacy guarantees, Windows compatibility, and daily usage.
              </p>

              <div className="matte-card mt-6 rounded-xl p-5">
                <p className="text-xs font-semibold uppercase tracking-wider text-[#90A4B8]">
                  Helpful References
                </p>
                <ul className="mt-3 space-y-2.5 text-sm">
                  <li>
                    <a
                      href={`${REPO_URL}/blob/main/docs/USER_GUIDE.md`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="inline-flex items-center gap-1.5 text-[#CBCBCB] transition hover:text-[#FFFFE3]"
                    >
                      User Guide &amp; Shortcuts
                      <ArrowUpRight className="h-3.5 w-3.5" />
                    </a>
                  </li>
                  <li>
                    <a
                      href={`${REPO_URL}/blob/main/docs/governance/PRIVACY.md`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="inline-flex items-center gap-1.5 text-[#CBCBCB] transition hover:text-[#FFFFE3]"
                    >
                      Privacy Architecture
                      <ArrowUpRight className="h-3.5 w-3.5" />
                    </a>
                  </li>
                  <li>
                    <a
                      href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="inline-flex items-center gap-1.5 text-[#CBCBCB] transition hover:text-[#FFFFE3]"
                    >
                      Known Limitations
                      <ArrowUpRight className="h-3.5 w-3.5" />
                    </a>
                  </li>
                  <li>
                    <a
                      href={`${REPO_URL}/issues`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="inline-flex items-center gap-1.5 text-[#CBCBCB] transition hover:text-[#FFFFE3]"
                    >
                      Report an Issue on GitHub
                      <ArrowUpRight className="h-3.5 w-3.5" />
                    </a>
                  </li>
                </ul>
              </div>
            </div>
          </div>

          {/* Right grouped clean accordion panels */}
          <div className="space-y-8 lg:col-span-8">
            {FAQ_GROUPS.map((section) => (
              <div key={section.group}>
                <h3 className="mb-3 font-mono text-xs font-semibold uppercase tracking-wider text-[#90A4B8]">
                  {section.group}
                </h3>
                <div className="divide-y divide-[#35373B] overflow-hidden rounded-xl border border-[#35373B] bg-[#212326]">
                  {section.items.map((item) => {
                    const open = openId === item.id;
                    return (
                      <div key={item.id}>
                        <button
                          type="button"
                          aria-expanded={open}
                          onClick={() => setOpenId(open ? null : item.id)}
                          className="flex w-full items-center justify-between gap-4 px-5 py-4 text-left text-sm font-semibold text-[#FFFFE3] transition hover:bg-[#272A2E] sm:text-base"
                        >
                          <span>{item.q}</span>
                          <ChevronDown
                            className={`h-4 w-4 shrink-0 text-[#A6AAB0] transition-transform duration-200 ${
                              open ? 'rotate-180 text-[#FFFFE3]' : ''
                            }`}
                          />
                        </button>
                        <AnimatePresence initial={false}>
                          {open && (
                            <motion.div
                              initial={{ height: 0, opacity: 0 }}
                              animate={{ height: 'auto', opacity: 1 }}
                              exit={{ height: 0, opacity: 0 }}
                              transition={{ duration: 0.18 }}
                              className="overflow-hidden"
                            >
                              <p className="px-5 pb-4 text-sm leading-relaxed text-[#CBCBCB]">
                                {item.a}
                              </p>
                            </motion.div>
                          )}
                        </AnimatePresence>
                      </div>
                    );
                  })}
                </div>
              </div>
            ))}
          </div>
        </div>
      </section>
    </div>
  );
}
