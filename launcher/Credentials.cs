using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Diagnostics;

class Window : Form
{
    protected static Color Ink = Color.FromArgb(24, 24, 24), Grey = Color.FromArgb(150, 150, 150), Ice = Color.FromArgb(186, 214, 48);
    protected Window(int w, int h)
    {
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(w, h);
        BackColor = Ink;
        ForeColor = Color.White;
        Font = Look.Type(9.5f);
        Text = "GlacierLink";
        DoubleBuffered = true;
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
    }

    protected Label LabelAt(string t, int x, int y, int w, int h, float sz, Color c, bool bold = false)
    {
        Label l = new Words
        {
            Text = t,
            AutoSize = false,
            Location = new Point(x, y),
            Size = new Size(w, h),
            ForeColor = c,
            BackColor = Color.Transparent,
            Font = Look.Type(sz, bold),
            UseMnemonic = false
        };
        Controls.Add(l);
        return l;
    }

    protected Button Btn(string t, int x, int y, int w, int h, bool main, EventHandler click)
    {
        var b = new GlacierButton
        {
            Bounds = new Rectangle(x, y, w, h),
            Font = Look.Type(9.5f, true)
        };
        b.Face(t, main ? Ice : Color.FromArgb(52, 52, 52), main ? Ink : Color.White);
        b.Click += click;
        Controls.Add(b);
        return b;
    }
}

class Credentials : Window
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GlacierLink");
    public static readonly string FileName = Path.Combine(Dir, "eos.dat");
    static readonly string[] Keys =
    {
        "Product ID",
        "Sandbox ID",
        "Deployment ID",
        "Client ID",
        "Client secret"
    };
    TextBox[] boxes = new TextBox[5];
    Label info;
    public Credentials() : base(552, 559)
    {
        Text = "Epic settings";
        LabelAt("Epic settings", 27, 40, 500, 49, 20, Color.White, true);
        LabelAt("Paste Epic’s C++ header or fill in all five fields. Saving encrypts the values for this Windows account.", 28, 105, 496, 58, 10, Grey);
        for (int i = 0; i < 5; i++)
        {
            int y = 172 + 44 * i;
            LabelAt(Keys[i], 28, y + 4, 140, 30, 10, Color.White, true);
            boxes[i] = new TextBox
            {
                Location = new Point(176, y),
                Width = 344,
                Font = Look.Type(11),
                MaxLength = 511,
                BackColor = Color.FromArgb(40, 40, 40),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true,
                ShortcutsEnabled = true
            };
            Controls.Add(boxes[i]);
        }

        Btn("Paste Epic header", 28, 401, 184, 39, false, PasteHeader);
        Btn("Clear fields", 224, 401, 132, 39, false, delegate
        {
            foreach (var b in boxes)
                b.Clear();
            info.Text = "";
        });
        info = LabelAt(File.Exists(FileName) ? "Already saved. Leave blank to keep your current settings." : "Use the same client and deployment for both PCs.", 28, 452, 496, 43, 9, Grey);
        Btn("Cancel", 28, 497, 128, 42, false, delegate
        {
            Close();
        });
        AcceptButton = Btn("Save privately", 171, 497, 349, 42, true, SaveLocal);
    }

    public static bool Valid(string[] values)
    {
        return values.Length == 5 && values.All(x => x.Length > 0 && x.Length < 511 && x.All(c => c >= 33 && c <= 126 && c != '"'));
    }

    static string[] Parse(string text)
    {
        string[] vals = new string[5];
        foreach (string line in text.Split('\n'))
        {
            string s = line.Trim();
            if (s.StartsWith("//") || s.StartsWith("/*"))
                continue;
            int a = s.IndexOf('"'), b = s.LastIndexOf('"');
            if (a < 0 || b <= a)
                continue;
            string name = Regex.Replace(s.Substring(0, a).ToLowerInvariant(), "[^a-z0-9]", "");
            for (int i = 0; i < Keys.Length; i++)
            {
                string key = Keys[i].Replace(" ", "").ToLowerInvariant();
                if (name.EndsWith(key) || name.EndsWith(key + "l"))
                    vals[i] = s.Substring(a + 1, b - a - 1);
            }
        }

        if (vals.Any(x => x == null) || !Valid(vals))
            throw new FormatException();
        return vals;
    }

    void PasteHeader(object sender, EventArgs e)
    {
        try
        {
            var values = Parse(Clipboard.GetText());
            for (int i = 0; i < 5; i++)
                boxes[i].Text = values[i];
            info.Text = "All five fields recognised. Save to confirm. Clear your clipboard after pasting.";
        }
        catch
        {
            info.Text = "Could not read all five values. Paste the full Epic header or use the individual fields.";
        }
    }

    public static string[] Built()
    {
        using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("player"))
        {
            if (s == null)
                return null;
            var data = new byte[s.Length];
            int at = 0, n;
            while (at < data.Length && (n = s.Read(data, at, data.Length - at)) > 0)
                at += n;
            return Open(data);
        }
    }

    static byte[] Key()
    {
        using (var sha = SHA256.Create())
            return sha.ComputeHash(Encoding.ASCII.GetBytes("GlacierLink/player/" + BuildInfo.Bundle));
    }

    public static byte[] Seal(string[] vals)
    {
        using (var aes = Aes.Create())
        {
            aes.Key = Key();
            aes.GenerateIV();
            byte[] raw = Encoding.ASCII.GetBytes(String.Join("\n", vals));
            using (var e = aes.CreateEncryptor())
                return aes.IV.Concat(e.TransformFinalBlock(raw, 0, raw.Length)).ToArray();
        }
    }

    public static string[] Open(byte[] data)
    {
        byte[] raw = null;
        try
        {
            using (var aes = Aes.Create())
            {
                aes.Key = Key();
                aes.IV = data.Take(16).ToArray();
                using (var d = aes.CreateDecryptor())
                {
                    raw = d.TransformFinalBlock(data, 16, data.Length - 16);
                    return Encoding.ASCII.GetString(raw).Split('\n');
                }
            }
        }
        catch (CryptographicException)
        {
            return new string[0];
        }
        catch (ArgumentException)
        {
            return new string[0];
        }
        finally
        {
            if (raw != null)
                Array.Clear(raw, 0, raw.Length);
        }
    }

    public static byte[] Protect(string[] vals)
    {
        if (!Valid(vals))
            throw new FormatException();
        byte[] raw = Encoding.ASCII.GetBytes(String.Join("\n", vals));
        try
        {
            return ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
        }
        finally
        {
            Array.Clear(raw, 0, raw.Length);
        }
    }

    public static bool Check(byte[] data)
    {
        byte[] raw = null;
        try
        {
            raw = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
            return Valid(Encoding.ASCII.GetString(raw).Split('\n'));
        }
        catch
        {
            return false;
        }
        finally
        {
            if (raw != null)
                Array.Clear(raw, 0, raw.Length);
        }
    }

    public static bool Ready()
    {
        try
        {
            return File.Exists(FileName) && Check(File.ReadAllBytes(FileName));
        }
        catch
        {
            return false;
        }
    }

    void SaveLocal(object sender, EventArgs args)
    {
        string[] vals = boxes.Select(x => x.Text.Trim()).ToArray();
        if (!Valid(vals))
        {
            info.Text = "Check all five fields for missing values, spaces or quotation marks.";
            return;
        }

        try
        {
            Directory.CreateDirectory(Dir);
            string tmp = FileName + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tmp, Protect(vals));
            if (!Check(File.ReadAllBytes(tmp)))
                throw new IOException();
            if (File.Exists(FileName))
                File.Replace(tmp, FileName, FileName + "." + DateTime.UtcNow.Ticks + ".bak");
            else
                File.Move(tmp, FileName);
            foreach (var b in boxes)
                b.Clear();
            DialogResult = DialogResult.OK;
            Close();
        }
        catch
        {
            info.Text = "Windows could not save your encrypted settings. Check folder access.";
        }
    }

    public static void Test()
    {
        string header = String.Join("\n", Keys.Select(k => "#define EOS_" + k.Replace(" ", "_").ToUpperInvariant() + " \"test-value\""));
        if (!Check(Protect(Parse(header))))
            throw new Exception();
        var sealedUp = Seal(Parse(header));
        if (!Open(sealedUp).SequenceEqual(Parse(header)) || Encoding.ASCII.GetString(sealedUp).Contains("test-value"))
            throw new Exception("sealing");
        sealedUp[sealedUp.Length - 1] ^= 1;
        if (Valid(Open(sealedUp)) && Open(sealedUp).SequenceEqual(Parse(header)))
            throw new Exception("sealing");
        if (Open(new byte[3]).Length != 0 || Open(new byte[0]).Length != 0)
            throw new Exception("sealing");
    }
#if PRIVATE_BOX
    [STAThread] static int Main(string[] a){
        if(a.Contains("--test")){Test();return 0;}
        Application.EnableVisualStyles();Application.Run(new Credentials());return 0;
    }
#endif
}
