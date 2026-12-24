using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

static class Pieces
{
    public class Changed
    {
        public int Moved, Packed, Other;
        public readonly List<string> List = new List<string>();
    }

    class Entry
    {
        public ulong Id;
        public long At;
        public uint Stored;
        public byte[] What;
        public int Final
        {
            get
            {
                return BitConverter.ToInt32(What, 12);
            }
        }

        public int Length
        {
            get
            {
                int n = (int)(Stored & 0x3fffffff);
                return n == 0 ? Final : n;
            }
        }
    }

    class Pack
    {
        public string File;
        public int Chunk, Patch;
        public Dictionary<ulong, Entry> All = new Dictionary<ulong, Entry>();
    }

    class Name
    {
        public int Length, Chunk;
        public string Raw, Content;
    }

    class Choice
    {
        public Entry From;
        public string File;
        public long At;
        public int Length;
        public uint Stored;
        public byte[] What;
    }

    static readonly byte[] key =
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
    static string Short(byte[] data)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data), 0, 12).Replace("-", "").ToLowerInvariant();
    }

    static byte[] Content(byte[] raw, uint stored, int final)
    {
        var d = raw;
        if ((stored & 0x80000000) != 0)
        {
            d = (byte[])raw.Clone();
            for (int i = 0; i < d.Length; i++)
                d[i] ^= key[i & 7];
        }

        if ((stored & 0x3fffffff) == 0)
            return d;
        try
        {
            return Outfits.Unpack(d, final);
        }
        catch (IndexOutOfRangeException)
        {
            throw new InvalidDataException("package entry");
        }
        catch (ArgumentException)
        {
            throw new InvalidDataException("package entry");
        }
    }

    static List<Entry> Table(Stream f, bool patch, out long table, out long data)
    {
        var r = new BinaryReader(f);
        f.Position = 0;
        string kind = Encoding.ASCII.GetString(r.ReadBytes(4));
        if (kind != "2KPR" && kind != "GKPR")
            throw new InvalidDataException("package");
        int begin = kind == "2KPR" ? 13 : 4;
        f.Position = begin;
        uint count = r.ReadUInt32(), first = r.ReadUInt32(), second = r.ReadUInt32();
        table = begin + 12;
        if (patch)
            table += 4 + r.ReadUInt32() * 8L;
        data = table + first + second;
        if (count * 20L != first || data > f.Length)
            throw new InvalidDataException("package");
        f.Position = table;
        var a = r.ReadBytes((int)first);
        var b = r.ReadBytes((int)second);
        var all = new List<Entry>((int)count);
        for (int i = 0, p = 0; i < count; i++)
        {
            int size = 24 + BitConverter.ToInt32(b, p + 4);
            var what = new byte[size];
            Buffer.BlockCopy(b, p, what, 0, size);
            p += size;
            all.Add(new Entry { Id = BitConverter.ToUInt64(a, i * 20), At = BitConverter.ToInt64(a, i * 20 + 8), Stored = BitConverter.ToUInt32(a, i * 20 + 16), What = what });
        }

        return all;
    }

    static byte[] Take(Dictionary<string, FileStream> open, string file, long at, int length)
    {
        FileStream f;
        if (!open.TryGetValue(file, out f))
            open[file] = f = File.OpenRead(file);
        if (at < 0 || at + length > f.Length)
            throw new InvalidDataException("package entry");
        f.Position = at;
        var d = new byte[length];
        int n = 0;
        while (n < length)
        {
            int got = f.Read(d, n, length - n);
            if (got <= 0)
                throw new InvalidDataException("package entry");
            n += got;
        }

        return d;
    }

    public static Changed Build(string runtime, string product, string output, int patches)
    {
        var changed = new Changed();
        var open = new Dictionary<string, FileStream>();
        var names = File.ReadAllLines(product + ".names").Where(l => l != "").Select(l => l.Split(' ')).ToDictionary(x => Convert.ToUInt64(x[0], 16), x => new Name { Length = int.Parse(x[1]), Raw = x[2], Content = x[3], Chunk = int.Parse(x[4]) });
        var lines = File.ReadAllLines(product + ".map").Skip(1).Where(l => l != "").Select(l => l.Split(' ')).ToArray();
        string delta = product + ".delta";
        try
        {
            long table, start;
            List<Entry> entries;
            var head = Take(open, delta, 0, int.Parse(lines[0][2]));
            using (var m = new MemoryStream(head))
                entries = Table(m, true, out table, out start);
            var packs = new List<Pack>();
            foreach (string file in Directory.GetFiles(runtime, "chunk*.rpkg"))
            {
                var m = Regex.Match(Path.GetFileName(file), @"^chunk([0-9]+)(?:patch([0-9]+))?\.rpkg$", RegexOptions.IgnoreCase);
                if (!m.Success)
                    continue;
                int patch = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
                if (patch > patches || new FileInfo(file).Length < 0x40)
                    continue;
                var pack = new Pack
                {
                    File = file,
                    Chunk = int.Parse(m.Groups[1].Value),
                    Patch = patch
                };
                long x, y;
                using (var f = File.OpenRead(file))
                    foreach (var e in Table(f, m.Groups[2].Success, out x, out y))
                        if (names.ContainsKey(e.Id))
                            pack.All[e.Id] = e;
                packs.Add(pack);
            }

            var starts = new long[lines.Length];
            long at = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                starts[i] = at;
                at += long.Parse(lines[i][2]);
            }

            var choices = new Dictionary<Entry, Choice>();
            foreach (var e in entries)
            {
                Name name;
                if (!names.TryGetValue(e.Id, out name))
                {
                    int i = Array.BinarySearch(starts, e.At);
                    if (i < 0)
                        i = ~i - 1;
                    while (i + 1 < starts.Length && starts[i + 1] <= e.At)
                        i++;
                    if (e.Length > 0 && (lines[i][0] != "delta" || e.At + e.Length > starts[i] + long.Parse(lines[i][2])))
                        throw new InvalidDataException("package map");
                    choices[e] = new Choice
                    {
                        From = e,
                        File = delta,
                        At = long.Parse(lines[i][1]) + e.At - starts[i],
                        Length = e.Length,
                        Stored = e.Stored,
                        What = e.What
                    };
                    continue;
                }

                var there = packs.Where(p => p.All.ContainsKey(e.Id)).OrderByDescending(p => p.Chunk == name.Chunk).ThenByDescending(p => p.Patch).ToArray();
                if (there.Length == 0)
                    throw new IOException("HITMAN is not fully installed (piece " + e.Id.ToString("X16") + " of chunk" + name.Chunk + " is missing). Install all of its content first.");
                Choice take = null, same = null, other = null;
                foreach (var p in there)
                {
                    var g = p.All[e.Id];
                    byte[] raw, content;
                    try
                    {
                        raw = Take(open, p.File, g.At, g.Length);
                    }
                    catch (InvalidDataException)
                    {
                        continue;
                    }

                    if (g.Length == name.Length && g.Stored == e.Stored && Short(raw) == name.Raw)
                    {
                        take = new Choice
                        {
                            From = e,
                            File = p.File,
                            At = g.At,
                            Length = g.Length,
                            Stored = g.Stored,
                            What = e.What
                        };
                        break;
                    }

                    if (same != null)
                        continue;
                    try
                    {
                        content = Content(raw, g.Stored, g.Final);
                    }
                    catch (InvalidDataException)
                    {
                        continue;
                    }

                    if (Short(content) == name.Content)
                        same = new Choice
                        {
                            From = e,
                            File = p.File,
                            At = g.At,
                            Length = g.Length,
                            Stored = g.Stored,
                            What = e.What
                        };
                    else if (other == null)
                    {
                        other = new Choice
                        {
                            From = e,
                            File = p.File,
                            At = g.At,
                            Length = g.Length,
                            Stored = g.Stored,
                            What = g.What
                        };
                    }
                }

                if (take != null)
                    changed.Moved++;
                else if (same != null)
                {
                    take = same;
                    changed.Packed++;
                }
                else if (other != null && BitConverter.ToUInt32(other.What, 0) == BitConverter.ToUInt32(e.What, 0))
                {
                    take = other;
                    changed.Other++;
                    changed.List.Add(e.Id.ToString("X16") + " " + Path.GetFileName(other.File) + " " + other.Length + " instead of " + name.Length);
                }
                else
                    throw new IOException("A game file is damaged (piece " + e.Id.ToString("X16") + " of chunk" + name.Chunk + "). Verify HITMAN in Steam or Epic Games.");
                choices[e] = take;
            }

            var what = entries.SelectMany(e => choices[e].What).ToArray();
            long write = table + entries.Count * 20L + what.Length;
            var places = new byte[entries.Count * 20];
            var order = entries.Select((e, i) => new { e, i }).OrderBy(x => x.e.At).ToArray();
            foreach (var x in order)
            {
                var c = choices[x.e];
                Buffer.BlockCopy(BitConverter.GetBytes(x.e.Id), 0, places, x.i * 20, 8);
                Buffer.BlockCopy(BitConverter.GetBytes(write), 0, places, x.i * 20 + 8, 8);
                Buffer.BlockCopy(BitConverter.GetBytes(c.Stored), 0, places, x.i * 20 + 16, 4);
                write += c.Length;
            }

            Buffer.BlockCopy(BitConverter.GetBytes(what.Length), 0, head, (head[0] == (byte)'2' ? 13 : 4) + 8, 4);
            using (var o = File.Create(output))
            {
                o.Write(head, 0, (int)table);
                o.Write(places, 0, places.Length);
                o.Write(what, 0, what.Length);
                foreach (var x in order)
                {
                    var c = choices[x.e];
                    if (c.Length == 0)
                        continue;
                    var d = Take(open, c.File, c.At, c.Length);
                    o.Write(d, 0, d.Length);
                }
            }

            return changed;
        }
        finally
        {
            foreach (var f in open.Values)
                f.Dispose();
        }
    }
}
