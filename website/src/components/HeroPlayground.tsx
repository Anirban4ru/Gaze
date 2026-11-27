'use client';

import { useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Eye, EyeOff, Lock, ShieldCheck, Users } from 'lucide-react';

type SimMode = 'clear' | 'away' | 'nearby';
type BlurPreset = 'Subtle' | 'Balanced' | 'Deep';

const BLUR_PX: Record<BlurPreset, number> = {
  Subtle: 10,
  Balanced: 20,
  Deep: 30
};

const MODE_META: Record<
  SimMode,
  { label: string; covered: boolean; title: string; sub: string; caption: string }
> = {
  clear: {
    label: 'Looking at screen',
    covered: false,
    title: 'Screen clear',
    sub: '',
    caption: 'Screen stays crisp and uninterrupted while you are looking at your display.'
  },
  away: {
    label: 'Look away',
    covered: true,
    title: 'Looking away',
    sub: 'Look back to reveal or press Ctrl+Alt+Shift+G',
    caption: 'Turn your head away briefly and GAZE frosts over every attached monitor.'
  },
  nearby: {
    label: 'Someone behind you',
    covered: true,
    title: 'Someone else is nearby',
    sub: 'Protected until clear · Ctrl+Alt+Shift+G to override',
    caption: 'When someone steps into view behind you, GAZE covers sensitive content immediately.'
  }
};

export function HeroPlayground() {
  const [mode, setMode] = useState<SimMode>('clear');
  const [blurPreset, setBlurPreset] = useState<BlurPreset>('Balanced');
  const meta = MODE_META[mode];

  return (
    <div className="w-full min-w-0">
      {/* Interactive mode switcher with sliding spring pill */}
      <div className="mb-3.5 flex flex-wrap items-center justify-between gap-2.5">
        <div
          className="inline-flex flex-wrap items-center gap-1 rounded-2xl border border-white/[0.09] bg-[#0c1018]/90 p-1 sm:rounded-full"
          role="group"
          aria-label="Try GAZE protection modes"
        >
          {(['clear', 'away', 'nearby'] as SimMode[]).map((key) => {
            const active = mode === key;
            const Icon = key === 'clear' ? Eye : key === 'away' ? EyeOff : Users;
            return (
              <button
                key={key}
                type="button"
                data-mode={key}
                aria-pressed={active}
                onClick={() => setMode(key)}
                className={`stage-btn relative inline-flex min-h-[34px] items-center gap-1.5 rounded-full px-3 py-1.5 text-xs font-semibold transition-colors sm:text-[13px] ${
                  active ? 'is-active text-white' : 'text-slate-400 hover:text-slate-200'
                }`}
              >
                {active && (
                  <motion.span
                    layoutId="hero-mode-pill"
                    transition={{ type: 'spring', stiffness: 420, damping: 32 }}
                    className="absolute inset-0 rounded-full bg-blue-600 shadow-[0_0_20px_rgba(37,99,235,0.45)]"
                  />
                )}
                <Icon className="relative z-10 h-3.5 w-3.5" />
                <span className="relative z-10">{MODE_META[key].label}</span>
              </button>
            );
          })}
        </div>

        <div
          className="inline-flex items-center gap-1 rounded-full border border-white/[0.08] bg-[#0c1018]/80 px-2 py-1 text-[11px]"
          role="group"
          aria-label="Blur strength preset"
        >
          <span className="px-1.5 font-medium text-slate-400">Blur:</span>
          {(['Subtle', 'Balanced', 'Deep'] as BlurPreset[]).map((preset) => (
            <button
              key={preset}
              type="button"
              onClick={() => setBlurPreset(preset)}
              aria-pressed={blurPreset === preset}
              className={`rounded-full px-2 py-0.5 font-medium transition ${
                blurPreset === preset
                  ? 'bg-white/15 text-white'
                  : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              {preset}
            </button>
          ))}
        </div>
      </div>

      {/* Laptop screen frame */}
      <div
        id="hero-screen"
        data-covered={meta.covered ? 'true' : 'false'}
        data-mode={mode}
        className="relative w-full min-w-0 overflow-hidden rounded-2xl border border-white/[0.11] bg-[#0a0e17] shadow-[0_28px_80px_rgba(0,0,0,0.65),0_0_50px_rgba(37,99,235,0.12)]"
      >
        {/* Top webcam bezel bar */}
        <div className="flex items-center justify-between border-b border-white/[0.07] bg-[#0d121d] px-4 py-2.5 text-xs">
          <div className="flex items-center gap-2">
            <span className="inline-flex h-2.5 w-2.5 rounded-full bg-slate-700 ring-1 ring-white/15" />
            <span
              className={`h-2 w-2 rounded-full transition-colors ${
                meta.covered
                  ? 'animate-pulse bg-amber-400 shadow-[0_0_10px_#fbbf24]'
                  : 'bg-emerald-400 shadow-[0_0_10px_#34d399]'
              }`}
            />
            <span className="font-mono text-[11px] font-medium text-slate-300">
              {meta.covered ? 'SHIELD ENGAGED' : 'LOCAL CAMERA READY'}
            </span>
          </div>
          <span className="inline-flex items-center gap-1 rounded-full border border-white/[0.08] bg-white/[0.03] px-2 py-0.5 font-mono text-[10px] text-slate-400">
            <ShieldCheck className="h-3 w-3 text-emerald-400" />
            OFFLINE
          </span>
        </div>

        {/* Simulated desktop workspace area */}
        <div className="relative min-h-[265px] p-4 sm:min-h-[305px] sm:p-5">
          <motion.div
            animate={{
              filter: meta.covered ? `blur(${BLUR_PX[blurPreset]}px)` : 'blur(0px)',
              scale: meta.covered ? 0.98 : 1
            }}
            transition={{ duration: 0.24, ease: 'easeOut' }}
            className="flex h-full flex-col justify-between gap-4"
            aria-hidden="true"
          >
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="text-sm font-semibold text-slate-100">
                Payroll &amp; Access Keys &mdash; Q4
              </span>
              <span className="inline-flex items-center gap-1.5 rounded-full border border-emerald-400/25 bg-emerald-400/10 px-2.5 py-0.5 text-[11px] font-semibold text-emerald-300">
                <span className="h-1.5 w-1.5 rounded-full bg-emerald-400" />
                Protected &middot; Screen clear
              </span>
            </div>

            <div className="space-y-3 rounded-xl border border-white/[0.07] bg-[#121826]/95 p-4">
              <div className="flex items-center justify-between border-b border-white/[0.06] pb-2.5">
                <span className="text-xs text-slate-400">Primary Account Balance</span>
                <strong className="font-mono text-base font-bold text-white">$48,920.00</strong>
              </div>
              <div className="flex items-center justify-between border-b border-white/[0.06] pb-2.5">
                <span className="text-xs text-slate-400">Production API Token</span>
                <span className="rounded bg-amber-400/10 px-2 py-0.5 font-mono text-xs font-medium text-amber-300">
                  live_9f8c...3a1b
                </span>
              </div>
              <p className="text-xs leading-relaxed text-slate-300">
                Salary adjustments and client contract terms ready for tomorrow&apos;s board call. Keep window private in shared spaces.
              </p>
            </div>

            {/* Live animated optical beam bar */}
            <div className="flex items-center justify-between gap-3 pt-1">
              <div className="inline-flex items-center gap-2 text-xs text-slate-400">
                <span className="inline-flex h-5 w-5 items-center justify-center rounded-md bg-white/[0.06]">
                  <span className="h-2 w-2 rounded-full bg-emerald-400" />
                </span>
                <span>GAZE running locally &middot; 9 ms cycle</span>
              </div>

              <svg
                viewBox="0 0 120 22"
                width={120}
                height={22}
                className="shrink-0"
                fill="none"
              >
                <circle cx="12" cy="11" r="5" stroke="#64748b" strokeWidth="1.6" />
                <motion.line
                  x1="22"
                  y1="11"
                  x2="92"
                  y2="11"
                  stroke="#34d399"
                  strokeWidth="1.8"
                  strokeDasharray="4 4"
                  animate={{ strokeDashoffset: [0, -16] }}
                  transition={{ duration: 1.4, repeat: Infinity, ease: 'linear' }}
                />
                <rect
                  x="96"
                  y="4"
                  width="14"
                  height="14"
                  rx="3"
                  stroke="#34d399"
                  strokeWidth="1.6"
                  fill="#34d399"
                  fillOpacity="0.16"
                />
              </svg>
            </div>
          </motion.div>

          {/* Animated frosted glass shield overlay */}
          <AnimatePresence>
            {meta.covered && (
              <motion.div
                initial={{ opacity: 0 }}
                animate={{ opacity: 1 }}
                exit={{ opacity: 0 }}
                transition={{ duration: 0.22 }}
                className="absolute inset-0 flex flex-col items-center justify-center bg-[#080b12]/80 p-5 text-center backdrop-blur-xl"
              >
                {mode === 'away' ? (
                  <svg viewBox="0 0 196 72" width={196} height={72} className="mb-3" fill="none">
                    <rect
                      x="16"
                      y="15"
                      width="48"
                      height="36"
                      rx="6"
                      fill="#121826"
                      stroke="#60a5fa"
                      strokeWidth="1.7"
                    />
                    <path d="M33 51h14l2 6H31l2-6Z" fill="#64748b" />
                    <path
                      d="M30 33c3-4.5 6.8-6.8 10-6.8s7 2.3 10 6.8c-3 4.5-6.8 6.8-10 6.8s-7-2.3-10-6.8Z"
                      stroke="#f8fafc"
                      strokeWidth="1.6"
                    />
                    <circle cx="40" cy="33" r="2.2" fill="#60a5fa" />

                    <line
                      x1="74"
                      y1="33"
                      x2="116"
                      y2="33"
                      stroke="#fbbf24"
                      strokeWidth="1.7"
                      strokeDasharray="4 4"
                      strokeOpacity="0.7"
                    />
                    <path
                      d="M91 28l8 10M99 28l-8 10"
                      stroke="#fbbf24"
                      strokeWidth="1.8"
                      strokeLinecap="round"
                    />

                    <motion.g
                      animate={{ x: [0, 5, 0] }}
                      transition={{ duration: 2.6, repeat: Infinity, ease: 'easeInOut' }}
                    >
                      <circle cx="146" cy="29" r="11" fill="#1e293b" stroke="#f8fafc" strokeWidth="1.7" />
                      <circle cx="151" cy="27" r="2" fill="#fbbf24" />
                      <path
                        d="M129 55c0-8.5 7.5-13.5 17-13.5s17 5 17 13.5"
                        stroke="#f8fafc"
                        strokeWidth="1.7"
                        strokeLinecap="round"
                      />
                    </motion.g>
                  </svg>
                ) : (
                  <svg viewBox="0 0 196 72" width={196} height={72} className="mb-3" fill="none">
                    <rect
                      x="14"
                      y="15"
                      width="48"
                      height="36"
                      rx="6"
                      fill="#121826"
                      stroke="#fbbf24"
                      strokeWidth="1.7"
                    />
                    <path d="M31 51h14l2 6H29l2-6Z" fill="#64748b" />
                    <path
                      d="M28 33c3-4.5 6.8-6.8 10-6.8s7 2.3 10 6.8c-3 4.5-6.8 6.8-10 6.8s-7-2.3-10-6.8Z"
                      stroke="#f8fafc"
                      strokeWidth="1.6"
                    />
                    <circle cx="38" cy="33" r="2.2" fill="#fbbf24" />

                    <circle cx="110" cy="32" r="10" fill="#1e293b" stroke="#94a3b8" strokeWidth="1.7" />
                    <path
                      d="M95 55c0-7.5 6.5-12 15-12s15 4.5 15 12"
                      stroke="#94a3b8"
                      strokeWidth="1.7"
                      strokeLinecap="round"
                    />

                    <motion.g
                      animate={{ x: [6, 0, 6] }}
                      transition={{ duration: 2.5, repeat: Infinity, ease: 'easeInOut' }}
                    >
                      <circle cx="154" cy="25" r="11" fill="#451a03" stroke="#fbbf24" strokeWidth="1.8" />
                      <path
                        d="M138 55c0-8.5 7-13.5 16-13.5s16 5 16 13.5"
                        fill="#451a03"
                        fillOpacity="0.45"
                        stroke="#fbbf24"
                        strokeWidth="1.8"
                        strokeLinecap="round"
                      />
                    </motion.g>

                    <motion.path
                      d="M68 25c5 4 5 12 0 16"
                      stroke="#fbbf24"
                      strokeWidth="1.8"
                      strokeLinecap="round"
                      animate={{ opacity: [0.3, 1, 0.3] }}
                      transition={{ duration: 1.6, repeat: Infinity }}
                    />
                    <motion.path
                      d="M76 20c7 7 7 19 0 26"
                      stroke="#fbbf24"
                      strokeWidth="1.8"
                      strokeLinecap="round"
                      animate={{ opacity: [0.2, 0.9, 0.2] }}
                      transition={{ duration: 1.6, delay: 0.25, repeat: Infinity }}
                    />
                  </svg>
                )}

                <p className="text-lg font-bold tracking-tight text-white">{meta.title}</p>
                <p className="mt-1 text-xs text-slate-300">{meta.sub}</p>

                <button
                  type="button"
                  onClick={() => setMode('clear')}
                  className="mt-4 inline-flex items-center gap-1.5 rounded-full border border-white/15 bg-white/10 px-3.5 py-1.5 text-xs font-semibold text-white transition hover:bg-white/20"
                >
                  <Lock className="h-3.5 w-3.5 text-blue-300" />
                  Look back to reveal
                </button>
              </motion.div>
            )}
          </AnimatePresence>
        </div>
      </div>

      <p role="status" aria-live="polite" className="mt-3 text-sm text-slate-400">
        {meta.caption}
      </p>
    </div>
  );
}
