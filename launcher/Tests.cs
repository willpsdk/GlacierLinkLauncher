using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Diagnostics;

class Tests
{
    public static int Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "GlacierCheck-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string log = Path.Combine(dir, "result.txt");
        try
        {
            Installation.AppDir = dir;
            Installation.Content = Path.Combine(dir, "test");
            Credentials.Test();
            Updates(dir);
            File.AppendAllText(log, "Update checks verified\n");
            var player = Path.Combine(dir, "player.dat");
            MainWindow.PreparePlayer(player);
            if (System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("player") != null && !Credentials.Check(File.ReadAllBytes(player)))
                throw new Exception("player setup");
            File.Delete(player);
            var actual = new Installation(Installation.Locate());
            Installation.CheckGame(actual.root);
            Installation.Extract();
            foreach (var name in Installation.Chunks)
                actual.Rebuild(name);
            string found = Path.Combine(dir, "found.rpkg"), big = Installation.Chunks[0];
            var pieces = Pieces.Build(actual.runtime, actual.Product(big), found, 4);
            if (pieces.Packed + pieces.Other != 0 || Installation.Hash(found) != File.ReadLines(actual.Product(big + ".map")).First() || actual.Expected(big) != Installation.Hash(found))
                throw new IOException("pieces found by name");
            File.Delete(found);
            File.AppendAllText(log, "Archive and both local GhostShared reconstructions verified\n");
            var fake = new Installation(Path.Combine(dir, "Fake"));
            string sdk = Sdks(dir);
            File.AppendAllText(log, "Mod loader updates verified\n");
            Directory.CreateDirectory(fake.retail);
            Directory.CreateDirectory(fake.runtime);
            string clean = Path.Combine(actual.root, "Simple Mod Framework");
            bool smf = Directory.Exists(clean);
            string settings = Path.Combine(fake.retail, "thumbs.dat");
            File.WriteAllText(settings, "the settings of another store");
            File.Copy(smf ? Path.Combine(clean, "cleanPackageDefinition.txt") : Path.Combine(actual.runtime, "packagedefinition.txt"), Path.Combine(fake.runtime, "packagedefinition.txt"));
            var ours = File.ReadAllLines(Installation.ServerFiles);
            if (ours.Length < 9)
                throw new IOException("server file list");
            foreach (var f in ours)
            {
                var old = Path.Combine(fake.server, f);
                Directory.CreateDirectory(Path.GetDirectoryName(old));
                File.WriteAllText(old, "old");
            }

            var kept = Path.Combine(fake.server, "package.json");
            File.WriteAllText(kept, "player");
            fake.Server();
            foreach (var f in ours)
                if (Installation.Hash(Path.Combine(fake.server, f)) != Installation.Hash(Path.Combine(Installation.Content, "server", f)))
                    throw new IOException("server file not updated: " + f);
            if (File.ReadAllText(kept) != "player")
                throw new IOException("a file of the player's was replaced");
            if (!fake.Installed())
                throw new IOException("Package incomplete");
            if (Outfits.Ready(actual.runtime, fake.server))
                throw new IOException("outfit pictures too early");
            fake.Pictures(actual.runtime);
            string pictures = Outfits.Folder(fake.server);
            if (!Outfits.Ready(actual.runtime, fake.server) || Directory.GetFiles(pictures, "*.png").Length < 150 || Directory.GetFiles(pictures, "*.pending").Length > 0)
                throw new IOException("outfit pictures");
            using (var one = (Bitmap)Image.FromFile(Directory.GetFiles(pictures, "*.png")[0]))
                if (one.GetPixel(0, 0).A != 0 || one.GetPixel(one.Width - 1, 0).A != 0)
                    throw new IOException("outfit picture has a box");
            File.AppendAllText(log, "Outfit pictures verified\n");
            string person = @"userdata\h3\users\someone.json", plain = File.ReadAllText(Path.Combine(fake.server, @"static\config.json"));
            File.WriteAllText(Path.Combine(fake.server, person), "first");
            File.WriteAllText(Path.Combine(fake.server, "glacierlink_server.log"), "log");
            fake.SecondServer();
            if (!Outfits.Ready(actual.runtime, fake.Second))
                throw new IOException("second server outfit pictures");
            Func<string, string> other = f => File.ReadAllText(Path.Combine(fake.Second, f));
            if (other(person) != "first" || !Directory.Exists(Path.Combine(fake.Second, @"userdata\h1\users")) || File.Exists(Path.Combine(fake.Second, "glacierlink_server.log")))
                throw new IOException("second server files");
            if (!plain.Contains("//localhost") || other(@"static\config.json") != plain.Replace("//localhost", "//127.0.0.2") || File.ReadAllText(Path.Combine(fake.server, @"static\config.json")) != plain)
                throw new IOException("second server address");
            foreach (var f in new[]
            {
                "serb.js",
                "node.exe"
            }

            )
                if (Installation.Hash(Path.Combine(fake.Second, f)) != Installation.Hash(Path.Combine(fake.server, f)))
                    throw new IOException("second server " + f);
            File.WriteAllText(Path.Combine(fake.Second, person), "second");
            File.WriteAllText(Path.Combine(fake.server, "package.json"), "player two");
            fake.SecondServer();
            if (other(person) != "second" || File.ReadAllText(Path.Combine(fake.server, person)) != "first" || other("package.json") != "player two")
                throw new IOException("second server update");
            var runtime = Path.Combine(fake.mods, @"GlacierLink\EOSSDK-Win64-Shipping.dll");
            File.Move(runtime, runtime + ".test");
            if (fake.Installed())
                throw new IOException("Missing runtime not detected");
            File.Move(runtime + ".test", runtime);
            fake.Preflight();
            fake.ActivateAll();
            if (File.ReadAllText(settings) != "the settings of another store")
                throw new IOException("the game's own settings file was changed");
            foreach (var n in Installation.Loader)
                if (Installation.Hash(Path.Combine(fake.retail, n)) != Installation.Hash(Path.Combine(sdk, n)))
                    throw new IOException(n);
            foreach (var n in Sdk.Extras)
                if (Installation.Hash(Path.Combine(fake.mods, n)) != Installation.Hash(Path.Combine(sdk, "mods", n)))
                    throw new IOException(n);
            if (File.ReadAllText(Path.Combine(fake.retail, "mods.ini")) != Sdk.Settings(""))
                throw new IOException("mods.ini");
            foreach (var n in Installation.Chunks)
                if (Installation.Hash(Path.Combine(fake.runtime, n)) != Installation.Hash(fake.Staged(n)))
                    throw new IOException(n);
            if (!File.Exists(Path.Combine(fake.mods, "GlacierLink.dll")))
                throw new IOException("activation");
            using (var self = Process.GetCurrentProcess())
            {
                Report.Reset();
                Report.Sample(self, 1);
                var report = File.ReadAllText(Report.Save(fake, self, 1, dir));
                if (!report.Contains("dinput8.dll") || !report.Contains("1s  ") || report.Contains("unavailable:"))
                    throw new IOException("startup report");
            }

            var system = Environment.SystemDirectory;
            using (var p = global::Start.WithLibrary(Path.Combine(system, "cmd.exe"), "/c exit 7", system, Path.Combine(system, "dbghelp.dll")))
            {
                if (!p.WaitForExit(20000) || p.ExitCode != 7)
                    throw new IOException("start with library");
            }

            File.AppendAllText(log, "Paused start with a loaded library verified\n");
            fake.Recover();
            fake.Preflight();
            if (File.ReadAllText(settings) != "the settings of another store")
                throw new IOException("the game's own settings file was not left alone");
            if (File.Exists(Path.Combine(fake.mods, "GlacierLink.dll")) || File.Exists(Path.Combine(fake.retail, "dinput8.dll")) || File.Exists(Path.Combine(fake.retail, "mods.ini")) || Sdk.Extras.Any(n => File.Exists(Path.Combine(fake.mods, n))))
                throw new IOException("restore");
            File.AppendAllText(log, "Activation, clean loader install, server staging and recovery verified\n");
            Editions(dir, actual, fake);
            File.AppendAllText(log, "Game check, Epic Games start and game report verified\n");
            Versions(dir, fake);
            File.AppendAllText(log, "Full version and free starter pack verified\n");
            Private();
            File.AppendAllText(log, "No setting for online play can be read in the launcher\n");
            using (var w = new MainWindow())
            using (var img = new Bitmap(w.Width, w.Height))
            {
                w.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                w.Location = new Point(-5000, -5000);
                w.Show();
                System.Windows.Forms.Application.DoEvents();
                w.DrawToBitmap(img, w.ClientRectangle);
                img.Save(Path.Combine(dir, "preview.png"));
                Seen(w, Path.Combine(dir, "seen.png"));
                foreach (var b in w.Controls.OfType<GlacierButton>())
                    using (var one = new Bitmap(b.Width, b.Height))
                    {
                        b.DrawToBitmap(one, b.ClientRectangle);
                        foreach (var at in new[]
                        {
                            new Point(0, 0),
                            new Point(b.Width - 1, 0),
                            new Point(0, b.Height - 1),
                            new Point(b.Width - 1, b.Height - 1)
                        }

                        )
                            if (Apart(one.GetPixel(at.X, at.Y), w.back.GetPixel(b.Left + at.X, b.Top + at.Y)) > 12)
                                throw new IOException("the picture is not behind " + b.Text + " " + at);
                        Centred(one, b.Text);
                    }

                if (w.Controls.OfType<System.Windows.Forms.Panel>().Any(c => !(c is Drawer)))
                    throw new IOException("a panel covers the picture");
                var cog = w.Controls.OfType<GlacierButton>().First(c => c.Text == "Settings");
                var play = w.Controls.OfType<GlacierButton>().First(c => c != cog);
                if (play.Width != cog.Width * 3 || play.Height != cog.Height)
                    throw new IOException("Play is not three times Settings");
                play.Face("Play", Look.Green, Look.Dark, Icons.Play);
                using (var one = new Bitmap(play.Width, play.Height))
                {
                    play.DrawToBitmap(one, play.ClientRectangle);
                    Centred(one, "Play icon");
                }

                var logos = w.Controls.OfType<Logo>().OrderBy(c => c.Left).ToArray();
                if (logos.Length != 2 || logos[0].Text != "Discord" || logos[0].Address != "https://discord.com" || logos[1].Text != "YouTube" || logos[1].Address != "https://www.youtube.com/@glacierlinkproject")
                    throw new IOException("logos");
                if (logos[0].Left < 0 || logos[0].Right > logos[1].Left || logos[1].Right > w.ClientSize.Width / 4 || cog.Left < w.ClientSize.Width / 2 || cog.Right > play.Left || play.Right > w.ClientSize.Width || logos.Any(c => c.Top < w.ClientSize.Height / 2))
                    throw new IOException("the logos are not at the bottom left or the buttons not at the right");
                Func<System.Windows.Forms.Control, System.Collections.Generic.IEnumerable<System.Windows.Forms.Control>> within = null;
                within = c => new[]
                {
                    c
                }.Concat(c.Controls.Cast<System.Windows.Forms.Control>().SelectMany(within));
                foreach (var c in within(w))
                    if (c.Font.Name != "Arial")
                        throw new IOException("another font: " + c.Text + " " + c.Font.Name);
                cog.PerformClick();
                if (logos.Any(c => !c.Visible || c.Bounds.IntersectsWith(w.Controls.OfType<Drawer>().First().Bounds)))
                    throw new IOException("the logos lie over the settings");
                for (int i = 0; i < 24; i++)
                {
                    System.Threading.Thread.Sleep(30);
                    System.Windows.Forms.Application.DoEvents();
                }

                w.DrawToBitmap(img, w.ClientRectangle);
                img.Save(Path.Combine(dir, "settings.png"));
                Seen(w, Path.Combine(dir, "seen-settings.png"));
                var panel = w.Controls.OfType<Drawer>().First();
                if (String.Join("|", panel.Controls.OfType<GlacierButton>().OrderBy(b => b.Top).Select(b => b.Text)) != "Full version|Free starter pack|Change folder|Verify and repair|Launch second instance|Back")
                    throw new IOException("settings buttons");
                Apart(panel);
                Func<string, GlacierButton> button = text => panel.Controls.OfType<GlacierButton>().First(b => b.Text == text);
                Func<string, bool> lit = text =>
                {
                    using (var one = new Bitmap(button(text).Width, button(text).Height))
                    {
                        button(text).DrawToBitmap(one, button(text).ClientRectangle);
                        return Apart(one.GetPixel(one.Width / 2, 3), Look.Green) < 13;
                    }
                };
                if (!lit("Full version") || lit("Free starter pack"))
                    throw new IOException("the version at the start");
                button("Free starter pack").PerformClick();
                if (!panel.Visible || lit("Full version") || !lit("Free starter pack") || Choice.App(actual.root) != Choice.Starter)
                    throw new IOException("free starter pack not chosen");
                for (int i = 0; i < 8; i++)
                {
                    System.Threading.Thread.Sleep(30);
                    System.Windows.Forms.Application.DoEvents();
                }

                Seen(w, Path.Combine(dir, "seen-starter.png"));
                button("Full version").PerformClick();
                if (!panel.Visible || !lit("Full version") || lit("Free starter pack") || Choice.App(actual.root) != Choice.Full)
                    throw new IOException("full version not chosen again");
                foreach (var b in panel.Controls.OfType<GlacierButton>())
                    using (var one = new Bitmap(b.Width, b.Height))
                    {
                        b.DrawToBitmap(one, b.ClientRectangle);
                        foreach (var at in new[]
                        {
                            new Point(0, 0),
                            new Point(b.Width - 1, 0),
                            new Point(0, b.Height - 1),
                            new Point(b.Width - 1, b.Height - 1)
                        }

                        )
                            if (Apart(one.GetPixel(at.X, at.Y), panel.BackColor) > 12)
                                throw new IOException("button edge " + b.Text + " " + at + " " + one.GetPixel(at.X, at.Y));
                        Centred(one, b.Text);
                    }
            }

            string stores = Edition.Manifests;
            try
            {
                Edition.Manifests = Path.Combine(dir, "epic");
                Directory.CreateDirectory(Edition.Manifests);
                File.WriteAllText(Path.Combine(Edition.Manifests, "1.item"), "{\"DisplayName\": \"HITMAN\", \"InstallLocation\": \"" + actual.root.Replace(@"\", @"\\") + "\", \"CatalogNamespace\": \"a\", \"CatalogItemId\": \"b\", \"AppName\": \"c\"}");
                using (var w = new MainWindow())
                {
                    w.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                    w.Location = new Point(-5000, -5000);
                    w.Show();
                    System.Windows.Forms.Application.DoEvents();
                    w.Controls.OfType<GlacierButton>().First(c => c.Text == "Settings").PerformClick();
                    var panel = w.Controls.OfType<Drawer>().First();
                    if (String.Join("|", panel.Controls.OfType<GlacierButton>().Where(b => b.Visible).OrderBy(b => b.Top).Select(b => b.Text)) != "Change folder|Verify and repair|Launch second instance|Back")
                        throw new IOException("settings buttons for Epic Games");
                    Apart(panel);
                    Seen(w, Path.Combine(dir, "seen-epic.png"));
                }
            }
            finally
            {
                Edition.Manifests = stores;
            }

            using (var w = new UpdateBox(new Updater.Release { Number = new Version(1, 4, 0, 0) }))
            using (var img = new Bitmap(w.Width, w.Height))
            {
                w.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
                w.Location = new Point(-5000, -5000);
                w.Show();
                System.Windows.Forms.Application.DoEvents();
                w.DrawToBitmap(img, new Rectangle(Point.Empty, w.Size));
                img.Save(Path.Combine(dir, "update.png"));
            }

            File.AppendAllText(log, "Ready\n");
            return 0;
        }
        catch (Exception e)
        {
            File.AppendAllText(log, e.ToString());
            return 1;
        }
    }

    static void Apart(System.Windows.Forms.Control panel)
    {
        var all = panel.Controls.Cast<System.Windows.Forms.Control>().Where(c => c.Visible).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            if (!panel.ClientRectangle.Contains(all[i].Bounds))
                throw new IOException("outside of the settings: " + all[i].Text);
            for (int k = 0; k < i; k++)
                if (all[i].Bounds.IntersectsWith(all[k].Bounds))
                    throw new IOException("on top of each other: " + all[i].Text + ", " + all[k].Text);
        }
    }

    static void Versions(string dir, Installation fake)
    {
        Action<bool, string> check = (ok, what) =>
        {
            if (!ok)
                throw new Exception("version: " + what);
        };
        string library = Path.Combine(dir, @"library\steamapps"), root = Path.Combine(library, @"common\HITMAN 3"), saved = Path.Combine(Installation.AppDir, "version.txt"), tag = Path.Combine(fake.retail, "steam_appid.txt");
        Directory.CreateDirectory(root);
        Func<string, string> manifest = app => Path.Combine(library, "appmanifest_" + app + ".acf");
        check(!File.Exists(saved) && Choice.App(null) == Choice.Full && Choice.App(root) == Choice.Full, "nothing known");
        File.WriteAllText(manifest("1847520"), "");
        check(Choice.App(root) == "1847520", "only the free starter pack installed");
        check(Choice.Known(root, Choice.Starter) && Choice.Known(root, Choice.Full), "installed in Steam");
        File.WriteAllText(manifest("1659040"), "");
        check(Choice.App(root) == "1659040", "both installed");
        Choice.Pick(Choice.Starter);
        check(Choice.App(root) == "1847520" && Choice.App(null) == "1847520", "free starter pack chosen");
        File.Delete(manifest("1659040"));
        Choice.Pick(Choice.Full);
        check(Choice.App(root) == "1659040", "full version chosen");
        foreach (var bad in new[]
        {
            "",
            "1",
            "starter",
            "16590401847520"
        }

        )
        {
            File.WriteAllText(saved, bad);
            check(Choice.App(root) == "1847520", "unreadable choice " + bad);
        }

        File.WriteAllText(saved, " 1659040\r\n");
        check(Choice.App(root) == "1659040", "choice with a line end");
        bool refused = false;
        try
        {
            Choice.Pick("236870");
        }
        catch (ArgumentException)
        {
            refused = true;
        }

        check(refused && Choice.App(root) == "1659040", "another game");
        string before = Edition.Manifests;
        try
        {
            Edition.Manifests = Path.Combine(dir, "none");
            foreach (var app in new[]
            {
                Choice.Full,
                Choice.Starter,
                Choice.Full
            }

            )
            {
                Choice.Pick(app);
                fake.ActivateAll();
                check(File.ReadAllText(tag) == app, "file for Steam " + app);
                var start = new ProcessStartInfo("x")
                {
                    UseShellExecute = false
                };
                Choice.Apply(start, Choice.App(fake.root));
                check(start.EnvironmentVariables["SteamAppId"] == app && start.EnvironmentVariables["SteamGameId"] == app, "start " + app);
                fake.Recover();
                check(!File.Exists(tag), "file for Steam taken back " + app);
            }
        }
        finally
        {
            Edition.Manifests = before;
        }

        File.Delete(saved);
    }

    static int Apart(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
    }

    static void Centred(Bitmap one, string text)
    {
        var fill = one.GetPixel(one.Width / 2, 3);
        int left = one.Width, right = -1, top = one.Height, bottom = -1;
        foreach (var at in new[]
        {
            new Point(one.Width / 2, 0),
            new Point(one.Width / 2, one.Height - 1),
            new Point(0, one.Height / 2),
            new Point(one.Width - 1, one.Height / 2)
        }

        )
            if (Apart(one.GetPixel(at.X, at.Y), fill) > 12)
                throw new IOException("a line around " + text + " " + at);
        for (int y = 4; y < one.Height - 4; y++)
            for (int x = 10; x < one.Width - 10; x++)
                if (Apart(one.GetPixel(x, y), fill) > 150)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }

        double across = (left + right) / 2.0 - (one.Width - 1) / 2.0, down = (top + bottom) / 2.0 - (one.Height - 1) / 2.0, most = text.IndexOfAny("gjpqy".ToCharArray()) < 0 ? 2.5 : 1;
        if (right < 0 || Math.Abs(across) > 1 || Math.Abs(down) > most)
            throw new IOException("text not in the middle: " + text + " " + across + " " + down);
    }

    static void Editions(string dir, Installation actual, Installation fake)
    {
        Action<bool, string> check = (ok, what) =>
        {
            if (!ok)
                throw new Exception("edition: " + what);
        };
        Func<string, string, string, string, string> item = (name, root, app, main) => "{\n\t\"FormatVersion\": 0,\n\t\"LaunchCommand\": \"-a \\\"b\\\"\",\n\t\"MainGameAppName\": \"" + main + "\",\n\t\"DisplayName\": \"" + name + "\",\n\t\"InstallLocation\": \"" + root.Replace(@"\", @"\\") + "\",\n\t\"CatalogNamespace\": \"abc123\",\n\t\"CatalogItemId\": \"def456\",\n\t\"AppName\": \"" + app + "\"\n}";
        const string title = "HITMAN World of Assassination", at = @"D:\Epic Games\HITMAN3";
        foreach (var main in new[]
        {
            "",
            "Some_App-1"
        }

        )
        {
            var s = Edition.Read(item(title, at, "Some_App-1", main));
            check(s != null && s.Root == at && s.Address == "com.epicgames.launcher://apps/abc123%3Adef456%3ASome_App-1?action=launch&silent=true", "address");
        }

        check(Edition.Read(item(title + " - Access Pass", at, "Extra", "Some_App-1")) == null, "added content");
        check(Edition.Read(item("Another game", @"D:\Epic Games\Other", "Other", "Other")) == null, "another game");
        foreach (var bad in new[]
        {
            "a&b",
            "a b",
            "",
            "../x",
            "a%3Ab",
            "a\nb",
            new string ('a', 81)
        }

        )
            check(Edition.Read(item(title, at, bad, "")) == null, "app name " + bad);
        foreach (var bad in new[]
        {
            "",
            "{",
            "null",
            "{\"AppName\": 5}"
        }

        )
            check(Edition.Read(bad) == null, "file " + bad);
        string before = Edition.Manifests, exe = Path.Combine(fake.retail, "HITMAN3.exe"), tag = Path.Combine(fake.retail, "steam_appid.txt");
        try
        {
            Edition.Manifests = Path.Combine(dir, "manifests");
            check(Edition.Epic() == null, "nothing installed");
            Directory.CreateDirectory(Edition.Manifests);
            File.WriteAllText(Path.Combine(Edition.Manifests, "1.item"), "{ broken");
            File.WriteAllText(Path.Combine(Edition.Manifests, "2.item"), item(title + " - Access Pass", fake.root, "Extra", "Some_App-1"));
            File.WriteAllText(Path.Combine(Edition.Manifests, "3.item"), item(title, fake.root, "Some_App-1", "Some_App-1"));
            check(Edition.Epic() == null, "listed, but not there");
            File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
            check(Edition.Epic() != null && Edition.Epic().App == "Some_App-1" && Edition.Epic(fake.root.ToUpperInvariant() + @"\") != null && Edition.Epic(actual.root) == null, "found");
            string why = "";
            try
            {
                Installation.CheckGame(fake.root);
            }
            catch (IOException e)
            {
                why = e.Message;
            }

            check(why.Contains("needs version 3.300.1"), "another exe: " + why);
            Func<int, string, string> answer = (result, text) =>
            {
                Edition.Set(fake.root, new Edition.Verdict { Result = result, Number = Edition.Version, Text = text });
                return Edition.Problem(fake.root);
            };
            check(answer(2, "") == "", "a usable Epic game");
            check(answer(0, "").Contains("could not be read"), "unreadable");
            string seen = answer(3, "places: 470 of 476 found, 6 missing\nserver places: login1 login2 address\n"), saved = Path.Combine(Installation.AppDir, "GlacierLink-game.txt");
            check(seen.Contains("(470 of 476, 3 of 6)") && File.Exists(saved), "unknown program: " + seen);
            File.Delete(saved);
            Edition.Manifests = Path.Combine(dir, "none");
            check(answer(2, "").Contains("does not list HITMAN"), "not from Epic");
            string away = Path.Combine(dir, "Away");
            Directory.CreateDirectory(Path.Combine(away, "Retail"));
            File.WriteAllText(Path.Combine(away, @"Retail\HITMAN3.exe"), "x");
            Edition.Manifests = Path.Combine(dir, "manifests2");
            Directory.CreateDirectory(Edition.Manifests);
            File.WriteAllText(Path.Combine(Edition.Manifests, "1.item"), item(title, away, "Some_App-1", ""));
            check(answer(2, "").Contains("another folder: " + away), "another folder");
            Edition.Manifests = Path.Combine(dir, "manifests");
            fake.ActivateAll();
            check(!File.Exists(tag) && File.Exists(Path.Combine(fake.mods, "GlacierLink.dll")), "files for Epic Games");
            fake.Recover();
            Edition.Manifests = Path.Combine(dir, "none");
            fake.ActivateAll();
            check(File.Exists(tag), "files for Steam");
            fake.Recover();
            check(!File.Exists(tag), "files for Steam taken back");
        }
        finally
        {
            Edition.Manifests = before;
            File.Delete(exe);
        }

        var v = Edition.Look(actual.root, true);
        check(v.Result == 1 && v.Usable && v.Number == Edition.Version && v.Text.Length > 1000 && Edition.Looked(actual.root), "the known build, result " + v.Result);
        string report = File.ReadAllText(Edition.Report(actual.root, dir));
        check(report.Contains(", result 1") && report.Contains("packagedefinition.txt  ") && report.Contains("library ") && report.Contains("lobby places: ") && report.Contains("network functions ("), "report");
        foreach (var personal in new[]
        {
            Environment.UserName,
            Environment.MachineName,
            actual.root,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        }

        )
            check(report.IndexOf(personal, StringComparison.OrdinalIgnoreCase) < 0, "something personal in the report");
    }

    static void Private()
    {
        var values = Credentials.Built();
        if (values == null)
            return;
        if (!Credentials.Valid(values))
            throw new Exception("player settings");
        var exe = System.Text.Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(System.Windows.Forms.Application.ExecutablePath));
        foreach (var v in values)
            foreach (var form in new[]
            {
                v,
                String.Join("\0", v.ToCharArray()),
                Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(v)).TrimEnd('=')
            }

            )
                if (v.Length >= 8 && exe.IndexOf(form, StringComparison.Ordinal) >= 0)
                    throw new Exception("a setting for online play can be read in the launcher");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    static void Seen(System.Windows.Forms.Form w, string file)
    {
        for (int i = 0; i < 8; i++)
        {
            System.Threading.Thread.Sleep(30);
            System.Windows.Forms.Application.DoEvents();
        }

        using (var img = new Bitmap(w.Width, w.Height))
        {
            using (var g = Graphics.FromImage(img))
            {
                var dc = g.GetHdc();
                PrintWindow(w.Handle, dc, 2);
                g.ReleaseHdc(dc);
            }

            img.Save(file);
        }
    }

    static int Find(byte[] d, byte[] what)
    {
        for (int i = 0; i <= d.Length - what.Length; i++)
        {
            int n = 0;
            while (n < what.Length && d[i + n] == what[n])
                n++;
            if (n == what.Length)
                return i;
        }

        return -1;
    }

    static string Sdks(string dir)
    {
        Action<bool, string> check = (ok, what) =>
        {
            if (!ok)
                throw new Exception("mod loader: " + what);
        };
        string own = Path.Combine(Installation.Content, "loader"), mod = Path.Combine(Installation.Content, @"mod\GlacierLink.dll"), box = Path.Combine(dir, "sdk"), dll = Path.Combine(box, "ZHMModSDK.dll");
        check(Sdk.Current() == own, "own");
        check(Sdk.Fits(own, mod), "own does not fit");
        var old = Sdk.Number(own);
        var next = new Version(old.Major, old.Minor, old.Build + 1, 0);
        var far = new Version(old.Major, old.Minor + 1, 0, 0);
        Directory.CreateDirectory(Path.Combine(box, "mods"));
        foreach (var n in Installation.Loader)
            File.Copy(Path.Combine(own, n), Path.Combine(box, n));
        foreach (var n in Sdk.Extras)
            File.Copy(Path.Combine(own, "mods", n), Path.Combine(box, "mods", n));
        var body = File.ReadAllBytes(dll);
        int at = Find(body, new byte[] { 0xbd, 4, 0xef, 0xfe });
        check(at > 0, "version place");
        Func<Version, byte[], string> pack = (v, data) =>
        {
            var copy = (byte[])data.Clone();
            BitConverter.GetBytes((v.Major << 16) | v.Minor).CopyTo(copy, at + 8);
            BitConverter.GetBytes((v.Build << 16) | v.Revision).CopyTo(copy, at + 12);
            File.WriteAllBytes(dll, copy);
            string zip = Path.Combine(dir, "sdk-" + Guid.NewGuid().ToString("N") + ".zip");
            System.IO.Compression.ZipFile.CreateFromDirectory(box, zip);
            return zip;
        };
        string good = pack(next, body);
        check(!Sdk.Install(good, far), "another version accepted");
        check(Sdk.Install(good, next) && Sdk.Current() == Path.Combine(dir, "sdk-" + Updater.Show(next)), "new version not used");
        string used = Sdk.Current(), part = Path.Combine(used, "mods", Sdk.Extras[0]);
        var kept = File.ReadAllBytes(part);
        File.WriteAllText(part, "x");
        check(Sdk.Current() == own, "changed file used");
        File.WriteAllBytes(part, kept);
        check(Sdk.Current() == used, "restored file not used");
        var broken = (byte[])body.Clone();
        string need = new Sdk.Library(mod).Needs.First(n => n.Contains("SignalOutputPin"));
        int place = Find(broken, System.Text.Encoding.ASCII.GetBytes(need + "\0"));
        check(place > 0, "needed name");
        broken[place + 2] ^= 1;
        var later = new Version(old.Major, old.Minor, old.Build + 2, 0);
        check(!Sdk.Install(pack(later, broken), later) && Sdk.Current() == used, "unfit version accepted");
        check(Sdk.Install(pack(far, body), far) && Sdk.Current() == used, "another line used");
        check(!Sdk.Refuse(own) && Sdk.Refuse(used) && Sdk.Current() == own, "refused version used");
        File.Delete(Path.Combine(dir, "sdk-refused.txt"));
        check(Sdk.Current() == used, "allowed again");
        check(Updater.TrustedUrl("https://github.com/OrfeasZ/ZHMModSDK/releases/download/v4.2.1/ZHMModSDK-Release.zip", Sdk.Repository, Sdk.Asset) && !Updater.TrustedUrl("https://github.com/OrfeasZ/ZHMModSDK/releases/download/v4.2.1/ZHMModSDK-Debug.zip", Sdk.Repository, Sdk.Asset), "address");
        string s = Sdk.Settings("");
        foreach (var line in new[]
        {
            "[sdk]",
            "disable_update_check = true",
            "shown_ui_toggle_warning = true",
            "crash_reporting = false",
            "[noclip]",
            "[nopause]",
            "[glacierlink]"
        }

        )
            check(s.Split('\n').Count(l => l.Trim() == line) == 1, "setting " + line);
        check(Sdk.Settings(s) == s, "settings change again");
        string theirs = Sdk.Settings("[freecam]\r\n\r\n[SDK]\r\nconsole_key = 0x29\r\ncrash_reporting = true\r\n[NoPause]\r\n");
        check(theirs.Contains("console_key = 0x29") && theirs.Contains("crash_reporting = true") && !theirs.Contains("crash_reporting = false") && !theirs.Contains("[nopause]") && theirs.IndexOf("disable_update_check") > theirs.IndexOf("[SDK]") && theirs.IndexOf("disable_update_check") < theirs.IndexOf("[NoPause]") && theirs.StartsWith("[freecam]"), "the player's settings");
        return used;
    }

    public static void Updates(string dir)
    {
        Action<bool, string> check = (ok, what) =>
        {
            if (!ok)
                throw new Exception("update: " + what);
        };
        Func<Action, bool> fails = work =>
        {
            try
            {
                work();
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        };
        Func<string, string, bool> newer = (a, b) => Updater.ParseVersion(a) > Updater.ParseVersion(b);
        check(newer("v1.4", "1.3") && newer("1.10", "1.9") && newer("v2", "1.99.99") && newer("1.3.1", "1.3"), "newer");
        check(!newer("v1.3", "1.3") && !newer("v1.3.0.0", "1.3") && !newer("1.2.9", "1.3"), "not newer");
        foreach (var bad in new[]
        {
            null,
            "",
            "v",
            "1.",
            "1.4-beta",
            "1.4 ",
            "1.4\n",
            "latest",
            "1.2.3.4.5",
            "99999999",
            "-1.4"
        }

        )
            check(Updater.ParseVersion(bad) == null, "tag " + bad);
        check(Updater.Show(Updater.ParseVersion("v1.4")) == "1.4" && Updater.Show(Updater.ParseVersion("1.4.2")) == "1.4.2", "version text");
        check(Updater.ParseVersion(Updater.Current) != null, "own version");
        check(Updater.Repository == "" || Updater.ValidRepository(Updater.Repository), "repository setting");
        const string repo = "some-owner/some.repo", url = "https://github.com/some-owner/some.repo/releases/download/v1.4/Glacier-Link-Launcher.exe";
        check(Updater.TrustedUrl(url, repo), "own address");
        foreach (var bad in new[]
        {
            null,
            "",
            "http" + url.Substring(5),
            url + "?x=1",
            url + "#x",
            url.Replace("github.com", "github.com.example.org"),
            url.Replace("github.com", "github.com:444"),
            url.Replace("github.com", "github.com@example.org"),
            url.Replace("some-owner", "other"),
            url.Replace("some.repo", "someXrepo"),
            url.Replace("Launcher.exe", "Other.exe"),
            url.Replace("v1.4/", "v1.4/../../"),
            url.Replace("releases/download", "raw/main")
        }

        )
            check(!Updater.TrustedUrl(bad, repo), "address " + bad);
        check(!Updater.TrustedUrl(url, "") && !Updater.ValidRepository("owner") && !Updater.ValidRepository("a/b/c") && !Updater.ValidRepository("a/b?c"), "repository name");
        string sha = new string ('a', 64);
        check(Updater.ParseDigest("sha256:" + sha.ToUpperInvariant()) == sha, "digest");
        foreach (var bad in new[]
        {
            null,
            "",
            sha,
            "sha512:" + sha,
            "sha256:" + sha + "a",
            "sha256:" + sha.Substring(1),
            "sha256:" + sha.Substring(1) + "g"
        }

        )
            check(Updater.ParseDigest(bad) == null, "digest " + bad);
        string json = "{\"tag_name\":\"v1.4\",\"draft\":false,\"prerelease\":false,\"body\":\"quotes \\\" and {braces}\",\"assets\":[{\"name\":\"notes.txt\",\"size\":5},{\"name\":\"Glacier-Link-Launcher.exe\",\"size\":135966720,\"digest\":\"sha256:" + sha + "\",\"browser_download_url\":\"" + url + "\"}]}";
        var r = Updater.Parse(json, repo, "1.3");
        check(r != null && r.Url == url && r.Sha256 == sha && r.Size == 135966720 && Updater.Show(r.Number) == "1.4", "release");
        check(Updater.Parse(json, repo, "1.4") == null && Updater.Parse(json, repo, "1.5") == null, "same or older release");
        check(Updater.Parse(json, "other/some.repo", "1.3") == null, "another repository");
        foreach (var bad in new[]
        {
            "",
            "[]",
            "null",
            "{",
            "<html>",
            "{}",
            "{\"tag_name\":7}",
            "{\"tag_name\":\"v9\",\"assets\":3}",
            "{\"tag_name\":\"v9\",\"assets\":[null,4]}",
            json.Replace("\"draft\":false", "\"draft\":true"),
            json.Replace("\"prerelease\":false", "\"prerelease\":true"),
            json.Replace("\"digest\"", "\"other\""),
            json.Replace("sha256:a", "sha256:"),
            json.Replace("135966720", "0"),
            json.Replace("135966720", "9999999999999"),
            json.Replace("Glacier-Link-Launcher.exe\",\"size", "Other.exe\",\"size")
        }

        )
            check(Updater.Parse(bad, repo, "1.3") == null, "answer " + bad);
        string box = Path.Combine(dir, "updater");
        Directory.CreateDirectory(box);
        string exe = Path.Combine(box, "Launcher.exe"), next = exe + ".update", old = exe + ".old";
        File.WriteAllText(next, "new");
        var good = new Updater.Release
        {
            Size = 3,
            Sha256 = Installation.Hash(next)
        };
        Updater.Verify(next, good);
        check(fails(() => Updater.Verify(next, new Updater.Release { Size = 3, Sha256 = sha })), "wrong checksum");
        check(fails(() => Updater.Verify(next, new Updater.Release { Size = 3 })), "missing checksum");
        check(fails(() => Updater.Verify(next, new Updater.Release { Size = 4, Sha256 = good.Sha256 })), "wrong size");
        File.WriteAllText(exe, "old");
        File.WriteAllText(old, "left over");
        Updater.Replace(exe, next, () => File.ReadAllText(exe) == "new" && File.ReadAllText(old) == "old");
        check(File.ReadAllText(exe) == "new" && !File.Exists(next), "replace");
        Updater.Clean(exe);
        check(!File.Exists(old) && File.Exists(exe), "clean up");
        File.WriteAllText(exe, "old");
        File.WriteAllText(next, "new");
        check(fails(() => Updater.Replace(exe, next, () => false)) && File.ReadAllText(exe) == "old" && !File.Exists(old), "roll back when the start fails");
        check(fails(() => Updater.Replace(exe, next, () =>
        {
            throw new IOException();
        })) && File.ReadAllText(exe) == "old" && !File.Exists(old), "roll back on an error");
        File.Delete(next);
        check(fails(() => Updater.Replace(exe, next, () => true)) && File.ReadAllText(exe) == "old" && !File.Exists(old), "roll back without a new file");
        Directory.Delete(box, true);
    }
}
