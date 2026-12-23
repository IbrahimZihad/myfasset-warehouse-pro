using WarehousePro.Web.Domain;

namespace WarehousePro.Tests;

public class WorkloadCalculatorTests
{
    [Fact]
    public void BasicWorkloadRequiresFourEmployees()
    {
        var now = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var result = WorkloadCalculator.Calculate(2000, 0, 0, new[] { 100m }, 5m, 4, now.AddHours(5), now);

        Assert.Equal(2000, result.RemainingColli);
        Assert.Equal(20m, result.RequiredLaborHours);
        Assert.Equal(4, result.RequiredEmployees);
    }

    [Fact]
    public void AdditionalAndCompletedColliProduceCorrectRemaining()
    {
        var now = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var result = WorkloadCalculator.Calculate(2000, 300, 1200, new[] { 100m }, 5m, 2, now.AddHours(8), now);

        Assert.Equal(1100, result.RemainingColli);
    }

    [Fact]
    public void TwoEmployeesAtCombinedCapacityFinishIn5Point5Hours()
    {
        var now = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var result = WorkloadCalculator.Calculate(2000, 300, 1200, new[] { 100m, 100m }, 5m, 2, now.AddHours(8), now);

        Assert.Equal(5.5m, result.ExpectedCompletionHours);
    }

    [Fact]
    public void CompletionCannotExceedDeadline()
    {
        var now = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var result = WorkloadCalculator.Calculate(2000, 0, 0, new[] { 100m }, 5m, 2, now.AddHours(3), now);

        Assert.True(result.IsDeadlineAtRisk);
    }

    [Fact]
    public void MissingProductivityUsesDocumentedAssumption()
    {
        var now = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var result = WorkloadCalculator.Calculate(1000, 0, 0, Array.Empty<decimal>(), 5m, 1, now.AddHours(8), now);

        Assert.Contains(result.Warnings, warning => warning.Contains("100 colli/hour"));
    }
}
