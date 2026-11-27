'use client';

import { useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { Moon, Sun } from 'lucide-react';

export function AppShowcase() {
  const [theme, setTheme] = useState<'dark' | 'light'>('dark');

  return (
    <div className="space-y-16 lg:space-y-20">
      {/* Row 01 */}
      <motion.article
        initial={{ opacity: 0, y: 16 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.15 }}
        transition={{ duration: 0.38 }}
        className="grid grid-cols-1 items-center gap-8 lg:grid-cols-12 lg:gap-12"
      >
        <div className="lg:col-span-5">
          <span className="font-mono text-xs font-bold tracking-widest text-[#F4A460]">01</span>
          <h3 className="mt-2 text-2xl font-bold tracking-tight text-[#F5F5DC] sm:text-3xl">
            Smooth frosted glass over every monitor
          </h3>
          <p className="mt-3 leading-relaxed text-[#B8AFA2]">
            Covers sensitive windows, code, or financial sheets across all connected displays in milliseconds while keeping your screen shares untouched in Zoom or Teams.
          </p>
        </div>
        <figure className="matte-card overflow-hidden rounded-xl p-2 lg:col-span-7">
          <img
            src="/images/frost-overlay.png"
            alt="GAZE frosted privacy overlay covering a Windows desktop cleanly"
            width={1920}
            height={1080}
            className="w-full rounded-lg"
          />
        </figure>
      </motion.article>

      {/* Row 02 */}
      <motion.article
        initial={{ opacity: 0, y: 16 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.15 }}
        transition={{ duration: 0.38 }}
        className="grid grid-cols-1 items-center gap-8 lg:grid-cols-12 lg:gap-12"
      >
        <div className="lg:order-2 lg:col-span-5">
          <span className="font-mono text-xs font-bold tracking-widest text-[#F4A460]">02</span>
          <h3 className="mt-2 text-2xl font-bold tracking-tight text-[#F5F5DC] sm:text-3xl">
            Built native for Windows 11
          </h3>
          <p className="mt-3 leading-relaxed text-[#B8AFA2]">
            Adapts to your Light or Dark Windows theme, shows active protection rules at a glance with no distracting webcam feed on Home, and closes cleanly down to tray monitoring.
          </p>

          <div
            className="mt-5 inline-flex items-center gap-1 rounded-full border border-[#F5F5DC]/12 bg-[#141210] p-1"
            role="group"
            aria-label="Preview Dark or Light Windows theme"
          >
            <button
              type="button"
              data-theme-img="/images/home-dark.png"
              aria-pressed={theme === 'dark'}
              onClick={() => setTheme('dark')}
              className={`theme-btn inline-flex items-center gap-1.5 rounded-full px-3.5 py-1.5 text-xs font-semibold transition ${
                theme === 'dark'
                  ? 'is-active bg-[#292521] text-[#F5F5DC]'
                  : 'text-[#9C9488] hover:text-[#F5F5DC]'
              }`}
            >
              <Moon className="h-3.5 w-3.5" />
              Dark
            </button>
            <button
              type="button"
              data-theme-img="/images/home-light.png"
              aria-pressed={theme === 'light'}
              onClick={() => setTheme('light')}
              className={`theme-btn inline-flex items-center gap-1.5 rounded-full px-3.5 py-1.5 text-xs font-semibold transition ${
                theme === 'light'
                  ? 'is-active bg-[#F5F5DC] text-[#121110]'
                  : 'text-[#9C9488] hover:text-[#F5F5DC]'
              }`}
            >
              <Sun className="h-3.5 w-3.5" />
              Light
            </button>
          </div>
        </div>

        <figure className="matte-card relative overflow-hidden rounded-xl p-2 lg:order-1 lg:col-span-7">
          <AnimatePresence mode="wait">
            <motion.img
              key={theme}
              id="home-theme-img"
              src={theme === 'dark' ? '/images/home-dark.png' : '/images/home-light.png'}
              alt={`GAZE home control window in Windows 11 ${theme} theme`}
              width={1470}
              height={1050}
              initial={{ opacity: 0.45 }}
              animate={{ opacity: 1 }}
              exit={{ opacity: 0.45 }}
              transition={{ duration: 0.16 }}
              className="w-full rounded-lg"
            />
          </AnimatePresence>
        </figure>
      </motion.article>

      {/* Row 03 */}
      <motion.article
        initial={{ opacity: 0, y: 16 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.15 }}
        transition={{ duration: 0.38 }}
        className="grid grid-cols-1 items-center gap-8 lg:grid-cols-12 lg:gap-12"
      >
        <div className="lg:col-span-5">
          <span className="font-mono text-xs font-bold tracking-widest text-[#F4A460]">03</span>
          <h3 className="mt-2 text-2xl font-bold tracking-tight text-[#F5F5DC] sm:text-3xl">
            Tuned to your desk and keyboard
          </h3>
          <p className="mt-3 leading-relaxed text-[#B8AFA2]">
            A guided 6-pose calibration maps where your displays sit and accounts for glancing down at your keyboard, preventing annoying false triggers while working.
          </p>
        </div>
        <figure className="matte-card overflow-hidden rounded-xl p-2 lg:col-span-7">
          <img
            src="/images/onboarding-calibrate-dark.png"
            alt="GAZE 6-pose onboarding calibration wizard screen"
            width={1091}
            height={847}
            className="w-full rounded-lg"
          />
        </figure>
      </motion.article>

      {/* Row 04 */}
      <motion.article
        initial={{ opacity: 0, y: 16 }}
        whileInView={{ opacity: 1, y: 0 }}
        viewport={{ once: true, amount: 0.15 }}
        transition={{ duration: 0.38 }}
        className="grid grid-cols-1 items-center gap-8 lg:grid-cols-12 lg:gap-12"
      >
        <div className="lg:order-2 lg:col-span-5">
          <span className="font-mono text-xs font-bold tracking-widest text-[#F4A460]">04</span>
          <h3 className="mt-2 text-2xl font-bold tracking-tight text-[#F5F5DC] sm:text-3xl">
            Adjust blur or escape in one shortcut
          </h3>
          <p className="mt-3 leading-relaxed text-[#B8AFA2]">
            Fine-tune blur strength, dark tint, presets, or multi-monitor behavior anytime. Lock manually or clear protection immediately whenever needed:
          </p>
          <div className="mt-4 flex flex-wrap items-center gap-4 text-xs text-[#F5F5DC]">
            <div className="flex items-center gap-1.5">
              <span className="keycap">Ctrl</span>
              <span>+</span>
              <span className="keycap">Alt</span>
              <span>+</span>
              <span className="keycap">G</span>
              <span className="ml-1 text-[#9C9488]">Cover</span>
            </div>
            <div className="flex items-center gap-1.5">
              <span className="keycap">Ctrl</span>
              <span>+</span>
              <span className="keycap">Alt</span>
              <span>+</span>
              <span className="keycap">Shift</span>
              <span>+</span>
              <span className="keycap">G</span>
              <span className="ml-1 text-[#9C9488]">Reveal</span>
            </div>
          </div>
        </div>
        <figure className="matte-card overflow-hidden rounded-xl p-2 lg:order-1 lg:col-span-7">
          <img
            src="/images/settings-overlay-dark.png"
            alt="GAZE overlay customization settings screen with live preview"
            width={1470}
            height={1050}
            className="w-full rounded-lg"
          />
        </figure>
      </motion.article>
    </div>
  );
}
