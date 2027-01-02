using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Cure.Core;

namespace Cure.Publish;

/// <summary>The glibc a server must have, and what makes it so.</summary>
public sealed record GlibcNeed(Version Version, string File, IReadOnlyList<string> Symbols)
{
    /// <summary>"Api needs fmod": the file and at most three of the functions.</summary>
    public string Why
    {
        get
        {
            if (Symbols.Count == 0) return File;
            var names = string.Join(", ", Symbols.Take(3)) + (Symbols.Count > 3 ? ", ..." : "");
            return L.T($"{File} needs {names}", $"{File} butuh {names}");
        }
    }
}

/// <summary>
/// What a folder of files needs. <see cref="Unreadable"/> names Linux files whose need could not be read:
/// with one of those in the folder, <see cref="Need"/> is not the whole answer.
/// </summary>
public sealed record GlibcScan(GlibcNeed? Need, IReadOnlyList<string> Unreadable);

/// <summary>
/// Reads from the Linux files themselves which glibc they ask for. The loader refuses to start a program
/// whose version table names a glibc newer than the one on the machine, so that table is the real answer;
/// the version on the build machine is not.
/// </summary>
public static class Glibc
{
    /// <summary>"2.36", two numbers as glibc itself writes them. Nothing else is accepted.</summary>
    public static bool TryParse(string? text, out Version version)
    {
        version = new Version(0, 0);
        var parts = text?.Split('.');
        if (parts is not { Length: 2 }
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor)
            || major != 2) return false;
        version = new Version(major, minor);
        return true;
    }

    public static GlibcScan Scan(string directory)
    {
        GlibcNeed? highest = null;
        var unreadable = new List<string>();
        foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            // Debug symbols never run.
            if (path.EndsWith(".dbg", StringComparison.OrdinalIgnoreCase)) continue;
            var name = Path.GetRelativePath(directory, path).Replace('\\', '/');
            try
            {
                using var file = File.OpenRead(path);
                if (!ElfFile.IsElf(file)) continue;
                if (Highest(ElfFile.ReadVersionNeeds(file), name) is { } need && (highest is null || need.Version > highest.Version)) highest = need;
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                unreadable.Add(name);
            }
        }
        return new GlibcScan(highest, unreadable);
    }

    public static GlibcNeed? Highest(IReadOnlyList<ElfVersionNeed> needs, string file)
    {
        var known = needs.Select(n => (Version: VersionOf(n.Name), n.Symbols)).Where(n => n.Version is not null).ToList();
        if (known.Count == 0) return null;
        var top = known.Max(n => n.Version)!;
        return new GlibcNeed(top, file, known.Where(n => n.Version == top).SelectMany(n => n.Symbols).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList());
    }

    /// <summary>GLIBC_2.2.5 and the like. The ABI marker for packed relocations arrived with glibc 2.36.</summary>
    private static Version? VersionOf(string name)
    {
        const string prefix = "GLIBC_";
        if (name == "GLIBC_ABI_DT_RELR") return new Version(2, 36);
        return name.StartsWith(prefix, StringComparison.Ordinal) && Version.TryParse(name.AsSpan(prefix.Length), out var v) ? v : null;
    }
}

/// <summary>One version a file asks of a library, and the functions it asks for in that version.</summary>
public sealed record ElfVersionNeed(string Library, string Name, IReadOnlyList<string> Symbols);

/// <summary>
/// The few parts of a 64-bit little-endian ELF file that say which library versions it needs. Every offset
/// comes from the file, so each one is checked against the file's length before it is used; a file that
/// does not add up throws <see cref="InvalidDataException"/>.
/// </summary>
public static class ElfFile
{
    private const uint Dynamic = 6, SymbolTable = 11, VersionNeeds = 0x6ffffffe, VersionIndexes = 0x6fffffff;
    private const int MaxTable = 64 * 1024 * 1024, MaxNeeds = 10_000;

    private readonly record struct Section(uint Type, ulong Offset, ulong Size, uint Link);

    public static bool IsElf(Stream file)
    {
        Span<byte> magic = stackalloc byte[4];
        file.Position = 0;
        return file.ReadAtLeast(magic, 4, throwOnEndOfStream: false) == 4 && magic.SequenceEqual("\u007fELF"u8);
    }

    /// <summary>The libraries the loader looks for before the program starts. A static file names none.</summary>
    public static IReadOnlyList<string> ReadLibraries(Stream file)
    {
        const ulong end = 0, needed = 1;
        var sections = Sections(file);
        if (Find(sections, Dynamic) is not { } table) return Array.Empty<string>();
        var strings = Linked(file, sections, table);
        var data = Read(file, table);
        var found = new SortedSet<string>(StringComparer.Ordinal);
        for (int at = 0; at <= data.Length - 16; at += 16)
        {
            ulong kind = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at));
            if (kind == end) break;
            if (kind != needed) continue;
            ulong name = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(at + 8));
            if (name > uint.MaxValue) throw new InvalidDataException("a name lies outside the string table");
            found.Add(Text(strings, (uint)name));
        }
        return found.ToList();
    }

    public static IReadOnlyList<ElfVersionNeed> ReadVersionNeeds(Stream file)
    {
        var sections = Sections(file);

        // A statically linked file has no such table: it needs no library at all.
        if (Find(sections, VersionNeeds) is not { } needs) return Array.Empty<ElfVersionNeed>();
        var symbols = SymbolsByVersion(file, sections);
        var strings = Linked(file, sections, needs);
        var data = Read(file, needs);

        var result = new List<ElfVersionNeed>();
        int at = 0;
        while (true)
        {
            var need = Slice(data, at, 16);
            int libraries = BinaryPrimitives.ReadUInt16LittleEndian(need[2..]);
            string library = Text(strings, BinaryPrimitives.ReadUInt32LittleEndian(need[4..]));
            int aux = Forward(at, BinaryPrimitives.ReadUInt32LittleEndian(need[8..]), data.Length);
            for (int i = 0; i < libraries; i++)
            {
                if (result.Count == MaxNeeds) throw new InvalidDataException("the version table is too long to be real");
                var one = Slice(data, aux, 16);
                int index = BinaryPrimitives.ReadUInt16LittleEndian(one[6..]) & 0x7fff;
                result.Add(new ElfVersionNeed(library, Text(strings, BinaryPrimitives.ReadUInt32LittleEndian(one[8..])),
                    symbols.TryGetValue(index, out var names) ? names : Array.Empty<string>()));
                uint nextAux = BinaryPrimitives.ReadUInt32LittleEndian(one[12..]);
                if (nextAux == 0) break;
                aux = Forward(aux, nextAux, data.Length);
            }
            uint next = BinaryPrimitives.ReadUInt32LittleEndian(need[12..]);
            if (next == 0) return result;
            at = Forward(at, next, data.Length);
        }
    }

    private static Section[] Sections(Stream file)
    {
        var header = Read(file, 0, 64);
        if (header[4] != 2 || header[5] != 1) throw new InvalidDataException("not a 64-bit little-endian ELF file");
        ulong table = BinaryPrimitives.ReadUInt64LittleEndian(header.AsSpan(40));
        int entry = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(58)), count = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(60));
        // Without section headers nothing can be said, and "needs nothing" would be a guess.
        if (table == 0 || count == 0 || entry < 64) throw new InvalidDataException("no section headers");

        var raw = Read(file, table, (ulong)entry * (ulong)count);
        var sections = new Section[count];
        for (int i = 0; i < count; i++)
        {
            var s = raw.AsSpan(i * entry, 64);
            sections[i] = new Section(
                BinaryPrimitives.ReadUInt32LittleEndian(s[4..]), BinaryPrimitives.ReadUInt64LittleEndian(s[24..]),
                BinaryPrimitives.ReadUInt64LittleEndian(s[32..]), BinaryPrimitives.ReadUInt32LittleEndian(s[40..]));
        }
        return sections;
    }

    private static Dictionary<int, IReadOnlyList<string>> SymbolsByVersion(Stream file, Section[] sections)
    {
        var found = new Dictionary<int, IReadOnlyList<string>>();
        if (Find(sections, SymbolTable) is not { } table || Find(sections, VersionIndexes) is not { } versions) return found;
        var strings = Linked(file, sections, table);
        var symbols = Read(file, table);
        var indexes = Read(file, versions);
        for (int i = 0; i < Math.Min(symbols.Length / 24, indexes.Length / 2); i++)
        {
            // Only names that come from elsewhere: section index 0 means undefined here.
            if (BinaryPrimitives.ReadUInt16LittleEndian(symbols.AsSpan(i * 24 + 6)) != 0) continue;
            int index = BinaryPrimitives.ReadUInt16LittleEndian(indexes.AsSpan(i * 2)) & 0x7fff;
            string name = Text(strings, BinaryPrimitives.ReadUInt32LittleEndian(symbols.AsSpan(i * 24)));
            if (index < 2 || name.Length == 0) continue;
            if (!found.TryGetValue(index, out var names)) found[index] = names = new List<string>();
            ((List<string>)names).Add(name);
        }
        return found;
    }

    private static Section? Find(Section[] sections, uint type)
    {
        foreach (var s in sections)
            if (s.Type == type) return s;
        return null;
    }

    private static byte[] Linked(Stream file, Section[] sections, Section from) =>
        from.Link < sections.Length ? Read(file, sections[from.Link]) : throw new InvalidDataException("a section points outside the file");

    private static byte[] Read(Stream file, Section section) => Read(file, section.Offset, section.Size);

    private static byte[] Read(Stream file, ulong offset, ulong size)
    {
        ulong length = (ulong)file.Length;
        if (size > MaxTable || offset > length || size > length - offset) throw new InvalidDataException("a table lies outside the file");
        var data = new byte[(int)size];
        file.Position = (long)offset;
        file.ReadExactly(data);
        return data;
    }

    private static ReadOnlySpan<byte> Slice(byte[] data, int at, int size) =>
        at <= data.Length - size ? data.AsSpan(at, size) : throw new InvalidDataException("a table is cut short");

    /// <summary>Links in the version table only ever point forward, so a loop is impossible.</summary>
    private static int Forward(int at, uint step, int length) =>
        step > 0 && step < length - at ? at + (int)step : throw new InvalidDataException("a version table link points outside the table");

    private static string Text(byte[] strings, uint at)
    {
        if (at >= strings.Length) throw new InvalidDataException("a name lies outside the string table");
        var rest = strings.AsSpan((int)at);
        int end = rest.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? rest : rest[..end]);
    }
}
