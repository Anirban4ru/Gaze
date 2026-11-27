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
      <p className="mt-3 text-base text-[#c7baa8]">
        The link you followed may have moved. Head back to the GAZE home page to download the app or read how it works.
      </p>
      <Link
        href="/"
        className="mt-7 inline-flex items-center gap-2 rounded-xl bg-[#E35336] px-5 py-2.5 text-sm font-bold text-[#0b0908] transition hover:bg-[#F4A460]"
      >
        <ArrowLeft className="h-4 w-4" />
        Return to GAZE
      </Link>
    </section>
  );
}
