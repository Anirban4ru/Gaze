'use client';

import { motion } from 'framer-motion';
import { Camera, Code2, Monitor, ShieldAlert } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

export function PrivacyBento() {
  return (
    <div className="grid grid-cols-1 gap-5 md:grid-cols-6">
      {/* Wide Bento 1: Zero Internet */}
      <motion.div
        initial={{ opacity: 0, y: 16 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.2 }}
        className="glass-card flex flex-col justify-between rounded-2xl p-6 md:col-span-3"
      >
        <div>
          <div
            aria-hidden="true"
            className="mb-5 flex h-28 items-center justify-between rounded-xl border border-[#A0522D]/25 bg-[#0e0a08] px-5"
          >
            <div className="flex items-center gap-3">
              <div className="relative flex h-11 w-11 items-center justify-center rounded-xl border border-[#E35336]/40 bg-[#E35336]/15">
                <motion.span
                  animate={{ scale: [0.9, 1.35], opacity: [0.55, 0] }}
                  transition={{ duration: 2.2, repeat: Infinity }}
                  className="absolute inset-0 rounded-xl border border-[#F4A460]"
                />
                <span className="font-mono text-xs font-bold text-[#F4A460]">CPU</span>
              </div>
              <div>
                <p className="font-mono text-xs font-semibold text-[#F5F5DC]">Local Vision Host</p>
                <p className="text-xs text-[#F4A460]">0 outbound sockets</p>
              </div>
            </div>

            <svg viewBox="0 0 76 32" width={76} height={32} fill="none">
              <line
                x1="4"
                y1="16"
                x2="34"
                y2="16"
                stroke="#5c3624"
                strokeWidth="1.6"
                strokeDasharray="3 3"
              />
              <path
                d="M46 18a5 5 0 0 1 9.5-2A4 4 0 1 1 58 23H47a3.5 3.5 0 0 1-1-5Z"
                fill="#2a1c16"
                stroke="#b4a796"
                strokeWidth="1.3"
              />
              <line
                x1="43"
                y1="25"
                x2="65"
                y2="7"
                stroke="#E35336"
                strokeWidth="1.9"
                strokeLinecap="round"
              />
            </svg>
          </div>

          <h3 className="text-lg font-bold text-[#F5F5DC]">Works 100% offline</h3>
          <p className="mt-2 text-sm leading-relaxed text-[#c7baa8]">
            Runs vision models locally inside an isolated Windows process. Zero user accounts, zero crash uploaders, and zero network connections — enforced statically in CI.
          </p>
        </div>
      </motion.div>

      {/* Wide Bento 2: RAM-only Frames */}
      <motion.div
        initial={{ opacity: 0, y: 16 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.2 }}
        transition={{ delay: 0.06 }}
        className="glass-card flex flex-col justify-between rounded-2xl p-6 md:col-span-3"
      >
        <div>
          <div
            aria-hidden="true"
            className="mb-5 flex h-28 items-center justify-between rounded-xl border border-[#A0522D]/25 bg-[#0e0a08] px-5"
          >
            <div className="space-y-1.5">
              <div className="flex items-center gap-2">
                <span className="h-2 w-2 rounded-full bg-[#E35336]" />
                <span className="font-mono text-xs font-semibold text-[#F5F5DC]">Volatile RAM Buffer</span>
              </div>
              <motion.div
                animate={{ scaleX: [0.35, 1, 0.2], opacity: [0.55, 1, 0.45] }}
                transition={{ duration: 2.8, repeat: Infinity, ease: 'easeInOut' }}
                className="h-1.5 w-36 origin-left rounded-full bg-gradient-to-r from-[#E35336] via-[#F4A460] to-[#F5F5DC]"
              />
              <p className="text-[11px] text-[#b4a796]">Disposed after every frame check</p>
            </div>

            <div className="rounded-lg border border-[#F4A460]/30 bg-[#A0522D]/25 px-3 py-1.5 text-right">
              <p className="font-mono text-xs font-bold text-[#F5F5DC]">0 Bytes</p>
              <p className="text-[10px] text-[#F4A460]">Written to disk</p>
            </div>
          </div>

          <h3 className="text-lg font-bold text-[#F5F5DC]">Zero saved photos or video</h3>
          <p className="mt-2 text-sm leading-relaxed text-[#c7baa8]">
            Camera frames stay strictly in volatile memory while monitoring is enabled. Only lightweight posture ratios are saved locally if calibrated.
          </p>
        </div>
      </motion.div>

      {/* Compact 4 cards */}
      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-[#F4A460]/35 bg-[#F4A460]/12 text-[#F4A460]">
          <Camera className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">Honest hardware camera LED</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#c7baa8]">
          Pausing protection or locking Windows shuts the camera worker down completely, so your webcam light turns off.
        </p>
      </div>

      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-[#E35336]/35 bg-[#E35336]/15 text-[#E35336]">
          <Monitor className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">Multi-monitor DPI sync</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#c7baa8]">
          Protects every attached display simultaneously or only the primary monitor, scaled accurately per Windows DPI.
        </p>
      </div>

      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-[#A0522D]/60 bg-[#A0522D]/25 text-[#F4A460]">
          <ShieldAlert className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">Fail-closed fallback rules</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#c7baa8]">
          If the webcam is covered in darkness or unplugged while protection is enabled, GAZE covers conservatively instead of failing open.
        </p>
      </div>

      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-[#F5F5DC]/20 bg-[#F5F5DC]/10 text-[#F5F5DC]">
          <Code2 className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">MIT open source &amp; clear limits</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#c7baa8]">
          Auditable source code on GitHub. Software overlays cannot block phone cameras or Windows UAC/Lock prompts (
          <a
            href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
            target="_blank"
            rel="noopener noreferrer"
            className="text-[#F4A460] underline decoration-[#F4A460]/50 hover:text-[#E35336]"
          >
            details
          </a>
          ).
        </p>
      </div>
    </div>
  );
}
