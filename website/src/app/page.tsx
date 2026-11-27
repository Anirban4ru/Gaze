import { ArrowDown, ArrowRight, ShieldCheck } from 'lucide-react';
import { HeroPlayground } from '@/components/HeroPlayground';
import { StepsShowcase } from '@/components/StepsShowcase';
import { AppShowcase } from '@/components/AppShowcase';
import { PrivacyBento } from '@/components/PrivacyBento';
import { DownloadFaq } from '@/components/DownloadFaq';
import { INSTALLER_URL, VERSION } from '@/lib/constants';

export default function HomePage() {
  return (
    <div className="relative">
      {/* Subtle atmospheric top glow and faded dot grid */}
      <div
        aria-hidden="true"
        className="pointer-events-none absolute inset-x-0 top-0 h-[620px] overflow-hidden"
      >
        <div className="bg-obsidian-grid absolute inset-0 opacity-45 [mask-image:radial-gradient(ellipse_75%_65%_at_50%_15%,#000_35%,transparent_100%)]" />
        <div className="absolute left-1/2 top-[-140px] h-[420px] w-[780px] -translate-x-1/2 rounded-full bg-blue-600/20 blur-[130px]" />
      </div>

      {/* Viewport 1: Hero & Interactive Playground */}
      <section className="relative mx-auto max-w-6xl px-4 pb-20 pt-12 sm:px-6 lg:px-8 lg:pb-28 lg:pt-20">
        <div className="grid grid-cols-1 items-center gap-12 lg:grid-cols-12 lg:gap-10">
          <div className="lg:col-span-5">
            <span className="inline-flex items-center gap-2 rounded-full border border-white/10 bg-white/[0.04] px-3.5 py-1 text-xs font-semibold text-slate-300">
              <span className="h-2 w-2 rounded-full bg-emerald-400 shadow-[0_0_8px_#34d399]" />
              Free &amp; open source &middot; Windows 10 &amp; 11
            </span>

            <h1 className="mt-6 text-5xl font-extrabold tracking-tight text-white sm:text-6xl">
              Look away.
              <br />
              <span className="bg-gradient-to-r from-white via-blue-100 to-blue-400 bg-clip-text text-transparent">
                Covered.
              </span>
            </h1>

            <p className="mt-5 max-w-lg text-base leading-relaxed text-slate-300 sm:text-lg">
              GAZE uses your webcam locally on your PC to blur your screen the instant you turn away or someone walks up behind you. Look back, and it clears smoothly.
            </p>

            <div className="mt-8 flex flex-wrap items-center gap-3.5">
              <a
                href={INSTALLER_URL}
                className="inline-flex min-h-[48px] items-center gap-2 rounded-xl bg-blue-600 px-6 py-3 text-sm font-semibold text-white shadow-[0_0_32px_rgba(37,99,235,0.45)] transition hover:bg-blue-500"
              >
                <ArrowDown className="h-4 w-4" />
                Download for Windows
              </a>
              <a
                href="#how-it-works"
                className="inline-flex min-h-[48px] items-center gap-2 rounded-xl border border-white/15 bg-white/[0.04] px-5 py-3 text-sm font-semibold text-slate-200 transition hover:border-white/25 hover:bg-white/[0.08]"
              >
                See how it works
                <ArrowRight className="h-4 w-4" />
              </a>
            </div>

            <div className="mt-7 flex flex-wrap items-center gap-x-5 gap-y-2 text-xs font-medium text-slate-400">
              <span className="inline-flex items-center gap-1.5">
                <ShieldCheck className="h-3.5 w-3.5 text-emerald-400" />
                v{VERSION} &middot; 100% offline
              </span>
              <span>Zero saved frames</span>
              <span>macOS not available today</span>
            </div>
          </div>

          <div className="lg:col-span-7">
            <HeroPlayground />
          </div>
        </div>
      </section>

      {/* Viewport 2: How It Works (3 Animated SVG Step Cards) */}
      <section
        id="how-it-works"
        className="scroll-mt-20 border-t border-white/[0.07] py-20 lg:py-28"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-14 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-blue-400">
              How it works
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
              Private in three calm steps
            </h2>
            <p className="mt-3 text-base text-slate-400 sm:text-lg">
              Set up your viewing posture once, then let GAZE protect your screen automatically from the system tray.
            </p>
          </div>

          <StepsShowcase />
        </div>
      </section>

      {/* Viewport 3: Real Windows 11 App Showcase */}
      <section
        id="showcase"
        className="scroll-mt-20 border-t border-white/[0.07] bg-[#080b12]/60 py-20 lg:py-28"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-16 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-blue-400">
              Real app captures
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
              See GAZE in action
            </h2>
            <p className="mt-3 text-base text-slate-400 sm:text-lg">
              Designed for Windows 11 &mdash; subtle when clear, unmistakable the moment your screen needs cover.
            </p>
          </div>

          <AppShowcase />
        </div>
      </section>

      {/* Viewport 4: Privacy Architecture Bento Grid */}
      <section
        id="privacy"
        className="scroll-mt-20 border-t border-white/[0.07] py-20 lg:py-28"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-14 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-emerald-400">
              Local-first privacy
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
              Your camera stays yours
            </h2>
            <p className="mt-3 text-base text-slate-400 sm:text-lg">
              Built from day one with isolated CPU inference, zero telemetry, and transparent platform boundaries.
            </p>
          </div>

          <PrivacyBento />
        </div>
      </section>

      {/* Viewport 5: Download CTA + FAQ Accordion */}
      <div className="border-t border-white/[0.07] bg-[#070a10] py-20 lg:py-28">
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <DownloadFaq />
        </div>
      </div>
    </div>
  );
}
