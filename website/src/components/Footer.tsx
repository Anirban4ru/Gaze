import Link from 'next/link';
import { REPO_URL, VERSION } from '@/lib/constants';

export function Footer() {
  return (
    <footer className="mt-auto border-t border-white/[0.07] bg-[#05070b] py-14 text-sm text-slate-400">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="grid grid-cols-1 gap-10 md:grid-cols-4">
          <div className="md:col-span-1">
            <div className="flex items-center gap-2.5 text-white">
              <img
                src="/favicon.svg"
                alt=""
                width={26}
                height={26}
                className="rounded-md ring-1 ring-white/15"
              />
              <span className="font-bold tracking-tight">GAZE</span>
            </div>
            <p className="mt-3 max-w-xs leading-relaxed text-slate-400">
              Automatic frosted screen protection for Windows 10 and 11. 100% offline, MIT licensed.
            </p>
          </div>

          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-200">
              Product
            </h3>
            <ul className="mt-3 space-y-2.5">
              <li>
                <a href="/#how-it-works" className="transition hover:text-white">
                  How it works
                </a>
              </li>
              <li>
                <a href="/#showcase" className="transition hover:text-white">
                  App Showcase
                </a>
              </li>
              <li>
                <a href="/#download" className="transition hover:text-white">
                  Download v{VERSION}
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/USER_GUIDE.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  User Guide
                </a>
              </li>
            </ul>
          </div>

          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-200">
              Safety &amp; Docs
            </h3>
            <ul className="mt-3 space-y-2.5">
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/governance/PRIVACY.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  Privacy Architecture
                </a>
              </li>
              <li>
                <Link href="/privacy" className="transition hover:text-white">
                  Website Privacy Notice
                </Link>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  Known Limitations
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/governance/CODE_SIGNING_POLICY.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  Code Signing Policy
                </a>
              </li>
            </ul>
          </div>

          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-200">
              Open Source
            </h3>
            <ul className="mt-3 space-y-2.5">
              <li>
                <a
                  href={REPO_URL}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  GitHub Repository
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/architecture/ARCHITECTURE.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  Architecture Docs
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/ROADMAP.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  Roadmap
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/CHANGELOG.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-white"
                >
                  Changelog
                </a>
              </li>
            </ul>
          </div>
        </div>

        <div className="mt-12 flex flex-wrap items-center justify-between gap-4 border-t border-white/[0.06] pt-6 text-xs text-slate-500">
          <p>
            GAZE v{VERSION} &middot; Windows 10 &amp; 11 &middot;{' '}
            <a
              href={`${REPO_URL}/blob/main/LICENSE`}
              target="_blank"
              rel="noopener noreferrer"
              className="underline decoration-white/20 hover:text-slate-300"
            >
              MIT License
            </a>
          </p>
          <p>Built cleanly for local-first Windows privacy</p>
        </div>
      </div>
    </footer>
  );
}
