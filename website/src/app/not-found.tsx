import Link from 'next/link';
import { ArrowLeft } from 'lucide-react';

export default function NotFoundPage() {
  return (
    <section className="mx-auto flex max-w-2xl flex-col items-center px-4 py-28 text-center sm:px-6">
      <span className="font-mono text-xs font-semibold uppercase tracking-widest text-blue-400">
        404
      </span>
      <h1 className="mt-3 text-3xl font-bold tracking-tight text-white sm:text-4xl">
        This page does not exist.
      </h1>
      <p className="mt-3 text-base text-slate-400">
        The link you followed may have moved. Head back to the GAZE home page to download the app or read how it works.
      </p>
      <Link
        href="/"
        className="mt-7 inline-flex items-center gap-2 rounded-xl bg-blue-600 px-5 py-2.5 text-sm font-semibold text-white transition hover:bg-blue-500"
      >
        <ArrowLeft className="h-4 w-4" />
        Return to GAZE
      </Link>
    </section>
  );
}
