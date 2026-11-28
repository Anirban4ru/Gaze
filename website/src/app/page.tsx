import { ArrowDown, ArrowRight, ShieldCheck } from 'lucide-react';
import { HeroPlayground } from '@/components/HeroPlayground';
import { LaunchFilm } from '@/components/LaunchFilm';
import { StepsShowcase } from '@/components/StepsShowcase';
import { AppShowcase } from '@/components/AppShowcase';
import { PrivacyBento } from '@/components/PrivacyBento';
import { DownloadFaq } from '@/components/DownloadFaq';
import { getLatestRelease } from '@/lib/release';

export const revalidate = 300;

export default async function HomePage() {
  const release = await getLatestRelease();

  return (
    <div>
      {/* Viewport 1: Hero & Interactive Stage */}
      <section className="mx-auto max-w-6xl px-4 pb-20 pt-12 sm:px-6 lg:px-8 lg:pb-24 lg:pt-20">
        <div className="grid grid-cols-1 items-center gap-12 lg:grid-cols-12 lg:gap-10">
          <div className="lg:col-span-5">
            <p className="font-mono text-xs font-semibold uppercase tracking-widest text-[#90A4B8]">
              Windows 10 &amp; 11 &middot; Open Source
            </p>

            <h1 className="mt-4 text-5xl font-extrabold tracking-tight text-[#FFFFE3] sm:text-6xl">
              Look away.
              <br />
              <span className="text-[#6D8196]">Covered.</span>
            </h1>

            <p className="mt-5 max-w-lg text-base leading-relaxed text-[#CBCBCB] sm:text-lg">
              GAZE uses your webcam locally on your PC to blur your screen the instant you turn away or someone walks up behind you. Look back, and it clears cleanly.
            </p>

            <div className="mt-8 flex flex-wrap items-center gap-3.5">
              <a
                href={release.installerUrl}
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg bg-[#FFFFE3] px-5 py-2.5 text-sm font-bold text-[#161719] transition hover:bg-[#CBCBCB]"
              >
                <ArrowDown className="h-4 w-4" />
                Download for Windows
              </a>
              <a
                href="#how-it-works"
                className="inline-flex min-h-[46px] items-center gap-2 rounded-lg border border-[#4A4A4A] bg-[#212326] px-5 py-2.5 text-sm font-semibold text-[#FFFFE3] transition hover:border-[#6D8196]"
              >
                See how it works
                <ArrowRight className="h-4 w-4 text-[#90A4B8]" />
              </a>
            </div>

            <div className="mt-7 flex flex-wrap items-center gap-x-5 gap-y-2 text-xs font-medium text-[#A6AAB0]">
              <span className="inline-flex items-center gap-1.5">
                <ShieldCheck className="h-3.5 w-3.5 text-[#90A4B8]" />
                v{release.version} &middot; 100% offline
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

      {/* Viewport 2: 60s Silent Launch Film Showcase */}
      <section
        id="film"
        className="scroll-mt-20 border-t border-[#35373B] bg-[#101113] py-20 lg:py-24"
      >
        <LaunchFilm />
      </section>

      {/* Viewport 3: How It Works */}
      <section
        id="how-it-works"
        className="scroll-mt-20 border-t border-[#35373B] bg-[#1B1C1F] py-20 lg:py-24"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-14 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#90A4B8]">
              How it works
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#FFFFE3] sm:text-4xl">
              Private in three simple steps
            </h2>
            <p className="mt-3 text-base text-[#CBCBCB] sm:text-lg">
              Calibrate your viewing posture once, then let GAZE protect your screen automatically from the system tray.
            </p>
          </div>

          <StepsShowcase />
        </div>
      </section>

      {/* Viewport 3: Real Windows 11 App Showcase */}
      <section
        id="showcase"
        className="scroll-mt-20 border-t border-[#35373B] py-20 lg:py-24"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-16 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#90A4B8]">
              Windows 11 Interface
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#FFFFE3] sm:text-4xl">
              See GAZE in action
            </h2>
            <p className="mt-3 text-base text-[#CBCBCB] sm:text-lg">
              Quiet when you are looking at your screen, unmistakable the moment your display needs cover.
            </p>
          </div>

          <AppShowcase />
        </div>
      </section>

      {/* Viewport 4: Privacy Architecture */}
      <section
        id="privacy"
        className="scroll-mt-20 border-t border-[#35373B] bg-[#1B1C1F] py-20 lg:py-24"
      >
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <div className="mx-auto mb-14 max-w-2xl text-center">
            <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#90A4B8]">
              Privacy Architecture
            </span>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#FFFFE3] sm:text-4xl">
              Your camera stays yours
            </h2>
            <p className="mt-3 text-base text-[#CBCBCB] sm:text-lg">
              Local CPU inference, explicit opt-in onboarding consent, and zero network traffic.
            </p>
          </div>

          <PrivacyBento />
        </div>
      </section>

      {/* Viewport 5: Download CTA + Organized Two-Column FAQ */}
      <div className="border-t border-[#35373B] py-20 lg:py-24">
        <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
          <DownloadFaq release={release} />
        </div>
      </div>
    </div>
  );
}
