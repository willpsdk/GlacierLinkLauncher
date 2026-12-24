using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

class Installation
{
    public static string AppDir = Credentials.Dir;
    public static string Content = Path.Combine(AppDir, "package-" + BuildInfo.Bundle.Substring(0, 12));
    public static string Combine(string p, string f)
    {
        return Path.Combine(p, f);
    }

    public static string Hash(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    public static string Locate()
    {
        var list = new List<string>();
        string last = Combine(AppDir, "game.txt");
        if (File.Exists(last))
            list.Add(File.ReadAllText(last));
        string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", "") as string;
        if (!String.IsNullOrEmpty(steam))
        {
            list.Add(Combine(steam, @"steamapps\common\HITMAN 3"));
            var vdf = Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (string line in File.ReadLines(vdf))
                {
                    var m = Regex.Match(line, "\"path\"\\s+\"([^\"]+)\"");
                    if (m.Success)
                        list.Add(Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common\HITMAN 3"));
                }
        }

        list.Add(Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Steam\steamapps\common\HITMAN 3"));
        var epic = Edition.Epic();
        if (epic != null)
            list.Add(epic.Root);
        return list.Where(x => File.Exists(Combine(x, @"Retail\HITMAN3.exe"))).Select(x => Path.GetFullPath(x)).FirstOrDefault();
    }

    public static void CheckGame(string root)
    {
        if (String.IsNullOrWhiteSpace(root) || !File.Exists(Combine(root, @"Retail\HITMAN3.exe")))
            throw new IOException("Select the HITMAN 3 folder containing Retail and Runtime.");
        if (Edition.Known(Combine(root, @"Retail\HITMAN3.exe")))
            return;
        string problem = Edition.Problem(root);
        if (problem != "")
            throw new IOException(problem);
    }

    public static void RequireClosed()
    {
        if (Process.GetProcessesByName("HITMAN3").Length != 0)
            throw new IOException("Close HITMAN before continuing.");
    }

    static void EnsureDir(string p)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(p));
    }

    public static void Extract()
    {
        Directory.CreateDirectory(AppDir);
        string tmp = Combine(AppDir, "extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Bundle.zip"))
        {
            using (var sha = SHA256.Create())
            {
                if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "") != BuildInfo.Bundle)
                    throw new IOException("Installer integrity check failed.");
            }

            input.Position = 0;
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            {
                foreach (var entry in zip.Entries)
                {
                    var target = Path.GetFullPath(Combine(tmp, entry.FullName));
                    if (!target.StartsWith(tmp + @"\", StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Invalid component path.");
                    EnsureDir(target);
                    entry.ExtractToFile(target);
                }
            }
        }

        if (Directory.Exists(Content))
            Directory.Move(Content, Content + ".old-" + DateTime.UtcNow.Ticks);
        Directory.Move(tmp, Content);
    }

    public readonly string root, retail, runtime, mods, server;
    readonly string state;
    public Installation(string game)
    {
        root = Path.GetFullPath(game);
        retail = Combine(root, "Retail");
        runtime = Combine(root, "Runtime");
        mods = Combine(retail, "mods");
        server = Combine(mods, @"GlacierLink\server");
        state = Combine(mods, @"GlacierLink\Sessions");
    }

    public string Product(string file)
    {
        return Combine(Content, @"ghost\" + file);
    }

    public static string ServerFiles
    {
        get
        {
            return Combine(Content, "server-files.txt");
        }
    }

    public string Staged(string name)
    {
        return Combine(Content, @"prepared\" + name);
    }

    public static readonly string[] Chunks =
    {
        "chunk0patch300.rpkg",
        "chunk20patch300.rpkg"
    };
    public static readonly string[] Tables =
    {
        "packagedefinition.txt"
    };
    public static readonly string[] Loader =
    {
        "dinput8.dll",
        "ZHMModSDK.dll",
        "ResourceLib_HM3.dll",
        "crashpad_handler.exe",
        "discord_game_sdk.dll"
    };
    public static readonly string[] Runtimes =
    {
        "msvcp140.dll",
        "vcruntime140.dll",
        "vcruntime140_1.dll"
    };
    string Target(string file)
    {
        if (file == "steam_appid.txt")
            return Combine(retail, file);
        if (file == "GlacierLink.dll" || Sdk.Extras.Contains(file))
            return Combine(mods, file);
        if (file == "thumbs.dat" || file == "mods.ini" || Loader.Contains(file))
            return Combine(retail, file);
        if (Chunks.Contains(file) || file == "packagedefinition.txt")
            return Combine(runtime, file);
        throw new IOException("Unknown file in session record.");
    }

    public string Expected(string name)
    {
        string first = File.ReadLines(Product(name + ".map")).First(), own = Staged(name) + ".sum";
        if (File.Exists(own))
        {
            var x = File.ReadAllText(own).Split(' ');
            if (x.Length == 2 && x[0] == first)
                return x[1];
        }

        return first;
    }

    public void Rebuild(string name)
    {
        var output = Staged(name);
        EnsureDir(output);
        if (File.Exists(output) && Hash(output) == Expected(name))
            return;
        string own = output + ".sum";
        if (File.Exists(own))
            File.Delete(own);
        if (!File.Exists(Product(name + ".names")))
        {
            Copy(name);
            return;
        }

        try
        {
            Copy(name);
            return;
        }
        catch (IOException)
        {
        }

        string pending = output + ".tmp";
        Pieces.Changed changed;
        try
        {
            changed = Pieces.Build(runtime, Product(name), pending, 4);
        }
        catch (InvalidDataException)
        {
            throw new IOException("A game file could not be read (" + name + "). Verify HITMAN in Steam or Epic Games.");
        }

        string first = File.ReadLines(Product(name + ".map")).First(), hash = Hash(pending);
        File.WriteAllLines(Combine(AppDir, "GlacierLink-files.txt"), new[] { "Glacier Link launcher " + Updater.Current + ", " + name, "found " + changed.Moved + ", packed differently " + changed.Packed + ", different " + changed.Other }.Concat(changed.List));
        if (hash != first && Edition.Epic(root) == null)
            throw new IOException("The game files are not the ones Glacier Link knows (" + name + "). Verify HITMAN in Steam.");
        if (File.Exists(output))
            File.Replace(pending, output, null);
        else
            File.Move(pending, output);
        if (hash != first)
            File.WriteAllText(own, first + " " + hash);
    }

    void Copy(string name)
    {
        var lines = File.ReadAllLines(Product(name + ".map"));
        var output = Staged(name);
        var sources = new Dictionary<string, FileStream>();
        byte[] buf = new byte[131072];
        string pending = output + ".tmp";
        try
        {
            using (var dest = File.Create(pending))
            {
                foreach (string line in lines.Skip(1))
                {
                    var x = line.Split(' ');
                    string f = x[0];
                    if (f != "delta" && !Regex.IsMatch(f, @"^chunk[0-9]+(patch[0-9]+)?\.rpkg$"))
                        throw new IOException("Invalid game source.");
                    FileStream src;
                    if (!sources.TryGetValue(f, out src))
                    {
                        string from = f == "delta" ? Product(name + ".delta") : Combine(runtime, f);
                        if (f != "delta" && !File.Exists(from))
                            throw new IOException("HITMAN is not fully installed (" + f + " is missing). Install all of its content first.");
                        src = File.OpenRead(from);
                        sources[f] = src;
                    }

                    src.Position = long.Parse(x[1]);
                    long remaining = long.Parse(x[2]);
                    while (remaining > 0)
                    {
                        int read = src.Read(buf, 0, (int)Math.Min(remaining, buf.Length));
                        if (read <= 0)
                            throw new IOException("Game files are incomplete. Verify HITMAN in Steam or Epic Games.");
                        dest.Write(buf, 0, read);
                        remaining -= read;
                    }
                }
            }
        }
        finally
        {
            foreach (var s in sources.Values)
                s.Dispose();
        }

        if (Hash(pending) != lines[0])
            throw new IOException("The game files are not the ones Glacier Link knows (" + name + "). Verify HITMAN in Steam or Epic Games.");
        if (File.Exists(output))
            File.Replace(pending, output, null);
        else
            File.Move(pending, output);
    }

    public void Preflight()
    {
        foreach (var name in Tables)
        {
            var hash = Hash(Target(name));
            if (hash != File.ReadAllText(Product(name + ".source")) && hash != File.ReadAllText(Product(name + ".hash")))
                throw new IOException("Unrecognised " + name + ". Other game modifications were left intact.");
        }

        foreach (var n in Chunks)
        {
            if (File.Exists(Target(n)) && Hash(Target(n)) != Expected(n))
                throw new IOException("A different mod already uses " + n + ". Its files were left intact.");
        }
    }

    public void Server()
    {
        var source = Combine(Content, "server");
        bool existing = File.Exists(Combine(server, "serb.js"));
        var allowed = new HashSet<string>(File.ReadAllLines(ServerFiles), StringComparer.OrdinalIgnoreCase);
        var backup = Combine(state, "server-" + DateTime.UtcNow.Ticks);
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = file.Substring(source.Length + 1);
            var target = Combine(server, rel);
            EnsureDir(target);
            if (File.Exists(target))
            {
                if (!allowed.Contains(rel) || Hash(file) == Hash(target))
                    continue;
                var old = Combine(backup, rel);
                EnsureDir(old);
                File.Copy(target, old);
                if (Hash(target) != Hash(old))
                    throw new IOException("Server backup failed.");
            }

            string tmp = target + ".pending-" + Guid.NewGuid().ToString("N");
            File.Copy(file, tmp);
            if (File.Exists(target))
                File.Replace(tmp, target, null);
            else
                File.Move(tmp, target);
        }

        foreach (var ver in new[]
        {
            "h1",
            "h2",
            "h3"
        }

        )
            foreach (var sub in new[]
            {
                "users",
                "localids",
                "steamids",
                "epicids",
                "gogids"
            }

            )
                Directory.CreateDirectory(Combine(server, @"userdata\" + ver + @"\" + sub));
        var sdk = Combine(mods, @"GlacierLink\EOSSDK-Win64-Shipping.dll");
        var sourceSdk = Combine(Content, @"mod\GlacierLink\EOSSDK-Win64-Shipping.dll");
        RequireClosed();
        if (!File.Exists(sdk))
            File.Copy(sourceSdk, sdk);
        if (Hash(sdk) != Hash(sourceSdk))
            throw new IOException("Existing EOS runtime differs. No replacement made.");
        foreach (var n in Runtimes)
        {
            var dll = Combine(mods, @"GlacierLink\" + n);
            if (!File.Exists(dll))
                File.Copy(Combine(Content, @"mod\GlacierLink\" + n), dll);
        }
    }

    public string Second
    {
        get
        {
            return Combine(mods, @"GlacierLink\second\server");
        }
    }

    static void CopyTree(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Combine(to, file.Substring(from.Length + 1));
            EnsureDir(target);
            File.Copy(file, target, true);
        }
    }

    public void SecondServer()
    {
        string people = Combine(server, "userdata") + @"\", mine = Combine(Second, "userdata"), config = Combine(server, @"static\config.json");
        foreach (string file in Directory.GetFiles(server, "*", SearchOption.AllDirectories))
        {
            if (file.StartsWith(people, StringComparison.OrdinalIgnoreCase) || file.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || file.Contains(".pending-") || file == config)
                continue;
            var target = Combine(Second, file.Substring(server.Length + 1));
            var a = new FileInfo(file);
            var b = new FileInfo(target);
            if (b.Exists && a.Length == b.Length && a.LastWriteTimeUtc == b.LastWriteTimeUtc)
                continue;
            EnsureDir(target);
            File.Copy(file, target, true);
        }

        var own = Combine(Second, @"static\config.json");
        EnsureDir(own);
        File.WriteAllText(own, File.ReadAllText(config).Replace("//localhost", "//" + SecondAddress), new UTF8Encoding(false));
        if (Directory.Exists(mine))
            return;
        string tmp = mine + ".pending-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(tmp);
        CopyTree(Combine(server, "userdata"), tmp);
        foreach (string dir in Directory.GetDirectories(Combine(server, "userdata"), "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Combine(tmp, dir.Substring(people.Length)));
        Directory.Move(tmp, mine);
    }

    public const string SecondAddress = "127.0.0.2";
    public void Prepare(Action<string> progress)
    {
        RequireClosed();
        CheckGame(root);
        Recover();
        progress("Unpacking…");
        Extract();
        Preflight();
        progress("Building the game files…");
        foreach (var name in Chunks)
            Rebuild(name);
        RequireClosed();
        progress("Setting up the server…");
        Server();
        progress("Cutting out the outfits…");
        Pictures(runtime);
        RequireClosed();
        var legacy = Combine(mods, "GlacierLink.dll");
        if (File.Exists(legacy) && Hash(legacy) == "68d57c204f912f26cd517ba7d2f45950a38d27747560c4f89fc823fc88a59fe9")
        {
            Directory.CreateDirectory(state);
            File.Move(legacy, Combine(state, "legacy-" + DateTime.UtcNow.Ticks + ".dll.bak"));
        }

        if (!Installed())
            throw new IOException("Incomplete installation. Run Verify and repair.");
        File.WriteAllText(Combine(AppDir, "game.txt"), root);
        foreach (var old in Directory.GetDirectories(AppDir, "package-*"))
            if (!String.Equals(old, Content, StringComparison.OrdinalIgnoreCase))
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
    }

    public void Pictures(string from)
    {
        try
        {
            Outfits.Prepare(from, server);
        }
        catch (InvalidDataException)
        {
            throw new IOException("The outfit pictures could not be read from the game files. Verify the game files and try again.");
        }
    }

    public bool Installed()
    {
        return Chunks.All(n => File.Exists(Staged(n)) && File.Exists(Product(n + ".map"))) && Tables.All(n => File.Exists(Product(n + ".data"))) && Loader.Concat(Sdk.Extras).All(n => File.Exists(Sdk.Source(Combine(Content, "loader"), n))) && File.Exists(Combine(Content, @"mod\GlacierLink.dll")) && File.Exists(Combine(mods, @"GlacierLink\EOSSDK-Win64-Shipping.dll")) && Runtimes.All(n => File.Exists(Combine(mods, @"GlacierLink\" + n))) && new[]
        {
            "serb.js",
            "node.exe",
            @"components\h3\multiplayerHandler.js",
            @"menudata\h3\menusystem\pages\gamemodes\gamemodeversus_page.json",
            @"menudata\h3\menudata\multiplayerpresets.json"
        }.All(n => File.Exists(Combine(server, n)));
    }

    public string SdkFolder = "";
    string active
    {
        get
        {
            return Combine(state, "active");
        }
    }

    void Activate(string name, string source)
    {
        string dest = Target(name);
        string hash = Hash(source);
        bool had = File.Exists(dest);
        if (had && Hash(dest) == hash)
            return;
        RequireClosed();
        if (had)
        {
            string save = Combine(active, name);
            File.Copy(dest, save);
            if (Hash(save) != Hash(dest))
                throw new IOException("Backup check failed for " + name);
        }

        string tmp = dest + ".gl-" + Guid.NewGuid().ToString("N");
        File.Copy(source, tmp);
        if (Hash(tmp) != hash)
            throw new IOException("Copy check failed for " + name);
        File.AppendAllText(Combine(active, "journal"), name + " " + hash + " " + (had ? Hash(dest) : "-") + "\n");
        RequireClosed();
        if (had)
            File.Replace(tmp, dest, null);
        else
            File.Move(tmp, dest);
    }

    public void Recover()
    {
        if (!Directory.Exists(active))
            return;
        RequireClosed();
        var journal = Combine(active, "journal");
        if (File.Exists(journal))
            foreach (string line in File.ReadAllLines(journal).Reverse())
            {
                var a = line.Split(' ');
                if (a.Length != 3)
                    throw new IOException("Session recovery record is incomplete.");
                string dest = Target(a[0]), original = Combine(active, a[0]);
                string current = File.Exists(dest) ? Hash(dest) : "-";
                if (current == a[2])
                    continue;
                if (current != a[1] && a[0] != "mods.ini")
                    throw new IOException("Changed file preserved during recovery: " + a[0]);
                RequireClosed();
                if (a[2] != "-")
                {
                    if (Hash(original) != a[2])
                        throw new IOException("Backup does not match " + a[0]);
                    string tmp = dest + ".restore-" + Guid.NewGuid().ToString("N");
                    File.Copy(original, tmp);
                    if (File.Exists(dest))
                        File.Replace(tmp, dest, null);
                    else
                        File.Move(tmp, dest);
                }
                else if (File.Exists(dest))
                    File.Delete(dest);
            }

        Directory.Move(active, Combine(state, "closed-" + DateTime.UtcNow.Ticks));
    }

    public void ActivateAll()
    {
        RequireClosed();
        Recover();
        Preflight();
        Directory.CreateDirectory(active);
        try
        {
            if (Edition.Epic(root) == null)
            {
                var appid = Combine(active, "appid.txt");
                File.WriteAllText(appid, Choice.App(root), Encoding.ASCII);
                Activate("steam_appid.txt", appid);
            }

            foreach (var n in Chunks)
            {
                if (Hash(Staged(n)) != Expected(n))
                    throw new IOException("Open Settings and press Verify and repair.");
                Activate(n, Staged(n));
            }

            foreach (var n in Tables)
                Activate(n, Product(n + ".data"));
            SdkFolder = Sdk.Current();
            foreach (var n in Loader.Concat(Sdk.Extras))
                Activate(n, Sdk.Source(SdkFolder, n));
            var ini = Target("mods.ini");
            string cfg = Combine(active, "play.ini");
            File.WriteAllText(cfg, Sdk.Settings(File.Exists(ini) ? File.ReadAllText(ini) : ""), new UTF8Encoding(false));
            Activate("mods.ini", cfg);
            Activate("GlacierLink.dll", Combine(Content, @"mod\GlacierLink.dll"));
        }
        catch
        {
            Recover();
            throw;
        }
    }
}
