using ITServiceDeskApp.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace ITServiceDeskApp.Controllers;
public partial class OperacionesController
{
    [HttpGet]
    public IActionResult CalendarioImc(string? month, bool all = true)
    {
        var today = HsCalendarSource.Local(DateTime.UtcNow).Date;
        var rows = ImcSchedule.Build(_context.OperationalImcInspections.AsNoTracking().ToArray(), today);
        ViewBag.Today = today;
        ViewBag.All = all;
        ViewBag.Month = DateTime.TryParseExact(month, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var selected) ? selected.ToString("yyyy-MM") : today.ToString("yyyy-MM");
        ViewBag.CanManage = OperationalFleetBoard.CanManage(User);
        return View(rows);
    }
}
