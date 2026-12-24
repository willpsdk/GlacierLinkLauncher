using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

static class Outfits
{
    const string Made = "4";
    public class Pack
    {
        public readonly string File;
        public class Entry
        {
            public ulong Id;
            public long At;
            public uint Stored, Kind;
            public int Size;
        }

        public const uint Image = 0x47465849, Repository = 0x5245504f;
        public readonly List<Entry> Entries = new List<Entry>();
        static readonly byte[] Key =
        {
            0xdc,
            0x45,
            0xa6,
            0x9c,
            0xd3,
            0x72,
            0x4c,
            0xab
        };
        public Pack(string file)
        {
            File = file;
            using (var f = System.IO.File.OpenRead(file))
            using (var r = new BinaryReader(f))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "2KPR")
                    throw new InvalidDataException("package");
                f.Position = 0x0d;
                uint count = r.ReadUInt32(), first = r.ReadUInt32(), second = r.ReadUInt32();
                long at = 0x19;
                if (Path.GetFileName(file).Contains("patch"))
                    at += 4 + r.ReadUInt32() * 8L;
                if (count * 20L != first || at + first + second > f.Length)
                    throw new InvalidDataException("package");
                f.Position = at;
                var a = r.ReadBytes((int)first);
                var b = r.ReadBytes((int)second);
                for (int i = 0, p = 0; i < count; i++)
                {
                    uint kind = BitConverter.ToUInt32(b, p);
                    if (kind == Image || kind == Repository)
                        Entries.Add(new Entry { Id = BitConverter.ToUInt64(a, i * 20), At = BitConverter.ToInt64(a, i * 20 + 8), Stored = BitConverter.ToUInt32(a, i * 20 + 16), Kind = kind, Size = (int)BitConverter.ToUInt32(b, p + 12) });
                    p += 24 + (int)BitConverter.ToUInt32(b, p + 4);
                }
            }
        }

        public byte[] Read(Entry e)
        {
            byte[] raw;
            int stored = (int)(e.Stored & 0x3fffffff);
            using (var f = System.IO.File.OpenRead(File))
            {
                f.Position = e.At;
                raw = new byte[stored == 0 ? e.Size : stored];
                int n = 0;
                while (n < raw.Length)
                {
                    int got = f.Read(raw, n, raw.Length - n);
                    if (got <= 0)
                        throw new InvalidDataException("package entry");
                    n += got;
                }
            }

            if ((e.Stored & 0x80000000) != 0)
                for (int i = 0; i < raw.Length; i++)
                    raw[i] ^= Key[i & 7];
            return raw.Length == e.Size ? raw : Unpack(raw, e.Size);
        }
    }

    public static byte[] Unpack(byte[] s, int size)
    {
        var d = new byte[size];
        int i = 0, o = 0;
        while (i < s.Length)
        {
            int token = s[i++], plain = token >> 4;
            if (plain == 15)
            {
                int more;
                do
                {
                    more = s[i++];
                    plain += more;
                }
                while (more == 255);
            }

            Buffer.BlockCopy(s, i, d, o, plain);
            i += plain;
            o += plain;
            if (i >= s.Length)
                break;
            int back = s[i] | s[i + 1] << 8;
            i += 2;
            int same = (token & 15) + 4;
            if ((token & 15) == 15)
            {
                int more;
                do
                {
                    more = s[i++];
                    same += more;
                }
                while (more == 255);
            }

            if (back == 0 || back > o)
                throw new InvalidDataException("package entry");
            for (int n = 0; n < same; n++, o++)
                d[o] = d[o - back];
        }

        if (o != size)
            throw new InvalidDataException("package entry");
        return d;
    }

    public class Picture
    {
        public int W, H;
        public byte[] Rgb;
        public Picture(byte[] d)
        {
            if (d.Length < 128 || Encoding.ASCII.GetString(d, 0, 4) != "DDS " || Encoding.ASCII.GetString(d, 84, 4) != "DXT5")
                throw new InvalidDataException("picture");
            H = BitConverter.ToInt32(d, 12);
            W = BitConverter.ToInt32(d, 16);
            if (W < 8 || H < 8 || W > 4096 || H > 4096 || W % 4 != 0 || H % 4 != 0 || d.Length < 128 + W * H)
                throw new InvalidDataException("picture");
            Rgb = new byte[W * H * 3];
            var c = new int[12];
            for (int by = 0, p = 128; by < H; by += 4)
                for (int bx = 0; bx < W; bx += 4, p += 16)
                {
                    int a = BitConverter.ToUInt16(d, p + 8), b = BitConverter.ToUInt16(d, p + 10);
                    uint bits = BitConverter.ToUInt32(d, p + 12);
                    c[0] = (a >> 11) * 255 / 31;
                    c[1] = (a >> 5 & 63) * 255 / 63;
                    c[2] = (a & 31) * 255 / 31;
                    c[3] = (b >> 11) * 255 / 31;
                    c[4] = (b >> 5 & 63) * 255 / 63;
                    c[5] = (b & 31) * 255 / 31;
                    for (int k = 0; k < 3; k++)
                    {
                        c[6 + k] = (2 * c[k] + c[3 + k]) / 3;
                        c[9 + k] = (c[k] + 2 * c[3 + k]) / 3;
                    }

                    for (int n = 0; n < 16; n++)
                    {
                        int from = (int)(bits >> (2 * n) & 3) * 3, to = ((by + n / 4) * W + bx + n % 4) * 3;
                        Rgb[to] = (byte)c[from];
                        Rgb[to + 1] = (byte)c[from + 1];
                        Rgb[to + 2] = (byte)c[from + 2];
                    }
                }
        }
    }

    static float[] Mean(float[] v, int w, int h, int r)
    {
        var sum = new double[(w + 1) * (h + 1)];
        var o = new float[w * h];
        for (int y = 0; y < h; y++)
        {
            double row = 0;
            for (int x = 0; x < w; x++)
            {
                row += v[y * w + x];
                sum[(y + 1) * (w + 1) + x + 1] = sum[y * (w + 1) + x + 1] + row;
            }
        }

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int l = Math.Max(0, x - r), t = Math.Max(0, y - r), e = Math.Min(w, x + r + 1), b = Math.Min(h, y + r + 1);
                o[y * w + x] = (float)((sum[b * (w + 1) + e] - sum[t * (w + 1) + e] - sum[b * (w + 1) + l] + sum[t * (w + 1) + l]) / ((e - l) * (b - t)));
            }

        return o;
    }

    static float[] Mean(bool[] v, int w, int h, int r)
    {
        return Mean(Array.ConvertAll(v, b => b ? 1f : 0f), w, h, r);
    }

    static bool[] Outside(bool[] open, int w, int h)
    {
        var seen = new bool[w * h];
        var todo = new Stack<int>();
        Action<int> add = i =>
        {
            if (open[i] && !seen[i])
            {
                seen[i] = true;
                todo.Push(i);
            }
        };
        for (int x = 0; x < w; x++)
            add(x);
        for (int y = 0; y < h; y++)
        {
            add(y * w);
            add(y * w + w - 1);
        }

        while (todo.Count > 0)
        {
            int i = todo.Pop(), x = i % w;
            if (x > 0)
                add(i - 1);
            if (x < w - 1)
                add(i + 1);
            if (i >= w)
                add(i - w);
            if (i < w * (h - 1))
                add(i + w);
        }

        return seen;
    }

    static List<List<int>> Parts(bool[] m, int w, int h)
    {
        var seen = new bool[w * h];
        var all = new List<List<int>>();
        for (int s = 0; s < m.Length; s++)
        {
            if (!m[s] || seen[s])
                continue;
            var part = new List<int>
            {
                s
            };
            seen[s] = true;
            for (int k = 0; k < part.Count; k++)
            {
                int i = part[k], x = i % w;
                foreach (int n in new[]
                {
                    x > 0 ? i - 1 : -1,
                    x < w - 1 ? i + 1 : -1,
                    i - w,
                    i + w < w * h ? i + w : -1
                }

                )
                    if (n >= 0 && m[n] && !seen[n])
                    {
                        seen[n] = true;
                        part.Add(n);
                    }
            }

            all.Add(part);
        }

        return all;
    }

    class Look
    {
        public int W, H;
        public int[] Back = new int[3];
        public float[] Apart;
        public Look(Picture p)
        {
            W = p.W;
            H = p.H;
            var smooth = new float[3][];
            int side = Math.Min(40, W / 8), deep = Math.Min(300, H * 3 / 5);
            Apart = new float[W * H];
            for (int k = 0; k < 3; k++)
            {
                var many = new int[256];
                int total = 0;
                var one = new float[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        byte v = p.Rgb[(y * W + x) * 3 + k];
                        one[y * W + x] = v;
                        if (y < deep && (x < side || x >= W - side))
                        {
                            many[v]++;
                            total++;
                        }
                    }

                int half = 0, at = 0;
                while (half + many[at] <= total / 2)
                    half += many[at++];
                Back[k] = at;
                smooth[k] = Mean(one, W, H, 1);
                for (int i = 0; i < one.Length; i++)
                    Apart[i] = Math.Max(Apart[i], Math.Abs(smooth[k][i] - at));
            }
        }

        public bool[] Body()
        {
            return Array.ConvertAll(Outside(Array.ConvertAll(Apart, a => a < 5), W, H), o => !o);
        }
    }

    static float Within(float p)
    {
        return p <= .1f ? 8 - 10 * p : p <= .5f ? 7 - 7.5f * (p - .1f) : 4 - 5.8f * (p - .5f);
    }

    public static Bitmap Cut(Picture p, float[] usual)
    {
        var look = new Look(p);
        int w = p.W, h = p.H, size = w * h;
        var apart = look.Apart;
        var tight = new bool[size];
        var loose = new bool[size];
        for (int i = 0; i < size; i++)
            if (usual[i] <= .93f)
            {
                tight[i] = apart[i] < 7;
                loose[i] = apart[i] < Within(usual[i]);
            }

        tight = Outside(tight, w, h);
        loose = Outside(loose, w, h);
        var smooth = Mean(Mean(Array.ConvertAll(loose, b => b ? 0f : 1f), w, h, 1), w, h, 1);
        var extra = new bool[size];
        for (int i = 0; i < size; i++)
            extra[i] = smooth[i] > .5f && tight[i];
        var solid = Mean(Mean(extra, w, h, 3).Select(v => v > .97f).ToArray(), w, h, 4);
        var m = new bool[size];
        for (int i = 0; i < size; i++)
            m[i] = !tight[i] || extra[i] && solid[i] > .001f;
        smooth = Mean(m, w, h, 2);
        for (int i = 0; i < size; i++)
            m[i] = smooth[i] > .5f;
        var parts = Parts(m, w, h);
        if (parts.Count == 0)
            return null;
        var main = parts.OrderByDescending(c => c.Count).First();
        if (main.Count < size / 10 || main.Count > size * 4 / 5)
            return null;
        m = new bool[size];
        foreach (int i in main)
            m[i] = true;
        var gaps = new bool[size];
        for (int i = 0; i < size; i++)
            gaps[i] = m[i] && apart[i] < 3 && usual[i] < .8f;
        foreach (var gap in Parts(gaps, w, h).Where(c => c.Count >= 120 && c.Average(i => apart[i]) < 2))
        {
            var g = new bool[size];
            foreach (int i in gap)
                g[i] = true;
            var wide = Mean(g, w, h, 1);
            for (int i = 0; i < size; i++)
                if (wide[i] > .12f)
                    m[i] = false;
        }

        var inner = Mean(m, w, h, 1);
        Func<int, int> raw = i => Math.Max(Math.Abs(p.Rgb[i * 3] - look.Back[0]), Math.Max(Math.Abs(p.Rgb[i * 3 + 1] - look.Back[1]), Math.Abs(p.Rgb[i * 3 + 2] - look.Back[2])));
        for (int i = 0; i < size; i++)
            if (m[i] && inner[i] <= .99f && raw(i) < 14 && usual[i] <= .93f)
                m[i] = false;
        var edge = Mean(m, w, h, 1);
        int left = w, right = 0;
        for (int i = 0; i < size; i++)
            if (edge[i] > .3f)
            {
                left = Math.Min(left, i % w);
                right = Math.Max(right, i % w);
            }

        if (right <= left)
            return null;
        left = Math.Max(0, left - 2);
        right = Math.Min(w - 1, right + 2);
        int wide2 = right - left + 1;
        var o = new byte[wide2 * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < wide2; x++)
            {
                int i = y * w + x + left, to = (y * wide2 + x) * 4;
                float a = Math.Max(0, Math.Min(1, edge[i] * 1.6f - .45f));
                if (a <= .05f)
                    continue;
                for (int k = 0; k < 3; k++)
                    o[to + 2 - k] = (byte)Math.Max(0, Math.Min(255, Math.Round((p.Rgb[i * 3 + k] - (1 - a) * look.Back[k]) / a)));
                o[to + 3] = (byte)Math.Round(a * 255);
            }

        return Make(o, wide2, h);
    }

    static Bitmap Make(byte[] o, int w, int h)
    {
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, b.PixelFormat);
        for (int y = 0; y < h; y++)
            Marshal.Copy(o, y * w * 4, d.Scan0 + y * d.Stride, w * 4);
        b.UnlockBits(d);
        return b;
    }

    static Bitmap Whole(Picture p)
    {
        var o = new byte[p.W * p.H * 4];
        for (int i = 0; i < p.W * p.H; i++)
        {
            for (int k = 0; k < 3; k++)
                o[i * 4 + 2 - k] = p.Rgb[i * 3 + k];
            o[i * 4 + 3] = 255;
        }

        return Make(o, p.W, p.H);
    }

    public static ulong Name(string path, string ext)
    {
        using (var md5 = MD5.Create())
        {
            var h = md5.ComputeHash(Encoding.UTF8.GetBytes("[assembly:/_pro/online/default/cloudstorage/resources/" + path.ToLowerInvariant() + "]." + ext));
            ulong v = 0;
            for (int i = 1; i < 8; i++)
                v = v << 8 | h[i];
            return v;
        }
    }

    static int[] Order(string file)
    {
        var m = Regex.Match(Path.GetFileName(file), @"^chunk(\d+)(?:patch(\d+))?\.rpkg$");
        return m.Success ? new[]
        {
            int.Parse(m.Groups[1].Value),
            m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0
        }

        : null;
    }

    static string[] Files(string runtime)
    {
        return Directory.GetFiles(runtime, "chunk*.rpkg").Where(f => Order(f) != null && Order(f)[1] < 300).OrderBy(f => Order(f)[0]).ThenBy(f => Order(f)[1]).ToArray();
    }

    static object[] Json(string text)
    {
        return (object[])new JavaScriptSerializer
        {
            MaxJsonLength = int.MaxValue,
            RecursionLimit = 200
        }.DeserializeObject(text);
    }

    static object Get(object from, string name)
    {
        var d = from as Dictionary<string, object>;
        object v;
        return d != null && d.TryGetValue(name, out v) ? v : null;
    }

    public static HashSet<string> Offered(string file)
    {
        return new HashSet<string>(Json(File.ReadAllText(file)).Where(u => Get(u, "Type") as string == "disguise").Select(u => Get(Get(u, "Properties"), "RepositoryId") as string).Where(i => i != null), StringComparer.OrdinalIgnoreCase);
    }

    public static Dictionary<string, string> List(byte[] repository, HashSet<string> offered)
    {
        int at = Array.IndexOf(repository, (byte)'[');
        if (at < 0)
            throw new InvalidDataException("repository");
        int end = Array.LastIndexOf(repository, (byte)']');
        var found = new Dictionary<string, string>();
        foreach (var one in Json(Encoding.UTF8.GetString(repository, at, end - at + 1)))
        {
            string id = Get(one, "ID_") as string, image = Get(one, "Image") as string;
            Guid g;
            if (image != null && id != null && offered.Contains(id) && String.IsNullOrEmpty(Get(one, "ImageTransparent") as string) && Guid.TryParse(id, out g))
                found[g.ToString()] = image;
        }

        return found;
    }

    public static string Folder(string server)
    {
        return Path.Combine(server, @"menudata\h3\images\glacierlink");
    }

    static string Mark(string[] files)
    {
        return Made + " " + String.Join(" ", files.Select(f => Path.GetFileName(f) + ":" + new FileInfo(f).Length));
    }

    public static bool Ready(string runtime, string server)
    {
        string done = Path.Combine(Folder(server), "made.txt");
        return File.Exists(done) && File.ReadAllText(done) == Mark(Files(runtime));
    }

    public static int Prepare(string runtime, string server)
    {
        var files = Files(runtime);
        string folder = Folder(server), done = Path.Combine(folder, "made.txt");
        if (Ready(runtime, server))
            return Directory.GetFiles(folder, "*.png").Length;
        Directory.CreateDirectory(folder);
        var packs = files.Select(f => new Pack(f)).ToArray();
        var pictures = new Dictionary<ulong, Tuple<Pack, Pack.Entry>>();
        Tuple<Pack, Pack.Entry> list = null;
        foreach (var p in packs)
            foreach (var e in p.Entries)
            {
                if (e.Kind == Pack.Image)
                    pictures[e.Id] = Tuple.Create(p, e);
                else if (e.Kind == Pack.Repository)
                    list = Tuple.Create(p, e);
            }

        if (list == null)
            throw new InvalidDataException("repository");
        Func<string, Tuple<Pack, Pack.Entry>> find = image =>
        {
            Tuple<Pack, Pack.Entry> v;
            return pictures.TryGetValue(Name(image, "pc_gfx"), out v) ? v : null;
        };
        var work = List(list.Item1.Read(list.Item2), Offered(Path.Combine(server, @"userdata\h3\allunlockables.json"))).Select(x => Tuple.Create(x.Key, find(x.Value))).Where(x => x.Item2 != null).ToArray();
        Func<int, Picture> open = i =>
        {
            try
            {
                return new Picture(work[i].Item2.Item1.Read(work[i].Item2.Item2));
            }
            catch (InvalidDataException)
            {
                return null;
            }
        };
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2))
        };
        var bodies = new bool[work.Length][];
        var shape = new Size[work.Length];
        Parallel.For(0, work.Length, options, i =>
        {
            var p = open(i);
            if (p != null)
            {
                bodies[i] = new Look(p).Body();
                shape[i] = new Size(p.W, p.H);
            }
        });
        var usual = new float[work.Length][];
        foreach (var group in Enumerable.Range(0, work.Length).Where(i => bodies[i] != null).GroupBy(i => shape[i]))
        {
            int w = group.Key.Width, h = group.Key.Height;
            var members = group.ToArray();
            GC.Collect();
            var near = members.ToDictionary(i => i, i =>
            {
                int n = 0, all = 0;
                for (int y = h * 5 / 13; y < h * 10 / 13; y++)
                    for (int x = w * 27 / 40; x < w * 3 / 4; x++)
                    {
                        all++;
                        if (bodies[i][y * w + x])
                            n++;
                    }

                return n * 2 > all;
            });
            float[][] mean = null;
            for (int round = 0; round < 5; round++)
            {
                mean = new[]
                {
                    new float[w * h],
                    new float[w * h]
                };
                foreach (int g in new[]
                {
                    0,
                    1
                }

                )
                {
                    var own = members.Where(i => near[i] == (g == 1)).ToArray();
                    if (own.Length == 0)
                        continue;
                    foreach (int i in own)
                        for (int k = 0; k < w * h; k++)
                            if (bodies[i][k])
                                mean[g][k]++;
                    for (int k = 0; k < w * h; k++)
                        mean[g][k] /= own.Length;
                }

                var fit = members.AsParallel().WithDegreeOfParallelism(options.MaxDegreeOfParallelism).ToDictionary(i => i, i =>
                {
                    double a = 0, b = 0, c = 0, d = 0;
                    for (int k = 0; k < w * h; k++)
                    {
                        float v = bodies[i][k] ? 1 : 0;
                        a += Math.Min(v, mean[1][k]);
                        b += Math.Max(v, mean[1][k]);
                        c += Math.Min(v, mean[0][k]);
                        d += Math.Max(v, mean[0][k]);
                    }

                    return a * d > c * b;
                });
                if (members.All(i => fit[i] == near[i]))
                    break;
                near = fit;
            }

            var few = new float[w * h];
            foreach (int i in members)
                usual[i] = members.Count(j => near[j] == near[i]) < 8 ? few : mean[near[i] ? 1 : 0];
        }

        Parallel.For(0, work.Length, options, i =>
        {
            var p = open(i);
            if (p == null)
                return;
            if (i % 16 == 0)
                GC.Collect();
            using (var cut = (usual[i] == null ? null : Cut(p, usual[i])) ?? Whole(p))
            {
                string file = Path.Combine(folder, work[i].Item1 + ".png"), tmp = file + ".pending";
                cut.Save(tmp, ImageFormat.Png);
                if (File.Exists(file))
                    File.Delete(file);
                File.Move(tmp, file);
            }
        });
        File.WriteAllText(done, Mark(files));
        int made = bodies.Count(b => b != null);
        bodies = null;
        usual = null;
        GC.Collect();
        return made;
    }
}
