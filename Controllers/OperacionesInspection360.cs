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
    public async Task<IActionResult> Inspeccion360(int? id, CancellationToken cancellationToken)
    {
        if (id.HasValue)
        {
            var record = await _context.HsInspections.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == id && x.Category == "Inspección 360", cancellationToken);
            if (record?.Inspection360Json is null) return NotFound();
            ViewData["Inspection360Record"] = record;
            return View(JsonSerializer.Deserialize<Inspection360Input>(record.Inspection360Json));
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
    public async Task<IActionResult> Inspeccion360(Inspection360Input input, CancellationToken cancellationToken, bool download = false)
    {
        if (!Inspection360Catalog.CanSave(User)) return Forbid();
        await LoadInspection360Masters(input, cancellationToken);
        if (!Inspection360Evidence.Sites.Contains(input.Site))
            ModelState.AddModelError(nameof(input.Site), "Selecciona uno de los sitios disponibles.");
        if (!input.InspectorOptions.Contains(input.Inspector))
            ModelState.AddModelError(nameof(input.Inspector), "Selecciona a quien verifica el equipo.");
        var photoFiles = input.PhotoFiles.Selected();
        input.Photos = [];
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
                input.Photos.Add(new Inspection360Photo { Slot = slot.Key, ContentType = contentType,
                    Base64 = Convert.ToBase64String(bytes) });
        }
        var validCompany = input.Company is "EQUINOX" or "HOLCIM";
        var equipment = input.Masters.FirstOrDefault(x => x.Kind == "equipos" && x.Name == input.EquipmentCode &&
            validCompany && (x.CompanyClassification == input.Company || x.CompanyClassification == "HOLCIM/EQUINOX"));
        if (equipment is null)
            ModelState.AddModelError(nameof(input.EquipmentCode), "Selecciona un equipo de la empresa elegida.");
        // Always use the master's plate, including when a client submits a different value.
        input.HeadPlate = equipment?.Plate ?? "";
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
        if (!ModelState.IsValid)
        {
            input.Photos = [];
            if (photoFiles.Count > 0)
                ModelState.AddModelError(nameof(input.PhotoFiles), "Corrige los datos indicados y vuelve a seleccionar las fotos antes de guardar.");
            return View(input);
        }
        input.FailedItems = input.FailedItems.Distinct().ToList();
        // The JSON keeps the full master name; summary columns retain their existing limits.
        var equipmentName = input.EquipmentCode.Trim();
        var record = new HsInspection
        {
            InspectionNumber = "360-" + Guid.NewGuid().ToString("N")[..20],
            InspectionDateUtc = DateTime.SpecifyKind(dates.Min().AddHours(6), DateTimeKind.Utc),
            Site = input.Site, Area = equipmentName[..Math.Min(equipmentName.Length, 120)],
            EquipmentCode = equipmentName[..Math.Min(equipmentName.Length, 80)],
            Inspector = input.Inspector.Trim(), Category = "Inspección 360",
            Status = input.FailedItems.Count > 0 ? "Requiere reparación" : "Completada",
            FindingsCount = input.FailedItems.Count, CriticalFindingsCount = input.FailedItems.Count,
            ScorePercent = Math.Round(100m * (Inspection360Catalog.ItemIds.Count - input.FailedItems.Count) / Inspection360Catalog.ItemIds.Count, 2),
            Notes = input.Observations, Inspection360Json = JsonSerializer.Serialize(input),
            CreatedBy = User.Identity?.Name ?? "Sistema", CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow
        };
        _context.HsInspections.Add(record);
        await _context.SaveChangesAsync(cancellationToken);
        return RedirectToAction(download ? nameof(DescargarInspeccion360) : nameof(Inspeccion360), new { id = record.Id });
    }
}
