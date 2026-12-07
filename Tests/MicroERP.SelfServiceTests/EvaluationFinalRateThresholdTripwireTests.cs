using System.Reflection;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// Threshold triplication tripwire (design section 6 section 2.7
// item 6, section 16 L1, FinalRate F5). The FinalRate thresholds
// exist in three places:
//   1. EvaluationCalculationService.CalculateFinalRate (public,
//      enum switch)
//   2. EmployeeEvaluationService.GetEvaluationMessage (private
//      static, string labels)
//   3. EmployeeSelfEvaluationService.GetEvaluationMessage (private
//      static, string labels)
// The same in-range vector is pushed through all three and must
// produce the same level; the documented divergences (negative
// throws everywhere, score > 100 accepted only by the calculator)
// are pinned as actual behaviour. The private helpers are reached
// by reflection and null-checked so a rename fails loudly here.
// =========================================================
public sealed class EvaluationFinalRateThresholdTripwireTests
{
    private const string CriterionName = "TripwireCriterion";

    private const string RangeGuardMessage =
        "Score must be between 0 and 100.";

    private static readonly Dictionary<string, FinalRate> LabelsToLevels =
        new(StringComparer.Ordinal)
        {
            ["Poor"] = FinalRate.Poor,
            ["Acceptable"] = FinalRate.Acceptable,
            ["Good"] = FinalRate.Good,
            ["Very good"] = FinalRate.VeryGood,
            ["Excellent"] = FinalRate.Excellent,
        };

    public static IEnumerable<object[]> InRangeScores()
    {
        yield return [0m, FinalRate.Poor];
        yield return [59.99m, FinalRate.Poor];
        yield return [60m, FinalRate.Acceptable];
        yield return [69.99m, FinalRate.Acceptable];
        yield return [70m, FinalRate.Good];
        yield return [79.99m, FinalRate.Good];
        yield return [80m, FinalRate.VeryGood];
        yield return [89.99m, FinalRate.VeryGood];
        yield return [90m, FinalRate.Excellent];
        yield return [100m, FinalRate.Excellent];
    }

    // ---------------------------------------------------------
    // Reflection tripwire (rename / visibility / signature)
    // ---------------------------------------------------------

    [Fact]
    public void BothStringHelpers_AreStillDiscoverableViaReflection()
    {
        ResolveMessageMethod(typeof(EmployeeEvaluationService));
        ResolveMessageMethod(typeof(EmployeeSelfEvaluationService));
    }

    // ---------------------------------------------------------
    // In-range vector: all three paths agree with the approved
    // thresholds
    // ---------------------------------------------------------

    [Theory]
    [MemberData(nameof(InRangeScores))]
    public void AllThreeThresholdPaths_Agree_OnInRangeScores(
        decimal score,
        FinalRate expected)
    {
        var calculator = new EvaluationCalculationService();

        Assert.Equal(
            expected,
            calculator.CalculateFinalRate(score));

        Assert.Equal(
            expected,
            InvokeStringHelper(
                ResolveMessageMethod(typeof(EmployeeEvaluationService)),
                score));

        Assert.Equal(
            expected,
            InvokeStringHelper(
                ResolveMessageMethod(typeof(EmployeeSelfEvaluationService)),
                score));
    }

    // ---------------------------------------------------------
    // Documented divergence: negative throws on all three paths
    // ---------------------------------------------------------

    [Fact]
    public void NegativeScore_ThrowsOnAllThreePaths()
    {
        var calculator = new EvaluationCalculationService();

        var calculatorEx = Assert.Throws<ArgumentOutOfRangeException>(
            () => calculator.CalculateFinalRate(-1m));

        Assert.Contains(
            "Score cannot be negative.",
            calculatorEx.Message);

        AssertStringHelperThrows(
            ResolveMessageMethod(typeof(EmployeeEvaluationService)),
            -1m,
            RangeGuardMessage);

        AssertStringHelperThrows(
            ResolveMessageMethod(typeof(EmployeeSelfEvaluationService)),
            -1m,
            RangeGuardMessage);
    }

    // ---------------------------------------------------------
    // Documented F3/F5 asymmetry: 100.01 is Excellent for the
    // calculator but out of range for both string helpers
    // ---------------------------------------------------------

    [Fact]
    public void ScoreAbove100_CalculatorReturnsExcellent_ButStringHelpersThrow()
    {
        var calculator = new EvaluationCalculationService();

        Assert.Equal(
            FinalRate.Excellent,
            calculator.CalculateFinalRate(100.01m));

        Assert.Equal(
            FinalRate.Excellent,
            calculator.CalculateFinalRate(105m));

        AssertStringHelperThrows(
            ResolveMessageMethod(typeof(EmployeeEvaluationService)),
            100.01m,
            RangeGuardMessage);

        AssertStringHelperThrows(
            ResolveMessageMethod(typeof(EmployeeSelfEvaluationService)),
            100.01m,
            RangeGuardMessage);
    }

    // ---------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------

    private static MethodInfo ResolveMessageMethod(Type serviceType)
    {
        var method = serviceType.GetMethod(
            "GetEvaluationMessage",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.True(
            method is not null,
            $"{serviceType.Name}.GetEvaluationMessage(string, decimal) was not " +
            "found with BindingFlags.NonPublic | BindingFlags.Static. The private " +
            "static threshold helper was renamed, removed or made non-static - " +
            "update this tripwire (threshold triplication, design section 2.7 " +
            "item 6).");

        var parameters = method!.GetParameters();

        Assert.Equal(
            new[] { typeof(string), typeof(decimal) },
            parameters.Select(p => p.ParameterType).ToArray());

        return method;
    }

    private static FinalRate InvokeStringHelper(
        MethodInfo method,
        decimal score)
    {
        var message =
            (string)method.Invoke(null, [CriterionName, score])!;

        return ParseLevel(message);
    }

    private static void AssertStringHelperThrows(
        MethodInfo method,
        decimal score,
        string expectedMessageFragment)
    {
        var wrapper = Assert.Throws<TargetInvocationException>(
            () => { method.Invoke(null, [CriterionName, score]); });

        var inner = wrapper.InnerException;

        Assert.IsType<ArgumentOutOfRangeException>(inner);
        Assert.Contains(expectedMessageFragment, inner!.Message);
    }

    private static FinalRate ParseLevel(string message)
    {
        var suffix = $" {CriterionName}.";

        Assert.EndsWith(suffix, message);

        var label = message[..^suffix.Length];

        Assert.True(
            LabelsToLevels.TryGetValue(label, out var level),
            $"Unknown quality label '{label}' returned by GetEvaluationMessage.");

        return level;
    }
}
