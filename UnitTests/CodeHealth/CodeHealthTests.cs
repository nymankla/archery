using System.Text.Json;

namespace UnitTests.CodeHealth;

/// <summary>
/// Complexity gate for the production code (see .claude/skills/code-health/SKILL.md). Every method must stay within the
/// limits below, except the ones in <see cref="Baseline"/>, which were over when the gate was added and may not get
/// worse. Never raise a limit or add to the baseline to let new code in: split the method or type instead.
/// </summary>
public sealed class CodeHealthTests
{
    /// <summary>A method metric and the highest value allowed.</summary>
    internal sealed record MethodMetric(string Name, Func<MethodMetrics, int> Value, int Limit);

    internal static readonly MethodMetric[] MethodMetrics =
    [
        new("Lines", m => m.Lines, Limit: 30),
        new("Cyclomatic", m => m.Cyclomatic, Limit: 10),
        new("Cognitive", m => m.Cognitive, Limit: 15),
        // The method body is level 0, so an `if` in a loop is 2: the target "at most 2 levels".
        new("Nesting", m => m.Nesting, Limit: 2),
        new("Parameters", m => m.Parameters, Limit: 4),
    ];

    /// <summary>Lines of one type declaration (each file of a partial class counts on its own).</summary>
    internal const int MaxTypeLines = 500;

    /// <summary>Production code lines in a block duplicated elsewhere, in percent.</summary>
    internal const double MaxDuplicationPercent = 3.0;

    /// <summary>Values a method in the baseline may reach. Anything not given keeps the normal limit.</summary>
    internal sealed record Allowance(int Lines = 0, int Cyclomatic = 0, int Cognitive = 0, int Nesting = 0, int Parameters = 0)
    {
        public int For(string metric) => metric switch
        {
            nameof(Lines) => Lines,
            nameof(Cyclomatic) => Cyclomatic,
            nameof(Cognitive) => Cognitive,
            nameof(Nesting) => Nesting,
            nameof(Parameters) => Parameters,
            _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "Unknown metric."),
        };
    }

    /// <summary>
    /// Methods over a limit when the gate was added, with their values then. Lower or remove an entry when its method is
    /// refactored.
    /// </summary>
    internal static readonly Dictionary<string, Allowance> Baseline = new(StringComparer.Ordinal)
    {
        ["ArcheryApiClient.SendAsJsonAsync"] = new(Parameters: 5),
        ["ArcheryApiErrors.Parse"] = new(Lines: 67, Cyclomatic: 17, Cognitive: 19, Nesting: 3),
        ["ArcheryDbContext.OnModelCreating"] = new(Lines: 144),
        ["BaseViewModel.RunAsync"] = new(Lines: 56),
        ["CompetitionDetailViewModel.ApplyFilters"] = new(Lines: 52, Cyclomatic: 11),
        ["DashboardViewModel.LoadAsync"] = new(Lines: 39),
        ["ExternalParticipantsViewModel.ApplyFilter"] = new(Cyclomatic: 11),
        ["ExternalParticipantsViewModel.LoadAsync"] = new(Lines: 33),
        ["MembersViewModel.ApplyFilter"] = new(Lines: 34, Cyclomatic: 13),
        ["ResultEditViewModel.Apply"] = new(Parameters: 5),
        ["ResultEditViewModel.SaveAsync"] = new(Lines: 34),
        ["TrainingAttendanceViewModel.ApplyExistingAttendanceAsync"] = new(Lines: 36),
        ["TrainingHistoryViewModel.LoadDetailAsync"] = new(Lines: 31),
        ["ArcheryAuthService..ctor"] = new(Lines: 38),
        ["ArcheryAuthService.ApplyAsync"] = new(Parameters: 5),
        ["ArcheryAuthService.GetAccessTokenAsync"] = new(Lines: 44),
        ["MauiOidcBrowser.InvokeAsync"] = new(Lines: 44),
        ["MauiProgram.CreateMauiApp"] = new(Lines: 97),
        ["PersonnummerParser.HasValidChecksum"] = new(Nesting: 3),
        ["PersonnummerParser.TryExtractParts"] = new(Lines: 38),
        ["SpreadsheetWriter.Write"] = new(Parameters: 5),
        ["CompetitionResultService.UpdateAsync"] = new(Lines: 32),
        ["CompetitionService.ImportAsync"] = new(Lines: 66, Cognitive: 16),
        ["DashboardService.GetDashboardAsync"] = new(Lines: 110, Cyclomatic: 29),
        ["ExternalParticipantService.ImportAsync"] = new(Lines: 62, Nesting: 3),
        ["MemberService.ImportAsync"] = new(Lines: 114, Cyclomatic: 17, Cognitive: 25, Nesting: 3),
        ["MemberService.local:TryClaimPersonnummer"] = new(Parameters: 5),
        ["MembershipFeeService.BulkCreateAsync"] = new(Lines: 40, Parameters: 6),
        ["TrainingAttendanceService.SaveAttendanceAsync"] = new(Lines: 63),
        ["Extensions.ConfigureOpenTelemetry"] = new(Lines: 33),
        ["TokenRefreshService.TryRefreshAsync"] = new(Lines: 63, Cyclomatic: 13),
        ["FeeOverview.FilteredRows.get"] = new(Cyclomatic: 16),
    };

    /// <summary>Set to a file path to write the full JSON report (the code-health skill's summarize.js reads it).</summary>
    private const string ReportVariable = "ARCHERY_CODE_HEALTH_REPORT";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static readonly Lazy<CodeHealthReport> Report = new(() => CodeMetrics.Analyze(RepositoryRoot()));

    private static IEnumerable<MethodMetrics> ProductionMethods => Report.Value.Methods.Where(m => CodeMetrics.IsProduction(m.Area));

    private static IEnumerable<TypeMetrics> ProductionTypes => Report.Value.Types.Where(t => CodeMetrics.IsProduction(t.Area));

    [Fact]
    public void Production_methods_stay_within_the_complexity_limits()
    {
        WriteRequestedReport();

        var violations = ProductionMethods
            .Select(m => (Method: m, Broken: BrokenLimits(m, Baseline.GetValueOrDefault($"{m.Type}.{m.Name}"))))
            .Where(x => x.Broken.Length > 0)
            .OrderBy(x => x.Method.Location, StringComparer.Ordinal)
            .Select(x => $"  {x.Method.Location} {x.Method.Type}.{x.Method.Name}: {string.Join(", ", x.Broken)}")
            .ToList();

        Assert.True(violations.Count == 0,
            $"{violations.Count} production method(s) exceed the code-health limits " +
            $"({string.Join(", ", MethodMetrics.Select(x => $"{x.Name.ToLowerInvariant()} {x.Limit}"))}). " +
            "Split them up rather than raising a limit: see .claude/skills/code-health/SKILL.md.\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void Production_types_stay_within_the_size_limit()
    {
        var violations = ProductionTypes.Where(t => t.Lines > MaxTypeLines)
            .Select(t => $"  {t.File} {t.Kind} {t.Name}: {t.Lines} lines")
            .ToList();

        Assert.True(violations.Count == 0,
            $"{violations.Count} production type declaration(s) exceed {MaxTypeLines} lines. Split the responsibilities " +
            "into smaller types, or a partial class into files per concern: see .claude/skills/code-health/SKILL.md.\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void Production_code_duplication_stays_within_the_limit()
    {
        var report = Report.Value;
        Assert.True(report.DuplicationPercent <= MaxDuplicationPercent,
            $"{report.DuplicationPercent:F2} % of the production code is duplicated (limit {MaxDuplicationPercent} %). " +
            "Move shared code to a shared helper: see .claude/skills/code-health/SKILL.md.\n" +
            string.Join("\n", report.Duplicates.Select(d => "  " + string.Join("  =  ", d.FirstLines))));
    }

    [Fact]
    public void The_analyzer_finds_the_production_code()
    {
        // Guards the gate against passing vacuously, e.g. if the repository root or the file filter goes wrong.
        var methods = ProductionMethods.ToList();
        Assert.True(methods.Count > 400, $"Only {methods.Count} production methods found.");
        Assert.Contains(methods, m => m is { Area: "aspire.ApiService", Type: "MemberService" });
        Assert.Contains(methods, m => m is { Area: "Archery.Mobile", Type: "ArcheryAuthService" });
        Assert.Contains(methods, m => m.File.EndsWith("Pages/Members.razor", StringComparison.Ordinal) && m.Type == "Members");
        Assert.DoesNotContain(Report.Value.Files, f => f.File.Contains("/Migrations/", StringComparison.Ordinal));
        Assert.DoesNotContain(Report.Value.Methods, m => m.File.Contains("/obj/", StringComparison.Ordinal));
        Assert.True(Report.Value.ProductionCodeLines > 7000, $"Only {Report.Value.ProductionCodeLines} production code lines found.");
    }

    [Fact]
    public void Baseline_entries_are_still_needed()
    {
        var methods = ProductionMethods.ToLookup(m => $"{m.Type}.{m.Name}", StringComparer.Ordinal);

        var stale = Baseline.Keys.Where(name => !methods[name].Any(m => BrokenLimits(m, allowance: null).Length > 0)).ToList();

        Assert.True(stale.Count == 0,
            "These methods are gone or within the limits now, so remove them from the baseline: " + string.Join(", ", stale));
    }

    [Fact]
    public void A_baseline_method_may_not_get_worse()
    {
        var method = new MethodMetrics("F.cs", "a", 1, "C", "M", Lines: 50, Cyclomatic: 3, Cognitive: 3, Nesting: 1, Parameters: 5, Awaits: 0);

        Assert.Equal(["lines 50 > 30", "parameters 5 > 4"], BrokenLimits(method, allowance: null));
        Assert.Empty(BrokenLimits(method, new Allowance(Lines: 50, Parameters: 5)));
        Assert.Equal(["lines 51 > 50"], BrokenLimits(method with { Lines = 51 }, new Allowance(Lines: 50, Parameters: 5)));
        // Constructor parameters are filled by the DI container.
        Assert.Empty(BrokenLimits(method with { Name = ".ctor", Lines = 5 }, allowance: null));
    }

    [Fact]
    public void Metrics_of_a_known_method()
    {
        const string source = """
            class C
            {
                void M(int a, bool b)
                {
                    if (a > 0)
                    {
                        for (var i = 0; i < a; i++)
                        {
                            if (b && a > 1) { }
                        }
                    }
                    else { }
                }
            }
            """;

        var m = Assert.Single(CodeMetrics.MeasureMethods(source));

        Assert.Equal(("C", "M", 3), (m.Type, m.Name, m.Line));
        Assert.Equal(11, m.Lines);
        Assert.Equal(5, m.Cyclomatic);   // 1 + if + for + if + &&
        Assert.Equal(8, m.Cognitive);    // if 1, for 2 (nested), inner if 3, && 1, else 1
        Assert.Equal(3, m.Nesting);
        Assert.Equal(2, m.Parameters);
    }

    [Fact]
    public void Metrics_of_local_functions_and_else_if()
    {
        const string source = """
            class C
            {
                int M(int a)
                {
                    if (a == 1) return 1;
                    else if (a == 2) return 2;
                    return Local(a);

                    int Local(int x) => x > 0 ? x : -x;
                }
            }
            """;

        var methods = CodeMetrics.MeasureMethods(source);
        var outer = Assert.Single(methods, m => m.Name == "M");
        var local = Assert.Single(methods, m => m.Name == "local:Local");

        Assert.Equal((3, 2), (outer.Cyclomatic, outer.Cognitive));   // the local function's ?: is not counted here
        Assert.Equal((2, 1), (local.Cyclomatic, local.Cognitive));
    }

    [Fact]
    public void A_razor_code_block_is_measured_on_the_lines_of_the_razor_file()
    {
        const string razor = """
            @page "/x"
            <h1>Title</h1>
            @if (_shown) { <p>Text</p> }

            @code {
                private bool _shown;

                private void Toggle()
                {
                    if (_shown)
                        _shown = false;
                }
            }
            """;

        var code = CodeMetrics.RazorCode(razor, "Page");
        var method = Assert.Single(CodeMetrics.MeasureMethods(code!));

        Assert.Equal(("Page", "Toggle", 8), (method.Type, method.Name, method.Line));
        Assert.Equal(2, method.Cyclomatic);
        Assert.Null(CodeMetrics.RazorCode("<p>Only markup</p>", "Page"));
    }

    [Theory]
    [InlineData("aspire.ApiService/Services/MemberService.cs", "aspire.ApiService", true)]
    [InlineData("Archery.Mobile.Core/Routes.cs", "Archery.Mobile.Core", true)]
    [InlineData("Archery.Mobile.Core.Tests/Fakes.cs", "Archery.Mobile.Core.Tests", false)]
    [InlineData("UnitTests/CodeHealth/CodeMetrics.cs", "UnitTests", false)]
    [InlineData("Tests/WebTests.cs", "Tests", false)]
    public void The_area_is_the_project(string file, string area, bool production)
    {
        Assert.Equal(area, CodeMetrics.Area(file));
        Assert.Equal(production, CodeMetrics.IsProduction(area));
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Archery.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Archery.sln was not found above the test output folder.");
    }

    private static string[] BrokenLimits(MethodMetrics m, Allowance? allowance)
        => [.. MethodMetrics
            .Where(metric => metric.Name != nameof(Allowance.Parameters) || m.Name != ".ctor")
            .Select(metric => (metric.Name, Value: metric.Value(m), Limit: Math.Max(metric.Limit, allowance?.For(metric.Name) ?? 0)))
            .Where(x => x.Value > x.Limit)
            .Select(x => $"{x.Name.ToLowerInvariant()} {x.Value} > {x.Limit}")];

    private static void WriteRequestedReport()
    {
        if (Environment.GetEnvironmentVariable(ReportVariable) is { Length: > 0 } reportPath)
            File.WriteAllText(reportPath, JsonSerializer.Serialize(Report.Value, Indented));
    }
}
