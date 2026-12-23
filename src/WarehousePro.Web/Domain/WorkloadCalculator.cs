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

public sealed record EmployeeCapacity(
    string EmployeeName,
    decimal ColliPerHour,
    decimal RemainingProductiveHours,
    decimal StartsInHours = 0);

public sealed record StaffingForecast(
    decimal ScheduledCapacityColli,
    decimal ExtraEmployeeHours,
    decimal ProjectedCompletionHours,
    DateTime? ProjectedCompletionAt,
    bool CanFinishWithinShift,
    bool CanMeetDeadline,
    decimal AverageProductivity,
    int RequiredEmployees,
    IReadOnlyCollection<string> Warnings);

public static class WorkloadCalculator
{
    public static StaffingForecast Forecast(
        int remainingColli,
        IReadOnlyCollection<EmployeeCapacity> employees,
        decimal assumedProductivity,
        decimal assumedShiftHours,
        DateTime deadline,
        DateTime now)
    {
        var warnings = new List<string>();
        var safeAssumption = assumedProductivity > 0 ? assumedProductivity : 100m;
        var averageProductivity = employees.Count > 0
            ? employees.Where(x => x.ColliPerHour > 0).Select(x => x.ColliPerHour).DefaultIfEmpty(safeAssumption).Average()
            : safeAssumption;
        var active = employees.Where(x => x.ColliPerHour > 0 && x.RemainingProductiveHours > 0)
            .OrderBy(x => x.StartsInHours)
            .ToArray();

        if (employees.Count == 0)
            warnings.Add($"No qualified employees have remaining scheduled productive time. Forecast assumes {safeAssumption:0} colli/hour.");
        if (remainingColli <= 0)
            return new StaffingForecast(0, 0, 0, now, true, true, averageProductivity, 0, warnings);

        var deadlineHours = Math.Max(0m, (decimal)(deadline - now).TotalHours);
        var deadlineCapacity = active.Sum(x =>
            x.ColliPerHour * Math.Max(0, Math.Min(x.StartsInHours + x.RemainingProductiveHours, deadlineHours) - x.StartsInHours));
        var scheduledCapacity = active.Sum(x => x.ColliPerHour * x.RemainingProductiveHours);
        var requiredLaborHours = remainingColli / averageProductivity;
        var extraEmployeeHours = Math.Max(0, (remainingColli - scheduledCapacity) / averageProductivity);

        var requiredEmployees = active.Length > 0
            ? (int)Math.Ceiling(requiredLaborHours / active.Average(x => x.RemainingProductiveHours))
            : (int)Math.Ceiling(requiredLaborHours / Math.Max(0.25m, assumedShiftHours));

        var left = (decimal)remainingColli;
        var elapsed = 0m;
        var previousHours = 0m;
        var boundaries = active.SelectMany(x => new[]
            {
                Math.Max(0, x.StartsInHours),
                Math.Max(0, x.StartsInHours) + x.RemainingProductiveHours
            })
            .Append(0m)
            .Distinct()
            .OrderBy(x => x)
            .ToArray();
        for (var i = 1; i < boundaries.Length; i++)
        {
            var boundary = boundaries[i];
            var interval = boundary - previousHours;
            var rate = active.Where(x =>
                x.StartsInHours <= previousHours &&
                x.StartsInHours + x.RemainingProductiveHours > previousHours)
                .Sum(x => x.ColliPerHour);
            var intervalCapacity = interval * rate;
            if (left <= intervalCapacity && rate > 0)
            {
                elapsed = previousHours + left / rate;
                left = 0;
                break;
            }
            left -= intervalCapacity;
            previousHours = boundary;
        }

        if (left > 0)
        {
            var overtimeRate = active.Length == 0
                ? averageProductivity
                : active.Where(x => x.StartsInHours + x.RemainingProductiveHours <= previousHours)
                    .Sum(x => x.ColliPerHour);
            if (overtimeRate <= 0) overtimeRate = active.Sum(x => x.ColliPerHour);
            elapsed = previousHours + left / Math.Max(0.01m, overtimeRate);
        }

        var finishAt = active.Length == 0 ? (DateTime?)null : now.AddHours((double)elapsed);
        var canFinishWithinShift = remainingColli <= scheduledCapacity;
        var canMeetDeadline = remainingColli <= deadlineCapacity ||
                              (finishAt.HasValue && finishAt.Value <= deadline);
        if (extraEmployeeHours > 0)
            warnings.Add($"{extraEmployeeHours:0.0} extra employee-hours are needed beyond scheduled shift capacity.");
        if (!canMeetDeadline)
            warnings.Add("Current staffed capacity is forecast to miss the workload deadline.");

        return new StaffingForecast(
            decimal.Round(scheduledCapacity, 0),
            decimal.Round(extraEmployeeHours, 1),
            decimal.Round(elapsed, 2),
            finishAt,
            canFinishWithinShift,
            canMeetDeadline,
            decimal.Round(averageProductivity, 1),
            requiredEmployees,
            warnings);
    }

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
