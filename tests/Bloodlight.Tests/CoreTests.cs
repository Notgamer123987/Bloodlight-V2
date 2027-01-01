using Bloodlight.AI;
using Bloodlight.Core.Models;
using Bloodlight.Search;
using Bloodlight.Workflows;
using Xunit;

namespace Bloodlight.Tests;

public class FuzzySearchTests
{
    private static readonly IReadOnlyList<IndexEntry> SampleCatalog =
    [
        new("1", ResultKind.Application, "Google Chrome", @"C:\Program Files\Google\Chrome\chrome.exe"),
        new("2", ResultKind.Application, "Visual Studio", @"C:\VS\devenv.exe"),
        new("3", ResultKind.Application, "Visual Studio Code", @"C:\VSCode\Code.exe"),
        new("4", ResultKind.Application, "Notepad", @"C:\Windows\notepad.exe"),
        new("5", ResultKind.Folder, "Downloads", @"C:\Users\dev\Downloads"),
        new("6", ResultKind.Application, "Python", @"C:\Python\python.exe"),
        new("7", ResultKind.Application, "Firefox", @"C:\Mozilla\firefox.exe"),
    ];

    [Theory]
    [InlineData("chorme", "Google Chrome")]
    [InlineData("chom", "Google Chrome")]
    [InlineData("vissual studio", "Visual Studio")]
    [InlineData("vscode", "Visual Studio Code")]
    [InlineData("notepd", "Notepad")]
    [InlineData("downlods", "Downloads")]
    [InlineData("pyhton", "Python")]
    [InlineData("firefx", "Firefox")]
    public void FuzzySearch_FindsTypoAndAliasQueriesFirst(string query, string expectedTopTitle)
    {
        var engine = new SearchEngine();
        var results = engine.Search(query, SampleCatalog, maxResults: 5, spellCorrection: true);
        Assert.NotEmpty(results);
        Assert.Equal(expectedTopTitle, results[0].Title);
    }

    [Fact]
    public void FuzzySearch_ChomPrefersChromeOverVisitJavaCom()
    {
        var catalog = new List<IndexEntry>(SampleCatalog)
        {
            new("java", ResultKind.Application, "Visit Java.com", @"C:\ProgramData\Java\Visit Java.com.url"),
            new("crd", ResultKind.Application, "Chrome Remote Desktop", @"C:\Chrome\crd.lnk"),
            new("vid", ResultKind.Video, "Static methods.mp4", @"C:\Videos\Static methods.mp4")
        };
        var engine = new SearchEngine();
        var results = engine.Search("chom", catalog, maxResults: 5, spellCorrection: true);
        Assert.NotEmpty(results);
        Assert.Equal("Google Chrome", results[0].Title);
        Assert.DoesNotContain(results, r => r.Title == "Static methods.mp4");
        Assert.DoesNotContain(results, r => r.Title == "Visit Java.com");
    }

    [Fact]
    public void DamerauLevenshtein_HandlesAdjacentTransposition()
    {
        Assert.Equal(1, FuzzyMatcher.DamerauLevenshtein("chorme", "chrome"));
        Assert.Equal(1, FuzzyMatcher.DamerauLevenshtein("pyhton", "python"));
    }
}

public class CalculatorAndUnitsTests
{
    [Theory]
    [InlineData("2 + 2", "4")]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2 + 3) * 4", "20")]
    [InlineData("10 / 4", "2.5")]
    [InlineData("2 ^ 10", "1024")]
    [InlineData("2 × 6 ÷ 3", "4")]
    public void Calculator_EvaluatesCorrectly(string expr, string expected)
    {
        Assert.True(CalculatorEngine.TryEvaluate(expr, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("10 / 0")]
    [InlineData("42")]
    [InlineData("hello")]
    public void Calculator_RejectsInvalidOrPlainNumbers(string expr)
    {
        Assert.False(CalculatorEngine.TryEvaluate(expr, out _));
    }

    [Fact]
    public void UnitConverter_ConvertsCommonUnits()
    {
        Assert.True(UnitConverter.TryConvert("100 c to f", out var disp, out _));
        Assert.Equal("212 °F", disp);

        Assert.True(UnitConverter.TryConvert("1 gb to mb", out var mb, out _));
        Assert.Equal("1024 MB", mb);
    }
}

public class AiAndWorkflowTests
{
    [Fact]
    public void OfflineAiParser_RecognizesNaturalLanguageIntents()
    {
        Assert.Equal(LocalIntentKind.TopRamProcesses, NaturalLanguageEngine.ParseOffline("Show applications consuming the most RAM").Kind);
        Assert.Equal(LocalIntentKind.LargestFiles, NaturalLanguageEngine.ParseOffline("Find the largest files on D drive").Kind);
        Assert.Equal(LocalIntentKind.RecentPdfs, NaturalLanguageEngine.ParseOffline("Find recently modified PDFs").Kind);
        Assert.Equal(LocalIntentKind.LockPc, NaturalLanguageEngine.ParseOffline("lock my pc").Kind);
    }

    [Fact]
    public void WorkflowEngine_MatchesBuiltInWorkflows()
    {
        var wf = new WorkflowEngine();
        var hits = wf.Match("coding");
        Assert.Single(hits);
        Assert.Equal("Start Coding", hits[0].Name);
    }
}
