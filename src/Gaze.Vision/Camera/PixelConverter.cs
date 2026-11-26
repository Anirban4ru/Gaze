using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Gaze.Vision.Camera;

/// <summary>
/// Allocation-free camera pixel format converters producing packed RGB24 frames (§7.1, §10.2, S4).
/// Uses bounds-check-free ref arithmetic and 2x2 NV12 chroma reuse for multi-fold throughput.
/// </summary>
public static class PixelConverter
{
    /// <summary>
    /// Converts YUY2 (4:2:2 packed: Y0, U, Y1, V) into packed RGB24.
    /// Uses ITU-R BT.601 integer math clamped cleanly to [0, 255].
    /// </summary>
    public static void ConvertYuy2ToRgb24(ReadOnlySpan<byte> src, int srcStride, Span<byte> dst, int width, int height)
    {
        int dstRow = width * 3;
        if (width <= 0 || height <= 0) return;

        ref byte sBase = ref MemoryMarshal.GetReference(src);
        ref byte dBase = ref MemoryMarshal.GetReference(dst);
        int pairs = width >> 1;

        for (int y = 0; y < height; y++)
        {
            ref byte sRow = ref Unsafe.Add(ref sBase, y * srcStride);
            ref byte dRow = ref Unsafe.Add(ref dBase, y * dstRow);
            for (int p = 0; p < pairs; p++)
            {
                int si = p * 4;
                int y0 = Unsafe.Add(ref sRow, si);
                int u = Unsafe.Add(ref sRow, si + 1) - 128;
                int y1 = Unsafe.Add(ref sRow, si + 2);
                int v = Unsafe.Add(ref sRow, si + 3) - 128;

                int d = 298 * (y0 - 16);
                int e = 298 * (y1 - 16);
                int rOff = 409 * v + 128;
                int gOff = -100 * u - 208 * v + 128;
                int bOff = 516 * u + 128;

                int di = p * 6;
                Unsafe.Add(ref dRow, di + 0) = ClampByte((d + rOff) >> 8);
                Unsafe.Add(ref dRow, di + 1) = ClampByte((d + gOff) >> 8);
                Unsafe.Add(ref dRow, di + 2) = ClampByte((d + bOff) >> 8);
                Unsafe.Add(ref dRow, di + 3) = ClampByte((e + rOff) >> 8);
                Unsafe.Add(ref dRow, di + 4) = ClampByte((e + gOff) >> 8);
                Unsafe.Add(ref dRow, di + 5) = ClampByte((e + bOff) >> 8);
            }
        }
    }

    /// <summary>Converts NV12 (planar Y followed by interleaved UV plane) into packed RGB24 with 2x2 UV chroma reuse.</summary>
    public static void ConvertNv12ToRgb24(ReadOnlySpan<byte> src, int srcStride, Span<byte> dst, int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        int uvOffset = srcStride * height;
        int dstRow = width * 3;
        int evenW = width & ~1;
        int evenH = height & ~1;

        ref byte sBase = ref MemoryMarshal.GetReference(src);
        ref byte dBase = ref MemoryMarshal.GetReference(dst);

        for (int y = 0; y < evenH; y += 2)
        {
            ref byte yRow0 = ref Unsafe.Add(ref sBase, y * srcStride);
            ref byte yRow1 = ref Unsafe.Add(ref sBase, (y + 1) * srcStride);
            ref byte uvRow = ref Unsafe.Add(ref sBase, uvOffset + (y >> 1) * srcStride);
            ref byte dRow0 = ref Unsafe.Add(ref dBase, y * dstRow);
            ref byte dRow1 = ref Unsafe.Add(ref dBase, (y + 1) * dstRow);

            for (int x = 0; x < evenW; x += 2)
            {
                int u = Unsafe.Add(ref uvRow, x) - 128;
                int v = Unsafe.Add(ref uvRow, x + 1) - 128;
                int rOff = 409 * v + 128;
                int gOff = -100 * u - 208 * v + 128;
                int bOff = 516 * u + 128;

                int di = x * 3;

                int b00 = 298 * (Unsafe.Add(ref yRow0, x) - 16);
                Unsafe.Add(ref dRow0, di + 0) = ClampByte((b00 + rOff) >> 8);
                Unsafe.Add(ref dRow0, di + 1) = ClampByte((b00 + gOff) >> 8);
                Unsafe.Add(ref dRow0, di + 2) = ClampByte((b00 + bOff) >> 8);

                int b01 = 298 * (Unsafe.Add(ref yRow0, x + 1) - 16);
                Unsafe.Add(ref dRow0, di + 3) = ClampByte((b01 + rOff) >> 8);
                Unsafe.Add(ref dRow0, di + 4) = ClampByte((b01 + gOff) >> 8);
                Unsafe.Add(ref dRow0, di + 5) = ClampByte((b01 + bOff) >> 8);

                int b10 = 298 * (Unsafe.Add(ref yRow1, x) - 16);
                Unsafe.Add(ref dRow1, di + 0) = ClampByte((b10 + rOff) >> 8);
                Unsafe.Add(ref dRow1, di + 1) = ClampByte((b10 + gOff) >> 8);
                Unsafe.Add(ref dRow1, di + 2) = ClampByte((b10 + bOff) >> 8);

                int b11 = 298 * (Unsafe.Add(ref yRow1, x + 1) - 16);
                Unsafe.Add(ref dRow1, di + 3) = ClampByte((b11 + rOff) >> 8);
                Unsafe.Add(ref dRow1, di + 4) = ClampByte((b11 + gOff) >> 8);
                Unsafe.Add(ref dRow1, di + 5) = ClampByte((b11 + bOff) >> 8);
            }

            if ((width & 1) != 0)
            {
                int x = evenW;
                int uvIdx = x & ~1;
                int u = Unsafe.Add(ref uvRow, uvIdx) - 128;
                int v = Unsafe.Add(ref uvRow, uvIdx + 1) - 128;
                int rOff = 409 * v + 128;
                int gOff = -100 * u - 208 * v + 128;
                int bOff = 516 * u + 128;
                int di = x * 3;
                int b0 = 298 * (Unsafe.Add(ref yRow0, x) - 16);
                Unsafe.Add(ref dRow0, di + 0) = ClampByte((b0 + rOff) >> 8);
                Unsafe.Add(ref dRow0, di + 1) = ClampByte((b0 + gOff) >> 8);
                Unsafe.Add(ref dRow0, di + 2) = ClampByte((b0 + bOff) >> 8);
                int b1 = 298 * (Unsafe.Add(ref yRow1, x) - 16);
                Unsafe.Add(ref dRow1, di + 0) = ClampByte((b1 + rOff) >> 8);
                Unsafe.Add(ref dRow1, di + 1) = ClampByte((b1 + gOff) >> 8);
                Unsafe.Add(ref dRow1, di + 2) = ClampByte((b1 + bOff) >> 8);
            }
        }

        if ((height & 1) != 0)
        {
            int y = evenH;
            ref byte yRow = ref Unsafe.Add(ref sBase, y * srcStride);
            ref byte uvRow = ref Unsafe.Add(ref sBase, uvOffset + (y >> 1) * srcStride);
            ref byte dRow = ref Unsafe.Add(ref dBase, y * dstRow);
            for (int x = 0; x < width; x++)
            {
                int uvIdx = x & ~1;
                int baseY = 298 * (Unsafe.Add(ref yRow, x) - 16);
                int u = Unsafe.Add(ref uvRow, uvIdx) - 128;
                int v = Unsafe.Add(ref uvRow, uvIdx + 1) - 128;
                int di = x * 3;
                Unsafe.Add(ref dRow, di + 0) = ClampByte((baseY + 409 * v + 128) >> 8);
                Unsafe.Add(ref dRow, di + 1) = ClampByte((baseY - 100 * u - 208 * v + 128) >> 8);
                Unsafe.Add(ref dRow, di + 2) = ClampByte((baseY + 516 * u + 128) >> 8);
            }
        }
    }

    /// <summary>Converts BGRA8 / Bgrx8 into tightly packed RGB24.</summary>
    public static void ConvertBgra8ToRgb24(ReadOnlySpan<byte> src, int srcStride, Span<byte> dst, int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        int dstRow = width * 3;
        ref byte sBase = ref MemoryMarshal.GetReference(src);
        ref byte dBase = ref MemoryMarshal.GetReference(dst);

        for (int y = 0; y < height; y++)
        {
            ref byte sRow = ref Unsafe.Add(ref sBase, y * srcStride);
            ref byte dRow = ref Unsafe.Add(ref dBase, y * dstRow);
            for (int x = 0; x < width; x++)
            {
                int si = x * 4;
                int di = x * 3;
                Unsafe.Add(ref dRow, di + 0) = Unsafe.Add(ref sRow, si + 2); // R
                Unsafe.Add(ref dRow, di + 1) = Unsafe.Add(ref sRow, si + 1); // G
                Unsafe.Add(ref dRow, di + 2) = Unsafe.Add(ref sRow, si + 0); // B
            }
        }
    }

    /// <summary>Converts RGBA8 / Rgba16-truncated into tightly packed RGB24.</summary>
    public static void ConvertRgba8ToRgb24(ReadOnlySpan<byte> src, int srcStride, Span<byte> dst, int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        int dstRow = width * 3;
        ref byte sBase = ref MemoryMarshal.GetReference(src);
        ref byte dBase = ref MemoryMarshal.GetReference(dst);

        for (int y = 0; y < height; y++)
        {
            ref byte sRow = ref Unsafe.Add(ref sBase, y * srcStride);
            ref byte dRow = ref Unsafe.Add(ref dBase, y * dstRow);
            for (int x = 0; x < width; x++)
            {
                int si = x * 4;
                int di = x * 3;
                Unsafe.Add(ref dRow, di + 0) = Unsafe.Add(ref sRow, si + 0); // R
                Unsafe.Add(ref dRow, di + 1) = Unsafe.Add(ref sRow, si + 1); // G
                Unsafe.Add(ref dRow, di + 2) = Unsafe.Add(ref sRow, si + 2); // B
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ClampByte(int v) => (byte)((uint)v <= 255u ? v : (v < 0 ? 0 : 255));
}
