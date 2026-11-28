import Link from 'next/link';
import { REPO_URL, VERSION } from '@/lib/constants';

export function Footer() {
  return (
    <footer className="mt-auto border-t border-[#35373B] bg-[#121315] py-14 text-sm text-[#A6AAB0]">
      <div className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
        <div className="grid grid-cols-1 gap-10 md:grid-cols-4">
          <div className="md:col-span-1">
            <div className="flex items-center gap-2.5 text-[#FFFFE3]">
              <img
                src="/favicon.svg"
                alt=""
                width={26}
                height={26}
                className="rounded-md border border-[#4A4A4A]"
              />
              <span className="font-bold tracking-tight">GAZE</span>
            </div>
            <p className="mt-3 max-w-xs leading-relaxed text-[#A6AAB0]">
              Automatic frosted screen protection for Windows 10 and 11. Offline, local-only, MIT licensed.
            </p>
          </div>

          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-[#90A4B8]">
              Product
            </h3>
            <ul className="mt-3 space-y-2.5">
              <li>
                <a href="/#film" className="transition hover:text-[#FFFFE3]">
                  Launch film
                </a>
              </li>
              <li>
                <a href="/#how-it-works" className="transition hover:text-[#FFFFE3]">
                  How it works
                </a>
              </li>
              <li>
                <a href="/#showcase" className="transition hover:text-[#FFFFE3]">
                  App Showcase
                </a>
              </li>
              <li>
                <a href="/#download" className="transition hover:text-[#FFFFE3]">
                  Download Latest
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/USER_GUIDE.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  User Guide
                </a>
              </li>
            </ul>
          </div>

          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-[#90A4B8]">
              Safety &amp; Docs
            </h3>
            <ul className="mt-3 space-y-2.5">
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/governance/PRIVACY.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  Privacy Architecture
                </a>
              </li>
              <li>
                <Link href="/privacy" className="transition hover:text-[#FFFFE3]">
                  Website Privacy Notice
                </Link>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  Known Limitations
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/governance/CODE_SIGNING_POLICY.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  Code Signing Policy
                </a>
              </li>
            </ul>
          </div>

          <div>
            <h3 className="text-xs font-semibold uppercase tracking-wider text-[#90A4B8]">
              Open Source
            </h3>
            <ul className="mt-3 space-y-2.5">
              <li>
                <a
                  href={REPO_URL}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  GitHub Repository
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/docs/architecture/ARCHITECTURE.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  Architecture Docs
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/ROADMAP.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  Roadmap
                </a>
              </li>
              <li>
                <a
                  href={`${REPO_URL}/blob/main/CHANGELOG.md`}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="transition hover:text-[#FFFFE3]"
                >
                  Changelog
                </a>
              </li>
            </ul>
          </div>
        </div>

        <div className="mt-12 flex flex-wrap items-center justify-between gap-4 border-t border-[#35373B] pt-6 text-xs text-[#8C9097]">
          <p>
            GAZE v{VERSION} &middot; Windows 10 &amp; 11 &middot;{' '}
            <a
              href={`${REPO_URL}/blob/main/LICENSE`}
              target="_blank"
              rel="noopener noreferrer"
              className="underline decoration-[#4A4A4A] hover:text-[#FFFFE3]"
            >
              MIT License
            </a>
          </p>
          <p>Local-first desktop screen privacy</p>
        </div>
      </div>
    </footer>
  );
}
