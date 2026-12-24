using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

static class Report
{
    static readonly List<string> history = new List<string>();
    static readonly HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public static void WriteDiagnostic(string path, string text)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            using (var writer = new StreamWriter(stream, Encoding.UTF8))
                writer.Write(text);
        }

        try
        {
            if (File.Exists(path))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unsafe report destination.");
                File.Replace(temp, path, null);
            }
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static void Reset()
    {
        history.Clear();
        known.Clear();
    }

    public static void Sample(Process p, double seconds)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Action<string> add = t =>
        {
            if (known.Add(t))
                history.Add((int)seconds + "s  " + t);
        };
        try
        {
            p.Refresh();
            if (p.MainWindowTitle != "")
                add("game window present");
            foreach (ProcessModule m in p.Modules)
            {
                if (!m.FileName.StartsWith(windows, StringComparison.OrdinalIgnoreCase) || m.ModuleName.Equals("dinput8.dll", StringComparison.OrdinalIgnoreCase))
                    add(m.ModuleName);
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    public static string Save(Installation game, Process child, double seconds, string folder = null)
    {
        var r = new StringBuilder();
        Action<string> line = t => r.AppendLine(t);
        Action<string, Action> part = (title, work) =>
        {
            line("");
            line("== " + title);
            try
            {
                work();
            }
            catch (Exception e)
            {
                line("unavailable: " + e.GetType().Name);
            }
        };
        line("Glacier Link launcher " + Updater.Current + " startup report, " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
        line("Windows " + Environment.OSVersion.Version + ", language " + CultureInfo.CurrentCulture.Name);
        line("Version: " + (Edition.Epic(game.root) != null ? "Epic Games" : Choice.Name(Choice.App(game.root)) + ", Steam"));
        line("Seconds since start: " + (int)seconds + ", started process " + child.Id + (child.HasExited ? " (exited)" : " (running)"));
        part("Loaded by the started game", () =>
        {
            foreach (var t in history)
                line(t);
        });
        part("Session files", () =>
        {
            var files = Installation.Loader.Select(n => Path.Combine(game.retail, n)).Concat(new[] { Path.Combine(game.retail, "mods.ini"), Path.Combine(game.retail, "thumbs.dat"), Path.Combine(game.retail, "steam_appid.txt"), Path.Combine(game.mods, "GlacierLink.dll"), Path.Combine(game.runtime, "packagedefinition.txt") }).Concat(Installation.Chunks.Select(n => Path.Combine(game.runtime, n)));
            foreach (var f in files)
                line(File.Exists(f) ? Path.GetFileName(f) + "  " + new FileInfo(f).Length + "  " + Installation.Hash(f).Substring(0, 16) : Path.GetFileName(f) + "  MISSING");
        });
        part("Libraries in the game folder", () =>
        {
            foreach (var f in Directory.GetFiles(game.retail, "*.dll"))
                line(Path.GetFileName(f));
        });
        part("HITMAN processes", () =>
        {
            foreach (var p in Process.GetProcessesByName("HITMAN3"))
                using (p)
                {
                    try
                    {
                        line("process " + p.Id);
                        foreach (ProcessModule m in p.Modules)
                        {
                            var name = m.ModuleName.ToLowerInvariant();
                            if (name == "dinput8.dll" || name == "zhmmodsdk.dll" || name == "glacierlink.dll" || name == "dxgi.dll" || (m.FileName.StartsWith(game.root, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".dll")))
                                line("  " + m.ModuleName);
                        }
                    }
                    catch (Exception e)
                    {
                        line("process " + p.Id + ": " + e.GetType().Name);
                    }
                }
        });
        var path = Path.Combine(folder ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "GlacierLink-report.txt");
        WriteDiagnostic(path, r.ToString());
        return path;
    }
}
