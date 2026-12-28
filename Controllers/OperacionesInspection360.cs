using System.Text.Json;
using ITServiceDeskApp.Models;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.ViewModels.Operaciones;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace ITServiceDeskApp.Controllers;
public partial class OperacionesController
{
    private async Task LoadInspection360Masters(Inspection360Input input, CancellationToken cancellationToken)
    {
        input.Masters = await _context.OperationalMasterRecords.AsNoTracking()
            .Where(x => x.Kind == "equipos" || x.Kind == "gondolas" || x.Kind == "conductores")
            .OrderBy(x => x.Name).ToListAsync(cancellationToken);
        var users = await _context.Users.AsNoTracking().Where(x => x.IsActive)
            .Select(x => new { x.FullName, x.Email, x.Department }).ToListAsync(cancellationToken);
        input.InspectorOptions = users.Where(x =>
                Inspection360Evidence.IsNamedInspector(x.FullName, x.Email) ||
                Inspection360Evidence.SiteUserEmails.Contains(x.Email.Trim(), StringComparer.OrdinalIgnoreCase) ||
                new[] { x.FullName, x.Department }.Any(value =>
                    value.Contains("Limón", StringComparison.OrdinalIgnoreCase) ||
                    value.Contains("Limon", StringComparison.OrdinalIgnoreCase) ||
                    value.Contains("Libertad", StringComparison.OrdinalIgnoreCase)))
            .Select(x => x.FullName.Trim()).Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x).ToList();
    }

    [HttpGet]
    public async Task<IActionResult> Inspeccion360(int? id, CancellationToken cancellationToken, bool edit = false, int? savedId = null, bool download = false)
    {
        if (edit && !Inspection360Catalog.CanManage(User)) return Forbid();
        if (id.HasValue)
        {
            var record = await _context.HsInspections.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.Category == "Inspección 360", cancellationToken);
            if (record?.Inspection360Json is null) return NotFound();
            ViewData["Inspection360Record"] = record;
            var saved = JsonSerializer.Deserialize<Inspection360Input>(record.Inspection360Json);
            if (saved is null) return NotFound();
            saved.HeadPlate = Inspection360Catalog.ResolveHeadPlate(saved.Company, saved.EquipmentCode, saved.HeadPlate);
            if (edit)
            {
                ViewData["Inspection360Editing"] = true;
                await LoadInspection360Masters(saved, cancellationToken);
                if (!saved.InspectorOptions.Contains(saved.Inspector)) saved.InspectorOptions.Add(saved.Inspector);
            }
            return View(saved);
        }
        if (savedId.HasValue)
        {
            ViewData["Inspection360Saved"] = await _context.HsInspections.AsNoTracking()
                .Where(x => x.Id == savedId && x.Category == "Inspección 360")
                .Select(x => new HsInspection { Id = x.Id, EquipmentCode = x.EquipmentCode }).SingleOrDefaultAsync(cancellationToken);
            ViewData["Inspection360AutoDownload"] = download;
        }
        ViewData["Inspection360History"] = await _context.HsInspections.AsNoTracking()
            .Where(x => x.Category == "Inspección 360")
            .OrderByDescending(x => x.CreatedAtUtc).Take(30)
            .Select(x => new HsInspection { Id = x.Id, InspectionNumber = x.InspectionNumber,
                EquipmentCode = x.EquipmentCode, Inspector = x.Inspector, Status = x.Status })
            .ToListAsync(cancellationToken);
        var input = new Inspection360Input();
        await LoadInspection360Masters(input, cancellationToken);
        return View(input);
    }

    [HttpGet]
    public async Task<IActionResult> DescargarInspeccion360(int id, CancellationToken cancellationToken)
    {
        var record = await _context.HsInspections.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.Category == "Inspección 360", cancellationToken);
        if (record?.Inspection360Json is null) return NotFound();
        var input = JsonSerializer.Deserialize<Inspection360Input>(record.Inspection360Json);
        if (input is null) return NotFound();
        return File(Inspection360PdfService.Generate(record, input, _environment.WebRootPath),
            "application/pdf", $"Inspeccion360_{record.InspectionNumber}.pdf");
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(Inspection360Evidence.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = Inspection360Evidence.MaxRequestBytes)]
    public async Task<IActionResult> Inspeccion360(Inspection360Input input, CancellationToken cancellationToken, bool download = false, int? id = null)
    {
        if (id.HasValue ? !Inspection360Catalog.CanManage(User) : !Inspection360Catalog.CanSave(User)) return Forbid();
        HsInspection? existing = null;
        Inspection360Input? original = null;
        if (id.HasValue)
        {
            existing = await _context.HsInspections.SingleOrDefaultAsync(x => x.Id == id && x.Category == "Inspección 360", cancellationToken);
            if (existing?.Inspection360Json is null) return NotFound();
            original = JsonSerializer.Deserialize<Inspection360Input>(existing.Inspection360Json);
            if (original is null) return NotFound();
            ViewData["Inspection360Record"] = existing;
            ViewData["Inspection360Editing"] = true;
        }
        await LoadInspection360Masters(input, cancellationToken);
        if (original is not null && !input.InspectorOptions.Contains(original.Inspector)) input.InspectorOptions.Add(original.Inspector);
        if (!Inspection360Evidence.Sites.Contains(input.Site))
            ModelState.AddModelError(nameof(input.Site), "Selecciona uno de los sitios disponibles.");
        if (!input.InspectorOptions.Contains(input.Inspector))
            ModelState.AddModelError(nameof(input.Inspector), "Selecciona a quien verifica el equipo.");
        var photoFiles = input.PhotoFiles.Selected();
        if (input.RemovePhotoSlots.Any(key => !Inspection360Evidence.Slots.Any(slot => slot.Key == key)))
            ModelState.AddModelError(nameof(input.RemovePhotoSlots), "La selección de fotos a eliminar no es válida.");
        input.Photos = original?.Photos.Where(photo => !input.RemovePhotoSlots.Contains(photo.Slot)).ToList() ?? [];
        foreach (var slot in Inspection360Evidence.Slots)
        {
            if (!photoFiles.TryGetValue(slot.Key, out var photo)) continue;
            if (photo.Length == 0 || photo.Length > Inspection360Evidence.MaxPhotoBytes)
            {
                ModelState.AddModelError(nameof(input.PhotoFiles), $"{slot.Label}: selecciona una foto de hasta 5 MB.");
                continue;
            }
            await using var stream = photo.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();
            var contentType = Inspection360Evidence.ContentType(bytes);
            if (bytes.Length > Inspection360Evidence.MaxPhotoBytes || contentType is null)
                ModelState.AddModelError(nameof(input.PhotoFiles), $"{slot.Label}: utiliza una imagen JPG, PNG o WEBP válida (hasta 5 MB).");
            else
            {
                input.Photos.RemoveAll(x => x.Slot == slot.Key);
                input.Photos.Add(new Inspection360Photo { Slot = slot.Key, ContentType = contentType,
                    Base64 = Convert.ToBase64String(bytes) });
            }
        }
        var validCompany = input.Company is "EQUINOX" or "HOLCIM";
        var equipment = input.Masters.FirstOrDefault(x => x.Kind == "equipos" && x.Name == input.EquipmentCode &&
            validCompany && (x.CompanyClassification == input.Company || x.CompanyClassification == "HOLCIM/EQUINOX"));
        if (equipment is null)
            ModelState.AddModelError(nameof(input.EquipmentCode), "Selecciona un equipo de la empresa elegida.");
        // Use catalog data; HOLCIM's NM code includes a trade prefix that is not part of the plate.
        input.HeadPlate = equipment is null ? "" : Inspection360Catalog.ResolveHeadPlate(input.Company, equipment.Name, equipment.Plate);
        ModelState.Remove(nameof(input.HeadPlate));
        if (string.IsNullOrWhiteSpace(input.HeadPlate))
            ModelState.AddModelError(nameof(input.HeadPlate), "El equipo seleccionado no tiene placa registrada en los maestros.");
        var trailer = input.Masters.FirstOrDefault(x => x.Kind == "gondolas" &&
            (string.IsNullOrWhiteSpace(x.Plate) ? x.Name : x.Plate) == input.TrailerPlate);
        if (trailer is null)
            ModelState.AddModelError(nameof(input.TrailerPlate), "Selecciona una placa del maestro de góndolas.");
        input.TrailerCode = trailer?.Name;
        ModelState.Remove(nameof(input.TrailerCode));
        if (!input.Masters.Any(x => x.Kind == "conductores" && x.Name == input.DriverName))
            ModelState.AddModelError(nameof(input.DriverName), "Selecciona un conductor de los maestros.");
        if (!input.Odometer.HasValue) ModelState.AddModelError(nameof(input.Odometer), "Indica el odómetro.");
        var days = new[] { "L", "K", "M", "J", "V", "S", "D" };
        var dates = new List<DateTime>();
        foreach (var day in days)
        {
            var date = input.Dates.GetValueOrDefault(day);
            var signature = input.Signatures.GetValueOrDefault(day);
            if (string.IsNullOrWhiteSpace(date) && string.IsNullOrWhiteSpace(signature)) continue;
            if (!DateTime.TryParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsed) || string.IsNullOrWhiteSpace(signature) || signature.Length > 120)
                ModelState.AddModelError("", $"Completa la fecha y el nombre de quien firma para el día {day}.");
            else
            {
                if (((int)parsed.DayOfWeek + 6) % 7 != Array.IndexOf(days, day))
                    ModelState.AddModelError("", $"La fecha del día {day} no corresponde a ese día de la semana.");
                dates.Add(parsed);
            }
        }
        if (dates.Count == 0) ModelState.AddModelError("", "Completa al menos una fecha y su firma.");
        if (dates.Select(date => date.AddDays(-((int)date.DayOfWeek + 6) % 7)).Distinct().Count() > 1)
            ModelState.AddModelError("", "Las fechas deben pertenecer a la misma semana.");
        if (input.Dates.Keys.Concat(input.Signatures.Keys).Any(key => !days.Contains(key)))
            ModelState.AddModelError("", "Los días del formulario no son válidos.");
        if (input.FailedItems.Count > 100 || input.FailedItems.Any(id => !Inspection360Catalog.ItemIds.Contains(id)))
            ModelState.AddModelError("", "La selección de requisitos no es válida.");
        if (input.PassedItems.Count > 100 || input.PassedItems.Any(id => !Inspection360Catalog.ItemIds.Contains(id)) ||
            input.PassedItems.Intersect(input.FailedItems).Any())
            ModelState.AddModelError("", "Cada requisito debe tener una sola marca: X (malo) o ✓ (bueno).");
        if (!ModelState.IsValid)
        {
            input.Photos = original?.Photos ?? [];
            if (photoFiles.Count > 0)
                ModelState.AddModelError(nameof(input.PhotoFiles), "Corrige los datos indicados y vuelve a seleccionar las fotos antes de guardar.");
            return View("Inspeccion360", input);
        }
        input.FailedItems = input.FailedItems.Distinct().ToList();
        input.PassedItems = input.PassedItems.Distinct().ToList();
        // The JSON keeps the full master name; summary columns retain their existing limits.
        var equipmentName = input.EquipmentCode.Trim();
        input.RemovePhotoSlots = [];
        var record = existing ?? new HsInspection
        {
            InspectionNumber = "360-" + Guid.NewGuid().ToString("N")[..20],
            Category = "Inspección 360", CreatedBy = User.Identity?.Name ?? "Sistema", CreatedAtUtc = DateTime.UtcNow
        };
        record.InspectionDateUtc = DateTime.SpecifyKind(dates.Min().AddHours(6), DateTimeKind.Utc);
        record.Site = input.Site;
        record.Area = equipmentName[..Math.Min(equipmentName.Length, 120)];
        record.EquipmentCode = equipmentName[..Math.Min(equipmentName.Length, 80)];
        record.Inspector = input.Inspector.Trim();
        record.Status = input.FailedItems.Count > 0 ? "Requiere reparación" : "Completada";
        record.FindingsCount = input.FailedItems.Count;
        record.CriticalFindingsCount = input.FailedItems.Count;
        record.ScorePercent = Math.Round(100m * (Inspection360Catalog.ItemIds.Count - input.FailedItems.Count) / Inspection360Catalog.ItemIds.Count, 2);
        record.Notes = input.Observations;
        record.Inspection360Json = JsonSerializer.Serialize(input);
        record.UpdatedAtUtc = DateTime.UtcNow;
        if (existing is null) _context.HsInspections.Add(record);
        await _context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Inspeccion360), new { id = (int?)null, savedId = record.Id, download });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EliminarInspeccion360(int id, CancellationToken cancellationToken)
    {
        if (!Inspection360Catalog.CanManage(User)) return Forbid();
        var record = await _context.HsInspections.SingleOrDefaultAsync(x => x.Id == id && x.Category == "Inspección 360", cancellationToken);
        if (record is null) return NotFound();
        _context.HsInspections.Remove(record);
        await _context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(DashboardInspeccion360));
    }
}
