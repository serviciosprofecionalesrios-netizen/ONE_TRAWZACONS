using ITServiceDeskApp.Models;
using ITServiceDeskApp.ViewModels.Operaciones;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ITServiceDeskApp.Controllers;

public partial class OperacionesController
{
    [HttpGet]
    public async Task<IActionResult> DashboardInspeccion360(DateTime? from, DateTime? to, string? inspector, string? site,
        CancellationToken cancellationToken, int page = 1)
    {
        var today = DateTime.UtcNow.AddHours(-6).Date;
        var model = new Inspection360Dashboard
        {
            From = from?.Date ?? new DateTime(today.Year, today.Month, 1),
            To = to?.Date ?? today, Inspector = inspector, Site = site
        };
        var all = _context.HsInspections.AsNoTracking().Where(x => x.Category == "Inspección 360");
        model.Inspectors = await all.Select(x => x.Inspector).Distinct().OrderBy(x => x).ToListAsync(cancellationToken);
        model.Sites = await all.Select(x => x.Site).Distinct().OrderBy(x => x).ToListAsync(cancellationToken);
        if (model.From > model.To || model.To == DateTime.MaxValue.Date)
            ModelState.AddModelError("", "Selecciona un intervalo de fechas válido.");
        if (!ModelState.IsValid) return View(model);
        // Filter by registration date in Nicaragua, with an exclusive upper UTC bound.
        var start = DateTime.SpecifyKind(model.From.AddHours(6), DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(model.To.AddDays(1).AddHours(6), DateTimeKind.Utc);
        var query = all.Where(x => x.CreatedAtUtc >= start && x.CreatedAtUtc < end);
        if (!string.IsNullOrWhiteSpace(inspector)) query = query.Where(x => x.Inspector == inspector);
        if (!string.IsNullOrWhiteSpace(site)) query = query.Where(x => x.Site == site);
        // Avoid loading embedded photographs for charts and the paginated history.
        var records = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Select(x => new HsInspection { Id = x.Id, InspectionNumber = x.InspectionNumber,
                EquipmentCode = x.EquipmentCode, Inspector = x.Inspector, Site = x.Site,
                FindingsCount = x.FindingsCount, Status = x.Status, CreatedAtUtc = x.CreatedAtUtc })
            .ToListAsync(cancellationToken);
        model.Total = records.Count;
        model.WithFailures = records.Count(x => x.FindingsCount > 0);
        model.Failures = records.Sum(x => x.FindingsCount);
        static List<Inspection360Summary> Group(IEnumerable<HsInspection> rows, Func<HsInspection, string> key) =>
            rows.GroupBy(key).Select(group => new Inspection360Summary(group.Key, group.Count(),
                group.Count(x => x.FindingsCount > 0), group.Sum(x => x.FindingsCount)))
                .OrderByDescending(x => x.Inspections).ThenBy(x => x.Name).ToList();
        model.ByInspector = Group(records, x => x.Inspector);
        model.BySite = Group(records, x => x.Site);
        model.ByEquipment = Group(records, x => x.EquipmentCode ?? "Sin equipo").OrderByDescending(x => x.Failures).Take(10).ToList();
        model.Pages = Math.Max(1, (int)Math.Ceiling(model.Total / 20d));
        model.Page = Math.Clamp(page, 1, model.Pages);
        model.Records = records.Skip((model.Page - 1) * 20).Take(20).ToList();
        return View(model);
    }
}
