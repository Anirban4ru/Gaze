import { Camera, Code2, Cpu, HardDrive, Monitor, ShieldAlert } from 'lucide-react';
import { REPO_URL } from '@/lib/constants';

const PRIVACY_TILES = [
  {
    icon: Cpu,
    title: 'Works 100% offline',
    body: 'Runs vision models locally inside an isolated Windows process. Zero user accounts, zero crash uploaders, and zero network connections — verified statically in CI.',
  },
  {
    icon: HardDrive,
    title: 'Zero saved photos or video',
    body: 'Camera frames remain strictly in volatile RAM with explicit onboarding opt-in. Zero facial recognition profiles or photos are ever persisted to disk.',
  },
  {
    icon: Camera,
    title: 'Honest hardware camera LED',
    body: 'Pausing protection or locking Windows shuts the camera worker down completely, so your webcam light turns off.',
  },
  {
    icon: Monitor,
    title: 'Multi-monitor DPI sync',
    body: 'Protects every attached display simultaneously or only the primary monitor, scaled accurately per Windows DPI.',
  },
  {
    icon: ShieldAlert,
    title: 'Fail-closed fallback rules',
    body: 'If the webcam is covered in darkness or unplugged while protection is enabled, GAZE covers conservatively instead of failing open.',
  },
] as const;

export function PrivacyBento() {
  return (
    <div className="grid grid-cols-1 gap-5 md:grid-cols-6">
      {PRIVACY_TILES.map(({ icon: Icon, title, body }) => (
        <div key={title} className="matte-card rounded-xl p-5 md:col-span-3">
          <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#161719] text-[#90A4B8]">
            <Icon className="h-5 w-5" />
          </div>
          <h3 className="text-base font-bold text-[#FFFFE3]">{title}</h3>
          <p className="mt-1.5 text-sm leading-relaxed text-[#CBCBCB]">{body}</p>
        </div>
      ))}

      <div className="matte-card rounded-xl p-5 md:col-span-3">
        <div className="mb-3 inline-flex h-10 w-10 items-center justify-center rounded-lg border border-[#4A4A4A] bg-[#161719] text-[#90A4B8]">
          <Code2 className="h-5 w-5" />
        </div>
        <h3 className="text-base font-bold text-[#FFFFE3]">MIT open source &amp; clear limits</h3>
        <p className="mt-1.5 text-sm leading-relaxed text-[#CBCBCB]">
          Auditable source code on GitHub. Software overlays cannot block phone cameras or Windows UAC/Lock prompts (
          <a
            href={`${REPO_URL}/blob/main/docs/governance/LIMITATIONS.md`}
            target="_blank"
            rel="noopener noreferrer"
            className="text-[#90A4B8] underline decoration-[#6D8196]/60 hover:text-[#FFFFE3]"
          >
            details
          </a>
          ).
        </p>
      </div>
    </div>
  );
}
