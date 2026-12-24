using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading.Tasks;

static class Sdk
{
    public const string Repository = "OrfeasZ/ZHMModSDK", Asset = "ZHMModSDK-Release.zip";
    public static readonly string[] Extras =
    {
        "Noclip.dll",
        "NoPause.dll"
    };
    static string Bundled
    {
        get
        {
            return Path.Combine(Installation.Content, "loader");
        }
    }

    static string Refused
    {
        get
        {
            return Path.Combine(Installation.AppDir, "sdk-refused.txt");
        }
    }

    static string Folder(Version v)
    {
        return Path.Combine(Installation.AppDir, "sdk-" + Updater.Show(v));
    }

    static IEnumerable<string> Files
    {
        get
        {
            return Installation.Loader.Concat(Extras.Select(n => @"mods\" + n));
        }
    }

    public class Library
    {
        public readonly HashSet<string> Offers = new HashSet<string>(StringComparer.Ordinal);
        public readonly HashSet<string> Needs = new HashSet<string>(StringComparer.Ordinal);
        public int Interface = -1;
        readonly byte[] d;
        readonly List<uint[]> parts = new List<uint[]>();
        uint U(long at)
        {
            return BitConverter.ToUInt32(d, checked((int)at));
        }

        ushort H(long at)
        {
            return BitConverter.ToUInt16(d, checked((int)at));
        }

        int At(uint rva)
        {
            foreach (var p in parts)
                if (rva >= p[0] && rva - p[0] < p[1])
                    return checked((int)(p[2] + rva - p[0]));
            throw new InvalidDataException("library");
        }

        string Text(int at)
        {
            int end = Array.IndexOf(d, (byte)0, at);
            if (end < 0)
                throw new InvalidDataException("library");
            return Encoding.ASCII.GetString(d, at, end - at);
        }

        public Library(string file)
        {
            d = File.ReadAllBytes(file);
            if (d.Length < 512 || H(0) != 0x5a4d)
                throw new InvalidDataException("library");
            uint pe = U(0x3c);
            if (U(pe) != 0x4550 || H(pe + 4) != 0x8664 || H(pe + 24) != 0x20b)
                throw new InvalidDataException("library");
            long table = pe + 24 + H(pe + 20);
            for (int i = 0, n = H(pe + 6); i < n; i++)
                parts.Add(new[] { U(table + i * 40 + 12), U(table + i * 40 + 16), U(table + i * 40 + 20) });
            uint offers = U(pe + 24 + 112), needs = U(pe + 24 + 120);
            if (offers != 0)
            {
                int e = At(offers);
                uint count = U(e + 24);
                int names = At(U(e + 32)), order = At(U(e + 36)), places = At(U(e + 28));
                for (uint i = 0; i < count; i++)
                {
                    string name = Text(At(U(names + 4 * i)));
                    Offers.Add(name);
                    if (name != "CompiledSdkAbiVersion")
                        continue;
                    uint code = U(places + 4 * H(order + 2 * i));
                    for (int hop = 0; hop < 4 && d[At(code)] == 0xe9; hop++)
                        code = (uint)(code + 5 + (int)U(At(code) + 1));
                    int c = At(code);
                    if (d[c] == 0xb8 && d[c + 5] == 0xc3)
                        Interface = (int)U(c + 1);
                }
            }

            if (needs != 0)
                for (int e = At(needs); U(e + 12) != 0; e += 20)
                {
                    if (!Text(At(U(e + 12))).Equals("ZHMModSDK.dll", StringComparison.OrdinalIgnoreCase))
                        continue;
                    uint first = U(e);
                    if (first == 0)
                        first = U(e + 16);
                    for (int a = At(first);; a += 8)
                    {
                        uint low = U(a), high = U(a + 4);
                        if (low == 0 && high == 0)
                            break;
                        Needs.Add((high & 0x80000000) != 0 ? "#" + (low & 0xffff) : Text(At(low) + 2));
                    }
                }
        }
    }

    public static Version Number(string folder)
    {
        var v = FileVersionInfo.GetVersionInfo(Path.Combine(folder, "ZHMModSDK.dll"));
        return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart);
    }

    public static bool Fits(string folder, string mod)
    {
        try
        {
            var sdk = new Library(Path.Combine(folder, "ZHMModSDK.dll"));
            var ours = new Library(mod);
            if (sdk.Offers.Count == 0 || ours.Needs.Count == 0 || ours.Interface < 0 || !ours.Needs.IsSubsetOf(sdk.Offers))
                return false;
            return Extras.Select(n => new Library(Path.Combine(folder, "mods", n))).All(x => x.Interface == ours.Interface && x.Needs.IsSubsetOf(sdk.Offers));
        }
        catch (InvalidDataException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (OverflowException)
        {
            return false;
        }
        catch (IndexOutOfRangeException)
        {
            return false;
        }
    }

    static bool Refuses(Version v)
    {
        return File.Exists(Refused) && File.ReadAllLines(Refused).Contains(Updater.Show(v));
    }

    static bool Follows(Version v, Version old)
    {
        return v.Major == old.Major && v.Minor == old.Minor && v > old;
    }

    static bool Whole(string folder)
    {
        string list = Path.Combine(folder, "files.txt");
        if (!File.Exists(list))
            return false;
        var hashes = File.ReadAllLines(list).Select(l => l.Split(new[] { ' ' }, 2)).Where(p => p.Length == 2).ToDictionary(p => p[1], p => p[0]);
        return Files.All(n => hashes.ContainsKey(n) && File.Exists(Path.Combine(folder, n)) && Installation.Hash(Path.Combine(folder, n)) == hashes[n]);
    }

    static IEnumerable<KeyValuePair<Version, string>> Kept()
    {
        if (!Directory.Exists(Installation.AppDir))
            yield break;
        foreach (var dir in Directory.GetDirectories(Installation.AppDir, "sdk-*"))
        {
            var v = Updater.ParseVersion(Path.GetFileName(dir).Substring(4));
            if (v != null)
                yield return new KeyValuePair<Version, string>(v, dir);
        }
    }

    public static string Current()
    {
        try
        {
            var own = Number(Bundled);
            string mod = Path.Combine(Installation.Content, @"mod\GlacierLink.dll");
            foreach (var k in Kept().OrderByDescending(k => k.Key))
                if (Follows(k.Key, own) && !Refuses(k.Key) && Whole(k.Value) && Fits(k.Value, mod))
                    return k.Value;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return Bundled;
    }

    public static string Source(string folder, string file)
    {
        return Path.Combine(folder, Extras.Contains(file) ? @"mods\" + file : file);
    }

    public static bool Refuse(string folder)
    {
        if (String.Equals(folder, Bundled, StringComparison.OrdinalIgnoreCase))
            return false;
        File.AppendAllText(Refused, Updater.Show(Number(folder)) + "\r\n");
        return true;
    }

    public static bool Install(string zip, Version v)
    {
        string tmp = Path.Combine(Installation.AppDir, "new-sdk-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(tmp, "mods"));
            using (var from = ZipFile.OpenRead(zip))
                foreach (var n in Files)
                {
                    var entry = from.Entries.FirstOrDefault(x => x.FullName.Replace('/', '\\') == n);
                    if (entry == null || entry.Length > 1L << 28)
                        return false;
                    entry.ExtractToFile(Path.Combine(tmp, n));
                }

            if (Number(tmp) != v || !Fits(tmp, Path.Combine(Installation.Content, @"mod\GlacierLink.dll")))
                return false;
            File.WriteAllLines(Path.Combine(tmp, "files.txt"), Files.Select(n => Installation.Hash(Path.Combine(tmp, n)) + " " + n));
            if (Directory.Exists(Folder(v)))
                Directory.Delete(Folder(v), true);
            Directory.Move(tmp, Folder(v));
            return true;
        }
        finally
        {
            if (Directory.Exists(tmp))
                Directory.Delete(tmp, true);
        }
    }

    static void Update()
    {
        string file = Path.Combine(Installation.AppDir, "sdk.download");
        try
        {
            var now = Number(Current());
            var found = Updater.Latest(Repository, Asset, Updater.Show(now));
            if (found == null || !Follows(found.Number, now) || Refuses(found.Number))
                return;
            Updater.Download(found, file, p =>
            {
            }, () => false);
            if (!Install(file, found.Number))
            {
                File.AppendAllText(Refused, Updater.Show(found.Number) + "\r\n");
                return;
            }

            string used = Current();
            foreach (var k in Kept())
                if (k.Key < now && !String.Equals(k.Value, used, StringComparison.OrdinalIgnoreCase))
                    Directory.Delete(k.Value, true);
        }
        finally
        {
            File.Delete(file);
        }
    }

    public static Task Keep()
    {
        return Task.Run(() =>
        {
            try
            {
                Update();
            }
            catch (Exception)
            {
            }
        });
    }

    public static string Settings(string text)
    {
        text = (text ?? "").Replace("\r\n", "\n").Trim('\n');
        Func<string, string, string> set = (key, value) =>
        {
            var section = Regex.Match(text, @"(?im)^[ \t]*\[sdk\][ \t]*$");
            if (!section.Success)
            {
                text = "[sdk]\n" + (text == "" ? "" : "\n" + text);
                section = Regex.Match(text, @"(?im)^[ \t]*\[sdk\][ \t]*$");
            }

            int from = section.Index + section.Length;
            var next = new Regex(@"(?m)^[ \t]*\[").Match(text, from);
            int to = next.Success ? next.Index : text.Length;
            string body = text.Substring(from, to - from);
            if (!Regex.IsMatch(body, @"(?im)^[ \t]*" + key + @"[ \t]*="))
                text = text.Insert(from, "\n" + key + " = " + value);
            return text;
        };
        set("shown_ui_toggle_warning", "true");
        set("disable_update_check", "true");
        set("crash_reporting", "false");
        foreach (var name in Extras.Select(n => Path.GetFileNameWithoutExtension(n).ToLowerInvariant()).Concat(new[] { "glacierlink" }))
            if (!Regex.IsMatch(text, @"(?im)^[ \t]*\[" + name + @"\][ \t]*$"))
                text += "\n\n[" + name + "]";
        return text.Replace("\n", "\r\n") + "\r\n";
    }
}
