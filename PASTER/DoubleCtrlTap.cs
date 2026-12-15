using System.Runtime.InteropServices;

namespace Paster;

/// <summary>
/// Detects a double tap of Ctrl (press and release Ctrl twice quickly, with no other key in between).
/// Uses Raw Input (WM_INPUT) instead of a global keyboard hook: nothing is inserted in the input chain,
/// typing is never slowed down, and keys injected by programs (including Paster's own Ctrl+C / Ctrl+V)
/// are recognised by their missing device handle and ignored.
/// </summary>
sealed class DoubleCtrlTap : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTHEADER { public uint Type, Size; public IntPtr Device, WParam; }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWKEYBOARD { public ushort MakeCode, Flags, Reserved, VKey; public uint Message, ExtraInformation; }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUT { public RAWINPUTHEADER Header; public RAWKEYBOARD Keyboard; }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr hRawInput, uint command, out RAWINPUT data, ref uint size, uint headerSize);

    const int WM_INPUT = 0x00FF, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_KEYUP = 0x101, WM_SYSKEYUP = 0x105;
    const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 0x1, RID_INPUT = 0x10000003, RIM_TYPEKEYBOARD = 1;
    const int MaxPressMs = 350, MaxGapMs = 450;

    bool enabled, ctrlDown, dirty;
    long downAt, lastTap;

    public event Action? Fired;

    public DoubleCtrlTap() => CreateHandle(new CreateParams());

    public bool Enabled
    {
        get => enabled;
        set
        {
            if (value == enabled) return;
            var dev = new[] { new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = value ? RIDEV_INPUTSINK : RIDEV_REMOVE, Target = value ? Handle : IntPtr.Zero } };
            bool ok = RegisterRawInputDevices(dev, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
            if (ok || !value) enabled = value;
            ctrlDown = dirty = false; lastTap = 0;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_INPUT && enabled) OnInput(m.LParam);
        base.WndProc(ref m);
    }

    void OnInput(IntPtr handle)
    {
        uint size = (uint)Marshal.SizeOf<RAWINPUT>();
        if (GetRawInputData(handle, RID_INPUT, out var raw, ref size, (uint)Marshal.SizeOf<RAWINPUTHEADER>()) == unchecked((uint)-1)) return;
        if (raw.Header.Type != RIM_TYPEKEYBOARD || raw.Header.Device == IntPtr.Zero) return; // injected keys have no device

        uint msg = raw.Keyboard.Message;
        bool isCtrl = raw.Keyboard.VKey is 0x11 or 0xA2 or 0xA3;
        long now = Environment.TickCount64;
        if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
        {
            if (isCtrl) { if (!ctrlDown) { ctrlDown = true; dirty = false; downAt = now; } }
            else { dirty = true; lastTap = 0; }   // Ctrl used as a modifier: not a tap
        }
        else if ((msg is WM_KEYUP or WM_SYSKEYUP) && isCtrl && ctrlDown)
        {
            ctrlDown = false;
            if (!dirty && now - downAt < MaxPressMs)
            {
                if (lastTap > 0 && now - lastTap < MaxGapMs) { lastTap = 0; Fired?.Invoke(); }
                else lastTap = now;
            }
            else lastTap = 0;
        }
    }

    public void Dispose()
    {
        Enabled = false;
        DestroyHandle();
    }
}
