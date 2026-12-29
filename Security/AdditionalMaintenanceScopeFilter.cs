using ITServiceDeskApp.Data;
using ITServiceDeskApp.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace ITServiceDeskApp.Security;

// Tickets and Calendar serve several modules. The additional permission must stay within Maintenance.
public sealed class AdditionalMaintenanceScopeFilter(ApplicationDbContext db) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!UserAccessProfiles.HasAdditionalMaintenanceAccess(context.HttpContext.User)) { await next(); return; }
        object? Argument(string key) => context.ActionArguments.TryGetValue(key, out var value) ? value : null;
        var controller = context.RouteData.Values["controller"]?.ToString() ?? "";
        var action = context.ActionDescriptor.RouteValues["action"] ?? "";
        if (controller.Equals("Calendar", StringComparison.OrdinalIgnoreCase) && action.Equals("Index", StringComparison.OrdinalIgnoreCase))
            context.ActionArguments["scope"] = "maintenance";
        if (controller.Equals("Tickets", StringComparison.OrdinalIgnoreCase))
        {
            if (action.Equals("Index", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(Argument("department")?.ToString(), "Inventario", StringComparison.OrdinalIgnoreCase))
                    context.ActionArguments["incidentType"] = "Salida de articulos";
                else context.ActionArguments["department"] = "Mantenimiento";
            }
            if (new[] { "Details", "DownloadPdf", "Edit", "QuickTake", "QuickAssign", "QuickStatus" }.Contains(action, StringComparer.OrdinalIgnoreCase))
            {
                if (Argument("id") is int id)
                {
                    var ticket = await db.Tickets.AsNoTracking().Where(x => x.Id == id)
                        .Select(x => new { x.Department, x.IncidentType }).SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                    if (ticket is not null)
                    {
                        var isMaintenance = string.Equals(ticket.Department, "Mantenimiento", StringComparison.OrdinalIgnoreCase);
                        var isDispatch = string.Equals(ticket.Department, "Inventario", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(ticket.IncidentType, "Salida de articulos", StringComparison.OrdinalIgnoreCase);
                        var posted = Argument("ticket") as Ticket;
                        if ((!isMaintenance && !isDispatch) || (posted is not null &&
                            (!string.Equals(posted.Department, ticket.Department, StringComparison.OrdinalIgnoreCase) ||
                             (isDispatch && !string.Equals(posted.IncidentType, ticket.IncidentType, StringComparison.OrdinalIgnoreCase)))))
                        { context.Result = new ForbidResult(); return; }
                        if (context.ActionArguments.ContainsKey("department")) context.ActionArguments["department"] = ticket.Department;
                    }
                }
            }
        }
        await next();
    }
}
