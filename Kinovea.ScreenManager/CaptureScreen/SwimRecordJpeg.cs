using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Kinovea.Services;

namespace Kinovea.ScreenManager
{
    /// <summary>
    /// (Swim 2.51.0) The compression of the recording of a gray camera (Y800: the Baumer cameras, a Mono8 or a raw Bayer image) with
    /// libjpeg-turbo, the JPEG library that comes with Kinovea.
    ///
    /// The MJPEG encoder of FFmpeg at its smallest quantizer (qscale 1) took longer than the 20 ms of a frame at 50 fps on images with
    /// detail: with five cameras recording, 10 to 20% of the frames were dropped by the program, none lost on the network (black images had
    /// none: they are quick to encode). A dropped frame is a frame missing in the file, whose time then runs faster than the race.
    /// libjpeg-turbo writes a JPEG of the same kind (baseline YUV 4:2:0: the gray in Y and neutral colour planes, as the encoder of FFmpeg
    /// made it from the gray image, but without squeezing the gray into 16-235) several times faster and smaller. The writer stores it as
    /// it is (its path for frames already in JPEG), so the files read as before.
    ///
    /// For an image that is not gray, stored bottom-up, an uncompressed recording or without the library nothing changes: the frames go
    /// to the encoder of FFmpeg as before. A frame that cannot be compressed sends the rest of the recording to the encoder of FFmpeg.
    /// </summary>
    public sealed class SwimRecordJpeg : IDisposable
    {
        /// <summary>The quality of the JPEG (1-100).</summary>
        public const int Quality = 95;

        private const string TurboJpeg = "turbojpeg.dll";
        private const int TJSAMP_420 = 2;
        private const int TJFLAG_NOREALLOC = 1024;
        private const int TJFLAG_FASTDCT = 2048;

        [DllImport(TurboJpeg)]
        private static extern IntPtr tjInitCompress();

        [DllImport(TurboJpeg)]
        private static extern int tjDestroy(IntPtr handle);

        [DllImport(TurboJpeg)]
        private static extern uint tjBufSize(int width, int height, int jpegSubsamp);

        [DllImport(TurboJpeg)]
        private static extern int tjCompressFromYUVPlanes(IntPtr handle, IntPtr[] srcPlanes, int width, int[] strides, int height, int subsamp,
            ref IntPtr jpegBuf, ref uint jpegSize, int jpegQual, int flags);

        [DllImport(TurboJpeg)]
        private static extern IntPtr tjGetErrorStr();

        /// <summary>The last compressed frame: its first bytes, as many as Compress returned.</summary>
        public byte[] Buffer
        {
            get { return jpeg; }
        }

        /// <summary>The frames compressed since the start.</summary>
        public int Frames
        {
            get { return frames; }
        }

        private readonly int width;
        private readonly int height;
        private readonly int[] strides;
        private readonly IntPtr[] planes = new IntPtr[3];
        private IntPtr handle;
        private IntPtr chroma;
        private byte[] jpeg;
        private GCHandle jpegPin;
        private uint capacity;
        private bool failed;
        private int frames;
        private long bytes;
        private long ticks;
        private long slowest;
        private readonly Stopwatch watch = new Stopwatch();
        private static readonly log4net.ILog log = log4net.LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private SwimRecordJpeg(int width, int height)
        {
            this.width = width;
            this.height = height;
            int chromaWidth = (width + 1) / 2;
            strides = new int[] { width, chromaWidth, chromaWidth };
        }

        ~SwimRecordJpeg()
        {
            Free();
        }

        /// <summary>
        /// A compressor for the frames of a recording, or null when they go to the encoder of FFmpeg as before: not gray (Y800), stored
        /// bottom-up, uncompressed recording, or libjpeg-turbo not there.
        /// </summary>
        public static SwimRecordJpeg For(ImageFormat format, int width, int height, bool topDown, bool uncompressed)
        {
            if (format != ImageFormat.Y800 || !topDown || uncompressed || width < 16 || height < 16)
                return null;

            SwimRecordJpeg compressor = null;
            try
            {
                compressor = new SwimRecordJpeg(width, height);
                if (compressor.Init())
                {
                    log.DebugFormat("The recording of {0}x{1} gray frames is compressed with libjpeg-turbo (quality {2}).", width, height, Quality);
                    return compressor;
                }

                log.WarnFormat("The recording of {0}x{1} gray frames goes to the encoder of FFmpeg: libjpeg-turbo could not be started.", width, height);
            }
            catch (Exception e)
            {
                log.WarnFormat("The recording of {0}x{1} gray frames goes to the encoder of FFmpeg: {2}", width, height, e.Message);
            }

            if (compressor != null)
                compressor.Dispose();

            return null;
        }

        private bool Init()
        {
            // The worst case size of a JPEG of this size: the buffer is never reallocated by the library (it is ours, pinned).
            capacity = tjBufSize(width, height, TJSAMP_420);
            if (capacity == 0 || capacity == uint.MaxValue || capacity > int.MaxValue / 2)
                return false;

            handle = tjInitCompress();
            if (handle == IntPtr.Zero)
                return false;

            // One plane of neutral colour (128) for U and V: the gray image as the encoder of FFmpeg stored it (YUV 4:2:0 from gray).
            int chromaWidth = (width + 1) / 2;
            int chromaHeight = (height + 1) / 2;
            byte[] neutral = new byte[chromaWidth * chromaHeight];
            for (int i = 0; i < neutral.Length; i++)
                neutral[i] = 128;

            chroma = Marshal.AllocHGlobal(neutral.Length);
            Marshal.Copy(neutral, 0, chroma, neutral.Length);
            planes[1] = chroma;
            planes[2] = chroma;

            jpeg = new byte[capacity];
            jpegPin = GCHandle.Alloc(jpeg, GCHandleType.Pinned);
            return true;
        }

        /// <summary>
        /// The frame (gray, top-down, width bytes a line) compressed into Buffer. Returns its length, or 0 when it could not be compressed
        /// (this frame and the next ones then go to the encoder of FFmpeg).
        /// </summary>
        public int Compress(byte[] gray, int length)
        {
            if (failed || handle == IntPtr.Zero || !jpegPin.IsAllocated || gray == null || length < width * height || gray.Length < width * height)
                return 0;

            watch.Restart();
            GCHandle pin = GCHandle.Alloc(gray, GCHandleType.Pinned);
            try
            {
                planes[0] = pin.AddrOfPinnedObject();
                IntPtr output = jpegPin.AddrOfPinnedObject();
                IntPtr buffer = output;
                uint size = capacity;
                int result = tjCompressFromYUVPlanes(handle, planes, width, strides, height, TJSAMP_420, ref buffer, ref size, Quality,
                    TJFLAG_NOREALLOC | TJFLAG_FASTDCT);

                if (result != 0 || buffer != output || size < 4 || size > capacity || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
                {
                    failed = true;
                    log.WarnFormat("A frame could not be compressed with libjpeg-turbo ({0}): the recording goes on with the encoder of FFmpeg.", ErrorText());
                    return 0;
                }

                long elapsed = watch.ElapsedTicks;
                frames++;
                bytes += size;
                ticks += elapsed;
                slowest = Math.Max(slowest, elapsed);
                return (int)size;
            }
            catch (Exception e)
            {
                failed = true;
                log.WarnFormat("A frame could not be compressed with libjpeg-turbo ({0}): the recording goes on with the encoder of FFmpeg.", e.Message);
                return 0;
            }
            finally
            {
                planes[0] = IntPtr.Zero;
                pin.Free();
            }
        }

        public void Dispose()
        {
            if (frames > 0)
            {
                double ms = 1000.0 / Stopwatch.Frequency;
                log.InfoFormat("{0} frames of {1}x{2} compressed with libjpeg-turbo (quality {3}): {4:0.0} ms and {5:0} KB a frame on average, the slowest {6:0.0} ms.",
                    frames, width, height, Quality, ticks * ms / frames, bytes / 1024.0 / frames, slowest * ms);
            }

            Free();
            GC.SuppressFinalize(this);
        }

        private void Free()
        {
            if (handle != IntPtr.Zero)
            {
                try
                {
                    tjDestroy(handle);
                }
                catch
                {
                }

                handle = IntPtr.Zero;
            }

            if (chroma != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(chroma);
                chroma = IntPtr.Zero;
            }

            if (jpegPin.IsAllocated)
                jpegPin.Free();
        }

        private static string ErrorText()
        {
            try
            {
                IntPtr text = tjGetErrorStr();
                return text == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(text);
            }
            catch
            {
                return "";
            }
        }
    }
}
