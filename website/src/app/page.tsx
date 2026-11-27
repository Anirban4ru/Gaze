import { ArrowDown, ArrowRight, ShieldCheck } from 'lucide-react';
import { HeroPlayground } from '@/components/HeroPlayground';
import { StepsShowcase } from '@/components/StepsShowcase';
import { AppShowcase } from '@/components/AppShowcase';
import { PrivacyBento } from '@/components/PrivacyBento';
import { DownloadFaq } from '@/components/DownloadFaq';
import { INSTALLER_URL, VERSION } from '@/lib/constants';

export default function HomePage() {
  return (
    <div>
      {/* Viewport 1: Hero & Interactive Stage */}
      <section className="mx-auto max-w-6xl px-4 pb-20 pt-12 sm:px-6 lg:px-8 lg:pb-24 lg:pt-20">
        <div className="grid grid-cols-1 items-center gap-12 lg:grid-cols-12 lg:gap-10">
          <div className="lg:col-span-5">
            <span className="inline-flex items-center gap-2 rounded-full border border-[#F5F5DC]/12 bg-[#191715] px-3.5 py-1 text-xs font-medium text-[#D6CFC2]">
              <span className="h-2 w-2 rounded-full bg-[#F4A460]" />
              Free &amp; open source &middot; Windows 10 &amp; 11
            </span>

            <h1 className="mt-6 text-5xl font-extrabold tracking-tight text-[#F5F5DC] sm:text-6xl">
              Look away.
              <br />
              <span className="text-[#E35336]">Covered.</span>
            </h1>

            <p className="mt-5 max-w-lg text-base leading-relaxed text-[#C9C2B6] sm:text-lg">
              GAZE uses your webcam locally on your PC to blur your screen the instant you turn away or someone walks up behind you. Look back, and it clears smoothly.
            </p>

            <div className="mt-8 flex flex-wrap items-center gap-3.5">
              <a
                href={INSTALLER_URL}
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg bg-[#E35336] px-5 py-2.5 text-sm font-bold text-[#121110] transition hover:bg-[#d44a2e]"
              >
                <ArrowDown className="h-4 w-4" />
                Download for Windows
              </a>
              <a
                href="#how-it-works"
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg border border-[#F5F5DC]/15 bg-[#191715] px-5 py-2.5 text-sm font-semibold text-[#F5F5DC] transition hover:border-[#F5F5DC]/30 hover:bg-[#221F1C]"
              >
                See how it works
                <ArrowRight className="h-4 w-4 text-[#F4A460]" />
              </a>
            </div>

            <div className="mt-7 flex flex-wrap items-center gap-x-5 gap-y-2 text-xs font-medium text-[#9C9488]">
              <span className="inline-flex items-center gap-1.5">
                <ShieldCheck className="h-3.5 w-3.5 text-[#F4A460]" />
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

      {/* Viewport 2: How It Works */}
      <section
        id="how-it-works"
        className="scroll-mt-20 border-t border-[#F5F5DC]/[0.08] bg-[#151311] py-20 lg:py-24"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-14 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#F4A460]">
              How it works
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
              Private in three calm steps
            </h2>
            <p className="mt-3 text-base text-[#B8AFA2] sm:text-lg">
              Set up your viewing posture once, then let GAZE protect your screen automatically from the system tray.
            </p>
          </div>

          <StepsShowcase />
        </div>
      </section>

      {/* Viewport 3: Real Windows 11 App Showcase */}
      <section
        id="showcase"
        className="scroll-mt-20 border-t border-[#F5F5DC]/[0.08] py-20 lg:py-24"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-16 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#F4A460]">
              Real app captures
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
              See GAZE in action
            </h2>
            <p className="mt-3 text-base text-[#B8AFA2] sm:text-lg">
              Designed for Windows 11 &mdash; subtle when clear, unmistakable the moment your screen needs cover.
            </p>
          </div>

          <AppShowcase />
        </div>
      </section>

      {/* Viewport 4: Privacy Architecture */}
      <section
        id="privacy"
        className="scroll-mt-20 border-t border-[#F5F5DC]/[0.08] bg-[#151311] py-20 lg:py-24"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-14 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#F4A460]">
              Local-first privacy
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
              Your camera stays yours
            </h2>
            <p className="mt-3 text-base text-[#B8AFA2] sm:text-lg">
              Built with isolated CPU inference, explicit opt-in onboarding consent, and zero telemetry.
            </p>
          </div>

          <PrivacyBento />
        </div>
      </section>

      {/* Viewport 5: Download CTA + Organized Two-Column FAQ */}
      <div className="border-t border-[#F5F5DC]/[0.08] py-20 lg:py-24">
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <DownloadFaq />
        </div>
      </div>
    </div>
  );
}
