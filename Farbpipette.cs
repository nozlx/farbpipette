// Farbpipette – hol dir jede Farbe vom Bildschirm. Mit Lupe, Verlauf und HEX/RGB/HSL zum Kopieren.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main()
    {
        UI.Init();
        string[] a = Environment.GetCommandLineArgs();
        int d = Array.IndexOf(a, "--lupe");
        if (d > 0) { PickOverlay.Demo(a[d + 1], a[d + 2], int.Parse(a[d + 3]), int.Parse(a[d + 4])); return; }
        Application.Run(new Pipette());
    }
}

static class Fmt
{
    public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
    public static string Rgb(Color c) { return "rgb(" + c.R + ", " + c.G + ", " + c.B + ")"; }
    public static string Hsl(Color c) { return "hsl(" + (int)Math.Round(c.GetHue()) + ", " + (int)Math.Round(c.GetSaturation() * 100) + "%, " + (int)Math.Round(c.GetBrightness() * 100) + "%)"; }
    public static bool Light(Color c) { return c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 160; }
}

// Eine Zeile wie "HEX  #1E90FF  Kopieren", Klick kopiert.
class ValueRow : Control
{
    public string Label, Value = "";
    bool hover;
    public event EventHandler Copied;

    public ValueRow(string label)
    {
        Label = label;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
    protected override void OnClick(EventArgs e)
    {
        try { Clipboard.SetText(Value); if (Copied != null) Copied(this, EventArgs.Empty); } catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (GraphicsPath p = UI.Round(r, 12 * u)) using (SolidBrush b = new SolidBrush(hover ? UI.Card2 : UI.Card)) g.FillPath(b, p);
        using (StringFormat sf = new StringFormat { LineAlignment = StringAlignment.Center })
        {
            using (Font f = UI.F(9, true)) using (SolidBrush b = new SolidBrush(UI.Dim)) g.DrawString(Label, f, b, new RectangleF(14 * u, 0, 60 * u, Height), sf);
            using (Font f = new Font("Consolas", 12)) using (SolidBrush b = new SolidBrush(UI.Text)) g.DrawString(Value, f, b, new RectangleF(70 * u, 0, Width - 160 * u, Height), sf);
            sf.Alignment = StringAlignment.Far;
            using (Font f = UI.F(9, true)) using (SolidBrush b = new SolidBrush(hover ? Color.FromArgb(120, 200, 255) : UI.Dim)) g.DrawString("Kopieren", f, b, new RectangleF(0, 0, Width - 14 * u, Height), sf);
        }
    }
}

class Pipette : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    readonly string dataFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Farbpipette", "verlauf.txt");
    readonly Btn pick = new Btn("Farbe vom Bildschirm holen");
    readonly ValueRow hex = new ValueRow("HEX"), rgb = new ValueRow("RGB"), hsl = new ValueRow("HSL");
    readonly Toggle autoCopy = new Toggle("HEX nach dem Picken automatisch kopieren");
    readonly List<Color> history = new List<Color>();
    readonly Timer toastTimer = new Timer { Interval = 1800 };
    Color current = Color.FromArgb(30, 144, 255);
    string toast;
    int hoverSwatch = -1;

    public Pipette()
    {
        Text = "Farbpipette";
        Icon = UI.AppIcon();
        BackColor = UI.Bg;
        ClientSize = new Size(UI.P(440), UI.P(640));
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true;

        pick.Accent = Color.FromArgb(108, 92, 231);
        pick.Size = new Size(UI.P(396), UI.P(52));
        pick.Font = UI.F(12, true);
        pick.Location = new Point(UI.P(22), UI.P(232));
        pick.Click += delegate { StartPick(); };
        int y = 300;
        foreach (ValueRow row in new[] { hex, rgb, hsl })
        {
            row.Size = new Size(UI.P(396), UI.P(46));
            row.Location = new Point(UI.P(22), UI.P(y));
            row.Copied += delegate(object s, EventArgs e) { ShowToast(((ValueRow)s).Value + " kopiert"); };
            Controls.Add(row);
            y += 54;
        }
        autoCopy.Size = new Size(UI.P(396), UI.P(36));
        autoCopy.Location = new Point(UI.P(22), UI.P(462));
        autoCopy.On = true;
        Controls.Add(pick); Controls.Add(autoCopy);
        toastTimer.Tick += delegate { toastTimer.Stop(); toast = null; Invalidate(); };

        LoadHistory();
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--demo") > 0)
            foreach (string h in new[] { "#FF6B6B", "#FFD93D", "#6BCB77", "#4D96FF", "#9B5DE5", "#F15BB5", "#00BBF9", "#FEE440", "#1E1E2E", "#F4A261", "#2A9D8F" }) history.Add(ColorTranslator.FromHtml(h));
        if (history.Count > 0) current = history[0];
        ShowColor(current);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UI.Dark(this);
        RegisterHotKey(Handle, 1, 0x0002 | 0x0001, (uint)Keys.C); // Strg + Alt + C
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) StartPick();
        base.WndProc(ref m);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) Close();
        if (e.KeyCode == Keys.P) StartPick();
        base.OnKeyDown(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { UnregisterHotKey(Handle, 1); base.OnFormClosed(e); }

    void ShowColor(Color c)
    {
        current = c;
        hex.Value = Fmt.Hex(c); rgb.Value = Fmt.Rgb(c); hsl.Value = Fmt.Hsl(c);
        hex.Invalidate(); rgb.Invalidate(); hsl.Invalidate();
        Invalidate();
    }

    void ShowToast(string s) { toast = s; toastTimer.Stop(); toastTimer.Start(); Invalidate(); }

    void StartPick()
    {
        bool wasVisible = Visible;
        Hide();
        Application.DoEvents();
        System.Threading.Thread.Sleep(150);
        using (PickOverlay o = new PickOverlay())
        {
            DialogResult r = o.ShowDialog();
            if (r == DialogResult.OK)
            {
                Color c = o.Picked;
                history.RemoveAll(h => h.ToArgb() == c.ToArgb());
                history.Insert(0, c);
                if (history.Count > 18) history.RemoveAt(history.Count - 1);
                SaveHistory();
                ShowColor(c);
                if (autoCopy.On) { try { Clipboard.SetText(Fmt.Hex(c)); ShowToast(Fmt.Hex(c) + " kopiert"); } catch { } }
            }
        }
        Show(); Activate();
    }

    void LoadHistory()
    {
        try
        {
            if (!File.Exists(dataFile)) return;
            foreach (string l in File.ReadAllLines(dataFile))
                if (l.Length == 7 && l[0] == '#') history.Add(ColorTranslator.FromHtml(l));
        }
        catch { }
    }

    void SaveHistory()
    {
        if (UI.Test) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dataFile));
            List<string> l = new List<string>();
            foreach (Color c in history) l.Add(Fmt.Hex(c));
            File.WriteAllLines(dataFile, l.ToArray());
        }
        catch { }
    }

    RectangleF SwatchRect(int i)
    {
        float u = UI.S, s = 36 * u, gap = 8 * u;
        return new RectangleF(22 * u + (i % 9) * (s + gap), 540 * u + (i / 9) * (s + gap), s, s);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = -1;
        for (int i = 0; i < history.Count; i++) if (SwatchRect(i).Contains(e.Location)) h = i;
        if (h != hoverSwatch) { hoverSwatch = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (hoverSwatch >= 0) ShowColor(history[hoverSwatch]);
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics; UI.Hq(g);
        float u = UI.S;
        int w = ClientSize.Width;
        using (Font f = UI.F(18, true)) using (SolidBrush b = new SolidBrush(UI.Text)) g.DrawString("Farbpipette", f, b, 20 * u, 16 * u);
        using (Font f = UI.F(9.5f, false)) using (SolidBrush b = new SolidBrush(UI.Dim)) g.DrawString("Überall auf dem PC:  Strg + Alt + C", f, b, 23 * u, 52 * u);

        RectangleF sw = new RectangleF(22 * u, 84 * u, w - 44 * u, 132 * u);
        using (GraphicsPath p = UI.Round(sw, 18 * u))
        {
            using (SolidBrush b = new SolidBrush(current)) g.FillPath(b, p);
            using (Pen pen = new Pen(Color.FromArgb(40, 255, 255, 255), 1.5f * u)) g.DrawPath(pen, p);
        }
        Color txt = Fmt.Light(current) ? Color.FromArgb(30, 30, 40) : Color.White;
        using (Font f = UI.F(24, true)) using (SolidBrush b = new SolidBrush(txt)) g.DrawString(Fmt.Hex(current), f, b, sw.X + 18 * u, sw.Bottom - 54 * u);
        if (toast != null)
        {
            using (Font f = UI.F(10, true))
            {
                SizeF ts = g.MeasureString(toast, f);
                RectangleF tr = new RectangleF(sw.Right - ts.Width - 30 * u, sw.Y + 14 * u, ts.Width + 18 * u, 28 * u);
                using (GraphicsPath p = UI.Round(tr, 14 * u)) using (SolidBrush b = new SolidBrush(Color.FromArgb(200, 20, 20, 28))) g.FillPath(b, p);
                UI.Centered(g, toast, f, Color.White, tr);
            }
        }

        using (Font f = UI.F(9, true)) using (SolidBrush b = new SolidBrush(UI.Dim)) g.DrawString("ZULETZT GEPICKT", f, b, 22 * u, 512 * u);
        if (history.Count == 0)
            using (Font f = UI.F(9.5f, false)) using (SolidBrush b = new SolidBrush(Color.FromArgb(100, 100, 125))) g.DrawString("Noch nichts. Klick oben auf den Knopf.", f, b, 22 * u, 544 * u);
        for (int i = 0; i < history.Count; i++)
        {
            RectangleF r = SwatchRect(i);
            if (i == hoverSwatch) r.Inflate(2 * u, 2 * u);
            using (GraphicsPath p = UI.Round(r, 9 * u))
            {
                using (SolidBrush b = new SolidBrush(history[i])) g.FillPath(b, p);
                if (history[i].ToArgb() == current.ToArgb()) using (Pen pen = new Pen(Color.White, 2.5f * u)) g.DrawPath(pen, p);
            }
        }
    }
}

// Vollbild über alle Monitore: zeigt ein eingefrorenes Bildschirmfoto mit Lupe.
class PickOverlay : Form
{
    readonly Bitmap shot;
    readonly Rectangle vs = SystemInformation.VirtualScreen;

    // Für die README: Lupe über einem Beispielbild.
    public static void Demo(string input, string output, int x, int y)
    {
        Bitmap src = new Bitmap(input);
        PickOverlay o = new PickOverlay(src);
        o.pos = new Point(x, y);
        using (Bitmap outBmp = new Bitmap(src.Width, src.Height))
        {
            using (Graphics g = Graphics.FromImage(outBmp)) o.Draw(g, new Rectangle(0, 0, src.Width, src.Height));
            outBmp.Save(output, ImageFormat.Png);
        }
    }
    Point pos;
    int zoomCells = 11;
    public Color Picked;

    public PickOverlay() : this(null) { }

    public PickOverlay(Bitmap demo)
    {
        if (demo != null) { vs = new Rectangle(0, 0, demo.Width, demo.Height); shot = demo; }
        else
        {
            shot = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(vs.X, vs.Y, 0, 0, vs.Size);
        }
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = vs;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Cross;
        pos = PointToClientSafe(Cursor.Position);
    }

    Point PointToClientSafe(Point screen) { return new Point(screen.X - vs.X, screen.Y - vs.Y); }

    protected override void OnMouseMove(MouseEventArgs e) { MoveTo(e.Location); }

    void MoveTo(Point p)
    {
        Rectangle old = LoupeBounds();
        pos = new Point(Math.Max(0, Math.Min(vs.Width - 1, p.X)), Math.Max(0, Math.Min(vs.Height - 1, p.Y)));
        Invalidate(old); Invalidate(LoupeBounds());
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Rectangle old = LoupeBounds();
        zoomCells = Math.Max(5, Math.Min(25, zoomCells + (e.Delta > 0 ? -2 : 2)));
        Invalidate(old); Invalidate(LoupeBounds());
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Finish();
        else DialogResult = DialogResult.Cancel;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys k)
    {
        if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        if (k == Keys.Enter || k == Keys.Space) { Finish(); return true; }
        // Pfeiltasten: pixelgenau verschieben
        int dx = k == Keys.Left ? -1 : k == Keys.Right ? 1 : 0, dy = k == Keys.Up ? -1 : k == Keys.Down ? 1 : 0;
        if (dx != 0 || dy != 0)
        {
            MoveTo(new Point(pos.X + dx, pos.Y + dy));
            Cursor.Position = new Point(pos.X + vs.X, pos.Y + vs.Y);
            return true;
        }
        return base.ProcessCmdKey(ref msg, k);
    }

    void Finish() { Picked = shot.GetPixel(pos.X, pos.Y); DialogResult = DialogResult.OK; }

    Rectangle LoupeBounds()
    {
        int size = UI.P(150), lx = pos.X + UI.P(24), ly = pos.Y + UI.P(24);
        if (lx + size > vs.Width) lx = pos.X - UI.P(24) - size;
        if (ly + size + UI.P(44) > vs.Height) ly = pos.Y - UI.P(24) - size - UI.P(44);
        return new Rectangle(lx - 4, ly - 4, size + 8, size + UI.P(48) + 8);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics, e.ClipRectangle); }

    void Draw(Graphics g, Rectangle clipRect)
    {
        g.DrawImage(shot, clipRect, clipRect, GraphicsUnit.Pixel);
        Rectangle lb = LoupeBounds();
        int size = UI.P(150);
        RectangleF loupe = new RectangleF(lb.X + 4, lb.Y + 4, size, size);
        float cell = size / (float)zoomCells;
        int half = zoomCells / 2;

        UI.Hq(g);
        using (GraphicsPath circle = new GraphicsPath())
        {
            circle.AddEllipse(loupe);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(80, 0, 0, 0))) g.FillEllipse(sh, loupe.X + 3, loupe.Y + 5, loupe.Width, loupe.Height);
            g.SetClip(circle);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.FillRectangle(Brushes.Black, loupe);
            g.DrawImage(shot, loupe, new RectangleF(pos.X - half, pos.Y - half, zoomCells, zoomCells), GraphicsUnit.Pixel);
            using (Pen grid = new Pen(Color.FromArgb(35, 255, 255, 255)))
                for (int i = 1; i < zoomCells; i++)
                {
                    g.DrawLine(grid, loupe.X + i * cell, loupe.Y, loupe.X + i * cell, loupe.Bottom);
                    g.DrawLine(grid, loupe.X, loupe.Y + i * cell, loupe.Right, loupe.Y + i * cell);
                }
            Color c = shot.GetPixel(pos.X, pos.Y);
            using (Pen center = new Pen(Fmt.Light(c) ? Color.Black : Color.White, 2))
                g.DrawRectangle(center, loupe.X + half * cell, loupe.Y + half * cell, cell, cell);
            g.ResetClip();
            UI.Hq(g);
            using (Pen ring = new Pen(Color.White, 3 * UI.S)) g.DrawEllipse(ring, loupe);

            // Beschriftung unter der Lupe
            RectangleF tag = new RectangleF(loupe.X + size / 2f - 62 * UI.S, loupe.Bottom + 8 * UI.S, 124 * UI.S, 32 * UI.S);
            using (GraphicsPath p = UI.Round(tag, 16 * UI.S)) using (SolidBrush b = new SolidBrush(Color.FromArgb(230, 20, 20, 28))) g.FillPath(b, p);
            RectangleF dot = new RectangleF(tag.X + 8 * UI.S, tag.Y + 7 * UI.S, 18 * UI.S, 18 * UI.S);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, dot);
            using (Pen p = new Pen(Color.FromArgb(120, 255, 255, 255))) g.DrawEllipse(p, dot);
            using (Font f = new Font("Consolas", 11, FontStyle.Bold))
                UI.Centered(g, Fmt.Hex(c), f, Color.White, new RectangleF(tag.X + 22 * UI.S, tag.Y, tag.Width - 22 * UI.S, tag.Height));
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) shot.Dispose(); base.Dispose(disposing); }
}
