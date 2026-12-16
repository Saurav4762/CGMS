using System.Data;
using CGMS.Domain.Entities;
using CGMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CGMS.API.Security;

internal static class AdminReporting
{
    private const int PageSize = 20;

    public static async Task<IActionResult> GetAsync(DateOnly asOf, string? department, string? deadlines, int? page,
        CgmsDbContext database, CancellationToken cancellationToken)
    {
        if (asOf == DateOnly.MinValue || asOf > DateOnly.MaxValue.AddDays(-7))
            return new BadRequestObjectResult(new { Error = "Choose a valid report date." });
        if (deadlines is not (null or "all" or "overdue" or "next7") || page is < 1)
            return new BadRequestObjectResult(new { Error = "Choose a valid deadline filter and page." });

        var unassigned = department == "unassigned";
        Guid? departmentId = null;
        if (!string.IsNullOrEmpty(department) && !unassigned)
        {
            if (!Guid.TryParse(department, out var parsed) || parsed == Guid.Empty)
                return new BadRequestObjectResult(new { Error = "Choose a valid department." });
            departmentId = parsed;
        }

        await using var snapshot = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var departments = await database.Departments.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new { item.Id, item.Name }).ToArrayAsync(cancellationToken);
        if (departmentId.HasValue && !departments.Any(item => item.Id == departmentId))
            return new BadRequestObjectResult(new { Error = "That department is no longer available." });

        var tasks = from task in database.ComplianceTasks.AsNoTracking()
                    join obligation in database.ComplianceObligations on task.ObligationId equals obligation.Id
                    where !unassigned && (!departmentId.HasValue || obligation.DepartmentId == departmentId)
                    select new { Task = task, Obligation = obligation };

        var taskCounts = await tasks.GroupBy(item => item.Task.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);
        var grievanceCounts = await database.Grievances.AsNoTracking()
            .Where(item => unassigned ? item.DepartmentId == null : !departmentId.HasValue || item.DepartmentId == departmentId)
            .GroupBy(item => item.Status).Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

        var nextWeek = asOf.AddDays(7);
        // Match the owner workspace's actionable deadlines.
        var open = tasks.Where(item => item.Task.Status == ComplianceTaskStatus.Assigned ||
            item.Task.Status == ComplianceTaskStatus.InProgress || item.Task.Status == ComplianceTaskStatus.ChangesRequested);
        var buckets = await open.GroupBy(item => item.Task.DueDate < asOf ? "overdue"
                : item.Task.DueDate <= nextWeek ? "next7" : "later")
            .Select(group => new { Bucket = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Bucket, item => item.Count, cancellationToken);
        var overdue = buckets.GetValueOrDefault("overdue");
        var dueNext7 = buckets.GetValueOrDefault("next7");
        var total = overdue + dueNext7 + buckets.GetValueOrDefault("later");
        var filtered = deadlines switch
        {
            "overdue" => open.Where(item => item.Task.DueDate < asOf),
            "next7" => open.Where(item => item.Task.DueDate >= asOf && item.Task.DueDate <= nextWeek),
            _ => open
        };
        var filteredCount = deadlines == "overdue" ? overdue : deadlines == "next7" ? dueNext7 : total;
        var lastPage = Math.Max(1, (int)Math.Ceiling(filteredCount / (double)PageSize));
        var currentPage = Math.Min(page ?? 1, lastPage);
        var rows = await (from item in filtered
                          join unit in database.Departments on item.Obligation.DepartmentId equals unit.Id
                          orderby item.Task.DueDate, item.Obligation.Title, item.Task.Id
                          select new
                          {
                              item.Task.Id, item.Obligation.Title, Department = unit.Name, item.Task.DueDate,
                              Status = item.Task.Status.ToString()
                          })
            .Skip((currentPage - 1) * PageSize).Take(PageSize).ToArrayAsync(cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        return new OkObjectResult(new
        {
            AsOf = asOf,
            Departments = departments,
            DeadlineSummary = new { Overdue = overdue, DueNext7 = dueNext7, Total = total },
            TaskStatuses = StatusCounts(taskCounts),
            GrievanceStatuses = StatusCounts(grievanceCounts),
            Deadlines = new { Rows = rows, Total = filteredCount, Page = currentPage, PageSize, LastPage = lastPage }
        });
    }

    private static object StatusCounts<T>(Dictionary<T, int> counts) where T : struct, Enum =>
        Enum.GetValues<T>().Select(status => new { Status = status.ToString(), Count = counts.GetValueOrDefault(status) }).ToArray();
}
