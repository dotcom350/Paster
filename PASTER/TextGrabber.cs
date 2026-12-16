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

    /// <summary>Pause between words when typing word by word (a little less when a lot is waiting).</summary>
    public const int WordMs = 38;

    /// <summary>
    /// Writes AI text into <paramref name="target"/> word by word, like a chatbot, as it arrives: the first word
    /// replaces the selection. <paramref name="source"/> gives the text so far and whether it is complete.
    /// Returns false if the user switched to another window (the rest is then not typed, never somewhere else).
    /// </summary>
    public static async Task<bool> TypeAsync(IntPtr target, Func<(string Text, bool Done)> source,
        (Sparkle.Effect Fx, TextLocator.Selection Before)? glow = null)
    {
        if (target != IntPtr.Zero && Native.IsWindow(target)) Native.SetForegroundWindow(target);
        await Task.Delay(120);
        await Native.WaitModifiersReleasedAsync(800);
        var before = glow?.Before ?? (Sparkle.Enabled ? await TextLocator.SelectionAsync(250) : null);
        var fx = glow?.Fx;
        string typed = "";
        bool ok = true;
        while (true)
        {
            var (raw, done) = source();
            string view = done ? Ai.Clean(raw) : StreamView(raw);
            if (!view.StartsWith(typed, StringComparison.Ordinal)) break;   // the start changed (a wrapper was removed): stop
            int cut = NextCut(view, typed.Length, done);
            if (cut > typed.Length)
            {
                if (target != IntPtr.Zero && Native.GetForegroundWindow() != target) { ok = false; break; }
                Native.TypeText(view[typed.Length..cut]);
                typed = view[..cut];
                await Task.Delay(WordMs);
            }
            else if (done) break;
            else await Task.Delay(15);
        }
        if (Sparkle.Enabled) _ = Sparkle.FinishAsync(fx, target, before);
        else fx?.End();
        return ok;
    }

    /// <summary>The streamed text without a wrapper the model may open it with (&lt;text&gt;, ```lang).</summary>
    static string StreamView(string raw)
    {
        var t = raw.TrimStart();
        if (t.StartsWith("<text>")) return t[6..].TrimStart();
        if (t.StartsWith("```")) { int nl = t.IndexOf('\n'); return nl < 0 ? "" : t[(nl + 1)..]; }
        if ("<text>".StartsWith(t) || "```".StartsWith(t)) return "";   // could still become a wrapper
        return t;
    }

    /// <summary>
    /// Where the next piece to type ends: after the next word and the spaces that follow it, once the word
    /// after has started (so a half word is never typed). Several words at once when a lot is waiting.
    /// </summary>
    internal static int NextCut(string view, int from, bool done)
    {
        int words = 1 + (view.Length - from) / 90;
        int i = from;
        for (int w = 0; w < words; w++)
        {
            int j = i;
            while (j < view.Length && char.IsWhiteSpace(view[j])) j++;
            while (j < view.Length && !char.IsWhiteSpace(view[j])) j++;
            while (j < view.Length && char.IsWhiteSpace(view[j])) j++;
            if (j >= view.Length) return done ? view.Length : i;   // the word may still be growing
            i = j;
        }
        return i;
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
