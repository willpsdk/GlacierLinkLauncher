using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;

static class Look
{
    public static readonly Color Panel = Color.FromArgb(24, 24, 24), Plain = Color.FromArgb(52, 52, 52), Muted = Color.FromArgb(150, 150, 150), Green = Color.FromArgb(186, 214, 48), Blue = Color.FromArgb(140, 203, 240), Dark = Color.FromArgb(20, 20, 20);
    public static Font Type(float size, bool bold = false)
    {
        return new Font("Arial", size, bold ? FontStyle.Bold : FontStyle.Regular);
    }

    static StringFormat Plainly()
    {
        return new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces
        };
    }

    public static float Wide(Graphics g, string text, Font font)
    {
        using (var f = Plainly())
            return g.MeasureString(text, font, PointF.Empty, f).Width;
    }

    public static void Write(Graphics g, string text, Font font, Brush brush, float x, float y)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using (var f = Plainly())
            g.DrawString(text, font, brush, x, y, f);
    }

    public static void Lines(Graphics g, string text, Font font, Brush brush, RectangleF area, bool middle)
    {
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        var lines = new System.Collections.Generic.List<string>();
        foreach (var part in text.Replace("\r", "").Split('\n'))
        {
            string row = "";
            foreach (Match m in Regex.Matches(part, @"\\?[^\s\\]+\s*|\s+|\\"))
            {
                if (row != "" && Wide(g, (row + m.Value).TrimEnd(), font) > area.Width)
                {
                    lines.Add(row.TrimEnd());
                    row = "";
                }

                row += m.Value;
            }

            lines.Add(row.TrimEnd());
        }

        float step = (float)Math.Round(font.SizeInPoints * g.DpiY / 72f * 1.35f), high = font.GetHeight(g);
        float y = middle ? area.Top + (area.Height - step * (lines.Count - 1) - high) / 2 : area.Top;
        foreach (var row in lines)
        {
            Write(g, row, font, brush, area.Left, (float)Math.Round(y));
            y += step;
        }
    }
}

class GlacierButton : Button
{
    Color fill = Look.Plain, ink = Color.White;
    bool over, down;
    static bool byKeys;
    protected override bool ProcessDialogKey(Keys key)
    {
        var k = key & Keys.KeyCode;
        if (k == Keys.Tab || k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right)
            byKeys = true;
        return base.ProcessDialogKey(key);
    }

    string icon;
    public GlacierButton()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = Look.Type(11.5f, true);
        MouseEnter += delegate
        {
            over = true;
            Invalidate();
        };
        MouseLeave += delegate
        {
            over = down = false;
            Invalidate();
        };
        MouseDown += delegate
        {
            down = true;
            byKeys = false;
            Invalidate();
        };
        MouseUp += delegate
        {
            down = false;
            Invalidate();
        };
    }

    public void Face(string text, Color back, Color letters, string picture = null)
    {
        Text = text;
        AccessibleName = text;
        fill = back;
        ink = letters;
        icon = picture;
        Invalidate();
    }

    static int Step(int v, int by)
    {
        return Math.Max(0, Math.Min(255, v + by));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int by = !Enabled ? 0 : down ? -14 : over ? 14 : 0;
        if (Parent != null)
        {
            var kept = g.Save();
            g.TranslateTransform(-Left, -Top);
            using (var under = new PaintEventArgs(g, Bounds))
                InvokePaintBackground(Parent, under);
            g.Restore(kept);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var shape = Shape(0f))
        using (var b = new SolidBrush(Color.FromArgb(Step(fill.R, by), Step(fill.G, by), Step(fill.B, by))))
            g.FillPath(b, shape);
        if (Focused && byKeys)
            using (var ring = Shape(4f))
            using (var p = new Pen(ink, 1.5f))
                g.DrawPath(p, ring);
        if (icon != null)
        {
            using (var picture = Icons.Draw(icon, Width, Height, Height * .5f))
            using (var b = new SolidBrush(ink))
                g.FillPath(b, picture);
            return;
        }

        g.PixelOffsetMode = PixelOffsetMode.Default;
        using (var b = new SolidBrush(ink))
            Look.Write(g, Text, Font, b, Across(), Down());
    }

    string measured;
    int start;
    int Across()
    {
        string now = Text + "|" + Width + "|" + Font.Size;
        if (measured == now || Text == "")
            return start;
        using (var b = new Bitmap(Width + 80, Height + 20))
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.Black);
            Look.Write(g, Text, Font, Brushes.White, 8, 2);
            int left = b.Width, right = 0;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).G > 100)
                    {
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                    }

            start = (int)Math.Floor((Width - right - left + 15) / 2.0);
        }

        measured = now;
        return start;
    }

    int row = -1, rowOf;
    float rowSize;
    int Down()
    {
        if (row >= 0 && rowOf == Height && rowSize == Font.Size)
            return row;
        using (var b = new Bitmap(80, Height + 40))
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.Black);
            Look.Write(g, "dg", Font, Brushes.White, 8, 2);
            int top = b.Height, bottom = 0;
            for (int y = 0; y < b.Height; y++)
                for (int x = 0; x < b.Width; x++)
                    if (b.GetPixel(x, y).G > 100)
                    {
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }

            row = Math.Max(0, (int)Math.Floor((Height - top - bottom + 4) / 2.0));
        }

        rowOf = Height;
        rowSize = Font.Size;
        return row;
    }

    GraphicsPath Shape(float inset)
    {
        var path = new GraphicsPath();
        float w = Width - inset * 2, h = Height - inset * 2, d = Math.Max(2f, Height / 3f - inset * 2);
        path.AddArc(inset, inset, d, d, 180, 90);
        path.AddArc(inset + w - d, inset, d, d, 270, 90);
        path.AddArc(inset + w - d, inset + h - d, d, d, 0, 90);
        path.AddArc(inset, inset + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

class Logo : Control
{
    readonly string icon, address;
    readonly Color plain, lit;
    bool over;
    public Logo(string name, string picture, Color colour, Color bright, string link)
    {
        plain = colour;
        lit = bright;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
        Text = name;
        AccessibleName = name;
        AccessibleRole = AccessibleRole.Link;
        icon = picture;
        address = link;
        MouseEnter += delegate
        {
            over = true;
            Invalidate();
        };
        MouseLeave += delegate
        {
            over = false;
            Invalidate();
        };
        GotFocus += delegate
        {
            Invalidate();
        };
        LostFocus += delegate
        {
            Invalidate();
        };
        KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
        };
    }

    public string Address
    {
        get
        {
            return address;
        }
    }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Enter || base.IsInputKey(key);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using (var picture = Icons.Draw(icon, Width, Height, Width - 6))
        using (var b = new SolidBrush(over ? lit : plain))
        {
            using (var solid = (GraphicsPath)picture.Clone())
            {
                solid.FillMode = FillMode.Winding;
                if (icon == Icons.YouTube)
                    using (var inside = new GraphicsPathIterator(solid))
                    using (var hole = new GraphicsPath())
                    {
                        bool closed;
                        inside.NextSubpath(hole, out closed);
                        inside.NextSubpath(hole, out closed);
                        g.FillPath(Brushes.White, hole);
                    }
            }

            g.FillPath(b, picture);
        }

        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}

class Drawer : Panel
{
    public Drawer()
    {
        DoubleBuffered = true;
    }
}

class Words : Label
{
    public Words()
    {
        DoubleBuffered = true;
        UseMnemonic = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (var b = new SolidBrush(ForeColor))
            Look.Lines(e.Graphics, Text, Font, b, ClientRectangle, false);
    }
}

class Message : Label
{
    Bitmap picture;
    string drawn;
    public Message()
    {
        DoubleBuffered = true;
        BackColor = Color.Transparent;
        ForeColor = Color.White;
        UseMnemonic = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Text == "" || Width < 1 || Height < 1)
            return;
        string now = Text + "|" + Width + "|" + Height + "|" + Font.Size;
        if (drawn != now)
        {
            if (picture != null)
                picture.Dispose();
            picture = Draw();
            drawn = now;
        }

        e.Graphics.DrawImageUnscaled(picture, 0, 0);
    }

    protected override void Dispose(bool all)
    {
        if (all && picture != null)
            picture.Dispose();
        base.Dispose(all);
    }

    Bitmap Draw()
    {
        var result = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        Action<Color> write = colour =>
        {
            using (var g = Graphics.FromImage(result))
            using (var b = new SolidBrush(colour))
                Look.Lines(g, Text, Font, b, new RectangleF(16, 0, Width - 32, Height), true);
        };
        write(Color.Black);
        var area = new Rectangle(0, 0, Width, Height);
        var bits = result.LockBits(area, System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var bytes = new byte[bits.Stride * Height];
        Marshal.Copy(bits.Scan0, bytes, 0, bytes.Length);
        var shade = new float[Width * Height];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                shade[y * Width + x] = bytes[y * bits.Stride + x * 4 + 3];
        for (int pass = 0; pass < 3; pass++)
        {
            shade = Soften(shade, 1, 0);
            shade = Soften(shade, 0, 1);
        }

        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int at = y * bits.Stride + x * 4;
                bytes[at] = bytes[at + 1] = bytes[at + 2] = 0;
                bytes[at + 3] = (byte)Math.Min(205f, shade[y * Width + x] * 2.2f);
            }

        Marshal.Copy(bytes, 0, bits.Scan0, bytes.Length);
        result.UnlockBits(bits);
        write(ForeColor);
        return result;
    }

    float[] Soften(float[] from, int across, int down)
    {
        var to = new float[from.Length];
        const int reach = 3;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                float sum = 0;
                for (int i = -reach; i <= reach; i++)
                {
                    int u = x + i * across, v = y + i * down;
                    if (u >= 0 && v >= 0 && u < Width && v < Height)
                        sum += from[v * Width + u];
                }

                to[y * Width + x] = sum / (reach * 2 + 1);
            }

        return to;
    }
}

class MainWindow : Window
{
    Installation game;
    Message line;
    Label location, edition;
    GlacierButton action, options;
    Logo[] logos;
    Panel drawer;
    bool busy, opened, installed, playing, starting, versionsShown;
    volatile Process second;
    GlacierButton[] choices, versions;
    System.Collections.Generic.List<Control> below;
    Image banner;
    internal Bitmap back;
    public MainWindow() : base(944, 531)
    {
        Text = "Glacier Link Launcher";
        banner = Image.FromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream("banner.jpg"));
        line = new Message
        {
            Bounds = new Rectangle(130, 431, 560, 88),
            Font = Look.Type(11, true)
        };
        options = new GlacierButton
        {
            Bounds = new Rectangle(752, 455, 40, 40)
        };
        options.Face("Settings", Look.Plain, Color.White, Icons.Cog);
        action = new GlacierButton
        {
            Bounds = new Rectangle(800, 455, 120, 40)
        };
        logos = new[]
        {
            new Logo("Discord", Icons.Discord, Color.FromArgb(114, 137, 255), Color.FromArgb(150, 168, 255), "https://discord.com"),
            new Logo("YouTube", Icons.YouTube, Color.FromArgb(255, 0, 0), Color.FromArgb(255, 70, 70), "https://www.youtube.com/@glacierlinkproject")
        };
        Controls.Add(line);
        Controls.Add(options);
        Controls.Add(action);
        AcceptButton = action;
        var hints = new ToolTip();
        hints.SetToolTip(options, "Settings");
        for (int i = 0; i < logos.Length; i++)
        {
            var logo = logos[i];
            logo.Bounds = new Rectangle(24 + i * 54, 455, 42, 40);
            Controls.Add(logo);
            hints.SetToolTip(logo, logo.Text);
            logo.Click += delegate
            {
                try
                {
                    using (Process.Start(new ProcessStartInfo(logo.Address) { UseShellExecute = true }))
                    {
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    line.Text = "Your browser could not be opened.";
                }
            };
        }

        var found = Installation.Locate();
        if (found != null)
            game = new Installation(found);
        action.Click += async (s, e) => await Run(false);
        options.Click += (s, e) => Settings();
        BuildDrawer();
        FormClosing += (s, e) =>
        {
            if (busy && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                line.Text = "Keep this open while you play.";
                WindowState = FormWindowState.Minimized;
            }
        };
        UpdateUI();
        Shown += delegate
        {
            if (game != null && Process.GetProcessesByName("HITMAN3").Length == 0)
                try
                {
                    game.Recover();
                }
                catch (Exception ex)
                {
                    line.Text = ex.Message;
                }
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var size = ClientSize;
        if (size.Width < 1 || size.Height < 1)
            return;
        if (back == null || back.Size != size)
        {
            if (back != null)
                back.Dispose();
            back = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(back))
            {
                g.Clear(Look.Panel);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var edge = new System.Drawing.Imaging.ImageAttributes())
                {
                    edge.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(banner, new Rectangle(0, 0, size.Width, size.Height), 0, 0, banner.Width, banner.Height, GraphicsUnit.Pixel, edge);
                }
            }
        }

        e.Graphics.DrawImage(back, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
    }

    void UpdateUI()
    {
        ShowVersion();
        location.Text = game == null ? "Not found" : Written(game.root);
        edition.Text = game == null ? "Not found" : "HITMAN 3";
        if (game != null && !Edition.Looked(game.root))
        {
            string root = game.root;
            line.Text = "Checking your game…";
            action.Face("Install", Look.Plain, Color.White);
            action.Enabled = false;
            Task.Run(() =>
            {
                try
                {
                    Edition.Look(root);
                    return "";
                }
                catch (Exception e)
                {
                    return e.Message;
                }
            }).ContinueWith(t =>
            {
                if (IsDisposed)
                    return;
                action.Enabled = !opened && !busy;
                if (t.Result != "")
                    line.Text = t.Result;
                else if (game != null && game.root == root)
                    UpdateUI();
            }, TaskScheduler.FromCurrentSynchronizationContext());
            return;
        }

        installed = game != null && game.Installed() && Outfits.Ready(game.runtime, game.server) && File.Exists(Path.Combine(Installation.AppDir, "game.txt")) && String.Equals(File.ReadAllText(Path.Combine(Installation.AppDir, "game.txt")), game.root, StringComparison.OrdinalIgnoreCase);
        action.Face(installed ? "Play" : "Install", Look.Green, Look.Dark, installed ? Icons.Play : null);
        line.Text = game == null ? "HITMAN was not found. Choose its folder in Settings." : "";
        if (game != null)
        {
            try
            {
                Installation.CheckGame(game.root);
                bool epic = Edition.Epic(game.root) != null;
                edition.Text = "HITMAN 3.300.1, " + (epic ? "Epic Games" : "Steam");
                if (epic)
                    line.Text = "Playing together with the Epic Games version is new and not tested yet.";
            }
            catch (IOException err)
            {
                line.Text = err.Message;
                edition.Text = "This version is not supported";
            }
        }
    }

    static string Written(string path)
    {
        try
        {
            var at = new DirectoryInfo(path);
            var parts = new System.Collections.Generic.List<string>();
            for (; at.Parent != null; at = at.Parent)
            {
                var real = at.Parent.GetDirectories(at.Name);
                parts.Insert(0, real.Length == 1 ? real[0].Name : at.Name);
            }

            return Path.Combine(at.Name.ToUpperInvariant(), Path.Combine(parts.ToArray()));
        }
        catch (IOException)
        {
            return path;
        }
        catch (UnauthorizedAccessException)
        {
            return path;
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    void SelectFolder()
    {
        using (var open = new FolderBrowserDialog
        {
            Description = "Choose the HITMAN folder that contains Retail and Runtime",
            ShowNewFolderButton = false
        }

        )
        {
            if (open.ShowDialog(this) != DialogResult.OK)
                return;
            string root = open.SelectedPath;
            if (File.Exists(Path.Combine(root, "HITMAN3.exe")))
                root = Path.GetDirectoryName(root);
            if (!File.Exists(Path.Combine(root, @"Retail\HITMAN3.exe")))
            {
                MessageBox.Show(this, "HITMAN is not in that folder.");
                return;
            }

            game = new Installation(root);
            UpdateUI();
        }
    }

    void BuildDrawer()
    {
        drawer = new Drawer
        {
            BackColor = Look.Panel,
            Bounds = new Rectangle(594, 0, 350, 531),
            Visible = false
        };
        Controls.Add(drawer);
        drawer.BringToFront();
        Action<string, int> title = (text, top) => drawer.Controls.Add(new Words { Text = text, Bounds = new Rectangle(26, top, 298, 20), ForeColor = Look.Muted, Font = Look.Type(9) });
        drawer.Controls.Add(new Words { Text = "Settings", Bounds = new Rectangle(25, 24, 298, 38), Font = Look.Type(18, true) });
        title("Game", 80);
        drawer.Controls.Add(edition = new Words { Bounds = new Rectangle(26, 100, 298, 24), AutoEllipsis = true, Font = Look.Type(10.5f) });
        versions = new[]
        {
            Choice.Full,
            Choice.Starter
        }.Select((app, i) =>
        {
            var btn = new GlacierButton
            {
                Text = Choice.Name(app),
                Tag = app,
                Bounds = new Rectangle(26 + i * 152, 134, 146, 36),
                Font = Look.Type(10, true)
            };
            btn.Click += delegate
            {
                PickVersion(app);
            };
            drawer.Controls.Add(btn);
            return btn;
        }).ToArray();
        int above = drawer.Controls.Count;
        title("Folder", 134);
        drawer.Controls.Add(location = new Words { Bounds = new Rectangle(26, 154, 298, 46), AutoEllipsis = true, UseMnemonic = false, Font = Look.Type(10) });
        int y = 214;
        Func<string, EventHandler, GlacierButton> add = (caption, handler) =>
        {
            var btn = new GlacierButton
            {
                Text = caption,
                Bounds = new Rectangle(26, y, 298, 46),
                Font = Look.Type(10.5f, true)
            };
            y += 56;
            btn.Click += (s, e) =>
            {
                Settings();
                handler(s, e);
            };
            drawer.Controls.Add(btn);
            return btn;
        };
        choices = new[]
        {
            add("Change folder", delegate
            {
                SelectFolder();
            }),
            add("Verify and repair", async (s, e) => await Run(true))
        };
        add("Launch second instance", async (s, e) => await LaunchSecond());
        add("Back", delegate
        {
        });
        below = drawer.Controls.Cast<Control>().Skip(above).ToList();
        title("Launcher " + Updater.Current, 490);
        KeyPreview = true;
        KeyDown += (s, e) =>
        {
            if (opened && e.KeyCode == System.Windows.Forms.Keys.Escape)
            {
                Settings();
                e.Handled = true;
            }
        };
    }

    void PickVersion(string app)
    {
        try
        {
            Choice.Pick(app);
        }
        catch (IOException)
        {
            line.Text = "The version could not be saved.";
        }
        catch (UnauthorizedAccessException)
        {
            line.Text = "The version could not be saved.";
        }

        ShowVersion();
    }

    void ShowVersion()
    {
        bool steam = game == null || Edition.Epic(game.root) == null;
        string app = Choice.App(game == null ? null : game.root);
        foreach (var b in versions)
        {
            bool on = (string)b.Tag == app;
            b.Visible = steam;
            b.Face(b.Text, on ? Look.Green : Look.Plain, on ? Look.Dark : Color.White);
        }

        if (steam == versionsShown)
            return;
        versionsShown = steam;
        foreach (var c in below)
            c.Top += (steam ? 1 : -1) * versions[0].Height * 4 / 3;
    }

    void Settings()
    {
        opened = !opened;
        AcceptButton = opened ? null : action;
        Allow();
        action.Visible = options.Visible = !opened;
        drawer.Visible = opened;
        if (opened)
            drawer.Controls.OfType<GlacierButton>().Except(versions).First(b => b.Enabled).Focus();
        else
            action.Focus();
    }

    void Allow()
    {
        action.Enabled = !opened && !busy;
        options.Enabled = !opened && (!busy || playing);
        foreach (var b in choices.Concat(versions))
            b.Enabled = !busy;
    }

    bool SecondOpen()
    {
        var p = second;
        if (p == null)
            return false;
        try
        {
            if (!p.HasExited)
                return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return true;
        }

        second = null;
        return false;
    }

    async Task LaunchSecond()
    {
        if (starting || SecondOpen())
        {
            line.Text = "The second game is already open.";
            return;
        }

        if (!playing)
        {
            line.Text = "Press Play first. When the game is open, launch the second one here.";
            return;
        }

        if (Edition.Epic(game.root) != null)
        {
            line.Text = "A second game only works with the Steam version.";
            return;
        }

        starting = true;
        line.Text = "Starting the second game…";
        try
        {
            await Task.Run(() => StartSecond());
            line.Text = "";
            WindowState = FormWindowState.Minimized;
        }
        catch (Exception ex)
        {
            line.Text = ex is UnauthorizedAccessException ? "Windows denied access. Check write permissions for the game folder." : ex.Message;
        }
        finally
        {
            starting = false;
        }
    }

    void StartSecond()
    {
        game.SecondServer();
        string token = Guid.NewGuid().ToString("N");
        using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\GlacierLink_Start_" + token))
        {
            var start = new ProcessStartInfo(Path.Combine(game.retail, "HITMAN3.exe"))
            {
                UseShellExecute = false,
                WorkingDirectory = game.retail
            };
            start.EnvironmentVariables["GLACIERLINK_LAUNCH"] = token;
            Choice.Apply(start, Choice.App(game.root));
            start.EnvironmentVariables["GLACIERLINK_SECOND"] = "1";
            start.EnvironmentVariables["GLACIERLINK_INSTANCE"] = "1";
            start.EnvironmentVariables["GLACIERLINK_DOMAIN"] = Installation.SecondAddress;
            for (int attempt = 1;; attempt++)
            {
                if (!playing)
                    throw new IOException("The first game was closed. Press Play, then launch the second one.");
                var child = attempt == 1 ? Process.Start(start) : StartWithLoader(start);
                second = child;
                var since = Stopwatch.StartNew();
                bool looked = false, again = false;
                while (!Ended(child))
                {
                    if (ready.WaitOne(0))
                        return;
                    if (!looked && since.Elapsed.TotalSeconds >= 5)
                    {
                        looked = true;
                        if (attempt == 1 && LoaderSkipped(child))
                        {
                            child.Kill();
                            child.WaitForExit(15000);
                            again = true;
                            Thread.Sleep(3000);
                            break;
                        }
                    }

                    if (since.Elapsed.TotalSeconds > 90)
                        throw new IOException("Glacier Link did not load in the second game. Close it and try again.");
                }

                second = null;
                if (!again)
                    throw new IOException("The second game closed while it was starting. Try again.");
            }
        }
    }

    void Status(string text)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(Status), text);
            return;
        }

        line.Text = text;
    }

    const string Registration = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlacierLink";
    static void Uninstall()
    {
        Installation.RequireClosed();
        string dir = Installation.AppDir;
        string exe = Path.Combine(dir, "Glacier Link Launcher.exe");
        if (!String.Equals(Application.ExecutablePath, exe, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Use Windows Installed apps to uninstall.");
        if (MessageBox.Show("Remove Glacier Link Launcher and its package? Your server data, settings and other mods will be preserved.", "Glacier Link", MessageBoxButtons.YesNo) != DialogResult.Yes)
            return;
        var root = Installation.Locate();
        if (root != null)
            new Installation(root).Recover();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        foreach (var location in new[]
        {
            Environment.SpecialFolder.Programs,
            Environment.SpecialFolder.DesktopDirectory
        }

        )
        {
            string link = Path.Combine(Environment.GetFolderPath(location), "Glacier Link Launcher.lnk");
            if (File.Exists(link) && String.Equals((string)shell.CreateShortcut(link).TargetPath, exe, StringComparison.OrdinalIgnoreCase))
                File.Delete(link);
        }

        if (Directory.Exists(Installation.Content))
        {
            using (var zip = new System.IO.Compression.ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("Bundle.zip")))
            {
                foreach (var entry in zip.Entries)
                {
                    var path = Path.GetFullPath(Path.Combine(Installation.Content, entry.FullName));
                    if (path.StartsWith(Installation.Content + "\\", StringComparison.OrdinalIgnoreCase))
                        File.Delete(path);
                }
            }

            foreach (var n in Installation.Chunks)
                File.Delete(Path.Combine(Installation.Content, "prepared", n));
        }

        foreach (var old in Directory.GetDirectories(dir, "sdk-*"))
            if (File.Exists(Path.Combine(old, "files.txt")))
                try
                {
                    Directory.Delete(old, true);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }

        File.Delete(Path.Combine(dir, "game.txt"));
        File.Move(exe, Path.Combine(Path.GetTempPath(), "GlacierLink-" + Guid.NewGuid().ToString("N") + ".old"));
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Registration, false);
    }

    static void InstallShortcut()
    {
        string exe = Path.Combine(Installation.AppDir, "Glacier Link Launcher.exe");
        if (!string.Equals(exe, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
        {
            string tmp = exe + ".new";
            File.Copy(Application.ExecutablePath, tmp, true);
            if (File.Exists(exe))
                File.Replace(tmp, exe, null);
            else
                File.Move(tmp, exe);
        }

        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Registration))
        {
            key.SetValue("DisplayName", "Glacier Link Launcher");
            key.SetValue("DisplayIcon", exe);
            key.SetValue("InstallLocation", Installation.AppDir);
            key.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
            key.SetValue("NoModify", 1);
            key.SetValue("NoRepair", 1);
        }

        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic sh = shell;
        foreach (var location in new[]
        {
            Environment.SpecialFolder.Programs,
            Environment.SpecialFolder.DesktopDirectory
        }

        )
        {
            string link = Path.Combine(Environment.GetFolderPath(location), "Glacier Link Launcher.lnk");
            dynamic shortcut = sh.CreateShortcut(link);
            shortcut.TargetPath = exe;
            shortcut.WorkingDirectory = Installation.AppDir;
            shortcut.IconLocation = exe + ",0";
            shortcut.Save();
        }
    }

    async Task Run(bool repair)
    {
        if (busy)
            return;
        if (game == null)
        {
            SelectFolder();
            return;
        }

        bool install = repair || !installed;
        busy = true;
        Allow();
        string error = null;
        try
        {
            if (install)
            {
                action.Face("Installing…", Look.Plain, Color.White);
                await Task.Run(() => game.Prepare(Status));
                InstallShortcut();
            }
            else
            {
                if (!PreparePlayer(Credentials.FileName) && !Credentials.Ready())
                    using (var box = new Credentials())
                        if (box.ShowDialog(this) != DialogResult.OK)
                            return;
                action.Face("Starting…", Look.Plain, Color.White);
                line.Text = "";
                await Task.Run(() => Play());
            }
        }
        catch (Exception ex)
        {
            error = ex is UnauthorizedAccessException ? "Windows denied access. Check write permissions for the game folder." : ex.Message;
        }
        finally
        {
            busy = playing = false;
            Allow();
            UpdateUI();
            if (error != null)
                line.Text = error;
            WindowState = FormWindowState.Normal;
        }
    }

    internal static bool PreparePlayer(string file)
    {
        var values = Credentials.Built();
        if (values == null)
            return false;
        if (!Credentials.Valid(values))
            throw new IOException("Online play could not be prepared. Download the launcher again.");
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp = file + "." + Guid.NewGuid().ToString("N");
        File.WriteAllBytes(tmp, Credentials.Protect(values));
        if (!Credentials.Check(File.ReadAllBytes(tmp)))
            throw new IOException("Online play could not be prepared.");
        if (File.Exists(file))
            File.Replace(tmp, file, null);
        else
            File.Move(tmp, file);
        return true;
    }

    void Play()
    {
        Installation.CheckGame(game.root);
        var epic = Edition.Epic(game.root);
        if (epic == null && Process.GetProcessesByName("steam").Length == 0)
            throw new IOException("Start Steam and sign in, then press Play.");
        string app = Choice.App(game.root);
        if (epic == null && !Choice.Known(game.root, app))
            throw new IOException("The free starter pack is not in your Steam library. Install HITMAN WOA Free Demo there, or choose Full version in Settings.");
        game.ActivateAll();
        string note = Path.Combine(Installation.AppDir, "launch.txt");
        try
        {
            string token = Guid.NewGuid().ToString("N");
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\GlacierLink_Start_" + token))
            {
                var start = new ProcessStartInfo(Path.Combine(game.retail, "HITMAN3.exe"))
                {
                    UseShellExecute = false,
                    WorkingDirectory = game.retail
                };
                if (epic == null)
                {
                    start.EnvironmentVariables["GLACIERLINK_LAUNCH"] = token;
                    Choice.Apply(start, app);
                }
                else
                    File.WriteAllText(note, token, System.Text.Encoding.ASCII);
                for (int attempt = 1;; attempt++)
                    using (var child = epic != null ? StartThroughEpic(epic) : attempt == 1 ? Process.Start(start) : StartWithLoader(start))
                    {
                        bool seen = false, reported = false, checkedLoader = false, again = false;
                        var since = Stopwatch.StartNew();
                        Report.Reset();
                        int ticks = 0;
                        while (!Ended(child))
                        {
                            if (!seen && !checkedLoader && since.Elapsed.TotalSeconds >= 5)
                            {
                                checkedLoader = true;
                                if (attempt == 1 && LoaderSkipped(child))
                                {
                                    Status("The mod loader did not start. Restarting HITMAN…");
                                    child.Kill();
                                    child.WaitForExit(15000);
                                    again = true;
                                    Thread.Sleep(3000);
                                    break;
                                }
                            }

                            if (!seen && ticks++ % 8 == 0)
                                Report.Sample(child, since.Elapsed.TotalSeconds);
                            if (!seen && ready.WaitOne(0))
                            {
                                seen = playing = true;
                                BeginInvoke(new Action(() =>
                                {
                                    Allow();
                                    action.Face("Running", Look.Blue, Look.Dark);
                                    line.Text = "";
                                    WindowState = FormWindowState.Minimized;
                                }));
                            }

                            if (!seen && !reported && since.Elapsed.TotalSeconds > 60)
                            {
                                reported = true;
                                SaveReport(child, since);
                                Status(Sdk.Refuse(game.SdkFolder) ? "The new mod loader did not work. Close HITMAN and press Play again." : "Glacier Link did not load. Close HITMAN and send GlacierLink-report.txt from your desktop.");
                            }
                        }

                        if (again)
                            continue;
                        if (!seen)
                        {
                            for (int i = 0; i < 40 && Process.GetProcessesByName("HITMAN3").Length == 0; i++)
                                Thread.Sleep(250);
                            if (Process.GetProcessesByName("HITMAN3").Length != 0)
                            {
                                if (epic != null && attempt < 3)
                                {
                                    next = true;
                                    continue;
                                }

                                Thread.Sleep(5000);
                            }

                            SaveReport(child, since);
                            if (!reported && Sdk.Refuse(game.SdkFolder))
                                throw new IOException("The new mod loader did not work. Press Play again.");
                            throw new IOException("HITMAN closed without loading Glacier Link. Send GlacierLink-report.txt from your desktop.");
                        }

                        for (int i = 0; i < 40 && epic == null; i++)
                        {
                            if (!starting && !SecondOpen() && Process.GetProcessesByName("HITMAN3").Length != 0)
                                throw new IOException("Steam reopened HITMAN without Glacier Link. Close HITMAN, restart Steam, then press Play.");
                            if (since.Elapsed.TotalSeconds >= 30)
                                break;
                            Thread.Sleep(250);
                        }

                        if (since.Elapsed.TotalSeconds < 30)
                            throw new IOException("HITMAN closed during startup. Check that " + (epic == null ? "Steam" : "Epic Games") + " is signed in, then press Play.");
                        break;
                    }
            }
        }
        finally
        {
            next = false;
            try
            {
                File.Delete(note);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            playing = false;
            BeginInvoke(new Action(Allow));
            while (starting || SecondOpen())
            {
                Status("The second game is still open.");
                Thread.Sleep(500);
            }

            BeginInvoke(new Action(() =>
            {
                action.Face("Closing…", Look.Plain, Color.White);
                line.Text = "Putting the original files back…";
            }));
            while (Process.GetProcessesByName("HITMAN3").Length != 0)
                Thread.Sleep(500);
            game.Recover();
        }
    }

    bool next;
    Process StartThroughEpic(Edition.Store epic)
    {
        if (!next)
        {
            Status("Epic Games is starting HITMAN…");
            try
            {
                using (Process.Start(new ProcessStartInfo(epic.Address) { UseShellExecute = true }))
                {
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                throw new IOException("Open the Epic Games Launcher and sign in, then press Play.");
            }
        }

        next = false;
        var since = Stopwatch.StartNew();
        bool told = false;
        while (since.Elapsed.TotalMinutes < 5)
        {
            var all = Process.GetProcessesByName("HITMAN3");
            if (all.Length != 0)
            {
                for (int i = 1; i < all.Length; i++)
                    all[i].Dispose();
                return all[0];
            }

            if (!told && since.Elapsed.TotalSeconds > 12)
            {
                told = true;
                Status("If the HITMAN launcher opens, press Play there.");
            }

            Thread.Sleep(250);
        }

        throw new IOException("HITMAN did not start. Open the Epic Games Launcher, sign in, then press Play here again.");
    }

    static bool Ended(Process p)
    {
        try
        {
            return p.WaitForExit(250);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Thread.Sleep(250);
            int id = p.Id;
            bool there = false;
            foreach (var x in Process.GetProcessesByName("HITMAN3"))
            {
                there |= x.Id == id;
                x.Dispose();
            }

            return !there;
        }
    }

    Process StartWithLoader(ProcessStartInfo start)
    {
        var names = new[]
        {
            "GLACIERLINK_LAUNCH",
            "SteamAppId",
            "SteamGameId",
            "GLACIERLINK_SECOND",
            "GLACIERLINK_INSTANCE",
            "GLACIERLINK_DOMAIN"
        };
        foreach (var n in names)
            Environment.SetEnvironmentVariable(n, start.EnvironmentVariables[n]);
        try
        {
            return global::Start.WithLibrary(start.FileName, "", start.WorkingDirectory, Path.Combine(game.retail, "ZHMModSDK.dll"));
        }
        finally
        {
            foreach (var n in names)
                Environment.SetEnvironmentVariable(n, null);
        }
    }

    bool LoaderSkipped(Process child)
    {
        try
        {
            child.Refresh();
            var loaded = child.Modules.Cast<ProcessModule>().Where(m => m.ModuleName.Equals("dinput8.dll", StringComparison.OrdinalIgnoreCase)).ToList();
            string ours = Path.Combine(game.retail, "dinput8.dll");
            return loaded.Count > 0 && !loaded.Any(m => m.FileName.Equals(ours, StringComparison.OrdinalIgnoreCase));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    void SaveReport(Process child, Stopwatch since)
    {
        try
        {
            Report.Save(game, child, since.Elapsed.TotalSeconds);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [STAThread]
    static int Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        if (args.Length > 0 && args[0] == "--check")
            return Tests.Run();
        Updater.Started(args);
        bool first;
        using (var mutex = new Mutex(true, @"Local\GlacierLink_Launcher", out first))
        {
            if (!first)
            {
                MessageBox.Show("Glacier Link Launcher is already open.");
                return 0;
            }

            if (args.Length == 1 && args[0] == "--uninstall")
            {
                try
                {
                    Uninstall();
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                    return 1;
                }
            }

            if (args.Length == 1 && args[0] == "--install")
            {
                try
                {
                    var target = new Installation(Installation.Locate());
                    target.Prepare(delegate (string stage)
                    {
                    });
                    InstallShortcut();
                    return 0;
                }
                catch (Exception ex)
                {
                    try
                    {
                        Report.WriteDiagnostic(Path.Combine(Path.GetTempPath(), "GlacierLink-install-error.txt"), ex.GetType().Name);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }

                    return 1;
                }
            }

            Updater.Clean(Application.ExecutablePath);
            var window = new MainWindow();
            window.Shown += async delegate
            {
                var keep = Sdk.Keep();
                if (Updater.Finished && window.game != null && File.Exists(Path.Combine(Installation.AppDir, "game.txt")))
                    await window.Run(true);
                await Updater.Offer(window, () => window.busy);
            };
            Application.Run(window);
        }

        return 0;
    }
}
