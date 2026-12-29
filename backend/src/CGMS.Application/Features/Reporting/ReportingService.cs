using CGMS.Application.Common.Models;
using System.Data;
using CGMS.Domain.Entities;
using CGMS.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CGMS.Application.Common.Models.WorkflowResult;

namespace CGMS.Application.Features.Reporting;

public sealed class ReportingService(IWorkflowStore database)
{
    private const int PageSize = 20;

    public async Task<WorkflowResult> GetAsync(DateOnly asOf, string? department, string? deadlines, int? page,
        CancellationToken cancellationToken)
    {
        if (asOf == DateOnly.MinValue || asOf > DateOnly.MaxValue.AddDays(-7))
            return Invalid("Choose a valid report date.");
        if (deadlines is not (null or "all" or "overdue" or "next7") || page is < 1)
            return Invalid("Choose a valid deadline filter and page.");

        if (!TryDepartment(department, out var unassigned, out var departmentId))
            return Invalid("Choose a valid department.");

        await using var snapshot = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.RepeatableRead);
        var departments = await database.Query<Department>().AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new { item.Id, item.Name }).ToArrayAsync(cancellationToken);
        if (departmentId.HasValue && !departments.Any(item => item.Id == departmentId))
            return Invalid("That department is no longer available.");

        var tasks = from task in database.Query<ComplianceTask>().AsNoTracking()
                    join obligation in database.Query<ComplianceObligation>() on task.ObligationId equals obligation.Id
                    where !unassigned && (!departmentId.HasValue || obligation.DepartmentId == departmentId)
                    select new { Task = task, Obligation = obligation };

        var taskCounts = await tasks.GroupBy(item => item.Task.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);
        var grievanceCounts = await Grievances(unassigned, departmentId)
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
                          join unit in database.Query<Department>() on item.Obligation.DepartmentId equals unit.Id
                          orderby item.Task.DueDate, item.Obligation.Title, item.Task.Id
                          select new
                          {
                              item.Task.Id, item.Obligation.Title, Department = unit.Name, item.Task.DueDate,
                              Status = item.Task.Status.ToString()
                          })
            .Skip((currentPage - 1) * PageSize).Take(PageSize).ToArrayAsync(cancellationToken);
        await snapshot.CommitAsync(cancellationToken);

        return Success(new
        {
            AsOf = asOf,
            Departments = departments,
            DeadlineSummary = new { Overdue = overdue, DueNext7 = dueNext7, Total = total },
            TaskStatuses = StatusCounts(taskCounts),
            GrievanceStatuses = StatusCounts(grievanceCounts),
            Deadlines = new { Rows = rows, Total = filteredCount, Page = currentPage, PageSize, LastPage = lastPage }
        });
    }

    private static bool TryDepartment(string? department, out bool unassigned, out Guid? departmentId)
    {
        unassigned = department == "unassigned";
        departmentId = null;
        if (unassigned || string.IsNullOrEmpty(department)) return true;
        if (!Guid.TryParse(department, out var parsed) || parsed == Guid.Empty) return false;
        departmentId = parsed;
        return true;
    }

    private IQueryable<Grievance> Grievances(bool unassigned, Guid? departmentId) =>
        database.Query<Grievance>().AsNoTracking()
            .Where(item => unassigned ? item.DepartmentId == null : !departmentId.HasValue || item.DepartmentId == departmentId);

    public async Task<WorkflowResult> GetGrievancesAsync(string status, string? department, int? page,
        CancellationToken cancellationToken)
    {
        if (!TryDepartment(department, out var unassigned, out var departmentId) || page is < 1)
            return Invalid("Choose a valid department and page.");

        var cases = Grievances(unassigned, departmentId);
        if (status == "Open")
            cases = cases.Where(item => item.Status != GrievanceStatus.Resolved && item.Status != GrievanceStatus.Closed &&
                item.Status != GrievanceStatus.Cancelled);
        else if (Enum.TryParse<GrievanceStatus>(status, out var selected) && Enum.GetName(selected) == status)
            cases = cases.Where(item => item.Status == selected);
        else
            return Invalid("Choose a valid grievance status.");

        await using var snapshot = await database.BeginTransactionAsync(cancellationToken, IsolationLevel.RepeatableRead);
        var total = await cases.CountAsync(cancellationToken);
        var lastPage = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var currentPage = Math.Min(page ?? 1, lastPage);
        var rows = await (from item in cases
                          join unit in database.Query<Department>() on item.DepartmentId equals unit.Id into units
                          from unit in units.DefaultIfEmpty()
                          orderby item.SubmittedAt descending, item.Id
                          select new
                          {
                              item.Reference, item.Subject, item.Category, item.SubmittedAt, item.ClosedAt,
                              Department = unit == null ? "Unassigned" : unit.Name, Status = item.Status.ToString()
                          })
            .Skip((currentPage - 1) * PageSize).Take(PageSize).ToArrayAsync(cancellationToken);
        await snapshot.CommitAsync(cancellationToken);
        return Success(new { Rows = rows, Total = total, Page = currentPage, LastPage = lastPage });
    }

    private static object StatusCounts<T>(Dictionary<T, int> counts) where T : struct, Enum =>
        Enum.GetValues<T>().Select(status => new { Status = status.ToString(), Count = counts.GetValueOrDefault(status) }).ToArray();
}
