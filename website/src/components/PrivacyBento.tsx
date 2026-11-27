'use client';

import { motion } from 'framer-motion';
import { Camera, Code2, Monitor, ShieldAlert } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

export function PrivacyBento() {
  return (
    <div className="grid grid-cols-1 gap-5 md:grid-cols-6">
      {/* Wide Card 1: Zero Internet */}
      <motion.div
        initial={{ opacity: 0, y: 12 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.2 }}
        transition={{ duration: 0.35 }}
        className="matte-card flex flex-col justify-between rounded-xl p-6 md:col-span-3"
      >
        <div>
          <div
            aria-hidden="true"
            className="mb-5 flex h-24 items-center justify-between rounded-lg border border-[#F5F5DC]/[0.07] bg-[#141210] px-5"
          >
            <div className="flex items-center gap-3">
              <div className="flex h-10 w-10 items-center justify-center rounded-lg border border-[#A0522D]/50 bg-[#A0522D]/20">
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
                stroke="#443D36"
                strokeWidth="1.5"
                strokeDasharray="3 3"
              />
              <path
                d="M46 18a5 5 0 0 1 9.5-2A4 4 0 1 1 58 23H47a3.5 3.5 0 0 1-1-5Z"
                fill="#24211D"
                stroke="#9C9488"
                strokeWidth="1.3"
              />
              <line
                x1="43"
                y1="25"
                x2="65"
                y2="7"
                stroke="#E35336"
                strokeWidth="1.8"
                strokeLinecap="round"
              />
            </svg>
          </div>

          <h3 className="text-lg font-bold text-[#F5F5DC]">Works 100% offline</h3>
          <p className="mt-2 text-sm leading-relaxed text-[#B8AFA2]">
            Runs vision models locally inside an isolated Windows process. Zero user accounts, zero crash uploaders, and zero network connections &mdash; verified statically in CI.
          </p>
        </div>
      </motion.div>

      {/* Wide Card 2: RAM-only Frames */}
      <motion.div
        initial={{ opacity: 0, y: 12 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.2 }}
        transition={{ duration: 0.35, delay: 0.05 }}
        className="matte-card flex flex-col justify-between rounded-xl p-6 md:col-span-3"
      >
        <div>
          <div
            aria-hidden="true"
            className="mb-5 flex h-24 items-center justify-between rounded-lg border border-[#F5F5DC]/[0.07] bg-[#141210] px-5"
          >
            <div className="space-y-1.5">
              <div className="flex items-center gap-2">
                <span className="h-2 w-2 rounded-full bg-[#E35336]" />
                <span className="font-mono text-xs font-semibold text-[#F5F5DC]">Volatile RAM Buffer</span>
              </div>
              <motion.div
                animate={{ scaleX: [0.4, 1, 0.25], opacity: [0.65, 1, 0.55] }}
                transition={{ duration: 3, repeat: Infinity, ease: 'easeInOut' }}
                className="h-1.5 w-36 origin-left rounded-full bg-[#F4A460]"
              />
              <p className="text-[11px] text-[#9C9488]">Cleared after each cycle</p>
            </div>

            <div className="rounded-lg border border-[#F5F5DC]/10 bg-[#1D1A17] px-3 py-1.5 text-right">
              <p className="font-mono text-xs font-bold text-[#F5F5DC]">0 Bytes</p>
              <p className="text-[10px] text-[#F4A460]">Written to disk</p>
            </div>
          </div>

          <h3 className="text-lg font-bold text-[#F5F5DC]">Zero saved photos or video</h3>
          <p className="mt-2 text-sm leading-relaxed text-[#B8AFA2]">
            Camera frames remain strictly in volatile RAM with explicit onboarding opt-in. Zero facial recognition profiles or photos are ever persisted to disk.
          </p>
        </div>
      </motion.div>

      {/* Compact 4 cards */}
      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#F5F5DC]/10 bg-[#24211D] text-[#F4A460]">
          <Camera className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">Honest hardware camera LED</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#B8AFA2]">
          Pausing protection or locking Windows shuts the camera worker down completely, so your webcam light turns off.
        </p>
      </div>

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#F5F5DC]/10 bg-[#24211D] text-[#E35336]">
          <Monitor className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">Multi-monitor DPI sync</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#B8AFA2]">
          Protects every attached display simultaneously or only the primary monitor, scaled accurately per Windows DPI.
        </p>
      </div>

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#F5F5DC]/10 bg-[#24211D] text-[#F4A460]">
          <ShieldAlert className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">Fail-closed fallback rules</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#B8AFA2]">
          If the webcam is covered in darkness or unplugged while protection is enabled, GAZE covers conservatively instead of failing open.
        </p>
      </div>

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#F5F5DC]/10 bg-[#24211D] text-[#F5F5DC]">
          <Code2 className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#F5F5DC]">MIT open source &amp; clear limits</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#B8AFA2]">
          Auditable source code on GitHub. Software overlays cannot block phone cameras or Windows UAC/Lock prompts (
          <a
            href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
            target="_blank"
            rel="noopener noreferrer"
            className="text-[#F4A460] underline decoration-[#F4A460]/45 hover:text-[#E35336]"
          >
            details
          </a>
          ).
        </p>
      </div>
    </div>
  );
}
