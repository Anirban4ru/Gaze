export const REPO_URL = 'https://github.com/Anirban4ru/Gaze';
export const VERSION = '1.0.0';
export const INSTALLER_URL = `${REPO_URL}/releases/download/v${VERSION}/Gaze-${VERSION}.exe`;
export const CHECKSUM_URL = `${REPO_URL}/releases/download/v${VERSION}/Gaze-${VERSION}.exe.sha256`;

export function getSiteUrl(): string {
  const vercelHost =
    process.env.VERCEL_PROJECT_PRODUCTION_URL || process.env.VERCEL_URL;
  return (
    process.env.SITE_URL ||
    (vercelHost ? `https://${vercelHost}` : '') ||
    process.env.CF_PAGES_URL ||
    'https://example.com'
  );
}
