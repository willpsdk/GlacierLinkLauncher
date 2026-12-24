using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

static class Choice
{
    public const string Full = "1659040", Starter = "1847520";
    public static string Name(string app)
    {
        return app == Starter ? "Free starter pack" : "Full version";
    }

    static string Saved
    {
        get
        {
            return Path.Combine(Installation.AppDir, "version.txt");
        }
    }

    static bool Listed(string root, string app)
    {
        return root != null && File.Exists(Path.Combine(root, @"..\..\appmanifest_" + app + ".acf"));
    }

    public static string App(string root)
    {
        try
        {
            if (File.Exists(Saved))
            {
                string s = File.ReadAllText(Saved).Trim();
                if (s == Full || s == Starter)
                    return s;
            }

            return Listed(root, Starter) && !Listed(root, Full) ? Starter : Full;
        }
        catch (IOException)
        {
            return Full;
        }
        catch (UnauthorizedAccessException)
        {
            return Full;
        }
    }

    public static void Pick(string app)
    {
        if (app != Full && app != Starter)
            throw new ArgumentException(app);
        Directory.CreateDirectory(Installation.AppDir);
        File.WriteAllText(Saved, app, Encoding.ASCII);
    }

    public static bool Known(string root, string app)
    {
        if (app == Full || Listed(root, app))
            return true;
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\" + app))
                return key != null;
        }
        catch (System.Security.SecurityException)
        {
            return true;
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

    public static void Apply(ProcessStartInfo start, string app)
    {
        start.EnvironmentVariables["SteamAppId"] = app;
        start.EnvironmentVariables["SteamGameId"] = app;
    }
}
