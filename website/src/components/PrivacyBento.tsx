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
            className="mb-5 flex h-28 items-center justify-between rounded-xl border border-white/[0.06] bg-[#070a11] px-5"
          >
            <div className="flex items-center gap-3">
              <div className="relative flex h-11 w-11 items-center justify-center rounded-xl border border-blue-500/30 bg-blue-500/10">
                <motion.span
                  animate={{ scale: [0.9, 1.35], opacity: [0.5, 0] }}
                  transition={{ duration: 2.2, repeat: Infinity }}
                  className="absolute inset-0 rounded-xl border border-blue-400"
                />
                <span className="font-mono text-xs font-bold text-blue-300">CPU</span>
              </div>
              <div>
                <p className="font-mono text-xs font-semibold text-white">Local Vision Host</p>
                <p className="text-xs text-emerald-400">0 outbound sockets</p>
              </div>
            </div>

            <svg viewBox="0 0 76 32" width={76} height={32} fill="none">
              <line
                x1="4"
                y1="16"
                x2="34"
                y2="16"
                stroke="#334155"
                strokeWidth="1.6"
                strokeDasharray="3 3"
              />
              <path
                d="M46 18a5 5 0 0 1 9.5-2A4 4 0 1 1 58 23H47a3.5 3.5 0 0 1-1-5Z"
                fill="#1e293b"
                stroke="#64748b"
                strokeWidth="1.3"
              />
              <line
                x1="43"
                y1="25"
                x2="65"
                y2="7"
                stroke="#f87171"
                strokeWidth="1.8"
                strokeLinecap="round"
              />
            </svg>
          </div>

          <h3 className="text-lg font-bold text-white">Works 100% offline</h3>
          <p className="mt-2 text-sm leading-relaxed text-slate-400">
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
            className="mb-5 flex h-28 items-center justify-between rounded-xl border border-white/[0.06] bg-[#070a11] px-5"
          >
            <div className="space-y-1.5">
              <div className="flex items-center gap-2">
                <span className="h-2 w-2 rounded-full bg-blue-400" />
                <span className="font-mono text-xs font-semibold text-white">Volatile RAM Buffer</span>
              </div>
              <motion.div
                animate={{ scaleX: [0.35, 1, 0.2], opacity: [0.5, 1, 0.4] }}
                transition={{ duration: 2.8, repeat: Infinity, ease: 'easeInOut' }}
                className="h-1.5 w-36 origin-left rounded-full bg-gradient-to-r from-blue-500 to-emerald-400"
              />
              <p className="text-[11px] text-slate-400">Disposed after every frame check</p>
            </div>

            <div className="rounded-lg border border-emerald-500/25 bg-emerald-500/10 px-3 py-1.5 text-right">
              <p className="font-mono text-xs font-bold text-emerald-300">0 Bytes</p>
              <p className="text-[10px] text-slate-400">Written to disk</p>
            </div>
          </div>

          <h3 className="text-lg font-bold text-white">Zero saved photos or video</h3>
          <p className="mt-2 text-sm leading-relaxed text-slate-400">
            Camera frames stay strictly in volatile memory while monitoring is enabled. Only lightweight posture ratios are saved locally if calibrated.
          </p>
        </div>
      </motion.div>

      {/* Compact 4 cards */}
      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-emerald-500/25 bg-emerald-500/10 text-emerald-400">
          <Camera className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-white">Honest hardware camera LED</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-slate-400">
          Pausing protection or locking Windows shuts the camera worker down completely, so your webcam light turns off.
        </p>
      </div>

      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-blue-500/25 bg-blue-500/10 text-blue-400">
          <Monitor className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-white">Multi-monitor DPI sync</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-slate-400">
          Protects every attached display simultaneously or only the primary monitor, scaled accurately per Windows DPI.
        </p>
      </div>

      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-amber-500/25 bg-amber-500/10 text-amber-300">
          <ShieldAlert className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-white">Fail-closed fallback rules</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-slate-400">
          If the webcam is covered in darkness or unplugged while protection is enabled, GAZE covers conservatively instead of failing open.
        </p>
      </div>

      <div className="glass-card rounded-2xl p-5 md:col-span-3 lg:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-xl border border-slate-500/30 bg-white/[0.05] text-slate-200">
          <Code2 className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-white">MIT open source &amp; clear limits</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-slate-400">
          Auditable source code on GitHub. Software overlays cannot block phone cameras or Windows UAC/Lock prompts (
          <a
            href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
            target="_blank"
            rel="noopener noreferrer"
            className="text-blue-400 underline decoration-blue-400/40 hover:text-blue-300"
          >
            details
          </a>
          ).
        </p>
      </div>
    </div>
  );
}
