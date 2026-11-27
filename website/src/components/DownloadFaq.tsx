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
import { CHECKSUM_URL, INSTALLER_URL, REPO_URL, VERSION } from '@/lib/constants';

const HASH_COMMAND = `(Get-FileHash .\\Gaze-${VERSION}.exe -Algorithm SHA256).Hash.ToLowerInvariant() -eq (Get-Content .\\Gaze-${VERSION}.exe.sha256).Split(' ')[0].Trim()`;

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

export function DownloadFaq() {
  const [hashOpen, setHashOpen] = useState(false);
  const [copied, setCopied] = useState(false);
  const [openId, setOpenId] = useState<string | null>('privacy-network');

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
    <div className="space-y-24">
      {/* Matte Download Banner */}
      <section id="download" className="scroll-mt-24">
        <div className="matte-card rounded-2xl p-8 sm:p-10 lg:p-12">
          <div className="flex flex-col justify-between gap-8 lg:flex-row lg:items-center">
            <div>
              <span className="inline-flex items-center rounded-md border border-[#A0522D]/50 bg-[#A0522D]/20 px-2.5 py-1 font-mono text-xs font-semibold text-[#F4A460]">
                Windows 11 &amp; 10 (22H2+, x64)
              </span>
              <h2 className="mt-4 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
                Download GAZE for Windows
              </h2>
              <p className="mt-2.5 max-w-md text-sm leading-relaxed text-[#B8AFA2] sm:text-base">
                Free per-user installer ({`v${VERSION}`}). No admin elevation required, self-contained local inference, and clean uninstall.
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-3 lg:shrink-0">
              <a
                href={INSTALLER_URL}
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg bg-[#E35336] px-5 py-2.5 text-sm font-bold text-[#121110] transition hover:bg-[#d44a2e]"
              >
                <Download className="h-4 w-4" />
                Download Gaze-{VERSION}.exe
              </a>
              <a
                href={REPO_URL}
                target="_blank"
                rel="noopener noreferrer"
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg border border-[#F5F5DC]/15 bg-[#211E1B] px-5 py-2.5 text-sm font-semibold text-[#F5F5DC] transition hover:border-[#F5F5DC]/30 hover:bg-[#2A2622]"
              >
                View on GitHub
                <ExternalLink className="h-4 w-4 text-[#F4A460]" />
              </a>
            </div>
          </div>

          <div className="mt-8 border-t border-[#F5F5DC]/[0.08] pt-5">
            <button
              type="button"
              onClick={() => setHashOpen((v) => !v)}
              aria-expanded={hashOpen}
              className="inline-flex items-center gap-2 text-xs font-semibold text-[#C9C2B6] transition hover:text-[#F5F5DC]"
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
                  transition={{ duration: 0.18 }}
                  className="overflow-hidden"
                >
                  <div className="mt-4 space-y-3 text-xs leading-relaxed text-[#B8AFA2]">
                    <p>
                      Existing <code className="text-[#F5F5DC]">v{VERSION}</code> downloads are{' '}
                      <strong className="text-[#F5F5DC]">unsigned</strong> (free open-source signing via SignPath Foundation awaits broader community adoption). Verify the{' '}
                      <a
                        href={CHECKSUM_URL}
                        className="text-[#F4A460] underline hover:text-[#E35336]"
                      >
                        companion <code>.sha256</code> file
                      </a>{' '}
                      before selecting <strong className="text-[#F5F5DC]">More info &rarr; Run anyway</strong> in SmartScreen.
                    </p>

                    <div className="flex items-center justify-between gap-3 rounded-lg border border-[#F5F5DC]/10 bg-[#121110] p-3">
                      <code className="overflow-x-auto whitespace-nowrap font-mono text-[11px] text-[#F4A460]">
                        {HASH_COMMAND}
                      </code>
                      <button
                        type="button"
                        onClick={handleCopy}
                        className="inline-flex shrink-0 items-center gap-1 rounded-md border border-[#F5F5DC]/12 bg-[#1D1A17] px-2.5 py-1 text-[11px] font-medium text-[#F5F5DC] transition hover:bg-[#282420]"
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

      {/* Organized Two-Column FAQ */}
      <section id="faq" className="scroll-mt-24">
        <div className="grid grid-cols-1 gap-10 lg:grid-cols-12 lg:gap-12">
          {/* Sticky left index & documentation card */}
          <div className="lg:col-span-4">
            <div className="lg:sticky lg:top-24">
              <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#F4A460]">
                FAQ
              </span>
              <h2 className="mt-2.5 text-3xl font-bold tracking-tight text-[#F5F5DC]">
                Questions &amp; answers
              </h2>
              <p className="mt-3 text-sm leading-relaxed text-[#B8AFA2]">
                Everything you need to know about privacy guarantees, Windows compatibility, and daily usage.
              </p>

              <div className="matte-card mt-6 rounded-xl p-5">
                <p className="text-xs font-semibold uppercase tracking-wider text-[#9C9488]">
                  Helpful References
                </p>
                <ul className="mt-3 space-y-2.5 text-sm">
                  <li>
                    <a
                      href={`${REPO_URL}/blob/main/docs/USER_GUIDE.md`}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="inline-flex items-center gap-1.5 text-[#D6CFC2] transition hover:text-[#F4A460]"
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
                      className="inline-flex items-center gap-1.5 text-[#D6CFC2] transition hover:text-[#F4A460]"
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
                      className="inline-flex items-center gap-1.5 text-[#D6CFC2] transition hover:text-[#F4A460]"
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
                      className="inline-flex items-center gap-1.5 text-[#D6CFC2] transition hover:text-[#F4A460]"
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
                <h3 className="mb-3 font-mono text-xs font-semibold uppercase tracking-wider text-[#9C9488]">
                  {section.group}
                </h3>
                <div className="divide-y divide-[#F5F5DC]/[0.08] overflow-hidden rounded-xl border border-[#F5F5DC]/10 bg-[#191715]">
                  {section.items.map((item) => {
                    const open = openId === item.id;
                    return (
                      <div key={item.id}>
                        <button
                          type="button"
                          aria-expanded={open}
                          onClick={() => setOpenId(open ? null : item.id)}
                          className="flex w-full items-center justify-between gap-4 px-5 py-4 text-left text-sm font-semibold text-[#F5F5DC] transition hover:bg-[#1E1C19] sm:text-base"
                        >
                          <span>{item.q}</span>
                          <ChevronDown
                            className={`h-4 w-4 shrink-0 text-[#9C9488] transition-transform duration-200 ${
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
                              transition={{ duration: 0.18 }}
                              className="overflow-hidden"
                            >
                              <p className="px-5 pb-4 text-sm leading-relaxed text-[#B8AFA2]">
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
