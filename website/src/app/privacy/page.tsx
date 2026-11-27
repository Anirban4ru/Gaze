import type { Metadata } from 'next';
import Link from 'next/link';
import { ArrowLeft, ShieldCheck } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

export const metadata: Metadata = {
  title: 'Website Privacy Notice — GAZE',
  description:
    'How the GAZE website operates with zero analytics, zero third-party pixels, and explicit camera consent on desktop.'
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

      <div className="inline-flex items-center gap-2 rounded-full border border-[#F5F5DC]/12 bg-[#191715] px-3 py-1 text-xs font-semibold text-[#F5F5DC]">
        <ShieldCheck className="h-3.5 w-3.5 text-[#F4A460]" />
        Zero trackers
      </div>

      <h1 className="mt-4 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
        Website Privacy Notice
      </h1>

      <div className="mt-8 space-y-5">
        <div className="matte-card rounded-xl p-6">
          <h2 className="text-lg font-bold text-[#F5F5DC]">No analytics, ads, or third-party pixels</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#C9C2B6]">
            This website uses zero analytics scripts, zero advertising pixels, zero remote web font requests, and zero tracking cookies. Strict HTTP headers block camera, microphone, and third-party network connections (`connect-src &apos;self&apos;`).
          </p>
        </div>

        <div className="matte-card rounded-xl p-6">
          <h2 className="text-lg font-bold text-[#F5F5DC]">Explicit desktop camera consent</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#C9C2B6]">
            This site never requests browser camera access. Inside the GAZE desktop app on Windows, camera access starts only after explicit user consent during onboarding or when protection is enabled. GAZE computes only transient head orientation in volatile RAM and maintains zero biometric identity database.
          </p>
        </div>

        <div className="matte-card rounded-xl p-6">
          <h2 className="text-lg font-bold text-[#F5F5DC]">Auditable source guarantee</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#C9C2B6]">
            Full local-only verification checks and limitations are published in{' '}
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
