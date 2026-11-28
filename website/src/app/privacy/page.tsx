import type { Metadata } from 'next';
import Link from 'next/link';
import { ArrowLeft, ShieldCheck } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

export const metadata: Metadata = {
  title: 'Website Privacy Notice — GAZE',
  description:
    'How the GAZE website uses cookieless first-party Vercel Web Analytics with zero cookies, zero ad pixels, and explicit desktop camera consent.'
};

export default function PrivacyPage() {
  return (
    <section className="mx-auto max-w-3xl px-4 py-16 sm:px-6 lg:py-24">
      <div className="mb-8">
        <Link
          href="/"
          className="inline-flex items-center gap-1.5 text-sm font-medium text-[#90A4B8] transition hover:text-[#FFFFE3]"
        >
          <ArrowLeft className="h-4 w-4" />
          Back to GAZE home
        </Link>
      </div>

      <div className="inline-flex items-center gap-2 rounded-full border border-[#4A4A4A] bg-[#212326] px-3 py-1 text-xs font-semibold text-[#FFFFE3]">
        <ShieldCheck className="h-3.5 w-3.5 text-[#90A4B8]" />
        Cookieless website metrics
      </div>

      <h1 className="mt-4 text-3xl font-bold tracking-tight text-[#FFFFE3] sm:text-4xl">
        Website Privacy Notice
      </h1>

      <div className="mt-8 space-y-5">
        <div className="matte-card rounded-xl p-6">
          <h2 className="text-lg font-bold text-[#FFFFE3]">Cookieless Vercel Web Analytics only</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#CBCBCB]">
            This website uses cookieless, privacy-friendly Vercel Web Analytics served from first-party origin headers (no tracking cookies, no advertising pixels, no cross-site identifiers, and no remote web font requests). Strict HTTP headers block camera, microphone, and external third-party connections (connect-src &apos;self&apos;).
          </p>
        </div>

        <div className="matte-card rounded-xl p-6">
          <h2 className="text-lg font-bold text-[#FFFFE3]">Explicit desktop camera consent</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#CBCBCB]">
            This site never requests browser camera access. Inside the GAZE desktop app on Windows, camera access starts only after explicit user consent during onboarding or when protection is enabled. GAZE computes only transient head orientation in volatile RAM and maintains zero biometric identity database.
          </p>
        </div>

        <div className="matte-card rounded-xl p-6">
          <h2 className="text-lg font-bold text-[#FFFFE3]">Auditable source guarantee</h2>
          <p className="mt-2 text-sm leading-relaxed text-[#CBCBCB]">
            Full local-only verification checks and limitations are published in{' '}
            <a
              href={`${REPO_URL}/blob/main/docs/governance/PRIVACY.md`}
              target="_blank"
              rel="noopener noreferrer"
              className="text-[#90A4B8] underline hover:text-[#FFFFE3]"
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
