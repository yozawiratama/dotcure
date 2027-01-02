using System.Buffers.Binary;
using System.Text;
using Cure.Cli;
using Cure.Core;
using Cure.Publish;

namespace Cure.Tests;

/// <summary>A publish for Linux says which glibc it needs, and stops before the server has to.</summary>
public class LinuxReleaseTests
{
    /// <summary>A small, valid 64-bit ELF file with the version tables a linker writes.</summary>
    private static byte[] Elf(params (string Version, string[] Symbols)[] needs)
    {
        var strings = new List<byte> { 0 };
        uint Add(string text) { uint at = (uint)strings.Count; strings.AddRange(Encoding.UTF8.GetBytes(text)); strings.Add(0); return at; }
        uint library = Add("libc.so.6");
        // NEEDED libm, something else, NEEDED libc, the end, and a name after the end that must not count.
        var dynamic = new byte[80];
        foreach (var (at, kind, value) in new[] { (0, 1ul, Add("libm.so.6")), (16, 30ul, 8u), (32, 1ul, library), (64, 1ul, Add("libstale.so")) })
        {
            BinaryPrimitives.WriteUInt64LittleEndian(dynamic.AsSpan(at), kind);
            BinaryPrimitives.WriteUInt64LittleEndian(dynamic.AsSpan(at + 8), value);
        }

        var verneed = new byte[16 + needs.Length * 16];
        BinaryPrimitives.WriteUInt16LittleEndian(verneed, 1);
        BinaryPrimitives.WriteUInt16LittleEndian(verneed.AsSpan(2), (ushort)needs.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(verneed.AsSpan(4), library);
        BinaryPrimitives.WriteUInt32LittleEndian(verneed.AsSpan(8), 16);

        var symbols = new List<byte>(new byte[24]);
        var versions = new List<byte>(new byte[2]);
        for (int i = 0; i < needs.Length; i++)
        {
            var aux = verneed.AsSpan(16 + i * 16);
            BinaryPrimitives.WriteUInt16LittleEndian(aux[6..], (ushort)(i + 2));
            BinaryPrimitives.WriteUInt32LittleEndian(aux[8..], Add(needs[i].Version));
            BinaryPrimitives.WriteUInt32LittleEndian(aux[12..], i == needs.Length - 1 ? 0u : 16u);
            foreach (var name in needs[i].Symbols)
            {
                var symbol = new byte[24];
                BinaryPrimitives.WriteUInt32LittleEndian(symbol, Add(name));
                symbols.AddRange(symbol);
                versions.AddRange(new[] { (byte)(i + 2), (byte)0 });
            }
        }

        // The first section is empty by convention; the others name their string table, number 1.
        var parts = new (uint Type, uint Link, byte[] Data)[]
        {
            (3, 0, strings.ToArray()), (11, 1, symbols.ToArray()), (0x6fffffff, 2, versions.ToArray()), (0x6ffffffe, 1, verneed), (6, 1, dynamic),
        };
        var file = new List<byte>(new byte[64]);
        var headers = new List<byte>(new byte[64]);
        foreach (var (type, link, data) in parts)
        {
            var header = new byte[64];
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), type);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(24), (ulong)file.Count);
            BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(32), (ulong)data.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), link);
            headers.AddRange(header);
            file.AddRange(data);
        }
        int table = file.Count;
        file.AddRange(headers);
        var bytes = file.ToArray();
        new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F', 2, 1, 1 }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(40), (ulong)table);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(58), 64);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(60), (ushort)(parts.Length + 1));
        return bytes;
    }

    private static readonly (string, string[])[] NeedsFmod =
        { ("GLIBC_2.2.5", new[] { "read", "write" }), ("GLIBC_2.38", new[] { "fmod" }), ("GLIBC_2.34", new[] { "pthread_create" }), ("GLIBC_PRIVATE", Array.Empty<string>()) };

    private sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("cure-glibc-").FullName;
        public Folder With(string name, byte[] content)
        {
            var path = System.IO.Path.Combine(Path, name);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
            return this;
        }
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    [Fact]
    public void The_highest_version_counts_by_number_and_names_its_function()
    {
        using var folder = new Folder().With("Api", Elf(NeedsFmod));

        var scan = Glibc.Scan(folder.Path);

        // 2.38 is newer than 2.5 and 2.34: numbers, not text.
        Assert.Equal(new Version(2, 38), scan.Need!.Version);
        Assert.Equal(new[] { "fmod" }, scan.Need.Symbols);
        Assert.Contains("fmod", scan.Need.Why);
        Assert.Empty(scan.Unreadable);
    }

    [Fact]
    public void A_library_next_to_the_program_counts_too()
    {
        using var folder = new Folder().With("Api", Elf(("GLIBC_2.29", new[] { "pow" }))).With("native/libe_sqlite3.so", Elf(("GLIBC_2.33", new[] { "stat" })));

        var need = Glibc.Scan(folder.Path).Need!;

        Assert.Equal((new Version(2, 33), "native/libe_sqlite3.so"), (need.Version, need.File));
    }

    [Fact]
    public void Packed_relocations_need_glibc_2_36_without_naming_a_function()
    {
        var need = Glibc.Highest(new[] { new ElfVersionNeed("libc.so.6", "GLIBC_2.34", new[] { "a" }), new ElfVersionNeed("libc.so.6", "GLIBC_ABI_DT_RELR", Array.Empty<string>()) }, "Api")!;
        Assert.Equal(new Version(2, 36), need.Version);
        Assert.Equal("Api", need.Why);
    }

    [Fact]
    public void The_libraries_come_from_the_program_itself()
    {
        using var folder = new Folder().With("Api", Elf(NeedsFmod)).With("cut", Elf(NeedsFmod)[..200]).With("script", "#!/bin/sh"u8.ToArray());
        NativeDependencyResult Inspect(string name, string rid) => NativeDependencyInspector.Inspect(Path.Combine(folder.Path, name), TargetInfo.TryParse(rid, out var target, out _) ? target! : throw new ArgumentException(rid));

        var api = Inspect("Api", "linux-arm64");
        Assert.Equal("elf", api.Discovery);
        Assert.Equal(new[] { "libc.so.6", "libm.so.6" }, api.Libraries);

        // Unknown is not the same as "needs nothing".
        foreach (var (name, rid) in new[] { ("cut", "linux-x64"), ("script", "linux-x64"), ("missing", "linux-x64"), ("Api", "win-x64") })
            Assert.Equal(("not-available", null), (Inspect(name, rid).Discovery, Inspect(name, rid).Libraries));
    }

    [Fact]
    public void Other_files_and_debug_symbols_are_passed_over()
    {
        using var folder = new Folder().With("appsettings.json", "{}"u8.ToArray()).With("empty", Array.Empty<byte>()).With("Api.dbg", Elf(NeedsFmod)).With("page.js", new byte[] { 0x7f, (byte)'E' });

        var scan = Glibc.Scan(folder.Path);

        Assert.Null(scan.Need);
        Assert.Empty(scan.Unreadable);
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_named_not_taken_for_fine()
    {
        var narrow = Elf(NeedsFmod);
        narrow[4] = 1; // 32-bit
        using var folder = new Folder().With("cut.so", Elf(NeedsFmod)[..200]).With("narrow.so", narrow);

        var scan = Glibc.Scan(folder.Path);

        Assert.Null(scan.Need);
        Assert.Equal(new[] { "cut.so", "narrow.so" }, scan.Unreadable);
    }

    [Fact]
    public void A_damaged_file_never_reads_outside_itself()
    {
        var good = Elf(NeedsFmod);
        for (int length = 0; length < good.Length; length++) Survives(good[..length]);

        var random = new Random(20270102);
        for (int round = 0; round < 20_000; round++)
        {
            var bad = (byte[])good.Clone();
            for (int i = random.Next(1, 5); i > 0; i--) bad[random.Next(4, bad.Length)] = random.Next(3) == 0 ? (byte)0xff : (byte)random.Next(256);
            Survives(bad);
        }

        static void Survives(byte[] bytes)
        {
            using var file = new MemoryStream(bytes);
            if (!ElfFile.IsElf(file)) return;
            try { ElfFile.ReadVersionNeeds(file); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { }
            try { ElfFile.ReadLibraries(file); }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException) { }
        }
    }

    [Theory]
    [InlineData("2.36", true)]
    [InlineData("2.5", true)]
    [InlineData("2", false)]
    [InlineData("2.36.1", false)]
    [InlineData("2,36", false)]
    [InlineData("-2.36", false)]
    [InlineData("12", false)]
    [InlineData("12.04", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_glibc_version_is_taken_for_one(string? text, bool good) => Assert.Equal(good, Glibc.TryParse(text, out _));

    private static (PublishRequest? Request, string Error) Parse(params string[] args)
    {
        var err = new StringWriter();
        var request = PublishCommand.BuildRequest(args, new CureConsole(new StringWriter(), err), projectOverride: "App.csproj");
        return (request, err.ToString());
    }

    [Fact]
    public void The_server_version_is_read_from_the_command_line()
    {
        Assert.Equal(new Version(2, 36), Parse("--target", "linux-x64", "--glibc", "2.36").Request!.Glibc);
        Assert.Null(Parse("--target", "linux-x64").Request!.Glibc);
        Assert.Contains("ldd --version", Parse("--target", "linux-x64", "--glibc", "new").Error);
    }

    [Theory]
    [InlineData("win-x64")]
    [InlineData("linux-musl-x64")]
    public void A_target_without_glibc_refuses_the_option(string rid)
    {
        var (request, error) = Parse("--target", rid, "--glibc", "2.36");
        Assert.Null(request);
        Assert.Contains(rid, error);
    }

    private const string Hole = "/app/App.csproj : warning NU1903: Package 'Newtonsoft.Json' 12.0.1 has a known high severity vulnerability, https://github.com/advisories/GHSA-5crp-9r3c-p9vr [/app/App.csproj]";

    [Fact]
    public void A_known_hole_is_found_once_whether_warning_or_error()
    {
        var holes = PackageAudit.Vulnerable(new[] { Hole, "  " + Hole, Hole.Replace("warning", "error"), "all fine" });

        var hole = Assert.Single(holes);
        Assert.Equal("NU1903", hole.Code);
        Assert.EndsWith("GHSA-5crp-9r3c-p9vr", hole.Message);
    }

    [Theory]
    [InlineData("NU1901", true)]
    [InlineData("NU1902", true)]
    [InlineData("NU1904", true)]
    [InlineData("NU1900", false)]
    [InlineData("NU1605", false)]
    public void Every_severity_counts_and_nothing_else(string code, bool counts) =>
        Assert.Equal(counts, PackageAudit.Vulnerable(new[] { $"App.csproj : warning {code}: text" }).Count == 1);

    [Fact]
    public void A_list_that_could_not_be_fetched_is_not_the_same_as_no_holes()
    {
        Assert.True(PackageAudit.NotChecked(new[] { "App.csproj : warning NU1900: Error occurred while getting package vulnerability data: Unable to load the service index" }));
        Assert.False(PackageAudit.NotChecked(new[] { Hole }));
        Assert.Equal("not-checked", new PublishManifest().PackageAudit.Status);
    }

    [Fact]
    public void Every_publish_asks_for_a_fresh_audit_and_fresh_pages()
    {
        foreach (var mode in new[] { "native", "self-contained", "framework-dependent" })
        {
            var request = Parse("--target", "linux-x64", "--mode", mode).Request!;
            var args = PublishPlanner.BuildArguments(request, request.Mode);
            foreach (var expected in new[] { "-p:NuGetAudit=true", "-p:NuGetAuditMode=all", "-p:NuGetAuditLevel=low", "-p:RestoreForce=true", "-p:CureWebFresh=true" })
                Assert.Contains(expected, args);
        }
    }

    [Fact]
    public void What_the_project_silences_is_listed()
    {
        Assert.Equal(new[] { "https://github.com/advisories/GHSA-1", "NoWarn NU1903" },
            PackageAudit.Accepted(new[] { "https://github.com/advisories/GHSA-1" }, new[] { "1701;1702;NU1903", "nu1903", "CS1591" }));
        Assert.Empty(PackageAudit.Accepted(Array.Empty<string>(), new[] { "1701;1702" }));
    }
}
