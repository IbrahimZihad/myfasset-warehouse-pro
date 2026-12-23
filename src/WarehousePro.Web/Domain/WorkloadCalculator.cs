namespace WarehousePro.Web.Domain;

public sealed record WorkloadCalculation(
    int RemainingColli,
    decimal RequiredLaborHours,
    int RequiredEmployees,
    decimal AverageCapacityPerHour,
    decimal ExpectedCompletionHours,
    bool IsDeadlineAtRisk,
    string Status,
    IReadOnlyCollection<string> Warnings);

public static class WorkloadCalculator
{
    public static WorkloadCalculation Calculate(
        int originalColli,
        int additionalColli,
        int completedColli,
        IReadOnlyCollection<decimal> employeeColliPerHour,
        decimal availableProductiveHoursPerEmployee,
        int assignedEmployeeCount,
        DateTime deadline,
        DateTime now)
    {
        var remaining = Math.Max(0, originalColli + additionalColli - completedColli);
        var average = employeeColliPerHour.Count == 0
            ? 100m
            : employeeColliPerHour.Average();
        if (average <= 0) average = 100m;

        var laborHours = remaining == 0 ? 0 : remaining / average;
        var productiveHours = Math.Max(0.25m, availableProductiveHoursPerEmployee);
        var required = remaining == 0
            ? 0
            : (int)Math.Ceiling(laborHours / productiveHours);

        var assignedCapacity = assignedEmployeeCount == 0
            ? 0
            : assignedEmployeeCount * average * productiveHours;
        var combinedCapacity = assignedCapacity == 0
            ? employeeColliPerHour.Sum() * productiveHours
            : assignedCapacity;
        var completionHours = combinedCapacity <= 0
            ? 999m
            : remaining / (combinedCapacity / productiveHours);

        var deadlineHours = (decimal)Math.Max(0, (deadline - now).TotalHours);
        var risk = remaining > 0 && completionHours > deadlineHours;
        var shortages = required - assignedEmployeeCount;
        var warnings = new List<string>();

        if (employeeColliPerHour.Count == 0)
            warnings.Add("No employee productivity data is available; the 100 colli/hour assumption is being used.");
        if (shortages > 0)
            warnings.Add($"{shortages} additional qualified employee(s) may be required.");
        if (remaining == 0)
            warnings.Add("This workload has no remaining work.");
        if (risk)
            warnings.Add("Estimated completion is later than the configured deadline.");

        var status = remaining == 0 ? "Complete"
            : shortages > 0 || risk ? "Shortage"
            : "On track";

        return new WorkloadCalculation(
            remaining,
            decimal.Round(laborHours, 2),
            required,
            decimal.Round(average, 2),
            decimal.Round(completionHours, 2),
            risk,
            status,
            warnings);
    }
}
