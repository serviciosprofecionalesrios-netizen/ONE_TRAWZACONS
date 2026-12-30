using ITServiceDeskApp.Controllers;
using ITServiceDeskApp.Data;
using ITServiceDeskApp.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text;

void Check(bool condition, string message) { if (!condition) throw new Exception(message); Console.WriteLine("PASS " + message); }
var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
using var db = new ApplicationDbContext(options);
var repair = new Ticket { Department = "Mantenimiento", TicketNumber = "TK-PDF-001", UnitCode = "W-0001", Description = "Falla reportada, pendiente de diagnóstico", SLADeadline = DateTime.UtcNow.AddDays(1) };
db.Tickets.Add(repair);
await db.SaveChangesAsync();
TicketsController Controller(ApplicationDbContext context) => new(context, new Env(), null!, null!, NullLogger<TicketsController>.Instance, null!) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
var controller = Controller(db);
var first = (FileContentResult)await controller.DownloadPdf(repair.Id, "Mantenimiento");
Check(first.ContentType == "application/pdf" && Encoding.ASCII.GetString(first.FileContents, 0, 5) == "%PDF-", "Incomplete open repair downloads valid PDF without assigned technician, delivery PDF, costs or solution");
Check(first.FileDownloadName.StartsWith("OrdenMantenimiento_TK-PDF-001_") && first.FileDownloadName.EndsWith(".pdf"), "Download identifies the maintenance order");
Check(controller.Response.Headers.CacheControl.ToString().Contains("no-store"), "Download prevents reuse of stale cached report");
var output = Path.Combine(Path.GetTempPath(), "repair-pdf-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(output);
await File.WriteAllBytesAsync(Path.Combine(output, "incompleta.pdf"), first.FileContents);
repair.AssignedTechnician = "Mecánico de prueba";
repair.CostCenterCode = "CC-123";
repair.TechnicianCategory = "Mecánico";
repair.RepairActionsPerformed = string.Join("\n", Enumerable.Repeat("Se cambió el alternador y se verificó el sistema eléctrico.", 50));
repair.RootCause = "Alternador dañado";
repair.ComponentChanged = true;
repair.ChangedComponentName = "Alternador nuevo";
repair.SparePartPurchased = true;
repair.SparePartRequired = true;
repair.SparePartDetails = "Correa y alternador";
repair.TechnicalTestsPerformed = "Prueba de carga satisfactoria";
repair.Observations = "Información agregada después de la primera descarga";
repair.LaborCostCordoba = 1500m;
repair.Status = TicketStatus.InProgress;
await db.SaveChangesAsync();
using var nextRequest = new ApplicationDbContext(options);
var nextController = Controller(nextRequest);
var updated = (FileContentResult)await nextController.DownloadPdf(repair.Id, "Mantenimiento");
Check(Encoding.ASCII.GetString(updated.FileContents, 0, 5) == "%PDF-" && !updated.FileContents.SequenceEqual(first.FileContents), "New request regenerates PDF after saved updates, including long work notes");
Check((await nextRequest.Tickets.AsNoTracking().SingleAsync()).RepairActionsPerformed == repair.RepairActionsPerformed, "Download reads current saved record in separate database context");
await File.WriteAllBytesAsync(Path.Combine(output, "actualizada.pdf"), updated.FileContents);
Check(await nextController.DownloadPdf(-1, "Mantenimiento") is NotFoundResult, "Unknown repair returns 404");
Console.WriteLine("PDF fixtures: " + output);

sealed class Env : IWebHostEnvironment {
    public string WebRootPath { get; set; } = Path.GetFullPath("wwwroot");
    public string ContentRootPath { get; set; } = Path.GetFullPath(".");
    public string ApplicationName { get; set; } = "RepairPdfChecks";
    public string EnvironmentName { get; set; } = "Testing";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
