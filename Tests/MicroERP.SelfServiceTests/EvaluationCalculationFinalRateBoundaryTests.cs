using MicroERP.Application.Features.EmployeeEvaluations;
using MicroERP.Application.Features.EmployeeEvaluations.Services;
using MicroERP.Domin.Enums;
using Xunit;

namespace MicroERP.SelfServiceTests;

// =========================================================
// EvaluationCalculationService - FinalRate boundary safety net
// (design section 6 section 2.7 item 1, section 15 11.2, FinalRate
// F1/F3/F6). Pins the approved thresholds exactly as implemented in
// CalculateFinalRate: <60 Poor, <70 Acceptable, <80 Good,
// <90 VeryGood, else Excellent. Also pins the negative-score guard,
// the documented F3 no-upper-bound behaviour (score > 100 maps to
// Excellent instead of throwing) and the banker's Math.Round(total, 2)
// midpoint behaviour of CalculateTotalScore.
// Theory data uses double because attribute arguments cannot be
// decimal; the double -> decimal conversion is exact for the
// two-decimal boundary values used here.
// =========================================================
public sealed class EvaluationCalculationFinalRateBoundaryTests
{
    private readonly EvaluationCalculationService _service = new();

    // ---------------------------------------------------------
    // In-range boundary vector (0 .. 100)
    // ---------------------------------------------------------

    [Theory]
    [InlineData(0.0, FinalRate.Poor)]
    [InlineData(59.99, FinalRate.Poor)]
    [InlineData(60.0, FinalRate.Acceptable)]
    [InlineData(69.99, FinalRate.Acceptable)]
    [InlineData(70.0, FinalRate.Good)]
    [InlineData(79.99, FinalRate.Good)]
    [InlineData(80.0, FinalRate.VeryGood)]
    [InlineData(89.99, FinalRate.VeryGood)]
    [InlineData(90.0, FinalRate.Excellent)]
    [InlineData(100.0, FinalRate.Excellent)]
    public void CalculateFinalRate_InRangeScores_MapToApprovedThresholds(
        double score,
        FinalRate expected)
    {
        Assert.Equal(
            expected,
            _service.CalculateFinalRate((decimal)score));
    }

    // ---------------------------------------------------------
    // Negative guard (EvaluationCalculationService.cs:45-48)
    // ---------------------------------------------------------

    [Theory]
    [InlineData(-1.0)]
    [InlineData(-0.01)]
    public void CalculateFinalRate_NegativeScore_ThrowsArgumentOutOfRange(
        double score)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => _service.CalculateFinalRate((decimal)score));

        Assert.Contains("Score cannot be negative.", ex.Message);
    }

    // ---------------------------------------------------------
    // F3 - no upper bound guard: >100 stays Excellent, no throw
    // ---------------------------------------------------------

    [Theory]
    [InlineData(100.01)]
    [InlineData(105.0)]
    public void CalculateFinalRate_ScoreAbove100_MapsToExcellent_NoUpperGuard(
        double score)
    {
        Assert.Equal(
            FinalRate.Excellent,
            _service.CalculateFinalRate((decimal)score));
    }

    // ---------------------------------------------------------
    // Midpoint rounding (EvaluationCalculationService.cs:40)
    // ---------------------------------------------------------

    [Fact]
    public void CalculateTotalScore_MidpointTotal_RoundsBankersToEven()
    {
        var items = new List<EmployeeEvaluationItemDto>
        {
            new()
            {
                CriterionName = "Quality",
                MaxScore = 100m,
                Weight = 50m,
                Score = 90m,
            },
            new()
            {
                CriterionName = "Output",
                MaxScore = 100m,
                Weight = 50m,
                Score = 78.85m,
            },
        };

        var total = _service.CalculateTotalScore(items);

        // 45 + 39.425 = 84.425; Math.Round(84.425, 2) uses ToEven
        // -> 84.42 (AwayFromZero would give 84.43).
        Assert.Equal(84.42m, total);
    }
}
