import type { Metadata } from 'next';
import Link from 'next/link';
import { ArrowLeft, ShieldCheck } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

export const metadata: Metadata = {
  title: 'Website Privacy Notice — GAZE',
  description:
    'How the GAZE website operates with zero analytics, zero ad trackers, and local desktop protection.'
};

export default function PrivacyPage() {
  return (
    <section className="mx-auto max-w-3xl px-4 py-16 sm:px-6 lg:py-24">
      <div className="mb-8">
        <Link
          href="/"
          className="inline-flex items-center gap-1.5 text-sm font-medium text-[#F4A460] transition hover:text-[#E35336]"
        >
          <ArrowLeft className="h-4 w-4" />
          Back to GAZE home
        </Link>
      </div>

      <div className="inline-flex items-center gap-2 rounded-full border border-[#A0522D]/50 bg-[#A0522D]/20 px-3 py-1 text-xs font-semibold text-[#F5F5DC]">
        <ShieldCheck className="h-3.5 w-3.5 text-[#F4A460]" />
        Zero trackers
      </div>

      <h1 className="mt-4 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
        Website Privacy Notice
      </h1>

      <div className="mt-8 space-y-6">
        <div className="glass-card rounded-2xl p-6">
          <h2 className="text-lg font-bold text-[#F5F5DC]">No analytics or tracking cookies</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#c7baa8]">
            This showcase site uses zero client-side analytics scripts, zero ad pixels, zero external web font beacons, and zero tracking cookies. Only ephemeral state for interactive UI previews stays in your browser tab.
          </p>
        </div>

        <div className="glass-card rounded-2xl p-6">
          <h2 className="text-lg font-bold text-[#F5F5DC]">No webcam access from your browser</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#c7baa8]">
            This website never requests browser camera permissions. The interactive hero preview uses client-side animations only; actual camera processing runs exclusively inside the Windows desktop app.
          </p>
        </div>

        <div className="glass-card rounded-2xl p-6">
          <h2 className="text-lg font-bold text-[#F5F5DC]">Desktop application guarantee</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#c7baa8]">
            GAZE runs offline on your PC with zero outbound sockets and zero saved camera frames. Read the audited guarantees in{' '}
            <a
              href={`${REPO_URL}/blob/main/docs/governance/PRIVACY.md`}
              target="_blank"
              rel="noopener noreferrer"
              className="text-[#F4A460] underline hover:text-[#E35336]"
            >
              PRIVACY.md on GitHub
            </a>
            .
          </p>
        </div>
      </div>
    </section>
  );
}
