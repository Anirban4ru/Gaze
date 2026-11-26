<#
.SYNOPSIS
    Generates the GAZE optical eye-aperture SVG mark, multi-resolution .ico
    (16, 20, 24, 32, 40, 48, 64, 128, 256 px) with small-size simplification,
    and a visual contact sheet (Light + Dark backgrounds) for inspection.
#>
$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot

$svgPath = Join-Path $RepoRoot "src\Gaze.App\Assets\gaze-brand.svg"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $svgPath) | Out-Null

# Exact almond geometry: half-width a=84, half-height b=46 => arc radius R=99.70, center offset d=53.70
$svg = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256">
  <defs>
    <linearGradient id="tileGrad" x1="0%" y1="0%" x2="0%" y2="100%">
      <stop offset="0%" stop-color="#1E2128"/>
      <stop offset="100%" stop-color="#111317"/>
    </linearGradient>
    <radialGradient id="irisGlow" cx="50%" cy="46%" r="55%">
      <stop offset="0%" stop-color="#353B47"/>
      <stop offset="100%" stop-color="#1C2027"/>
    </radialGradient>
  </defs>
  <rect x="10" y="10" width="236" height="236" rx="54" fill="url(#tileGrad)" stroke="#333842" stroke-width="3"/>
  <!-- Architectural eye contour -->
  <path d="M 44,128 A 99.7,99.7 0 0 1 212,128 A 99.7,99.7 0 0 1 44,128 Z"
        fill="#15181E" stroke="#F2F4F8" stroke-width="10" stroke-linejoin="round"/>
  <!-- Frosted iris ring & pupil -->
  <circle cx="128" cy="128" r="35" fill="url(#irisGlow)" stroke="#B8C0CC" stroke-width="6.5"/>
  <circle cx="128" cy="128" r="15.5" fill="#0B0D10"/>
  <!-- Specular optical catchlight -->
  <circle cx="137.5" cy="118.5" r="5.8" fill="#FFFFFF"/>
</svg>
'@
Set-Content -Path $svgPath -Value $svg -Encoding UTF8

Add-Type -Language CSharp @"
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

public static class GazeIcoGenerator
{
    public static byte[] RenderRgba(int size)
    {
        byte[] rgba = new byte[size * size * 4];
        float s = size / 256.0f;
        bool simplified = size <= 20;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double sumR = 0, sumG = 0, sumB = 0, sumA = 0;
            const int ss = 6;
            for (int sy = 0; sy < ss; sy++)
            for (int sx = 0; sx < ss; sx++)
            {
                float px = (x + (sx + 0.5f) / ss) / s;
                float py = (y + (sy + 0.5f) / ss) / s;
                SampleTileIcon(px, py, simplified, out double r, out double g, out double b, out double a);
                sumR += r * a;
                sumG += g * a;
                sumB += b * a;
                sumA += a;
            }
            double avgA = sumA / (ss * ss);
            int idx = (y * size + x) * 4;
            if (avgA > 0.002)
            {
                rgba[idx + 0] = (byte)Math.Clamp(sumR / sumA, 0, 255);
                rgba[idx + 1] = (byte)Math.Clamp(sumG / sumA, 0, 255);
                rgba[idx + 2] = (byte)Math.Clamp(sumB / sumA, 0, 255);
                rgba[idx + 3] = (byte)Math.Clamp(avgA * 255.0, 0, 255);
            }
        }
        return rgba;
    }

    public static byte[] RenderPng(int size) => EncodePng(size, size, RenderRgba(size));

    private static void SampleTileIcon(float px, float py, bool simplified, out double r, out double g, out double b, out double a)
    {
        // Rounded squircle tile: center (128,128), half-extent 118 (x,y in 10..246), corner 54
        float half = simplified ? 122f : 118f;
        float corner = 54f;
        float qx = MathF.Abs(px - 128f) - (half - corner);
        float qy = MathF.Abs(py - 128f) - (half - corner);
        float distRect = MathF.Sqrt(MathF.Max(qx, 0) * MathF.Max(qx, 0) + MathF.Max(qy, 0) * MathF.Max(qy, 0))
            + MathF.Min(MathF.Max(qx, qy), 0f) - corner;

        if (distRect > 1.2f) { r = g = b = a = 0; return; }

        a = Math.Clamp(0.8f - distRect * 0.7f, 0.0, 1.0);

        // Studio vertical graphite gradient (#1E2128 top -> #111317 bottom) + subtle specular rim
        float ty = Math.Clamp((py - 10f) / 236f, 0f, 1f);
        r = 30.0 - ty * 13.0;
        g = 33.0 - ty * 14.0;
        b = 40.0 - ty * 17.0;

        if (!simplified)
        {
            if (distRect > -3.6f && distRect <= 0.2f)
            {
                // Top rim slightly brighter specular highlight
                double sheen = 1.0 - ty * 0.42;
                r = 58.0 * sheen + 28.0 * (1.0 - sheen);
                g = 63.0 * sheen + 31.0 * (1.0 - sheen);
                b = 75.0 * sheen + 38.0 * (1.0 - sheen);
            }
        }

        // Architectural eye SDF: a=84, b=46 -> d=53.6956f, R=99.6956f
        const float cyOff = 53.6956f;
        const float eyeR = 99.6956f;
        float dx = px - 128f;
        float dy = py - 128f;
        float distTop = MathF.Sqrt(dx * dx + (dy - cyOff) * (dy - cyOff)) - eyeR;
        float distBot = MathF.Sqrt(dx * dx + (dy + cyOff) * (dy + cyOff)) - eyeR;
        float eyeSdf = MathF.Max(distTop, distBot);

        float dCenter = MathF.Sqrt(dx * dx + dy * dy);

        if (simplified)
        {
            // Small icons (16, 20 px): high-contrast bold eye contour + clean solid center iris
            float contourDist = MathF.Abs(eyeSdf) - 10.5f;
            double cCov = Math.Clamp(1.0 - (contourDist + 1.5f) / 3.0f, 0.0, 1.0);
            BlendOver(ref r, ref g, ref b, 245, 246, 248, cCov);

            if (eyeSdf < 0f)
            {
                float irisDot = dCenter - 28f;
                double dCov = Math.Clamp(1.0 - (irisDot + 1.5f) / 3.0f, 0.0, 1.0);
                BlendOver(ref r, ref g, ref b, 255, 255, 255, dCov);
            }
            return;
        }

        // Crisp inner sclera/lens cavity dark tint
        if (eyeSdf < 0f)
        {
            double innerCov = Math.Clamp(-eyeSdf / 1.5f, 0.0, 1.0);
            BlendOver(ref r, ref g, ref b, 21, 24, 30, innerCov * 0.45);

            // Iris frosted radial cavity fill (r <= 35)
            float irisFillDist = dCenter - 35f;
            double irisFillCov = Math.Clamp(1.0 - (irisFillDist + 0.8f) / 1.6f, 0.0, 1.0);
            if (irisFillCov > 0.001)
            {
                float radT = Math.Clamp(dCenter / 35f, 0f, 1f);
                double irR = 54.0 - radT * 24.0;
                double irG = 60.0 - radT * 26.0;
                double irB = 72.0 - radT * 31.0;
                BlendOver(ref r, ref g, ref b, irR, irG, irB, irisFillCov);
            }

            // Brushed silver machined iris ring (r = 35, stroke 6.5)
            float irisRingDist = MathF.Abs(dCenter - 35f) - 3.25f;
            double irisRingCov = Math.Clamp(1.0 - (irisRingDist + 0.8f) / 1.6f, 0.0, 1.0);
            BlendOver(ref r, ref g, ref b, 184, 192, 204, irisRingCov);

            // Precision dark pupil (r = 15.5)
            float pupilDist = dCenter - 15.5f;
            double pupilCov = Math.Clamp(1.0 - (pupilDist + 0.8f) / 1.6f, 0.0, 1.0);
            BlendOver(ref r, ref g, ref b, 11, 13, 16, pupilCov);

            // Crisp specular catchlight dot
            float cx = px - 137.5f, cy = py - 118.5f;
            float catchDist = MathF.Sqrt(cx * cx + cy * cy) - 5.8f;
            double catchCov = Math.Clamp(1.0 - (catchDist + 0.8f) / 1.6f, 0.0, 1.0);
            BlendOver(ref r, ref g, ref b, 255, 255, 255, catchCov);
        }

        // Architectural white-silver eye contour arc (halfStroke = 5.2f)
        float eyeContourDist = MathF.Abs(eyeSdf) - 5.2f;
        double eyeCov = Math.Clamp(1.0 - (eyeContourDist + 0.8f) / 1.6f, 0.0, 1.0);
        BlendOver(ref r, ref g, ref b, 242, 244, 248, eyeCov);
    }

    private static void BlendOver(ref double r, ref double g, ref double b, double sr, double sg, double sb, double alpha)
    {
        if (alpha <= 0.001) return;
        r = r * (1.0 - alpha) + sr * alpha;
        g = g * (1.0 - alpha) + sg * alpha;
        b = b * (1.0 - alpha) + sb * alpha;
    }

    public static byte[] BuildIco(int[] sizes)
    {
        var imgs = new List<byte[]>(sizes.Length);
        foreach (int sz in sizes) imgs.Add(RenderPng(sz));

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write((ushort)0);
        bw.Write((ushort)1);
        bw.Write((ushort)sizes.Length);

        int offset = 6 + sizes.Length * 16;
        for (int i = 0; i < sizes.Length; i++)
        {
            byte dim = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
            bw.Write(dim);
            bw.Write(dim);
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write((ushort)1);
            bw.Write((ushort)32);
            bw.Write((uint)imgs[i].Length);
            bw.Write((uint)offset);
            offset += imgs[i].Length;
        }
        foreach (var img in imgs) bw.Write(img);
        return ms.ToArray();
    }

    public static byte[] RenderContactSheet(int[] sizes)
    {
        int pad = 16;
        int w = pad;
        foreach (int sz in sizes) w += sz + pad;
        int stripH = 256 + 2 * pad;
        int h = stripH * 2;
        byte[] sheet = new byte[w * h * 4];

        void FillRect(int x0, int y0, int rw, int rh, byte rr, byte gg, byte bb)
        {
            for (int yy = y0; yy < y0 + rh; yy++)
            for (int xx = x0; xx < x0 + rw; xx++)
            {
                int i = (yy * w + xx) * 4;
                sheet[i] = rr; sheet[i + 1] = gg; sheet[i + 2] = bb; sheet[i + 3] = 255;
            }
        }

        FillRect(0, 0, w, stripH, 243, 243, 243);
        FillRect(0, stripH, w, stripH, 32, 32, 32);

        int curX = pad;
        foreach (int sz in sizes)
        {
            byte[] icon = RenderRgba(sz);
            int yLight = pad + (256 - sz) / 2;
            int yDark = stripH + pad + (256 - sz) / 2;

            for (int iy = 0; iy < sz; iy++)
            for (int ix = 0; ix < sz; ix++)
            {
                int sIdx = (iy * sz + ix) * 4;
                double a = icon[sIdx + 3] / 255.0;
                if (a <= 0.001) continue;

                foreach (int baseY in new[] { yLight, yDark })
                {
                    int dIdx = ((baseY + iy) * w + (curX + ix)) * 4;
                    sheet[dIdx + 0] = (byte)Math.Clamp(sheet[dIdx + 0] * (1 - a) + icon[sIdx + 0] * a, 0, 255);
                    sheet[dIdx + 1] = (byte)Math.Clamp(sheet[dIdx + 1] * (1 - a) + icon[sIdx + 1] * a, 0, 255);
                    sheet[dIdx + 2] = (byte)Math.Clamp(sheet[dIdx + 2] * (1 - a) + icon[sIdx + 2] * a, 0, 255);
                    sheet[dIdx + 3] = 255;
                }
            }
            curX += sz + pad;
        }
        return EncodePng(w, h, sheet);
    }

    private static byte[] EncodePng(int w, int h, byte[] rgba)
    {
        using var ms = new MemoryStream();
        ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });

        byte[] ihdr = new byte[13];
        WriteBE(ihdr, 0, (uint)w);
        WriteBE(ihdr, 4, (uint)h);
        ihdr[8] = 8; ihdr[9] = 6;
        WriteChunk(ms, "IHDR", ihdr);

        using var raw = new MemoryStream();
        for (int y = 0; y < h; y++)
        {
            raw.WriteByte(0);
            raw.Write(rgba, y * w * 4, w * 4);
        }
        byte[] compressed;
        using (var zms = new MemoryStream())
        {
            using (var z = new ZLibStream(zms, CompressionLevel.Optimal, leaveOpen: true))
            {
                var rBytes = raw.ToArray();
                z.Write(rBytes, 0, rBytes.Length);
            }
            compressed = zms.ToArray();
        }
        WriteChunk(ms, "IDAT", compressed);
        WriteChunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static void WriteChunk(Stream s, string tag, byte[] data)
    {
        byte[] len = new byte[4];
        WriteBE(len, 0, (uint)data.Length);
        s.Write(len, 0, 4);
        byte[] t = System.Text.Encoding.ASCII.GetBytes(tag);
        s.Write(t, 0, 4);
        if (data.Length > 0) s.Write(data, 0, data.Length);
        uint crc = Crc32(t, data);
        byte[] cb = new byte[4];
        WriteBE(cb, 0, crc);
        s.Write(cb, 0, 4);
    }

    private static uint Crc32(byte[] a, byte[] b)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte v in a) crc = StepCrc(crc, v);
        foreach (byte v in b) crc = StepCrc(crc, v);
        return ~crc;
    }

    private static uint StepCrc(uint crc, byte v)
    {
        crc ^= v;
        for (int i = 0; i < 8; i++)
            crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
        return crc;
    }

    private static void WriteBE(byte[] buf, int off, uint v)
    {
        buf[off] = (byte)(v >> 24);
        buf[off + 1] = (byte)(v >> 16);
        buf[off + 2] = (byte)(v >> 8);
        buf[off + 3] = (byte)v;
    }
}
"@

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$icoBytes = [GazeIcoGenerator]::BuildIco($sizes)
foreach ($rel in @("src\Gaze.Agent\Resources\gaze.ico", "src\Gaze.App\Resources\gaze.ico", "src\Gaze.VisionHost\Resources\gaze.ico")) {
    $dest = Join-Path $RepoRoot $rel
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) | Out-Null
    [IO.File]::WriteAllBytes($dest, $icoBytes)
    Write-Host "Generated multi-res ICO ($($sizes -join ',') px, $($icoBytes.Length) bytes): $dest"
}

$sheetBytes = [GazeIcoGenerator]::RenderContactSheet($sizes)
$sheetPath = Join-Path $RepoRoot "tools\screenshots\icon-contact-sheet.png"
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $sheetPath) | Out-Null
[IO.File]::WriteAllBytes($sheetPath, $sheetBytes)
Write-Host "Generated visual contact sheet: $sheetPath"
