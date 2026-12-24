using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class Edition
{
    public const string Version = "3.300.1.0";
    public class Store
    {
        public string Root, Space, Item, App;
        public string Address
        {
            get
            {
                return "com.epicgames.launcher://apps/" + Space + "%3A" + Item + "%3A" + App + "?action=launch&silent=true";
            }
        }
    }

    public class Verdict
    {
        public int Result;
        public string Text = "", Number = "";
        public bool Usable
        {
            get
            {
                return Result == 1 || Result == 2 && Number == Version;
            }
        }
    }

    static string Field(string text, string name)
    {
        var m = Regex.Match(text, "\"" + name + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        return m.Success ? Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1") : "";
    }

    public static Store Read(string text)
    {
        var s = new Store
        {
            Root = Field(text, "InstallLocation"),
            Space = Field(text, "CatalogNamespace"),
            Item = Field(text, "CatalogItemId"),
            App = Field(text, "AppName")
        };
        string main = Field(text, "MainGameAppName");
        if (Field(text, "DisplayName").IndexOf("HITMAN", StringComparison.OrdinalIgnoreCase) < 0 && s.Root.IndexOf("HITMAN", StringComparison.OrdinalIgnoreCase) < 0)
            return null;
        if (main != "" && main != s.App)
            return null;
        if (!new[]
        {
            s.Space,
            s.Item,
            s.App
        }.All(x => Regex.IsMatch(x, "^[A-Za-z0-9_-]{1,80}$")))
            return null;
        return s;
    }

    public static string Manifests = Folder();
    static string Folder()
    {
        try
        {
            var data = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", "AppDataPath", "") as string;
            if (!String.IsNullOrWhiteSpace(data) && Directory.Exists(Path.Combine(data, "Manifests")))
                return Path.Combine(data, "Manifests");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (System.Security.SecurityException)
        {
        }
        catch (ArgumentException)
        {
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
    }

    public static Store Epic(string root = null)
    {
        try
        {
            if (Directory.Exists(Manifests))
                foreach (var f in Directory.GetFiles(Manifests, "*.item"))
                {
                    Store s;
                    try
                    {
                        s = Read(File.ReadAllText(f));
                        if (s == null || !File.Exists(Path.Combine(s.Root, @"Retail\HITMAN3.exe")))
                            continue;
                        s.Root = Path.GetFullPath(s.Root).TrimEnd('\\');
                    }
                    catch (IOException)
                    {
                        continue;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        continue;
                    }
                    catch (ArgumentException)
                    {
                        continue;
                    }
                    catch (NotSupportedException)
                    {
                        continue;
                    }

                    if (root == null || String.Equals(s.Root, Path.GetFullPath(root).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        return s;
                }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (ArgumentException)
        {
        }
        catch (NotSupportedException)
        {
        }

        return null;
    }

    public static bool Known(string exe)
    {
        using (var br = new BinaryReader(new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
        {
            if (br.BaseStream.Length < 4096)
                return false;
            br.BaseStream.Position = 60;
            int off = br.ReadInt32();
            if (off < 0 || off > br.BaseStream.Length - 100)
                return false;
            br.BaseStream.Position = off + 8;
            uint stamp = br.ReadUInt32();
            br.BaseStream.Position = off + 24 + 56;
            return stamp == 0x6b128685 && br.ReadUInt32() == 0x4a44000;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int CheckGame(string path, StringBuilder text, int room);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryExW(string file, IntPtr zero, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);
    static CheckGame checker;
    static CheckGame Checker()
    {
        if (checker != null)
            return checker;
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GameCheck.dll"))
        {
            if (s == null)
                throw new IOException("This launcher cannot check the game.");
            var data = new byte[s.Length];
            int at = 0, n;
            while (at < data.Length && (n = s.Read(data, at, data.Length - at)) > 0)
                at += n;
            string hash;
            using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
            Directory.CreateDirectory(Installation.AppDir);
            string dll = Path.Combine(Installation.AppDir, "check-" + hash.Substring(0, 12) + ".dll");
            if (!File.Exists(dll) || Installation.Hash(dll) != hash)
            {
                string tmp = dll + "." + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(tmp, data);
                if (File.Exists(dll))
                    File.Delete(dll);
                File.Move(tmp, dll);
            }

            var module = LoadLibraryExW(dll, IntPtr.Zero, 0x800);
            var f = module == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(module, "GlacierLinkCheckGame");
            if (f == IntPtr.Zero)
                throw new IOException("Windows did not let the launcher check the game (error " + Marshal.GetLastWin32Error() + "). Check your antivirus.");
            return checker = (CheckGame)Marshal.GetDelegateForFunctionPointer(f, typeof(CheckGame));
        }
    }

    static readonly Dictionary<string, Verdict> seen = new Dictionary<string, Verdict>(StringComparer.OrdinalIgnoreCase);
    static string Key(string exe)
    {
        var f = new FileInfo(exe);
        return f.FullName + "|" + f.Length + "|" + f.LastWriteTimeUtc.Ticks;
    }

    public static void Set(string root, Verdict v)
    {
        lock (seen)
            seen[Key(Path.Combine(root, @"Retail\HITMAN3.exe"))] = v;
    }

    public static bool Looked(string root)
    {
        string exe = Path.Combine(root, @"Retail\HITMAN3.exe");
        try
        {
            lock (seen)
                return !File.Exists(exe) || seen.ContainsKey(Key(exe)) || Known(exe);
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    public static Verdict Look(string root, bool whole = false)
    {
        string exe = Path.Combine(root, @"Retail\HITMAN3.exe"), key = Key(exe);
        Verdict v;
        if (!whole)
            lock (seen)
                if (seen.TryGetValue(key, out v))
                    return v;
        v = new Verdict();
        var info = FileVersionInfo.GetVersionInfo(exe);
        v.Number = info.FileMajorPart + "." + info.FileMinorPart + "." + info.FileBuildPart + "." + info.FilePrivatePart;
        if (!whole && Known(exe))
            v.Result = 1;
        else
        {
            var text = new StringBuilder(65536);
            v.Result = Checker()(exe, text, text.Capacity);
            v.Text = text.ToString();
        }

        lock (seen)
            seen[key] = v;
        return v;
    }

    public static string Problem(string root)
    {
        var v = Look(root);
        if (v.Number != Version)
            return "This is HITMAN " + v.Number + ". Glacier Link needs version 3.300.1. No game files changed.";
        if (v.Result == 0)
            return "HITMAN3.exe could not be read. Close HITMAN and check your antivirus. No game files changed.";
        if (!v.Usable)
        {
            try
            {
                Report(root, Installation.AppDir, v);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            var m = Regex.Match(v.Text, @"places: (\d+) of (\d+) found");
            var server = Regex.Match(v.Text, @"server places:([^\n]*)");
            return "This HITMAN3.exe is not one Glacier Link knows (" + (m.Success ? m.Groups[1].Value + " of " + m.Groups[2].Value : "0") + ", " + server.Groups[1].Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length + " of 6). No game files changed.";
        }

        if (Epic(root) != null)
            return "";
        var other = Epic();
        return other != null ? "Epic Games has HITMAN in another folder: " + other.Root + ". Choose it in Settings." : "Epic Games does not list HITMAN as installed in this folder. Verify it in Epic Games, then try again.";
    }

    public static string Report(string root, string folder = null, Verdict known = null)
    {
        var v = known ?? Look(root, true);
        bool epic = Epic(root) != null;
        var r = new StringBuilder();
        r.AppendLine("Glacier Link launcher " + Updater.Current + ", game check");
        r.AppendLine("HITMAN " + v.Number + ", " + (epic ? "Epic Games" : File.Exists(Path.Combine(root, @"Retail\steam_api64.dll")) ? "Steam, " + Choice.Name(Choice.App(root)).ToLowerInvariant() : "unknown store") + ", result " + v.Result);
        foreach (var n in Installation.Tables.Concat(new[] { "thumbs.dat", "chunk0.rpkg" }))
        {
            var f = Path.Combine(root, (n == "thumbs.dat" ? @"Retail\" : @"Runtime\") + n);
            r.AppendLine(n + "  " + (File.Exists(f) ? new FileInfo(f).Length + (n == "chunk0.rpkg" ? "" : "  " + Installation.Hash(f).Substring(0, 16)) : "MISSING"));
        }

        foreach (var f in Directory.GetFiles(Path.Combine(root, "Retail"), "*.dll"))
            r.AppendLine("library " + Path.GetFileName(f) + (Path.GetFileName(f).StartsWith("EOSSDK", StringComparison.OrdinalIgnoreCase) ? " " + FileVersionInfo.GetVersionInfo(f).FileVersion : ""));
        r.AppendLine();
        r.Append(v.Text.Replace("\r", "").Replace("\n", "\r\n"));
        var path = Path.Combine(folder ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "GlacierLink-game.txt");
        global::Report.WriteDiagnostic(path, r.ToString());
        return path;
    }
}
