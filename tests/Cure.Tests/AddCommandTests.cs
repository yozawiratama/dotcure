using Cure.Cli;
using Cure.Core;

namespace Cure.Tests;

public class AddCommandTests
{
    [Theory]
    [InlineData("Sqlite", "Microsoft.Data.Sqlite")]
    [InlineData("sqlite", "Microsoft.Data.Sqlite")]
    [InlineData("Redis", "StackExchange.Redis")]
    public void A_short_name_on_the_list_becomes_its_package_id(string spec, string expected)
    {
        var r = AddCommand.Resolve(spec, exactId: false);
        Assert.Null(r.Error);
        Assert.Equal(expected, r.PackageId);
        Assert.NotNull(r.Alias);
        Assert.Null(r.Version);
    }

    [Fact]
    public void A_name_with_a_dot_is_used_as_written()
    {
        var r = AddCommand.Resolve("Some.Package.NotOnTheList", exactId: false);
        Assert.Null(r.Error);
        Assert.Equal("Some.Package.NotOnTheList", r.PackageId);
        Assert.Null(r.Alias);
    }

    [Fact]
    public void A_version_after_the_at_sign_is_kept()
    {
        var r = AddCommand.Resolve("Sqlite@9.0.0", exactId: false);
        Assert.Equal("Microsoft.Data.Sqlite", r.PackageId);
        Assert.Equal("9.0.0", r.Version);

        Assert.NotNull(AddCommand.Resolve("Sqlite@", exactId: false).Error);
    }

    [Fact]
    public void A_short_name_not_on_the_list_is_refused_with_a_suggestion_and_no_choice_made()
    {
        var r = AddCommand.Resolve("Sqlit", exactId: false);
        Assert.NotNull(r.Error);
        Assert.Null(r.PackageId);
        Assert.Contains("Sqlite", r.NextStep);

        var unknown = AddCommand.Resolve("Bogus", exactId: false);
        Assert.NotNull(unknown.Error);
        Assert.Null(unknown.PackageId);
    }

    [Fact]
    public void The_id_flag_takes_a_name_without_a_dot_as_a_package_id()
    {
        var r = AddCommand.Resolve("Bogus", exactId: true);
        Assert.Null(r.Error);
        Assert.Equal("Bogus", r.PackageId);
        Assert.Null(r.Alias);
    }

    [Theory]
    [InlineData("Sqlite;calc")]
    [InlineData("a b")]
    [InlineData("--source=http://x")]
    [InlineData("")]
    public void Anything_that_is_not_a_package_name_is_refused(string spec)
    {
        Assert.NotNull(AddCommand.Resolve(spec, exactId: true).Error);
    }

    [Fact]
    public void Every_alias_is_unique_and_points_at_a_dotted_or_identical_id()
    {
        Assert.Equal(AddCommand.Aliases.Count, AddCommand.Aliases.Select(a => a.Alias.ToLowerInvariant()).Distinct().Count());
        foreach (var (alias, id) in AddCommand.Aliases)
            Assert.True(id.Contains('.') || id == alias, $"{alias} -> {id}");
    }

    [Theory]
    [InlineData("net10.0", 10)]
    [InlineData("net10.0-windows10.0.19041.0", 10)]
    [InlineData("net48", null)]
    [InlineData("netstandard2.0", null)]
    [InlineData("", null)]
    public void The_dotnet_version_comes_from_the_target_framework(string framework, int? expected) =>
        Assert.Equal(expected, AddCommand.DotNetVersion(framework));

    [Fact]
    public void Packages_tied_to_a_dotnet_version_are_known_and_others_are_left_alone()
    {
        string[] tied = ["OpenApi", "JwtBearer", "EfSqlite", "EfSqlServer", "EfPostgres", "EfDesign"];
        Assert.Equal(tied.Order(), AddCommand.Aliases.Where(a => AddCommand.FollowsDotNet(a.PackageId)).Select(a => a.Alias).Order());
    }

    [Fact]
    public void The_newest_stable_version_for_that_dotnet_is_chosen()
    {
        const string json = """
            warning: something the SDK says first
            {"version":2,"problems":[],"searchResult":[
              {"sourceName":"broken","problems":[]},
              {"sourceName":"a","packages":[{"id":"X.Y","version":"10.0.9"},{"id":"X.Y","version":"10.0.16"},{"id":"X.Y","version":"10.1.0-rc.1"},{"id":"X.Y","version":"11.0.1"}]},
              {"sourceName":"b","packages":[{"id":"x.y","version":"10.0.2"},{"id":"Z","version":"10.9.0"}]}]}
            """;
        Assert.Equal("10.0.16", AddCommand.NewestFor(json, "X.Y", 10));
        Assert.Equal("11.0.1", AddCommand.NewestFor(json, "X.Y", 11));
        Assert.Null(AddCommand.NewestFor(json, "X.Y", 12));
        Assert.Null(AddCommand.NewestFor("no answer", "X.Y", 10));
        Assert.Null(AddCommand.NewestFor("{\"other\":1}", "X.Y", 10));
    }

    [Fact]
    public void Only_the_vulnerable_packages_that_came_with_the_new_one_are_replaced()
    {
        const string assets = """
            {"targets":{"net10.0":{
              "New/8.0.0":{"dependencies":{"Middle":"1.0.0"}},
              "Middle/1.0.0":{"dependencies":{"Deep":"10.0.15","New":"8.0.0"}},
              "Deep/10.0.15":{},
              "Older/2.0.0":{"dependencies":{"Elsewhere":"3.0.0"}},
              "Elsewhere/3.0.0":{}}}}
            """;
        const string list = """
            {"version":1,"projects":[{"path":"a.csproj","frameworks":[{"framework":"net10.0",
              "topLevelPackages":[{"id":"New","resolvedVersion":"8.0.0"}],
              "transitivePackages":[{"id":"Elsewhere","resolvedVersion":"3.0.0"},{"id":"deep","resolvedVersion":"10.0.15"}]}]}]}
            """;
        Assert.Equal(new[] { ("deep", new Version(10, 0, 15)) }, AddCommand.VulnerableBelow(list, assets, "new"));
        Assert.Equal(new[] { ("Elsewhere", new Version(3, 0, 0)) }, AddCommand.VulnerableBelow(list, assets, "Older"));
        // The answer of the SDK when nothing is wrong, and answers that are no answer.
        Assert.Empty(AddCommand.VulnerableBelow("""{"projects":[{"path":"a.csproj"}]}""", assets, "New"));
        Assert.Empty(AddCommand.VulnerableBelow("no answer", assets, "New"));
        Assert.Empty(AddCommand.VulnerableBelow(list, "{}", "New"));
    }

    private static async Task<(int Code, string Out, string Err)> Run(params string[] args)
    {
        var o = new StringWriter();
        var e = new StringWriter();
        int code = await CliApp.RunAsync(args, new CureConsole(o, e));
        return (code, o.ToString(), e.ToString());
    }

    [Fact]
    public async Task List_shows_every_short_name()
    {
        var (code, output, _) = await Run("add", "--list");
        Assert.Equal(ExitCodes.Ok, code);
        foreach (var (alias, id) in AddCommand.Aliases)
        {
            Assert.Contains(alias, output);
            Assert.Contains(id, output);
        }
    }

    [Fact]
    public async Task An_unknown_short_name_stops_before_the_sdk_runs()
    {
        var (code, output, err) = await Run("add", "Bogus");
        Assert.Equal(ExitCodes.Usage, code);
        Assert.DoesNotContain("->", output);
        Assert.Contains("Bogus", err);
    }

    [Fact]
    public async Task A_folder_without_a_project_names_the_subfolder_that_has_one_before_the_sdk_runs()
    {
        var dir = Directory.CreateTempSubdirectory("cure-add-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "Tasks"));
            File.WriteAllText(Path.Combine(dir, "Tasks", "Tasks.csproj"), "<Project />");

            var (code, output, err) = await Run("add", "Sqlite", "--project", dir);

            Assert.Equal(ExitCodes.Usage, code);
            Assert.DoesNotContain("->", output);
            Assert.Contains("cd Tasks", err);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task No_package_or_two_packages_is_a_usage_error()
    {
        Assert.Equal(ExitCodes.Usage, (await Run("add")).Code);
        Assert.Equal(ExitCodes.Usage, (await Run("add", "Sqlite", "Dapper")).Code);
    }
}
