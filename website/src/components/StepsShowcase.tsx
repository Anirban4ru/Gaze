'use client';

import { motion } from 'framer-motion';

const steps = [
  {
    num: '1',
    kind: 'calibrate' as const,
    title: 'Quick posture setup',
    body: 'Look toward your screen edges and keyboard once during setup so ordinary work glances stay completely clear.'
  },
  {
    num: '2',
    kind: 'tray' as const,
    title: 'Runs quietly in tray',
    body: 'Sits unobtrusively in your Windows system tray with minimal battery impact, zero popups, and zero internet traffic.'
  },
  {
    num: '3',
    kind: 'shield' as const,
    title: 'Frosts before eyes read',
    body: 'Turn away or get a bystander behind you? Connected screens blur immediately and clear cleanly when you look back.'
  }
];

function StepDiagram({ kind }: { kind: 'calibrate' | 'tray' | 'shield' }) {
  return (
    <div
      aria-hidden="true"
      className="mb-5 flex h-40 w-full items-center justify-center overflow-hidden rounded-xl border border-[#A0522D]/30 bg-[#0d0a08]"
    >
      {kind === 'calibrate' && (
        <svg viewBox="0 0 280 140" className="h-full w-full max-w-[280px]" fill="none">
          <rect
            x="64"
            y="18"
            width="152"
            height="84"
            rx="8"
            fill="#1a1310"
            stroke="#5c3624"
            strokeWidth="1.6"
          />
          <rect x="72" y="26" width="136" height="68" rx="4" fill="#100c0a" />
          <path d="M126 102h28l4 10h-36l4-10Z" fill="#5c3624" />
          <rect x="108" y="112" width="64" height="4" rx="2" fill="#7c472d" />

          <rect
            x="86"
            y="121"
            width="108"
            height="12"
            rx="4"
            fill="#1a1310"
            stroke="#5c3624"
            strokeWidth="1.4"
          />
          <line
            x1="96"
            y1="127"
            x2="184"
            y2="127"
            stroke="#7c472d"
            strokeWidth="2"
            strokeDasharray="6 4"
          />

          <path
            d="M140 60 L88 40 L192 40 L140 127 Z"
            stroke="#F4A460"
            strokeOpacity="0.4"
            strokeWidth="1.4"
            strokeDasharray="4 4"
          />

          <circle cx="88" cy="40" r="4.5" fill="#2a1c16" stroke="#b4a796" strokeWidth="1.6" />
          <circle cx="192" cy="40" r="4.5" fill="#2a1c16" stroke="#b4a796" strokeWidth="1.6" />
          <circle cx="140" cy="60" r="5" fill="#F4A460" />
          <circle cx="140" cy="127" r="4.5" fill="#2a1c16" stroke="#b4a796" strokeWidth="1.6" />

          <motion.g
            animate={{
              x: [140, 88, 192, 140, 140],
              y: [60, 40, 40, 127, 60]
            }}
            transition={{
              duration: 5.8,
              repeat: Infinity,
              ease: 'easeInOut'
            }}
          >
            <circle
              cx="0"
              cy="0"
              r="11"
              stroke="#E35336"
              strokeWidth="1.8"
              fill="#E35336"
              fillOpacity="0.22"
            />
            <circle cx="0" cy="0" r="3.5" fill="#F5F5DC" />
          </motion.g>

          <motion.g
            transform="translate(226, 26)"
            animate={{ opacity: [0.5, 1, 0.5] }}
            transition={{ duration: 2.9, repeat: Infinity }}
          >
            <rect
              x="0"
              y="0"
              width="34"
              height="20"
              rx="10"
              fill="#A0522D"
              fillOpacity="0.35"
              stroke="#F4A460"
              strokeWidth="1.2"
            />
            <path
              d="M11 10.2l3.5 3.3 7.5-7"
              stroke="#F5F5DC"
              strokeWidth="1.8"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
          </motion.g>
        </svg>
      )}

      {kind === 'tray' && (
        <svg viewBox="0 0 280 140" className="h-full w-full max-w-[280px]" fill="none">
          <rect
            x="20"
            y="94"
            width="166"
            height="28"
            rx="7"
            fill="#1a1310"
            stroke="#5c3624"
            strokeWidth="1.5"
          />
          <rect x="30" y="102" width="12" height="12" rx="3" fill="#E35336" fillOpacity="0.35" />
          <rect x="47" y="102" width="12" height="12" rx="3" fill="#2a1c16" />
          <line x1="72" y1="108" x2="108" y2="108" stroke="#5c3624" strokeWidth="3" strokeLinecap="round" />

          <motion.g
            animate={{ y: [0, -3, 0] }}
            transition={{ duration: 3.4, repeat: Infinity, ease: 'easeInOut' }}
          >
            <rect
              x="36"
              y="22"
              width="84"
              height="54"
              rx="7"
              fill="#19120e"
              stroke="#E35336"
              strokeOpacity="0.55"
              strokeWidth="1.5"
            />
            <rect x="45" y="32" width="34" height="4" rx="2" fill="#7c472d" />
            <rect
              x="45"
              y="42"
              width="66"
              height="22"
              rx="4"
              fill="#100c0a"
              stroke="#45281a"
              strokeWidth="1"
            />
            <circle cx="57" cy="53" r="3" fill="#F4A460" />
            <rect x="64" y="51" width="36" height="4" rx="2" fill="#d6cbb9" />
          </motion.g>

          <motion.path
            d="M126 52 Q154 56 158 92"
            stroke="#F4A460"
            strokeWidth="1.6"
            strokeDasharray="4 4"
            strokeLinecap="round"
            animate={{ strokeDashoffset: [0, -16] }}
            transition={{ duration: 1.8, repeat: Infinity, ease: 'linear' }}
          />

          <g transform="translate(158, 108)">
            <motion.circle
              cx="0"
              cy="0"
              r="14"
              fill="#F4A460"
              animate={{ scale: [0.85, 1.5], opacity: [0.45, 0] }}
              transition={{ duration: 2.2, repeat: Infinity, ease: 'easeOut' }}
            />
            <rect x="-12" y="-11" width="24" height="22" rx="6" fill="#100c0a" stroke="#F4A460" strokeOpacity="0.6" />
            <path
              d="M-8 0c2.2-3.4 4.8-5 8-5s5.8 1.6 8 5c-2.2 3.4-4.8 5-8 5s-5.8-1.6-8-5Z"
              stroke="#F5F5DC"
              strokeWidth="1.5"
            />
            <circle cx="0" cy="0" r="2.5" fill="#F4A460" />
          </g>

          <g transform="translate(204, 32)">
            <rect
              x="0"
              y="0"
              width="58"
              height="90"
              rx="10"
              fill="#1a1310"
              stroke="#5c3624"
              strokeWidth="1.4"
            />
            <path
              d="M18 33a6.5 6.5 0 0 1 12.2-2.6A5 5 0 1 1 33 40H19a4.5 4.5 0 0 1-1-8.9Z"
              fill="#2a1c16"
              stroke="#b4a796"
              strokeWidth="1.4"
            />
            <line
              x1="15"
              y1="42"
              x2="43"
              y2="20"
              stroke="#E35336"
              strokeWidth="1.9"
              strokeLinecap="round"
            />
            <text
              x="29"
              y="62"
              textAnchor="middle"
              fontSize="10"
              fontWeight="700"
              fill="#F5F5DC"
              fontFamily="ui-monospace, monospace"
            >
              0 KB
            </text>
            <text
              x="29"
              y="76"
              textAnchor="middle"
              fontSize="9"
              fontWeight="600"
              fill="#F4A460"
              fontFamily="system-ui, sans-serif"
            >
              Offline
            </text>
          </g>
        </svg>
      )}

      {kind === 'shield' && (
        <svg viewBox="0 0 280 140" className="h-full w-full max-w-[280px]" fill="none">
          <rect
            x="28"
            y="20"
            width="156"
            height="92"
            rx="9"
            fill="#1a1310"
            stroke="#5c3624"
            strokeWidth="1.6"
          />
          <rect x="36" y="28" width="140" height="76" rx="5" fill="#0d0a08" />
          <path d="M94 112h24l4 10H90l4-10Z" fill="#5c3624" />
          <rect x="77" y="122" width="58" height="4" rx="2" fill="#7c472d" />

          <rect x="48" y="40" width="56" height="6" rx="3" fill="#E35336" fillOpacity="0.65" />
          <rect x="48" y="53" width="114" height="5" rx="2.5" fill="#2c1d16" />
          <rect x="48" y="64" width="96" height="5" rx="2.5" fill="#2c1d16" />
          <rect x="48" y="75" width="70" height="5" rx="2.5" fill="#F4A460" fillOpacity="0.5" />

          <motion.g
            animate={{ opacity: [0, 0, 1, 1, 0] }}
            transition={{ duration: 4.8, times: [0, 0.25, 0.36, 0.78, 1], repeat: Infinity }}
          >
            <rect x="36" y="28" width="140" height="76" rx="5" fill="#130d0b" fillOpacity="0.94" />
            <rect
              x="42"
              y="34"
              width="128"
              height="64"
              rx="4"
              stroke="#F4A460"
              strokeOpacity="0.45"
              strokeDasharray="3 3"
            />
            <path
              d="M90 66c3.8-6 9-9 16-9s12.2 3 16 9c-3.8 6-9 9-16 9s-12.2-3-16-9Z"
              stroke="#F5F5DC"
              strokeWidth="2"
            />
            <circle cx="106" cy="66" r="4" stroke="#E35336" strokeWidth="1.7" />
            <circle cx="106" cy="66" r="1.5" fill="#F5F5DC" />
          </motion.g>

          <motion.g
            animate={{ x: [24, 0, 0, 24], opacity: [0.35, 1, 1, 0.35] }}
            transition={{ duration: 4.8, times: [0, 0.3, 0.75, 1], repeat: Infinity }}
          >
            <circle cx="228" cy="50" r="11" fill="#431a10" stroke="#E35336" strokeWidth="1.7" />
            <path
              d="M210 92c0-11 8-18 18-18s18 7 18 18"
              fill="#431a10"
              fillOpacity="0.5"
              stroke="#E35336"
              strokeWidth="1.7"
              strokeLinecap="round"
            />
          </motion.g>

          <motion.path
            d="M190 44c6 5 6 15 0 20"
            stroke="#F4A460"
            strokeWidth="2"
            strokeLinecap="round"
            animate={{ opacity: [0, 0, 0.95, 0.95, 0] }}
            transition={{ duration: 4.8, times: [0, 0.22, 0.35, 0.75, 1], repeat: Infinity }}
          />
          <motion.path
            d="M198 38c9 8 9 24 0 32"
            stroke="#E35336"
            strokeWidth="2"
            strokeLinecap="round"
            animate={{ opacity: [0, 0, 0.85, 0.85, 0] }}
            transition={{ duration: 4.8, times: [0, 0.26, 0.38, 0.75, 1], repeat: Infinity }}
          />
        </svg>
      )}
    </div>
  );
}

export function StepsShowcase() {
  return (
    <div className="grid grid-cols-1 gap-6 md:grid-cols-3">
      {steps.map((step, i) => (
        <motion.article
          key={step.num}
          initial={{ opacity: 0, y: 18 }}
          whileInView={{ opacity: 1, y: 0 }}
          viewport={{ once: true, amount: 0.2 }}
          transition={{ duration: 0.45, delay: i * 0.08, ease: 'easeOut' }}
          className="glass-card rounded-2xl p-6 transition-colors"
        >
          <StepDiagram kind={step.kind} />
          <div className="mb-2.5 flex items-center gap-3">
            <span className="inline-flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-[#A0522D]/35 font-mono text-xs font-bold text-[#F4A460] ring-1 ring-[#E35336]/55">
              {step.num}
            </span>
            <h3 className="text-base font-bold tracking-tight text-[#F5F5DC]">{step.title}</h3>
          </div>
          <p className="text-sm leading-relaxed text-[#c7baa8]">{step.body}</p>
        </motion.article>
      ))}
    </div>
  );
}
