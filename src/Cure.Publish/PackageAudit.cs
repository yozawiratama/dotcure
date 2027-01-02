using System.Text.RegularExpressions;

namespace Cure.Publish;

/// <summary>A package with a published security hole, as NuGet reports it (NU1901 low to NU1904 critical).</summary>
public sealed record VulnerablePackage(string Code, string Message);

/// <summary>
/// What NuGet said about known security holes during the restore of a publish. A program that carries its
/// own runtime and packages is not repaired by updating the server, so a known hole stops the publish.
/// </summary>
public static partial class PackageAudit
{
    /// <summary>
    /// The audit is asked for on the command line, where the project file cannot switch it off. The restore is
    /// forced: NuGet skips one with nothing to do, and would then repeat an answer from the day of that restore.
    /// </summary>
    public static readonly IReadOnlyList<string> Arguments = new[]
    {
        "-p:NuGetAudit=true", "-p:NuGetAuditMode=all", "-p:NuGetAuditLevel=low", "-p:RestoreForce=true",
    };

    [GeneratedRegex(@"\b(?:warning|error)\s+(?<code>NU190[0-4])\s*:\s*(?<msg>.*?)(?:\s*\[[^\]]*\])?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Finding();

    public static IReadOnlyList<VulnerablePackage> Vulnerable(IEnumerable<string> output) =>
        Findings(output).Where(f => f.Code != "NU1900").ToList();

    /// <summary>NU1900: the list of known holes could not be fetched, so nothing was compared.</summary>
    public static bool NotChecked(IEnumerable<string> output) => Findings(output).Any(f => f.Code == "NU1900");

    private static IEnumerable<VulnerablePackage> Findings(IEnumerable<string> output) => output
        .Select(line => Finding().Match(line)).Where(m => m.Success)
        .Select(m => new VulnerablePackage(m.Groups["code"].Value, m.Groups["msg"].Value)).Distinct();

    /// <summary>
    /// The holes the project decided to accept: an advisory in NuGetAuditSuppress, or a NU190x code in NoWarn
    /// (for the project or for one package). NuGet stays silent about them; the manifest does not.
    /// </summary>
    public static IReadOnlyList<string> Accepted(IEnumerable<string> suppressedAdvisories, IEnumerable<string> noWarn) =>
        suppressedAdvisories
            .Concat(noWarn.SelectMany(n => n.Split(';', ',', ' ')).Select(c => c.Trim()).Where(c => c.StartsWith("NU190", StringComparison.OrdinalIgnoreCase)).Select(c => "NoWarn " + c.ToUpperInvariant()))
            .Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
