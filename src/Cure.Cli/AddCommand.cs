using System.Text.Json;
using Cure.Core;
using Cure.Publish;

namespace Cure.Cli;

/// <summary>
/// 'cure add': adds a NuGet package through 'dotnet add package'. A short name is looked up in a
/// list that ships with this CLI (it never comes from the network), so the same Cure version
/// translates it the same way on every machine. A name with a dot is a NuGet package id and is
/// passed on as written. A short name that is not on the list is refused rather than sent to
/// NuGet, where a package of that exact name may belong to someone else.
/// </summary>
public static class AddCommand
{
    /// <summary>Alias → NuGet package id. Kept small and unsurprising; a change ships as a Cure release.</summary>
    public static readonly IReadOnlyList<(string Alias, string PackageId)> Aliases = new[]
    {
        ("Sqlite", "Microsoft.Data.Sqlite"),
        ("SqlClient", "Microsoft.Data.SqlClient"),
        ("Npgsql", "Npgsql"),
        ("Dapper", "Dapper"),
        ("EfSqlite", "Microsoft.EntityFrameworkCore.Sqlite"),
        ("EfSqlServer", "Microsoft.EntityFrameworkCore.SqlServer"),
        ("EfPostgres", "Npgsql.EntityFrameworkCore.PostgreSQL"),
        ("EfDesign", "Microsoft.EntityFrameworkCore.Design"),
        ("Redis", "StackExchange.Redis"),
        ("OpenApi", "Microsoft.AspNetCore.OpenApi"),
        ("JwtBearer", "Microsoft.AspNetCore.Authentication.JwtBearer"),
        ("Resilience", "Microsoft.Extensions.Http.Resilience"),
        ("Polly", "Polly"),
        ("Serilog", "Serilog"),
        ("FluentValidation", "FluentValidation"),
        ("xunit", "xunit"),
        ("Avalonia", "Avalonia"),
    };

    public sealed record Resolution(string? PackageId, string? Version, string? Alias, string? Error, string? NextStep);

    /// <summary>Translates what the user typed into a package id and an optional version. Pure, no I/O.</summary>
    public static Resolution Resolve(string spec, bool exactId)
    {
        string name = spec;
        string? version = null;
        int at = spec.IndexOf('@');
        if (at >= 0)
        {
            name = spec[..at];
            version = spec[(at + 1)..];
            if (version.Length == 0)
                return Fail(L.T($"'{spec}' has an '@' but no version after it.", $"'{spec}' punya '@' tetapi tanpa versi sesudahnya."),
                    L.T($"write {name}@<version>, or leave the '@' out for the latest stable version.", $"tulis {name}@<versi>, atau buang '@' untuk versi stabil terbaru."));
        }
        if (name.Length == 0 || name.Any(c => !(char.IsLetterOrDigit(c) || c is '.' or '_' or '-')))
            return Fail(L.T($"'{name}' is not a package name.", $"'{name}' bukan nama paket."),
                L.T($"see the short names with '{ProductInfo.CommandName} list --all'.", $"lihat nama pendek dengan '{ProductInfo.CommandName} list --all'."));

        if (exactId || name.Contains('.'))
            return new Resolution(name, version, null, null, null);

        var matches = Aliases.Where(a => string.Equals(a.Alias, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 1)
            return new Resolution(matches[0].PackageId, version, matches[0].Alias, null, null);

        // Not on the list: refuse. A suggestion is only text; nothing is chosen for the user.
        var near = Aliases.Where(a => Words.Distance(a.Alias.ToLowerInvariant(), name.ToLowerInvariant()) <= 2).Select(a => a.Alias).ToList();
        string hint = near.Count > 0
            ? L.T($"did you mean {string.Join(" or ", near)}? ", $"maksudmu {string.Join(" atau ", near)}? ")
            : "";
        return Fail(L.T($"'{name}' is not a {ProductInfo.ProductName} short name.", $"'{name}' bukan nama pendek {ProductInfo.ProductName}."),
            hint + L.T($"for the NuGet package with exactly that id, run '{ProductInfo.CommandName} add --id {name}'; see the short names with '{ProductInfo.CommandName} list --all'.",
                       $"untuk paket NuGet dengan id persis itu, jalankan '{ProductInfo.CommandName} add --id {name}'; lihat nama pendek dengan '{ProductInfo.CommandName} list --all'."));

        static Resolution Fail(string error, string next) => new(null, null, null, error, next);
    }

    /// <summary>
    /// Packages whose major version is a .NET version: 11.x is written for net11.0 and nothing older.
    /// 'dotnet add package' takes the newest one all the same, and the project stops building.
    /// </summary>
    public static bool FollowsDotNet(string packageId) =>
        new[] { "Microsoft.AspNetCore.", "Microsoft.EntityFrameworkCore", "Npgsql.EntityFrameworkCore." }
            .Any(p => packageId.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    /// <summary>The 10 in net10.0 or net10.0-windows; null for anything else (netstandard2.0, net48).</summary>
    public static int? DotNetVersion(string targetFramework) =>
        targetFramework.StartsWith("net", StringComparison.Ordinal) && targetFramework.Split('-')[0][3..].Split('.') is [var major, _]
        && int.TryParse(major, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>The newest stable version for this .NET version, from the JSON of 'dotnet package search --exact-match'.</summary>
    public static string? NewestFor(string searchJson, string packageId, int dotnet)
    {
        // Warnings of the SDK may stand before the document.
        int start = searchJson.IndexOf('{');
        if (start < 0) return null;
        try
        {
            using var document = JsonDocument.Parse(searchJson[start..]);
            return document.RootElement.GetProperty("searchResult").EnumerateArray()
                .Where(source => source.TryGetProperty("packages", out _))
                .SelectMany(source => source.GetProperty("packages").EnumerateArray())
                .Where(p => string.Equals(p.GetProperty("id").GetString(), packageId, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.GetProperty("version").GetString())
                .Select(v => (Text: v, Number: Version.TryParse(v, out var number) ? number : null)) // a prerelease does not parse
                .Where(v => v.Number is not null && v.Number.Major == dotnet)
                .OrderByDescending(v => v.Number).Select(v => v.Text).FirstOrDefault();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    public static async Task<int> RunAsync(IReadOnlyList<string> args, CureConsole console, CancellationToken ct)
    {
        var reader = CliApp.ParseOrReport(args, new[] { "project" }, new[] { "list", "id" }, forwardUnknown: true, console, "add");
        if (reader is null) return ExitCodes.Usage;

        // 'add --list' and 'list --all' are the same table.
        if (reader.Flag("list"))
            return ListCommand.PrintAll(console, reader.Value("project"));

        var given = reader.Positionals.ToList();
        if (given.Count == 0 && console.Interactive)
        {
            int choice = Prompt.Choose(console, L.T("Which package?", "Paket yang mana?"), Aliases.Select(a => (a.Alias, a.PackageId)).ToList());
            if (choice >= 0) given.Add(Aliases[choice].Alias);
        }
        if (given.Count != 1)
        {
            console.Error(L.T("Give one package: a short name or a NuGet package id.", "Berikan satu paket: nama pendek atau id paket NuGet."),
                L.T($"for example '{ProductInfo.CommandName} add Sqlite' or '{ProductInfo.CommandName} add Microsoft.Data.Sqlite'.", $"misalnya '{ProductInfo.CommandName} add Sqlite' atau '{ProductInfo.CommandName} add Microsoft.Data.Sqlite'."));
            return ExitCodes.Usage;
        }

        var r = Resolve(given[0], reader.Flag("id"));
        if (r.Error is not null)
        {
            console.Error(r.Error, r.NextStep);
            return ExitCodes.Usage;
        }

        // Find the project first, so a wrong folder is reported as a wrong folder, not as a NuGet problem.
        var project = CliApp.FindProject(reader.Value("project"), console);
        if (project is null) return ExitCodes.Usage;

        if (r.Alias is not null && !string.Equals(r.Alias, r.PackageId, StringComparison.Ordinal))
            console.Plain($"{r.Alias} -> {r.PackageId}");

        string? version = r.Version;
        bool chosenByUser = version is not null || reader.Passthrough.Any(a => a is "--version" or "-v" or "--prerelease" || a.StartsWith("--version=", StringComparison.Ordinal));
        if (!chosenByUser && FollowsDotNet(r.PackageId!)
            && await EnvironmentProbe.ReadProjectAsync(project, ct).ConfigureAwait(false) is { } facts && DotNetVersion(facts.TargetFramework) is { } dotnet)
        {
            version = await SearchAsync(project, r.PackageId!, dotnet, reader.Passthrough, ct).ConfigureAwait(false);
            if (version is null)
            {
                // The newest version may be for a later .NET: say so instead of adding it.
                console.Error(L.T($"No version of {r.PackageId} for .NET {dotnet} was found.", $"Tidak ditemukan versi {r.PackageId} untuk .NET {dotnet}."),
                    L.T($"check the connection to NuGet, or name the version: '{ProductInfo.CommandName} add {given[0]}@{dotnet}.0.0'.", $"periksa sambungan ke NuGet, atau sebut versinya: '{ProductInfo.CommandName} add {given[0]}@{dotnet}.0.0'."));
                return ExitCodes.Failure;
            }
            console.Plain(L.T($"version {version}, the newest for .NET {dotnet}", $"versi {version}, terbaru untuk .NET {dotnet}"));
        }

        var sdkArgs = new List<string> { "add", project, "package" };
        sdkArgs.Add(r.PackageId!);
        if (version is not null) { sdkArgs.Add("--version"); sdkArgs.Add(version); }
        sdkArgs.AddRange(reader.Passthrough);
        bool vulnerable = false;
        int code = await SdkCommands.RunAsync(sdkArgs, console, ct,
            L.T("The package was not added.", "Paket tidak ditambahkan."),
            L.T("read the NuGet message above; check the id and the version.", "baca pesan NuGet di atas; periksa id dan versinya."),
            line => vulnerable |= line.Contains("NU190", StringComparison.Ordinal)).ConfigureAwait(false);
        if (code == 0 && vulnerable) await LiftVulnerableAsync(project, r.PackageId!, reader.Passthrough, console, ct).ConfigureAwait(false);
        return code;
    }

    private static async Task<string?> SearchAsync(string project, string packageId, int major, IReadOnlyList<string> passthrough, CancellationToken ct)
    {
        var search = new List<string> { "package", "search", packageId, "--exact-match", "--format", "json" };
        int source = passthrough.ToList().FindIndex(a => a is "--source" or "-s");
        if (source >= 0 && source + 1 < passthrough.Count) { search.Add("--source"); search.Add(passthrough[source + 1]); }
        var answer = await ProcessRunner.RunAsync("dotnet", search, workingDirectory: Path.GetDirectoryName(Path.GetFullPath(project)), cancellationToken: ct).ConfigureAwait(false);
        return answer.ExitCode == 0 ? NewestFor(string.Join("\n", answer.Output), packageId, major) : null;
    }

    /// <summary>
    /// The new package may bring along another one with a known security hole. When that one has a newer version
    /// with the same major number, the project asks for it by name; every change is said on screen.
    /// </summary>
    private static async Task LiftVulnerableAsync(string project, string packageId, IReadOnlyList<string> passthrough, CureConsole console, CancellationToken ct)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(project))!;
        string assets = Path.Combine(directory, "obj", "project.assets.json");
        if (!File.Exists(assets)) return;
        var list = await ProcessRunner.RunAsync("dotnet", new[] { "list", project, "package", "--vulnerable", "--include-transitive", "--format", "json" }, workingDirectory: directory, cancellationToken: ct).ConfigureAwait(false);
        if (list.ExitCode != 0) return;
        foreach (var (id, current) in VulnerableBelow(string.Join("\n", list.Output), await File.ReadAllTextAsync(assets, ct).ConfigureAwait(false), packageId))
        {
            var newest = await SearchAsync(project, id, current.Major, passthrough, ct).ConfigureAwait(false);
            if (newest is null || Version.Parse(newest) <= current)
            {
                console.Plain(L.T($"{packageId} brings {id} {current}, which has a known security hole. There is no newer {current.Major}.x to take instead.",
                    $"{packageId} membawa {id} {current} yang punya celah keamanan. Belum ada {current.Major}.x yang lebih baru sebagai gantinya."));
                continue;
            }
            console.Plain(L.T($"{packageId} brings {id} {current}, which has a known security hole: adding {id} {newest} to the project instead.",
                $"{packageId} membawa {id} {current} yang punya celah keamanan: {id} {newest} ditambahkan ke proyek sebagai gantinya."));
            await SdkCommands.RunAsync(new List<string> { "add", project, "package", id, "--version", newest }, console, ct,
                L.T($"{packageId} was added, but {id} was not replaced.", $"{packageId} sudah ditambahkan, tetapi {id} tidak terganti."),
                L.T("read the NuGet message above.", "baca pesan NuGet di atas.")).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The packages with a known hole that <paramref name="packageId"/> brings along, directly or through others.
    /// What the project had for another reason is not this command's business.
    /// </summary>
    /// <param name="listJson">'dotnet list package --vulnerable --include-transitive --format json'.</param>
    /// <param name="assetsJson">obj/project.assets.json, where NuGet writes which package asked for which.</param>
    public static IReadOnlyList<(string Id, Version Version)> VulnerableBelow(string listJson, string assetsJson, string packageId)
    {
        int start = listJson.IndexOf('{');
        if (start < 0) return Array.Empty<(string, Version)>();
        try
        {
            var asks = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            using var assets = JsonDocument.Parse(assetsJson);
            foreach (var library in assets.RootElement.GetProperty("targets").EnumerateObject().SelectMany(t => t.Value.EnumerateObject()))
            {
                string id = library.Name.Split('/')[0];
                if (!asks.TryGetValue(id, out var names)) asks[id] = names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (library.Value.TryGetProperty("dependencies", out var dependencies)) names.UnionWith(dependencies.EnumerateObject().Select(d => d.Name));
            }
            var below = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var open = new Stack<string>([packageId]);
            while (open.TryPop(out var id))
                foreach (var name in asks.GetValueOrDefault(id) ?? [])
                    if (below.Add(name)) open.Push(name);

            using var list = JsonDocument.Parse(listJson[start..]);
            return list.RootElement.GetProperty("projects").EnumerateArray()
                .Where(p => p.TryGetProperty("frameworks", out _)).SelectMany(p => p.GetProperty("frameworks").EnumerateArray())
                .Where(f => f.TryGetProperty("transitivePackages", out _)).SelectMany(f => f.GetProperty("transitivePackages").EnumerateArray())
                .Select(p => (Id: p.GetProperty("id").GetString()!, Version: Version.TryParse(p.GetProperty("resolvedVersion").GetString(), out var v) ? v : null))
                .Where(p => p.Version is not null && below.Contains(p.Id))
                .Select(p => (p.Id, p.Version!)).Distinct().OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return Array.Empty<(string, Version)>(); }
    }
}
