namespace Paster;

/// <summary>Reads the selection of the active app and pastes text back, keeping the user's clipboard intact.</summary>
static class TextGrabber
{
    public static async Task<string> CaptureSelectionAsync()
    {
        await Native.WaitModifiersReleasedAsync();
        var backup = Backup();
        uint seq = Native.GetClipboardSequenceNumber();
        Native.SendCtrl('C');

        string text = "";
        for (int i = 0; i < 25 && Native.GetClipboardSequenceNumber() == seq; i++)
            await Task.Delay(20);
        if (Native.GetClipboardSequenceNumber() != seq)
        {
            await Task.Delay(30);
            text = Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : "") ?? "";
            Restore(backup);
        }
        return text;
    }

    /// <summary>
    /// Pastes over the selection of <paramref name="target"/>. <paramref name="glow"/>: a sparkle already shining
    /// over that selection (started when the AI began writing) together with where the selection was.
    /// </summary>
    public static async Task PasteAsync(IntPtr target, string text, (Sparkle.Effect Fx, TextLocator.Selection Before)? glow = null)
    {
        var backup = Backup();
        Retry(() => { Clipboard.SetText(text); return true; });
        if (target != IntPtr.Zero && Native.IsWindow(target)) Native.SetForegroundWindow(target);
        await Task.Delay(150);
        await Native.WaitModifiersReleasedAsync(800);
        TextLocator.Selection? before;
        Sparkle.Effect? fx;
        if (glow is { } gl && !gl.Fx.IsDisposed && Sparkle.Enabled) { before = gl.Before; fx = gl.Fx; }
        else
        {
            glow?.Fx.End();
            // where the selection is, so the sparkle can show what was replaced (never waits more than 250 ms)
            before = Sparkle.Enabled ? await TextLocator.SelectionAsync(250) : null;
            // the glow appears softly over the old text first, and the change happens under it
            fx = Sparkle.Enabled ? Sparkle.Begin(before?.Lines) : null;
            if (fx != null) await Task.Delay(Sparkle.FadeInMs);
        }
        Native.SendCtrl('V');
        if (Sparkle.Enabled) _ = Sparkle.FinishAsync(fx, target, before);
        await Task.Delay(500);
        Restore(backup);
    }

    public static void Copy(string text) => Retry(() => { Clipboard.SetText(text); return true; });

    static DataObject? Backup()
    {
        return Retry(() =>
        {
            var d = Clipboard.GetDataObject();
            var b = new DataObject();
            if (d == null) return b;
            foreach (var f in d.GetFormats(false))
            {
                try { var v = d.GetData(f, false); if (v != null) b.SetData(f, false, v); } catch { }
            }
            return b;
        });
    }

    static void Restore(DataObject? b)
    {
        if (b == null) return;
        if (b.GetFormats(false).Length == 0) { Retry(() => { Clipboard.Clear(); return true; }); return; }
        if (Retry(() => { Clipboard.SetDataObject(b, true); return true; })) return;
        // Fallback: at least restore the text.
        if (b.GetData(DataFormats.UnicodeText) is string s) Retry(() => { Clipboard.SetText(s); return true; });
    }

    static T? Retry<T>(Func<T> f)
    {
        for (int i = 0; i < 6; i++)
        {
            try { return f(); } catch { Thread.Sleep(40); }
        }
        return default;
    }
}
