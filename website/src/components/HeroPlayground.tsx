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
      {/* Mode switcher & blur selector */}
      <div className="mb-3.5 flex flex-wrap items-center justify-between gap-2.5">
        <div
          className="inline-flex flex-wrap items-center gap-1 rounded-xl border border-[#F5F5DC]/10 bg-[#191715] p-1 sm:rounded-full"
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
                  active ? 'is-active text-[#121110]' : 'text-[#B8AFA2] hover:text-[#F5F5DC]'
                }`}
              >
                {active && (
                  <motion.span
                    layoutId="hero-mode-pill"
                    transition={{ duration: 0.2, ease: 'easeOut' }}
                    className="absolute inset-0 rounded-full bg-[#E35336]"
                  />
                )}
                <Icon className="relative z-10 h-3.5 w-3.5" />
                <span className="relative z-10">{MODE_META[key].label}</span>
              </button>
            );
          })}
        </div>

        <div
          className="inline-flex items-center gap-1 rounded-full border border-[#F5F5DC]/10 bg-[#191715] px-2 py-1 text-[11px]"
          role="group"
          aria-label="Blur strength preset"
        >
          <span className="px-1.5 font-medium text-[#9C9488]">Blur:</span>
          {(['Subtle', 'Balanced', 'Deep'] as BlurPreset[]).map((preset) => (
            <button
              key={preset}
              type="button"
              onClick={() => setBlurPreset(preset)}
              aria-pressed={blurPreset === preset}
              className={`rounded-full px-2 py-0.5 font-semibold transition ${
                blurPreset === preset
                  ? 'bg-[#F5F5DC] text-[#121110]'
                  : 'text-[#B8AFA2] hover:text-[#F5F5DC]'
              }`}
            >
              {preset}
            </button>
          ))}
        </div>
      </div>

      {/* Matte laptop window frame */}
      <div
        id="hero-screen"
        data-covered={meta.covered ? 'true' : 'false'}
        data-mode={mode}
        className="relative w-full min-w-0 overflow-hidden rounded-xl border border-[#F5F5DC]/12 bg-[#161412] shadow-2xl"
      >
        {/* Webcam bezel header */}
        <div className="flex items-center justify-between border-b border-[#F5F5DC]/[0.08] bg-[#1B1917] px-4 py-2.5 text-xs">
          <div className="flex items-center gap-2">
            <span className="inline-flex h-2.5 w-2.5 rounded-full bg-[#2E2A25]" />
            <span
              className={`h-2 w-2 rounded-full transition-colors ${
                meta.covered ? 'bg-[#E35336]' : 'bg-[#F4A460]'
              }`}
            />
            <span className="font-mono text-[11px] font-medium text-[#D6CFC2]">
              {meta.covered ? 'Protection covered' : 'Local camera ready'}
            </span>
          </div>
          <span className="inline-flex items-center gap-1 rounded-md border border-[#F5F5DC]/10 bg-[#141210] px-2 py-0.5 font-mono text-[10px] text-[#C9C2B6]">
            <ShieldCheck className="h-3 w-3 text-[#F4A460]" />
            OFFLINE
          </span>
        </div>

        {/* Simulated workspace area */}
        <div className="relative min-h-[265px] p-4 sm:min-h-[305px] sm:p-5">
          <motion.div
            animate={{
              filter: meta.covered ? `blur(${BLUR_PX[blurPreset]}px)` : 'blur(0px)',
              scale: meta.covered ? 0.985 : 1
            }}
            transition={{ duration: 0.22, ease: 'easeOut' }}
            className="flex h-full flex-col justify-between gap-4"
            aria-hidden="true"
          >
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="text-sm font-semibold text-[#F5F5DC]">
                Payroll &amp; Access Keys &mdash; Q4
              </span>
              <span className="inline-flex items-center gap-1.5 rounded-full border border-[#F4A460]/30 bg-[#F4A460]/10 px-2.5 py-0.5 text-[11px] font-semibold text-[#F4A460]">
                <span className="h-1.5 w-1.5 rounded-full bg-[#F4A460]" />
                Protected &middot; Screen clear
              </span>
            </div>

            <div className="space-y-3 rounded-lg border border-[#F5F5DC]/[0.08] bg-[#1D1A17] p-4">
              <div className="flex items-center justify-between border-b border-[#F5F5DC]/[0.07] pb-2.5">
                <span className="text-xs text-[#9C9488]">Primary Account Balance</span>
                <strong className="font-mono text-base font-bold text-[#F5F5DC]">$48,920.00</strong>
              </div>
              <div className="flex items-center justify-between border-b border-[#F5F5DC]/[0.07] pb-2.5">
                <span className="text-xs text-[#9C9488]">Production API Token</span>
                <span className="rounded bg-[#A0522D]/30 px-2 py-0.5 font-mono text-xs font-medium text-[#F5F5DC]">
                  live_9f8c...3a1b
                </span>
              </div>
              <p className="text-xs leading-relaxed text-[#C9C2B6]">
                Salary adjustments and client contract terms ready for tomorrow&apos;s board call. Keep window private in shared spaces.
              </p>
            </div>

            {/* Quiet optical connection line */}
            <div className="flex items-center justify-between gap-3 pt-1">
              <div className="inline-flex items-center gap-2 text-xs text-[#9C9488]">
                <span className="inline-flex h-5 w-5 items-center justify-center rounded-md bg-[#24211D]">
                  <span className="h-2 w-2 rounded-full bg-[#F4A460]" />
                </span>
                <span>GAZE active on PC &middot; 9 ms cycle</span>
              </div>

              <svg
                viewBox="0 0 120 22"
                width={120}
                height={22}
                className="shrink-0"
                fill="none"
              >
                <circle cx="12" cy="11" r="5" stroke="#9C9488" strokeWidth="1.5" />
                <motion.line
                  x1="22"
                  y1="11"
                  x2="92"
                  y2="11"
                  stroke="#F4A460"
                  strokeWidth="1.6"
                  strokeDasharray="4 4"
                  animate={{ strokeDashoffset: [0, -16] }}
                  transition={{ duration: 1.6, repeat: Infinity, ease: 'linear' }}
                />
                <rect
                  x="96"
                  y="4"
                  width="14"
                  height="14"
                  rx="3"
                  stroke="#F4A460"
                  strokeWidth="1.5"
                  fill="#F4A460"
                  fillOpacity="0.14"
                />
              </svg>
            </div>
          </motion.div>

          {/* Calm frosted shield overlay */}
          <AnimatePresence>
            {meta.covered && (
              <motion.div
                initial={{ opacity: 0 }}
                animate={{ opacity: 1 }}
                exit={{ opacity: 0 }}
                transition={{ duration: 0.2 }}
                className="absolute inset-0 flex flex-col items-center justify-center bg-[#141210]/88 p-5 text-center backdrop-blur-xl"
              >
                {mode === 'away' ? (
                  <svg viewBox="0 0 196 72" width={196} height={72} className="mb-3" fill="none">
                    <rect
                      x="16"
                      y="15"
                      width="48"
                      height="36"
                      rx="6"
                      fill="#1D1A17"
                      stroke="#E35336"
                      strokeWidth="1.6"
                    />
                    <path d="M33 51h14l2 6H31l2-6Z" fill="#7D756B" />
                    <path
                      d="M30 33c3-4.5 6.8-6.8 10-6.8s7 2.3 10 6.8c-3 4.5-6.8 6.8-10 6.8s-7-2.3-10-6.8Z"
                      stroke="#F5F5DC"
                      strokeWidth="1.6"
                    />
                    <circle cx="40" cy="33" r="2.2" fill="#E35336" />

                    <line
                      x1="74"
                      y1="33"
                      x2="116"
                      y2="33"
                      stroke="#F4A460"
                      strokeWidth="1.6"
                      strokeDasharray="4 4"
                      strokeOpacity="0.7"
                    />
                    <path
                      d="M91 28l8 10M99 28l-8 10"
                      stroke="#E35336"
                      strokeWidth="1.8"
                      strokeLinecap="round"
                    />

                    <motion.g
                      animate={{ x: [0, 4, 0] }}
                      transition={{ duration: 2.8, repeat: Infinity, ease: 'easeInOut' }}
                    >
                      <circle cx="146" cy="29" r="11" fill="#24211D" stroke="#F5F5DC" strokeWidth="1.6" />
                      <circle cx="151" cy="27" r="2" fill="#F4A460" />
                      <path
                        d="M129 55c0-8.5 7.5-13.5 17-13.5s17 5 17 13.5"
                        stroke="#F5F5DC"
                        strokeWidth="1.6"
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
                      fill="#1D1A17"
                      stroke="#F4A460"
                      strokeWidth="1.6"
                    />
                    <path d="M31 51h14l2 6H29l2-6Z" fill="#7D756B" />
                    <path
                      d="M28 33c3-4.5 6.8-6.8 10-6.8s7 2.3 10 6.8c-3 4.5-6.8 6.8-10 6.8s-7-2.3-10-6.8Z"
                      stroke="#F5F5DC"
                      strokeWidth="1.6"
                    />
                    <circle cx="38" cy="33" r="2.2" fill="#F4A460" />

                    <circle cx="110" cy="32" r="10" fill="#24211D" stroke="#C9C2B6" strokeWidth="1.6" />
                    <path
                      d="M95 55c0-7.5 6.5-12 15-12s15 4.5 15 12"
                      stroke="#C9C2B6"
                      strokeWidth="1.6"
                      strokeLinecap="round"
                    />

                    <motion.g
                      animate={{ x: [5, 0, 5] }}
                      transition={{ duration: 2.8, repeat: Infinity, ease: 'easeInOut' }}
                    >
                      <circle cx="154" cy="25" r="11" fill="#321F18" stroke="#E35336" strokeWidth="1.7" />
                      <path
                        d="M138 55c0-8.5 7-13.5 16-13.5s16 5 16 13.5"
                        fill="#321F18"
                        fillOpacity="0.45"
                        stroke="#E35336"
                        strokeWidth="1.7"
                        strokeLinecap="round"
                      />
                    </motion.g>

                    <motion.path
                      d="M68 25c5 4 5 12 0 16"
                      stroke="#F4A460"
                      strokeWidth="1.7"
                      strokeLinecap="round"
                      animate={{ opacity: [0.35, 0.95, 0.35] }}
                      transition={{ duration: 1.8, repeat: Infinity }}
                    />
                    <motion.path
                      d="M76 20c7 7 7 19 0 26"
                      stroke="#E35336"
                      strokeWidth="1.7"
                      strokeLinecap="round"
                      animate={{ opacity: [0.25, 0.85, 0.25] }}
                      transition={{ duration: 1.8, delay: 0.25, repeat: Infinity }}
                    />
                  </svg>
                )}

                <p className="text-lg font-bold tracking-tight text-[#F5F5DC]">{meta.title}</p>
                <p className="mt-1 text-xs text-[#C9C2B6]">{meta.sub}</p>

                <button
                  type="button"
                  onClick={() => setMode('clear')}
                  className="mt-4 inline-flex items-center gap-1.5 rounded-full border border-[#F5F5DC]/20 bg-[#24211D] px-3.5 py-1.5 text-xs font-semibold text-[#F5F5DC] transition hover:bg-[#2F2A25]"
                >
                  <Lock className="h-3.5 w-3.5 text-[#F4A460]" />
                  Look back to reveal
                </button>
              </motion.div>
            )}
          </AnimatePresence>
        </div>
      </div>

      <p role="status" aria-live="polite" className="mt-3 text-sm text-[#9C9488]">
        {meta.caption}
      </p>
    </div>
  );
}
