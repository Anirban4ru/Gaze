import { NextResponse } from 'next/server';
import { getLatestRelease } from '@/lib/release';

export const dynamic = 'force-dynamic';

export async function GET() {
  const release = await getLatestRelease(true);
  return NextResponse.redirect(release.installerUrl, 307);
}
