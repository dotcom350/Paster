using System.Runtime.InteropServices;

namespace Paster;

/// <summary>
/// Webcam capture with Windows Media Foundation (built into Windows: nothing to install). Frames come out as
/// 32-bit BGRA, about 640 pixels wide. The COM interfaces are called through their v-tables, by slot number,
/// to keep the interop small. Every method must be used from the thread that opened the camera.
/// </summary>
sealed unsafe class Camera : IDisposable
{
    IntPtr source, reader;
    int stride;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public string Name { get; private set; } = "";

    /// <summary>Names of the cameras connected to this PC, in Windows' order.</summary>
    public static List<string> List()
    {
        var names = new List<string>();
        Startup();
        int count = Enumerate(out IntPtr* devices);
        try
        {
            for (int i = 0; i < count; i++) names.Add(GetString(devices[i], FriendlyName) ?? $"Camera {i + 1}");
        }
        finally { Free(devices, count); }
        return names;
    }

    /// <summary>Opens camera number <paramref name="index"/> (the first one if it does not exist).</summary>
    public static Camera Open(int index)
    {
        Startup();
        int count = Enumerate(out IntPtr* devices);
        var cam = new Camera();
        try
        {
            if (count == 0) throw new CameraException(CameraProblem.None, L.T("No camera found. Connect a webcam and try again.", "No se encontró ninguna cámara. Conecta una webcam e inténtalo de nuevo."));
            if (index < 0 || index >= count) index = 0;
            var dev = devices[index];
            cam.Name = GetString(dev, FriendlyName) ?? "";
            Guid iid = IID_IMFMediaSource;
            IntPtr src;
            Check(((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Slot(dev, 33))(dev, &iid, &src), "activate camera");
            cam.source = src;
            IntPtr attr = CreateAttributes();
            try
            {
                SetUInt32(attr, EnableVideoProcessing, 1);   // let Windows convert MJPG / NV12 / YUY2 to RGB32
                IntPtr r;
                Check(MFCreateSourceReaderFromMediaSource(src, attr, &r), "open camera");
                cam.reader = r;
            }
            finally { Release(attr); }
            cam.Setup();
            return cam;
        }
        catch { cam.Dispose(); throw; }
        finally { Free(devices, count); }
    }

    /// <summary>Test only: reads a video file instead of a camera.</summary>
    public static Camera OpenFile(string path)
    {
        Startup();
        var cam = new Camera { Name = Path.GetFileName(path) };
        IntPtr attr = CreateAttributes();
        try
        {
            SetUInt32(attr, EnableVideoProcessing, 1);
            IntPtr r;
            Check(MFCreateSourceReaderFromURL(path, attr, &r), "open video");
            cam.reader = r;
        }
        finally { Release(attr); }
        cam.Setup();
        return cam;
    }

    /// <summary>Chooses the camera's mode closest to 640 pixels wide (at 15+ fps) and asks for RGB32 frames.</summary>
    void Setup()
    {
        // only the video stream
        ((delegate* unmanaged<IntPtr, uint, int, int>)Slot(reader, 4))(reader, AllStreams, 0);
        ((delegate* unmanaged<IntPtr, uint, int, int>)Slot(reader, 4))(reader, FirstVideo, 1);

        IntPtr best = IntPtr.Zero; long bestCost = long.MaxValue;
        for (uint i = 0; i < 400; i++)
        {
            IntPtr t;
            if (((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, int>)Slot(reader, 5))(reader, FirstVideo, i, &t) < 0) break;
            ulong size = GetUInt64(t, FrameSize), rate = GetUInt64(t, FrameRate);
            int w = (int)(size >> 32), h = (int)(size & 0xFFFFFFFF);
            double fps = (rate & 0xFFFFFFFF) == 0 ? 30 : (double)(rate >> 32) / (rate & 0xFFFFFFFF);
            long cost = w == 0 ? long.MaxValue - 1 : Math.Abs(w - 640) * 100 + (fps < 14.5 ? 100000 : 0) - (long)Math.Min(fps, 60);
            if (cost < bestCost) { Release(best); best = t; bestCost = cost; }
            else Release(t);
        }

        int hr = -1;
        if (best != IntPtr.Zero)
        {
            IntPtr want;
            Check(MFCreateMediaType(&want), "media type");
            ((delegate* unmanaged<IntPtr, IntPtr, int>)Slot(best, 32))(best, want);   // CopyAllItems: same size and rate…
            SetGuid(want, Subtype, RGB32);                                              // …but RGB32
            hr = ((delegate* unmanaged<IntPtr, uint, uint*, IntPtr, int>)Slot(reader, 7))(reader, FirstVideo, null, want);
            Release(want);
            Release(best);
        }
        if (hr < 0)
        {
            IntPtr want;
            Check(MFCreateMediaType(&want), "media type");
            SetGuid(want, MajorType, Video);
            SetGuid(want, Subtype, RGB32);
            hr = ((delegate* unmanaged<IntPtr, uint, uint*, IntPtr, int>)Slot(reader, 7))(reader, FirstVideo, null, want);
            Release(want);
            Check(hr, "RGB32");
        }

        IntPtr cur;
        Check(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Slot(reader, 6))(reader, FirstVideo, &cur), "current type");
        ulong fs = GetUInt64(cur, FrameSize);
        Width = (int)(fs >> 32); Height = (int)(fs & 0xFFFFFFFF);
        uint st; Guid key = DefaultStride;
        stride = ((delegate* unmanaged<IntPtr, Guid*, uint*, int>)Slot(cur, 7))(cur, &key, &st) >= 0 ? (int)st : Width * 4;
        Release(cur);
        if (Width <= 0 || Height <= 0) throw new CameraException(CameraProblem.Other, "Camera reported no frame size.");
    }

    /// <summary>Waits for the next frame and copies it into <paramref name="f"/> (which must be Width × Height). False at the end of a video.</summary>
    public bool Read(Frame f)
    {
        while (true)
        {
            uint actual, flags; long ts; IntPtr sample;
            Check(((delegate* unmanaged<IntPtr, uint, uint, uint*, uint*, long*, IntPtr*, int>)Slot(reader, 9))(reader, FirstVideo, 0, &actual, &flags, &ts, &sample), "read frame");
            if ((flags & 1) != 0) { Release(sample); throw new CameraException(CameraProblem.Other, L.T("The camera stopped.", "La cámara se detuvo.")); }
            if ((flags & 2) != 0) { Release(sample); return false; }   // end of stream
            if (sample == IntPtr.Zero) continue;                       // stream tick, format change…
            try { Copy(sample, f); return true; }
            finally { Release(sample); }
        }
    }

    void Copy(IntPtr sample, Frame f)
    {
        IntPtr buf;
        Check(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Slot(sample, 40))(sample, 0, &buf), "buffer");
        try
        {
            int rowBytes = Math.Min(f.Width, Width) * 4, rows = Math.Min(f.Height, Height);
            // a 2-D buffer knows its real pitch (negative = bottom-up)
            Guid iid2d = IID_IMF2DBuffer;
            IntPtr b2;
            if (((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Slot(buf, 0))(buf, &iid2d, &b2) >= 0)
            {
                try
                {
                    byte* scan0; int pitch;
                    if (((delegate* unmanaged<IntPtr, byte**, int*, int>)Slot(b2, 3))(b2, &scan0, &pitch) >= 0)
                    {
                        try
                        {
                            fixed (byte* dst = f.Bgra)
                                for (int y = 0; y < rows; y++) Buffer.MemoryCopy(scan0 + (long)y * pitch, dst + (long)y * f.Width * 4, rowBytes, rowBytes);
                        }
                        finally { ((delegate* unmanaged<IntPtr, int>)Slot(b2, 4))(b2); }
                        return;
                    }
                }
                finally { Release(b2); }
            }
            byte* p; uint max, len;
            Check(((delegate* unmanaged<IntPtr, byte**, uint*, uint*, int>)Slot(buf, 3))(buf, &p, &max, &len), "lock");
            try
            {
                int s = stride == 0 ? Width * 4 : stride;
                byte* first = s > 0 ? p : p + (long)(-s) * (Height - 1);   // bottom-up: the first row in memory is the last one
                fixed (byte* dst = f.Bgra)
                    for (int y = 0; y < rows; y++)
                    {
                        long off = (long)y * s;
                        if ((first - p) + off < 0 || (first - p) + off + rowBytes > len) break;
                        Buffer.MemoryCopy(first + off, dst + (long)y * f.Width * 4, rowBytes, rowBytes);
                    }
            }
            finally { ((delegate* unmanaged<IntPtr, int>)Slot(buf, 4))(buf); }
        }
        finally { Release(buf); }
    }

    public void Dispose()
    {
        Release(reader); reader = IntPtr.Zero;
        if (source != IntPtr.Zero)
        {
            ((delegate* unmanaged<IntPtr, int>)Slot(source, 12))(source);   // IMFMediaSource::Shutdown: frees the camera (its light goes off)
            Release(source); source = IntPtr.Zero;
        }
    }

    // ------------------------------------------------------------------ plumbing
    static bool started;
    static void Startup()
    {
        CoInitializeEx(IntPtr.Zero, 0);   // multithreaded; S_FALSE / RPC_E_CHANGED_MODE are fine
        if (started) return;
        Check(MFStartup(0x20070, 0), "Media Foundation");
        started = true;
    }

    static int Enumerate(out IntPtr* devices)
    {
        IntPtr attr = CreateAttributes();
        try
        {
            SetGuid(attr, SourceType, SourceTypeVidcap);
            IntPtr* d; uint count;
            Check(MFEnumDeviceSources(attr, &d, &count), "list cameras");
            devices = d;
            return (int)count;
        }
        finally { Release(attr); }
    }

    static void Free(IntPtr* devices, int count)
    {
        if (devices == null) return;
        for (int i = 0; i < count; i++) Release(devices[i]);
        Marshal.FreeCoTaskMem((IntPtr)devices);
    }

    static IntPtr CreateAttributes()
    {
        IntPtr a;
        Check(MFCreateAttributes(&a, 4), "attributes");
        return a;
    }

    static IntPtr Slot(IntPtr obj, int i) => (*(IntPtr**)obj)[i];
    static void Release(IntPtr obj) { if (obj != IntPtr.Zero) ((delegate* unmanaged<IntPtr, uint>)Slot(obj, 2))(obj); }

    static void SetGuid(IntPtr attr, Guid key, Guid value) =>
        Check(((delegate* unmanaged<IntPtr, Guid*, Guid*, int>)Slot(attr, 24))(attr, &key, &value), "SetGUID");

    static void SetUInt32(IntPtr attr, Guid key, uint value) =>
        Check(((delegate* unmanaged<IntPtr, Guid*, uint, int>)Slot(attr, 21))(attr, &key, value), "SetUINT32");

    static ulong GetUInt64(IntPtr attr, Guid key)
    {
        ulong v;
        return ((delegate* unmanaged<IntPtr, Guid*, ulong*, int>)Slot(attr, 8))(attr, &key, &v) >= 0 ? v : 0;
    }

    static string? GetString(IntPtr attr, Guid key)
    {
        char* s; uint len;
        if (((delegate* unmanaged<IntPtr, Guid*, char**, uint*, int>)Slot(attr, 13))(attr, &key, &s, &len) < 0) return null;
        try { return new string(s, 0, (int)len); }
        finally { Marshal.FreeCoTaskMem((IntPtr)s); }
    }

    static void Check(int hr, string what)
    {
        if (hr >= 0) return;
        const int E_ACCESSDENIED = unchecked((int)0x80070005);
        const int MF_E_HW_MFT_FAILED_START_STREAMING = unchecked((int)0xC00D3704);
        const int MF_E_VIDEO_RECORDING_DEVICE_INVALIDATED = unchecked((int)0xC00D3EA2);
        const int MF_E_VIDEO_RECORDING_DEVICE_PREEMPTED = unchecked((int)0xC00D3EA3);
        if (hr == E_ACCESSDENIED)
            throw new CameraException(CameraProblem.Blocked, L.T("Windows is blocking the camera for desktop apps. Allow it in Settings → Privacy & security → Camera.",
                                                                 "Windows está bloqueando la cámara para las aplicaciones de escritorio. Permítelo en Configuración → Privacidad y seguridad → Cámara."));
        if (hr is MF_E_HW_MFT_FAILED_START_STREAMING or MF_E_VIDEO_RECORDING_DEVICE_PREEMPTED)
            throw new CameraException(CameraProblem.Busy, L.T("Another app is using the camera. Close it and try again.", "Otra aplicación está usando la cámara. Ciérrala e inténtalo de nuevo."));
        if (hr == MF_E_VIDEO_RECORDING_DEVICE_INVALIDATED)
            throw new CameraException(CameraProblem.Other, L.T("The camera was disconnected.", "La cámara se desconectó."));
        throw new CameraException(CameraProblem.Other, $"{what}: 0x{hr:X8}");
    }

    static readonly Guid SourceType = new("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
    static readonly Guid SourceTypeVidcap = new("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
    static readonly Guid FriendlyName = new("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
    static readonly Guid EnableVideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    static readonly Guid RGB32 = new("00000016-0000-0010-8000-00aa00389b71");
    static readonly Guid IID_IMFMediaSource = new("279a808d-aec7-40c8-9c6b-a6b492c78a66");
    static readonly Guid IID_IMF2DBuffer = new("7dc9d5f9-9ed9-44ec-9bbf-0600bb589fbb");
    const uint FirstVideo = 0xFFFFFFFC, AllStreams = 0xFFFFFFFE;

    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint coinit);
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(IntPtr* attributes, uint size);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(IntPtr* type);
    [DllImport("mf.dll")] static extern int MFEnumDeviceSources(IntPtr attributes, IntPtr** devices, uint* count);
    [DllImport("mfreadwrite.dll")] static extern int MFCreateSourceReaderFromMediaSource(IntPtr source, IntPtr attributes, IntPtr* reader);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string url, IntPtr attributes, IntPtr* reader);
}

enum CameraProblem { None, Blocked, Busy, Other }

sealed class CameraException(CameraProblem problem, string message) : Exception(message)
{
    public CameraProblem Problem { get; } = problem;
}
