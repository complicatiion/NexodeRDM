using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nexode.App.Services;

public static partial class Capture
{
    /// <summary>Screen pixels via GDI (also catches embedded native views such as the RDP control).</summary>
    [SupportedOSPlatform("windows")]
    internal static partial class Gdi
    {
        private const int SrcCopy = 0x00CC0020;
        private const int Halftone = 4;
        private const int CursorShowing = 1;
        private const int DiNormal = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public int Size;
            public int Width;
            public int Height;
            public short Planes;
            public short BitCount;
            public int Compression;
            public int SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public int ClrUsed;
            public int ClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CursorInfo
        {
            public int Size;
            public int Flags;
            public IntPtr Cursor;
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IconInfo
        {
            public int IsIcon;
            public int HotX;
            public int HotY;
            public IntPtr Mask;
            public IntPtr Color;
        }

        [LibraryImport("user32.dll")] private static partial IntPtr GetDC(IntPtr hwnd);
        [LibraryImport("user32.dll")] private static partial int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [LibraryImport("gdi32.dll")] private static partial IntPtr CreateCompatibleDC(IntPtr dc);
        [LibraryImport("gdi32.dll")] private static partial IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [LibraryImport("gdi32.dll")] private static partial IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [LibraryImport("gdi32.dll")] private static partial int DeleteObject(IntPtr obj);
        [LibraryImport("gdi32.dll")] private static partial int DeleteDC(IntPtr dc);
        [LibraryImport("gdi32.dll")] private static partial int BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [LibraryImport("gdi32.dll")] private static partial int StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int rop);
        [LibraryImport("gdi32.dll")] private static partial int SetStretchBltMode(IntPtr dc, int mode);
        [LibraryImport("gdi32.dll")] private static partial int SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
        [LibraryImport("gdi32.dll")] private static partial int GdiFlush();
        [LibraryImport("user32.dll")] private static partial int GetCursorInfo(ref CursorInfo info);
        [LibraryImport("user32.dll")] private static partial int GetIconInfo(IntPtr icon, out IconInfo info);
        [LibraryImport("user32.dll")] private static partial int DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);

        /// <summary>BGRA pixels of a screen rectangle, scaled to <paramref name="dstW"/> × <paramref name="dstH"/>.</summary>
        public static byte[] Grab(int x, int y, int srcW, int srcH, bool topDown, bool cursor, int dstW, int dstH)
        {
            var screen = GetDC(IntPtr.Zero);
            var mem = CreateCompatibleDC(screen);
            var bi = new BitmapInfoHeader { Size = 40, Width = dstW, Height = topDown ? -dstH : dstH, Planes = 1, BitCount = 32 };
            var bmp = CreateDIBSection(screen, ref bi, 0, out var bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero)
            {
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
                throw new InvalidOperationException("Screen capture failed.");
            }

            var old = SelectObject(mem, bmp);
            try
            {
                if (dstW == srcW && dstH == srcH)
                {
                    BitBlt(mem, 0, 0, dstW, dstH, screen, x, y, SrcCopy);
                }
                else
                {
                    SetStretchBltMode(mem, Halftone);
                    SetBrushOrgEx(mem, 0, 0, IntPtr.Zero);
                    StretchBlt(mem, 0, 0, dstW, dstH, screen, x, y, srcW, srcH, SrcCopy);
                }

                if (cursor)
                {
                    var ci = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
                    if (GetCursorInfo(ref ci) != 0 && (ci.Flags & CursorShowing) != 0 && GetIconInfo(ci.Cursor, out var ii) != 0)
                    {
                        if (ii.Mask != IntPtr.Zero) DeleteObject(ii.Mask);
                        if (ii.Color != IntPtr.Zero) DeleteObject(ii.Color);
                        var cx = (int)((ci.X - x) * (dstW / (double)srcW)) - ii.HotX;
                        var cy = (int)((ci.Y - y) * (dstH / (double)srcH)) - ii.HotY;
                        DrawIconEx(mem, cx, cy, ci.Cursor, 0, 0, 0, IntPtr.Zero, DiNormal);
                    }
                }

                GdiFlush();
                var data = new byte[dstW * dstH * 4];
                Marshal.Copy(bits, data, 0, data.Length);
                return data;
            }
            finally
            {
                SelectObject(mem, old);
                DeleteObject(bmp);
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }

    /// <summary>H.264/MP4 writer on the Media Foundation sink writer (part of Windows; COM calls through the vtable).</summary>
    [SupportedOSPlatform("windows")]
    internal sealed unsafe partial class MfWriter : IDisposable
    {
        private const uint MfVersion = 0x00020070;

        private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        private static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private static readonly Guid MediaTypeVideo = new("73646976-0000-0010-8000-00AA00389B71");
        private static readonly Guid FormatH264 = new("34363248-0000-0010-8000-00AA00389B71");
        private static readonly Guid FormatRgb32 = new("00000016-0000-0010-8000-00AA00389B71");
        private static readonly Guid AvgBitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        private static readonly Guid InterlaceMode = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        private static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
        private static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        private static readonly Guid PixelAspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        private static readonly Guid HardwareTransforms = new("a634a91c-822b-41b9-a494-4de4643612b0");

        [LibraryImport("mfplat.dll")] private static partial int MFStartup(uint version, uint flags);
        [LibraryImport("mfplat.dll")] private static partial int MFShutdown();
        [LibraryImport("mfplat.dll")] private static partial int MFCreateAttributes(out IntPtr attributes, uint size);
        [LibraryImport("mfplat.dll")] private static partial int MFCreateMediaType(out IntPtr type);
        [LibraryImport("mfplat.dll")] private static partial int MFCreateMemoryBuffer(uint length, out IntPtr buffer);
        [LibraryImport("mfplat.dll")] private static partial int MFCreateSample(out IntPtr sample);
        [LibraryImport("mfreadwrite.dll", StringMarshalling = StringMarshalling.Utf16)]
        private static partial int MFCreateSinkWriterFromURL(string url, IntPtr byteStream, IntPtr attributes, out IntPtr writer);

        private readonly int _length;
        private IntPtr _writer;
        private int _stream;
        private bool _started;

        public MfWriter(string path, int width, int height, int fps)
        {
            _length = width * height * 4;
            Check(MFStartup(MfVersion, 0));
            _started = true;
            IntPtr attrs = 0, output = 0, input = 0;
            try
            {
                Check(MFCreateAttributes(out attrs, 1));
                SetUInt32(attrs, HardwareTransforms, 1);
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out _writer));

                Check(MFCreateMediaType(out output));
                SetGuid(output, MajorType, MediaTypeVideo);
                SetGuid(output, SubType, FormatH264);
                SetUInt32(output, AvgBitrate, (uint)Math.Clamp((long)width * height * fps / 8, 1_000_000, 40_000_000));
                SetUInt32(output, InterlaceMode, 2);
                SetUInt64(output, FrameSize, ((ulong)width << 32) | (uint)height);
                SetUInt64(output, FrameRate, ((ulong)fps << 32) | 1);
                SetUInt64(output, PixelAspect, (1UL << 32) | 1);
                int stream;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, int>)Slot(_writer, 3))(_writer, output, &stream));
                _stream = stream;

                Check(MFCreateMediaType(out input));
                SetGuid(input, MajorType, MediaTypeVideo);
                SetGuid(input, SubType, FormatRgb32);
                SetUInt32(input, InterlaceMode, 2);
                SetUInt64(input, FrameSize, ((ulong)width << 32) | (uint)height);
                SetUInt64(input, FrameRate, ((ulong)fps << 32) | 1);
                SetUInt64(input, PixelAspect, (1UL << 32) | 1);
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, IntPtr, int>)Slot(_writer, 4))(_writer, _stream, input, IntPtr.Zero));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(_writer, 5))(_writer));
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                Release(attrs);
                Release(output);
                Release(input);
            }
        }

        /// <summary>One bottom-up BGRA frame; times in 100 ns units.</summary>
        public void Write(byte[] pixels, long time, long duration)
        {
            IntPtr buffer = 0, sample = 0;
            try
            {
                Check(MFCreateMemoryBuffer((uint)_length, out buffer));
                IntPtr data;
                int max, current;
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int*, int*, int>)Slot(buffer, 3))(buffer, &data, &max, &current));
                Marshal.Copy(pixels, 0, data, Math.Min(_length, pixels.Length));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(buffer, 4))(buffer));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Slot(buffer, 6))(buffer, _length));
                Check(MFCreateSample(out sample));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(sample, 42))(sample, buffer));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(sample, 36))(sample, time));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, long, int>)Slot(sample, 38))(sample, duration));
                Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, int>)Slot(_writer, 6))(_writer, _stream, sample));
            }
            finally
            {
                Release(sample);
                Release(buffer);
            }
        }

        public void Dispose()
        {
            if (_writer != IntPtr.Zero)
            {
                // Finalize writes the MP4 index; without it the file does not play.
                ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(_writer, 11))(_writer);
                Release(_writer);
                _writer = IntPtr.Zero;
            }

            if (_started)
            {
                MFShutdown();
                _started = false;
            }
        }

        private static IntPtr Slot(IntPtr com, int index) => (*(IntPtr**)com)[index];

        private static void Release(IntPtr com)
        {
            if (com != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(com, 2))(com);
        }

        // IMFAttributes: SetUINT32 = 21, SetUINT64 = 22, SetGUID = 24
        private static void SetUInt32(IntPtr attrs, Guid key, uint value)
        {
            var k = key;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)Slot(attrs, 21))(attrs, &k, value));
        }

        private static void SetUInt64(IntPtr attrs, Guid key, ulong value)
        {
            var k = key;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong, int>)Slot(attrs, 22))(attrs, &k, value));
        }

        private static void SetGuid(IntPtr attrs, Guid key, Guid value)
        {
            var k = key;
            var v = value;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)Slot(attrs, 24))(attrs, &k, &v));
        }

        private static void Check(int hr)
        {
            if (hr < 0) throw new COMException($"Media Foundation error 0x{hr:X8}", hr);
        }
    }
}
