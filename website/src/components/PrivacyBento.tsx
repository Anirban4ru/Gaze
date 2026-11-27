'use client';

import { motion } from 'framer-motion';
import { Camera, Code2, Monitor, ShieldAlert } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

export function PrivacyBento() {
  return (
    <div className="grid grid-cols-1 gap-5 md:grid-cols-6">
      {/* Wide Card 1: Zero Internet */}
      <div className="matte-card flex flex-col justify-between rounded-xl p-6 md:col-span-3">
        <div>
          <div
            aria-hidden="true"
            className="mb-5 flex h-24 items-center justify-between rounded-lg border border-[#35373B] bg-[#161719] px-5"
          >
            <div className="flex items-center gap-3">
              <div className="flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#212326]">
                <span className="font-mono text-xs font-bold text-[#FFFFE3]">CPU</span>
              </div>
              <div>
                <p className="font-mono text-xs font-semibold text-[#FFFFE3]">Local Vision Host</p>
                <p className="text-xs text-[#90A4B8]">0 outbound sockets</p>
              </div>
            </div>

            <svg viewBox="0 0 76 32" width={76} height={32} fill="none">
              <line
                x1="4"
                y1="16"
                x2="34"
                y2="16"
                stroke="#4A4A4A"
                strokeWidth="1.5"
                strokeDasharray="3 3"
              />
              <path
                d="M46 18a5 5 0 0 1 9.5-2A4 4 0 1 1 58 23H47a3.5 3.5 0 0 1-1-5Z"
                fill="#212326"
                stroke="#CBCBCB"
                strokeWidth="1.3"
              />
              <line
                x1="43"
                y1="25"
                x2="65"
                y2="7"
                stroke="#6D8196"
                strokeWidth="1.8"
                strokeLinecap="round"
              />
            </svg>
          </div>

          <h3 className="text-lg font-bold text-[#FFFFE3]">Works 100% offline</h3>
          <p className="mt-2 text-sm leading-relaxed text-[#CBCBCB]">
            Runs vision models locally inside an isolated Windows process. Zero user accounts, zero crash uploaders, and zero network connections &mdash; verified statically in CI.
          </p>
        </div>
      </div>

      {/* Wide Card 2: RAM-only Frames */}
      <div className="matte-card flex flex-col justify-between rounded-xl p-6 md:col-span-3">
        <div>
          <div
            aria-hidden="true"
            className="mb-5 flex h-24 items-center justify-between rounded-lg border border-[#35373B] bg-[#161719] px-5"
          >
            <div className="space-y-1.5">
              <div className="flex items-center gap-2">
                <span className="h-2 w-2 rounded-full bg-[#6D8196]" />
                <span className="font-mono text-xs font-semibold text-[#FFFFE3]">Volatile RAM Buffer</span>
              </div>
              <motion.div
                animate={{ scaleX: [0.4, 1, 0.25], opacity: [0.65, 1, 0.55] }}
                transition={{ duration: 3, repeat: Infinity, ease: 'easeInOut' }}
                className="h-1.5 w-36 origin-left rounded-full bg-[#6D8196]"
              />
              <p className="text-[11px] text-[#A6AAB0]">Cleared after each cycle</p>
            </div>

            <div className="rounded-lg border border-[#4A4A4A] bg-[#212326] px-3 py-1.5 text-right">
              <p className="font-mono text-xs font-bold text-[#FFFFE3]">0 Bytes</p>
              <p className="text-[10px] text-[#CBCBCB]">Written to disk</p>
            </div>
          </div>

          <h3 className="text-lg font-bold text-[#FFFFE3]">Zero saved photos or video</h3>
          <p className="mt-2 text-sm leading-relaxed text-[#CBCBCB]">
            Camera frames remain strictly in volatile RAM with explicit onboarding opt-in. Zero facial recognition profiles or photos are ever persisted to disk.
          </p>
        </div>
      </div>

      {/* Compact 4 cards */}
      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#161719] text-[#90A4B8]">
          <Camera className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#FFFFE3]">Honest hardware camera LED</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#CBCBCB]">
          Pausing protection or locking Windows shuts the camera worker down completely, so your webcam light turns off.
        </p>
      </div>

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#161719] text-[#90A4B8]">
          <Monitor className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#FFFFE3]">Multi-monitor DPI sync</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#CBCBCB]">
          Protects every attached display simultaneously or only the primary monitor, scaled accurately per Windows DPI.
        </p>
      </div>

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#161719] text-[#90A4B8]">
          <ShieldAlert className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#FFFFE3]">Fail-closed fallback rules</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#CBCBCB]">
          If the webcam is covered in darkness or unplugged while protection is enabled, GAZE covers conservatively instead of failing open.
        </p>
      </div>

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#161719] text-[#FFFFE3]">
          <Code2 className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#FFFFE3]">MIT open source &amp; clear limits</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#CBCBCB]">
          Auditable source code on GitHub. Software overlays cannot block phone cameras or Windows UAC/Lock prompts (
          <a
            href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
            target="_blank"
            rel="noopener noreferrer"
            className="text-[#90A4B8] underline decoration-[#6D8196]/60 hover:text-[#FFFFE3]"
          >
            details
          </a>
          ).
        </p>
      </div>
    </div>
  );
}
