import { CHECKSUM_URL, INSTALLER_URL, VERSION } from './constants';

export interface ReleaseInfo {
  version: string;
  installerName: string;
  installerUrl: string;
  checksumUrl: string;
  sizeMb: string;
}

interface GitHubAsset {
  name?: string;
  browser_download_url?: string;
  size?: number;
}

interface GitHubReleaseResponse {
  tag_name?: string;
  assets?: GitHubAsset[];
}

const FALLBACK_RELEASE: ReleaseInfo = {
  version: VERSION,
  installerName: `Gaze-${VERSION}.exe`,
  installerUrl: INSTALLER_URL,
  checksumUrl: CHECKSUM_URL,
  sizeMb: '59.6 MB'
};

export async function getLatestRelease(noStore = false): Promise<ReleaseInfo> {
  try {
    const res = await fetch('https://api.github.com/repos/Anirban4ru/Gaze/releases/latest', {
      headers: {
        Accept: 'application/vnd.github+json',
        'User-Agent': 'gaze-website'
      },
      signal: AbortSignal.timeout(2500),
      ...(noStore ? { cache: 'no-store' as const } : { next: { revalidate: 300 } })
    });

    if (!res.ok) return FALLBACK_RELEASE;
    const data = (await res.json()) as GitHubReleaseResponse;
    const assets = Array.isArray(data.assets) ? data.assets : [];

    const exe = assets.find((a) => a.name?.toLowerCase().endsWith('.exe'));
    const sha = assets.find((a) => a.name?.toLowerCase().endsWith('.sha256'));
    if (!exe?.browser_download_url || !exe.name) return FALLBACK_RELEASE;

    const tag = (data.tag_name || '').replace(/^v/i, '').trim() || VERSION;
    const sizeMb =
      typeof exe.size === 'number' && exe.size > 0
        ? `${(exe.size / (1024 * 1024)).toFixed(1)} MB`
        : FALLBACK_RELEASE.sizeMb;

    return {
      version: tag,
      installerName: exe.name,
      installerUrl: exe.browser_download_url,
      checksumUrl: sha?.browser_download_url || `${exe.browser_download_url}.sha256`,
      sizeMb
    };
  } catch {
    return FALLBACK_RELEASE;
  }
}
