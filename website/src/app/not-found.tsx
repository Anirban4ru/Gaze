import Link from 'next/link';
import { ArrowLeft } from 'lucide-react';

export default function NotFoundPage() {
  return (
    <section className="mx-auto flex max-w-2xl flex-col items-center px-4 py-28 text-center sm:px-6">
      <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#F4A460]">
        404
      </span>
      <h1 className="mt-3 text-3xl font-bold tracking-tight text-[#F5F5DC] sm:text-4xl">
        This page does not exist.
      </h1>
      <p className="mt-3 text-base text-[#B8AFA2]">
        The link you followed may have moved. Head back to the GAZE home page to download the app or read how it works.
      </p>
      <Link
        href="/"
        className="mt-7 inline-flex items-center gap-2 rounded-lg bg-[#E35336] px-5 py-2.5 text-sm font-bold text-[#121110] transition hover:bg-[#d44a2e]"
      >
        <ArrowLeft className="h-4 w-4" />
        Return to GAZE
      </Link>
    </section>
  );
}
