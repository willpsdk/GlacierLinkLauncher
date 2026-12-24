using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class Updater
{
    public static readonly string Repository = "willpsdk/GlacierLink";
    public const string Current = "2.15";
    public const string Asset = "Glacier-Link-Launcher.exe";
    const string Agent = "GlacierLink-Launcher";
    const long LargestDownload = 1L << 30;
    public class Release
    {
        public Version Number;
        public string Url, Sha256;
        public long Size;
    }

    public class Cancelled : Exception
    {
    }

    public static bool Finished;
    public static Version ParseVersion(string tag)
    {
        var m = Regex.Match(tag ?? "", @"\A[vV]?([0-9]{1,6})(?:\.([0-9]{1,6}))?(?:\.([0-9]{1,6}))?(?:\.([0-9]{1,6}))?\z");
        if (!m.Success)
            return null;
        var n = new int[4];
        for (int i = 0; i < 4; i++)
            if (m.Groups[i + 1].Success)
                n[i] = int.Parse(m.Groups[i + 1].Value);
        return new Version(n[0], n[1], n[2], n[3]);
    }

    public static string Show(Version v)
    {
        return v.ToString(v.Revision > 0 ? 4 : v.Build > 0 ? 3 : 2);
    }

    public static bool ValidRepository(string repository)
    {
        return Regex.IsMatch(repository ?? "", @"\A[A-Za-z0-9-]+/[A-Za-z0-9._-]+\z");
    }

    public static bool TrustedUrl(string url, string repository, string asset = Asset)
    {
        Uri u;
        if (!ValidRepository(repository) || !Uri.TryCreate(url, UriKind.Absolute, out u))
            return false;
        if (u.Scheme != "https" || u.Host != "github.com" || !u.IsDefaultPort || u.UserInfo != "" || u.Query != "" || u.Fragment != "")
            return false;
        return Regex.IsMatch(u.AbsolutePath, @"\A/" + Regex.Escape(repository) + @"/releases/download/[A-Za-z0-9._-]+/" + Regex.Escape(asset) + @"\z", RegexOptions.IgnoreCase);
    }

    public static string ParseDigest(string digest)
    {
        var m = Regex.Match(digest ?? "", @"\Asha256:([0-9a-fA-F]{64})\z");
        return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
    }

    static object Field(object from, string name)
    {
        var d = from as IDictionary<string, object>;
        object value;
        return d != null && d.TryGetValue(name, out value) ? value : null;
    }

    public static Release Parse(string json, string repository, string current, string asset = Asset)
    {
        object data;
        try
        {
            data = new JavaScriptSerializer().DeserializeObject(json);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        if (true.Equals(Field(data, "draft")) || true.Equals(Field(data, "prerelease")))
            return null;
        var number = ParseVersion(Field(data, "tag_name") as string);
        if (number == null || number <= ParseVersion(current))
            return null;
        var assets = Field(data, "assets") as IEnumerable;
        if (assets == null)
            return null;
        foreach (var a in assets)
        {
            if (Field(a, "name") as string != asset)
                continue;
            object raw = Field(a, "size");
            long size = raw is int ? (int)raw : raw is long ? (long)raw : 0;
            string url = Field(a, "browser_download_url") as string, sha = ParseDigest(Field(a, "digest") as string);
            if (size <= 0 || size > LargestDownload || sha == null || !TrustedUrl(url, repository, asset))
                return null;
            return new Release
            {
                Number = number,
                Url = url,
                Sha256 = sha,
                Size = size
            };
        }

        return null;
    }

    static bool FileHost(Uri u)
    {
        return u.Scheme == "https" && u.IsDefaultPort && (u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));
    }

    static bool ApiHost(Uri u)
    {
        return u.Scheme == "https" && u.IsDefaultPort && u.Host == "api.github.com";
    }

    static HttpWebResponse Open(string url, Func<Uri, bool> allowed, int timeout)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var at = new Uri(url);
        for (int step = 0; step < 6; step++)
        {
            if (!allowed(at))
                throw new IOException("The download address is not GitHub's.");
            var ask = (HttpWebRequest)WebRequest.Create(at);
            ask.UserAgent = Agent;
            ask.AllowAutoRedirect = false;
            ask.Timeout = timeout;
            ask.ReadWriteTimeout = timeout;
            var answer = (HttpWebResponse)ask.GetResponse();
            int code = (int)answer.StatusCode;
            if (code == 200)
                return answer;
            string next = answer.Headers["Location"];
            answer.Close();
            if (code < 301 || code > 308 || String.IsNullOrEmpty(next))
                throw new IOException("GitHub answered " + code + ".");
            at = new Uri(at, next);
        }

        throw new IOException("Too many redirects.");
    }

    static Release Latest()
    {
        return Latest(Repository, Asset, Current);
    }

    public static Release Latest(string repository, string asset, string current)
    {
        using (var answer = Open("https://api.github.com/repos/" + repository + "/releases/latest", ApiHost, 8000))
        using (var reader = new StreamReader(answer.GetResponseStream(), Encoding.UTF8))
        {
            var text = new StringBuilder();
            var part = new char[8192];
            for (int n; (n = reader.Read(part, 0, part.Length)) > 0;)
            {
                text.Append(part, 0, n);
                if (text.Length > 2000000)
                    return null;
            }

            return Parse(text.ToString(), repository, current, asset);
        }
    }

    public static void Download(Release r, string file, Action<int> progress, Func<bool> cancelled)
    {
        Download(r, file, progress, cancelled, FileHost);
    }

    internal static void Download(Release r, string file, Action<int> progress, Func<bool> cancelled, Func<Uri, bool> allowed)
    {
        using (var answer = Open(r.Url, allowed, 30000))
        {
            if (answer.ContentLength >= 0 && answer.ContentLength != r.Size)
                throw new IOException("The download has the wrong size.");
            using (var from = answer.GetResponseStream())
            using (var to = File.Create(file))
            {
                var part = new byte[131072];
                long done = 0;
                int shown = -1;
                for (int n; (n = from.Read(part, 0, part.Length)) > 0;)
                {
                    if (cancelled())
                        throw new Cancelled();
                    done += n;
                    if (done > r.Size)
                        throw new IOException("The download has the wrong size.");
                    to.Write(part, 0, n);
                    int percent = (int)(done * 100 / r.Size);
                    if (percent != shown)
                        progress(shown = percent);
                }
            }
        }

        Verify(file, r);
    }

    public static void Verify(string file, Release r)
    {
        if (new FileInfo(file).Length != r.Size)
            throw new IOException("The download is incomplete.");
        if (String.IsNullOrEmpty(r.Sha256) || Installation.Hash(file) != r.Sha256)
            throw new IOException("The download does not match GitHub's checksum.");
    }

    public static void Replace(string exe, string incoming, Func<bool> start)
    {
        string old = exe + ".old";
        File.Delete(old);
        File.Move(exe, old);
        try
        {
            File.Move(incoming, exe);
            if (!start())
                throw new IOException("The new launcher did not start.");
        }
        catch
        {
            if (File.Exists(exe))
                Retry(() => File.Move(exe, incoming));
            Retry(() => File.Move(old, exe));
            throw;
        }
    }

    static void Retry(Action work)
    {
        for (int i = 0;; i++)
            try
            {
                work();
                return;
            }
            catch (IOException)
            {
                if (i == 20)
                    throw;
                Thread.Sleep(150);
            }
            catch (UnauthorizedAccessException)
            {
                if (i == 20)
                    throw;
                Thread.Sleep(150);
            }
    }

    static string Signal(int id)
    {
        return @"Local\GlacierLink_Updated_" + id;
    }

    public static bool StartNew(string exe)
    {
        int id;
        using (var self = Process.GetCurrentProcess())
            id = self.Id;
        using (var up = new EventWaitHandle(false, EventResetMode.ManualReset, Signal(id)))
        using (var child = Process.Start(new ProcessStartInfo(exe, "--updated " + id) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }))
        {
            for (int i = 0; i < 240; i++)
            {
                if (up.WaitOne(250))
                    return true;
                if (child.HasExited)
                    return false;
            }

            child.Kill();
            child.WaitForExit(10000);
            return false;
        }
    }

    public static void Started(string[] args)
    {
        int id;
        if (args.Length != 2 || args[0] != "--updated" || !int.TryParse(args[1], out id))
            return;
        try
        {
            using (var old = Process.GetProcessById(id))
            {
                EventWaitHandle up;
                if (EventWaitHandle.TryOpenExisting(Signal(id), out up))
                    using (up)
                    {
                        Finished = true;
                        up.Set();
                    }

                if (Finished)
                    old.WaitForExit(30000);
            }
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    public static void Clean(string exe)
    {
        foreach (var end in new[]
        {
            ".old",
            ".update"
        }

        )
            try
            {
                File.Delete(exe + end);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
    }

    public static bool GameRunning()
    {
        var list = Process.GetProcessesByName("HITMAN3");
        foreach (var p in list)
            p.Dispose();
        return list.Length != 0;
    }

    public static async Task Offer(Form owner, Func<bool> busy)
    {
        if (!ValidRepository(Repository))
            return;
        Release found = null;
        try
        {
            found = await Task.Run(() => Latest());
        }
        catch (Exception)
        {
        }

        if (found == null)
            return;
        while (!owner.IsDisposed && (busy() || !owner.CanFocus || owner.WindowState == FormWindowState.Minimized || GameRunning()))
            await Task.Delay(1500);
        if (owner.IsDisposed)
            return;
        using (var box = new UpdateBox(found))
            if (box.ShowDialog(owner) == DialogResult.OK)
                owner.Close();
    }
}

class UpdateBox : Window
{
    class Bar : Control
    {
        public int Percent;
        public Bar()
        {
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var b = new SolidBrush(Look.Plain))
                e.Graphics.FillRectangle(b, ClientRectangle);
            var done = new Rectangle(0, 0, Width * Percent / 100, Height);
            if (done.Width > 0)
                using (var b = new SolidBrush(Look.Green))
                    e.Graphics.FillRectangle(b, done);
        }
    }

    readonly Updater.Release release;
    readonly Label title, text;
    readonly Bar bar = new Bar
    {
        Bounds = new Rectangle(32, 150, 456, 6),
        Visible = false
    };
    readonly GlacierButton yes, no;
    bool working, finishing;
    volatile bool stop;
    public UpdateBox(Updater.Release found) : base(520, 264)
    {
        release = found;
        Text = "Glacier Link Launcher";
        BackColor = Look.Panel;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        title = LabelAt("Update available", 30, 24, 464, 44, 18, Color.White, true);
        text = LabelAt("Version " + Updater.Show(found.Number) + " is out, you have " + Updater.Current + ".\nBoth players need the same version.", 31, 80, 458, 62, 11, Look.Muted);
        no = new GlacierButton
        {
            Text = "Not now",
            Bounds = new Rectangle(162, 184, 132, 52)
        };
        yes = new GlacierButton
        {
            Bounds = new Rectangle(306, 184, 182, 52)
        };
        yes.Face("Update", Look.Green, Look.Dark);
        Controls.Add(bar);
        Controls.Add(yes);
        Controls.Add(no);
        AcceptButton = yes;
        CancelButton = no;
        yes.Click += async (s, e) => await Work();
        FormClosing += (s, e) =>
        {
            if (!working || e.CloseReason == CloseReason.WindowsShutDown)
                return;
            e.Cancel = true;
            if (!finishing)
            {
                stop = true;
                no.Enabled = false;
                text.Text = "Cancelling…";
            }
        };
    }

    async Task Work()
    {
        string exe = Application.ExecutablePath, file = exe + ".update", error = null;
        working = true;
        stop = finishing = false;
        yes.Visible = false;
        no.Text = "Cancel";
        title.Text = "Updating";
        bar.Percent = 0;
        bar.Visible = true;
        try
        {
            if (Updater.GameRunning())
                throw new IOException("Close HITMAN, then try again.");
            text.Text = "Downloading…";
            Action<int> show = p =>
            {
                if (!stop)
                {
                    bar.Percent = p;
                    bar.Invalidate();
                    text.Text = "Downloading… " + p + "%";
                }
            };
            await Task.Run(() => Updater.Download(release, file, p => BeginInvoke(show, p), () => stop));
            if (stop)
                throw new Updater.Cancelled();
            if (Updater.GameRunning())
                throw new IOException("Close HITMAN, then try again.");
            finishing = true;
            no.Enabled = false;
            text.Text = "Restarting the launcher…";
            await Task.Run(() => Updater.Replace(exe, file, () => Updater.StartNew(exe)));
            working = false;
            DialogResult = DialogResult.OK;
            return;
        }
        catch (Updater.Cancelled)
        {
        }
        catch (UnauthorizedAccessException)
        {
            error = "Windows denied access to the launcher's folder.";
        }
        catch (WebException)
        {
            error = "The download failed. Check your internet connection.";
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        working = false;
        try
        {
            File.Delete(file);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        if (error == null)
        {
            Close();
            return;
        }

        title.Text = "Update failed";
        text.Text = error + "\nYou still have version " + Updater.Current + ".";
        bar.Visible = false;
        yes.Text = "Try again";
        yes.Visible = no.Enabled = true;
        no.Text = "Not now";
    }
}
