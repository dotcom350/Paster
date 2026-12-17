using System.Drawing.Drawing2D;
using System.Globalization;
using System.Xml.Linq;

namespace Paster;

/// <summary>Tiny SVG renderer for the embedded Reicon icons (path + g, fill/stroke, evenodd, arcs).</summary>
static class Icons
{
    record Shape(GraphicsPath Path, bool Fill, bool Stroke, float StrokeWidth, LineCap Cap, LineJoin Join);
    static readonly Dictionary<string, List<Shape>> Cache = new();

    /// <summary>Icons drawn for Paster in the same 24×24 outline style as Reicon.</summary>
    static readonly Dictionary<string, string> Extra = new()
    {
        ["mic"] = "<path fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" d=\"M12 15.25a3.5 3.5 0 0 0 3.5-3.5v-5.5a3.5 3.5 0 1 0-7 0v5.5a3.5 3.5 0 0 0 3.5 3.5Z\"/>" +
                  "<path fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" stroke-linecap=\"round\" d=\"M5.25 11.25a6.75 6.75 0 0 0 13.5 0M12 18v3.25\"/>",
        ["hand"] = "<path fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" stroke-linecap=\"round\" stroke-linejoin=\"round\" d=\"M8.25 12.5V6M11.25 11V3.75M14.25 11V4.75M17.25 12V7.25M17.25 12v2.75A6.25 6.25 0 0 1 11 21h-.5a5.75 5.75 0 0 1-4.6-2.3L3.6 15.6a1.6 1.6 0 0 1 2.4-2.1l2.25 2.15V12.5\"/>",
        ["update"] = "<path fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.6\" stroke-linecap=\"round\" stroke-linejoin=\"round\" d=\"M12 3.75v10.5M7.75 10l4.25 4.25L16.25 10M4.75 15.5v1.75a3 3 0 0 0 3 3h8.5a3 3 0 0 0 3-3V15.5\"/>",
    };

    public static void Draw(Graphics g, string name, RectangleF r, Color color)
    {
        var shapes = Get(name);
        if (shapes == null) return;
        float s = Math.Min(r.Width, r.Height) / 24f;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TranslateTransform(r.X + (r.Width - 24 * s) / 2, r.Y + (r.Height - 24 * s) / 2);
        g.ScaleTransform(s, s);
        using var brush = new SolidBrush(color);
        foreach (var sh in shapes)
        {
            if (sh.Fill) g.FillPath(brush, sh.Path);
            if (sh.Stroke)
            {
                using var pen = new Pen(color, sh.StrokeWidth) { StartCap = sh.Cap, EndCap = sh.Cap, LineJoin = sh.Join };
                g.DrawPath(pen, sh.Path);
            }
        }
        g.Restore(state);
    }

    public static Bitmap Bitmap(string name, int size, Color color)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        Draw(g, name, new RectangleF(0, 0, size, size), color);
        return bmp;
    }

    static List<Shape>? Get(string name)
    {
        if (Cache.TryGetValue(name, out var list)) return list;
        if (!ReiconData.Bodies.TryGetValue(name, out var body) && !BrandData.Bodies.TryGetValue(name, out body) && !Extra.TryGetValue(name, out body)) return null;
        list = new List<Shape>();
        try
        {
            var root = XElement.Parse("<svg>" + body + "</svg>");
            Walk(root, new Style(), list);
        }
        catch { }
        Cache[name] = list;
        return list;
    }

    record Style(string Fill = "currentColor", string Stroke = "none", float Width = 1, string Cap = "butt", string Join = "miter", string Rule = "nonzero");

    static void Walk(XElement el, Style st, List<Shape> list)
    {
        st = st with
        {
            Fill = (string?)el.Attribute("fill") ?? st.Fill,
            Stroke = (string?)el.Attribute("stroke") ?? st.Stroke,
            Width = el.Attribute("stroke-width") is { } w ? float.Parse(w.Value, CultureInfo.InvariantCulture) : st.Width,
            Cap = (string?)el.Attribute("stroke-linecap") ?? st.Cap,
            Join = (string?)el.Attribute("stroke-linejoin") ?? st.Join,
            Rule = (string?)el.Attribute("fill-rule") ?? st.Rule,
        };
        if (el.Name.LocalName == "path" && el.Attribute("d") is { } d)
        {
            var gp = PathData.Parse(d.Value);
            gp.FillMode = st.Rule == "evenodd" ? FillMode.Alternate : FillMode.Winding;
            list.Add(new Shape(gp, st.Fill != "none", st.Stroke != "none", st.Width,
                st.Cap switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Flat },
                st.Join switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter }));
        }
        foreach (var c in el.Elements()) Walk(c, st, list);
    }
}

/// <summary>SVG path "d" attribute → GraphicsPath.</summary>
class PathData
{
    readonly string s; int i;
    PathData(string s) { this.s = s; }

    public static GraphicsPath Parse(string d)
    {
        var p = new PathData(d);
        var gp = new GraphicsPath();
        p.Build(gp);
        return gp;
    }

    void Skip() { while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ',')) i++; }
    bool AtNum() { Skip(); return i < s.Length && (char.IsDigit(s[i]) || s[i] is '-' or '+' or '.'); }

    float Num()
    {
        Skip();
        int st = i;
        if (i < s.Length && s[i] is '-' or '+') i++;
        bool dot = false;
        while (i < s.Length)
        {
            char c = s[i];
            if (char.IsDigit(c)) i++;
            else if (c == '.' && !dot) { dot = true; i++; }
            else break;
        }
        if (i < s.Length && s[i] is 'e' or 'E')
        {
            i++;
            if (i < s.Length && s[i] is '-' or '+') i++;
            while (i < s.Length && char.IsDigit(s[i])) i++;
        }
        return float.Parse(s.AsSpan(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    bool Flag() { Skip(); return s[i++] == '1'; }

    void Build(GraphicsPath gp)
    {
        char cmd = ' ';
        PointF cur = default, start = default, lastC = default, lastQ = default;
        char prev = ' ';
        while (true)
        {
            Skip();
            if (i >= s.Length) break;
            char c = s[i];
            if (char.IsLetter(c)) { cmd = c; i++; }
            else if (cmd == ' ' || cmd is 'Z' or 'z') break;
            bool rel = char.IsLower(cmd);
            PointF P(float x, float y) => rel ? new PointF(cur.X + x, cur.Y + y) : new PointF(x, y);

            switch (char.ToUpperInvariant(cmd))
            {
                case 'M':
                    {
                        var p = P(Num(), Num());
                        gp.StartFigure();
                        cur = start = p;
                        cmd = rel ? 'l' : 'L';
                        break;
                    }
                case 'L': { var p = P(Num(), Num()); gp.AddLine(cur, p); cur = p; break; }
                case 'H': { float x = Num(); var p = new PointF(rel ? cur.X + x : x, cur.Y); gp.AddLine(cur, p); cur = p; break; }
                case 'V': { float y = Num(); var p = new PointF(cur.X, rel ? cur.Y + y : y); gp.AddLine(cur, p); cur = p; break; }
                case 'C':
                    {
                        var c1 = P(Num(), Num()); var c2 = P(Num(), Num()); var p = P(Num(), Num());
                        gp.AddBezier(cur, c1, c2, p); lastC = c2; cur = p; break;
                    }
                case 'S':
                    {
                        var c1 = prev is 'C' or 'S' ? new PointF(2 * cur.X - lastC.X, 2 * cur.Y - lastC.Y) : cur;
                        var c2 = P(Num(), Num()); var p = P(Num(), Num());
                        gp.AddBezier(cur, c1, c2, p); lastC = c2; cur = p; break;
                    }
                case 'Q':
                    {
                        var q = P(Num(), Num()); var p = P(Num(), Num());
                        Quad(gp, cur, q, p); lastQ = q; cur = p; break;
                    }
                case 'T':
                    {
                        var q = prev is 'Q' or 'T' ? new PointF(2 * cur.X - lastQ.X, 2 * cur.Y - lastQ.Y) : cur;
                        var p = P(Num(), Num());
                        Quad(gp, cur, q, p); lastQ = q; cur = p; break;
                    }
                case 'A':
                    {
                        float rx = Num(), ry = Num(), ang = Num();
                        bool large = Flag(), sweep = Flag();
                        var p = P(Num(), Num());
                        Arc(gp, cur, rx, ry, ang, large, sweep, p); cur = p; break;
                    }
                case 'Z':
                    gp.CloseFigure(); cur = start; break;
                default:
                    return;
            }
            prev = char.ToUpperInvariant(cmd);
        }
    }

    static void Quad(GraphicsPath gp, PointF p0, PointF q, PointF p)
    {
        var c1 = new PointF(p0.X + 2f / 3 * (q.X - p0.X), p0.Y + 2f / 3 * (q.Y - p0.Y));
        var c2 = new PointF(p.X + 2f / 3 * (q.X - p.X), p.Y + 2f / 3 * (q.Y - p.Y));
        gp.AddBezier(p0, c1, c2, p);
    }

    static void Arc(GraphicsPath gp, PointF p0, double rx, double ry, double angle, bool large, bool sweep, PointF p)
    {
        if (rx == 0 || ry == 0 || (p0.X == p.X && p0.Y == p.Y)) { gp.AddLine(p0, p); return; }
        rx = Math.Abs(rx); ry = Math.Abs(ry);
        double phi = angle * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
        double dx = (p0.X - p.X) / 2.0, dy = (p0.Y - p.Y) / 2.0;
        double x1 = cos * dx + sin * dy, y1 = -sin * dx + cos * dy;
        double lam = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
        if (lam > 1) { rx *= Math.Sqrt(lam); ry *= Math.Sqrt(lam); }
        double num = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1;
        double den = rx * rx * y1 * y1 + ry * ry * x1 * x1;
        double coef = (large == sweep ? -1 : 1) * Math.Sqrt(Math.Max(0, num / den));
        double cxp = coef * rx * y1 / ry, cyp = -coef * ry * x1 / rx;
        double cx = cos * cxp - sin * cyp + (p0.X + p.X) / 2.0, cy = sin * cxp + cos * cyp + (p0.Y + p.Y) / 2.0;
        static double Ang(double ux, double uy, double vx, double vy) => Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        double th1 = Ang(1, 0, (x1 - cxp) / rx, (y1 - cyp) / ry);
        double dth = Ang((x1 - cxp) / rx, (y1 - cyp) / ry, (-x1 - cxp) / rx, (-y1 - cyp) / ry);
        if (!sweep && dth > 0) dth -= 2 * Math.PI;
        else if (sweep && dth < 0) dth += 2 * Math.PI;

        int segs = Math.Max(1, (int)Math.Ceiling(Math.Abs(dth) / (Math.PI / 2)));
        double delta = dth / segs, t = 4.0 / 3 * Math.Tan(delta / 4);
        PointF Pt(double a) => new((float)(cx + rx * Math.Cos(a) * cos - ry * Math.Sin(a) * sin), (float)(cy + rx * Math.Cos(a) * sin + ry * Math.Sin(a) * cos));
        (double, double) D(double a) => (-rx * Math.Sin(a) * cos - ry * Math.Cos(a) * sin, -rx * Math.Sin(a) * sin + ry * Math.Cos(a) * cos);
        var prevPt = p0;
        for (int k = 0; k < segs; k++)
        {
            double a1 = th1 + k * delta, a2 = a1 + delta;
            var e2 = k == segs - 1 ? p : Pt(a2);
            var (d1x, d1y) = D(a1); var (d2x, d2y) = D(a2);
            var c1 = new PointF((float)(prevPt.X + t * d1x), (float)(prevPt.Y + t * d1y));
            var c2 = new PointF((float)(e2.X - t * d2x), (float)(e2.Y - t * d2y));
            gp.AddBezier(prevPt, c1, c2, e2);
            prevPt = e2;
        }
    }
}
