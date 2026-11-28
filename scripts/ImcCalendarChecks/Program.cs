using ITServiceDeskApp.Controllers;
using ITServiceDeskApp.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.Models;
using System.Reflection;
using System.Globalization;
void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
var parser = typeof(ImcSchedule).Assembly.GetType("ITServiceDeskApp.Services.ImcInspectionWorkbook")!.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static)!;
using var file = File.OpenRead(args[0]);
var rows = (List<OperationalImcInspection>)parser.Invoke(null, new object[]{file})!;
Console.WriteLine($"Workbook: {rows.Count} inspections, {rows.Min(x=>x.PresentedAt):yyyy-MM-dd} to {rows.Max(x=>x.PresentedAt):yyyy-MM-dd}");
Check(rows.Count > 0, "Attached workbook accepted by real importer");
OperationalImcInspection Row(DateTime date) => new(){ UnitCode="TEST-IMC", UnitKey="TESTIMC", PresentedAt=date, Month=date.ToString("yyyy-MM"), Color="Verde" };
var initial = Row(new DateTime(2026,1,1,23,59,0));
ImcScheduleRow At(DateTime today) => ImcSchedule.Build(new[]{initial},today).Single(x=>x.Unit=="TEST-IMC");
Check(At(new(2026,2,9)).Due == new DateTime(2026,2,15), "45 calendar days ignore submission hour");
Check(!At(new(2026,2,9)).Alert && At(new(2026,2,10)).Alert, "Alert starts exactly five days before");
Check(At(new(2026,2,15)).Status == "Inspección hoy" && At(new(2026,2,16)).Status == "Vencida", "Due and overdue boundaries");
var updated = ImcSchedule.Build(new[]{initial, Row(new DateTime(2026,2,14)),initial},new(2026,2,15)).Single(x=>x.Unit=="TEST-IMC");
Check(updated.Due == new DateTime(2026,3,31) && !updated.Alert,"Latest inspection resets deadline without duplicate equipment");
var baseline = ImcSchedule.Build([],new(2026,11,28));
foreach (var group in rows.GroupBy(x=>x.UnitKey))
    Check(baseline.Any(x=>x.Unit==group.First().UnitCode && x.PresentedAt>=group.Max(y=>y.PresentedAt)), "Attachment history included: " + group.Key);
var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
using var db = new ApplicationDbContext(options);
var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.Email,"monitoreo@trawzacons.com"),new Claim(ClaimTypes.Role,"Administrator")},"test")) };
var controller = new OperacionesController(null!,new OperacionesSeguimientoStore(db),null!,null!,null!,null!,db,null!,null!,NullLogger<OperacionesController>.Instance,null!,null!) {ControllerContext=new(){HttpContext=http},TempData=new TempDataDictionary(http,new MemoryTempData())};
async Task Import(byte[] bytes)
{
    using var stream = new MemoryStream(bytes);
    var result = await controller.ImportarInspeccionesImc(new FormFile(stream,0,bytes.Length,"imcFile","history.xlsx"),null,default,true);
    Check(result is RedirectToActionResult { ActionName: "CalendarioImc" } && !controller.TempData.ContainsKey("ImcImportError"), "Upload returns to calendar successfully");
}
await Import(File.ReadAllBytes(args[0]));
var count = db.OperationalImcInspections.Count();
var originalKeys = db.OperationalImcInspections.AsNoTracking().Select(x => new {x.Month,x.UnitKey,x.PresentedAt,x.Color}).ToArray();
await Import(File.ReadAllBytes(args[0]));
Check(count == db.OperationalImcInspections.Count(), "Repeated full upload adds no duplicates");
OfficeOpenXml.ExcelPackage.LicenseContext=OfficeOpenXml.LicenseContext.NonCommercial;
using var monthly=new OfficeOpenXml.ExcelPackage();
var sheet=monthly.Workbook.Worksheets.Add("Inspecciones");
sheet.Cells[1,1].Value="Unidad";sheet.Cells[1,2].Value="Presentada";sheet.Cells[1,3].Value="Semáforo";
sheet.Cells[2,1].Value="TEST-IMC";sheet.Cells[2,2].Value=new DateTime(2026,12,1);sheet.Cells[2,3].Value="Verde";
await Import(monthly.GetAsByteArray());
using var reopened = new ApplicationDbContext(options);
Check(reopened.OperationalImcInspections.Count()==count+1 && originalKeys.All(key=>reopened.OperationalImcInspections.Any(x=>x.Month==key.Month && x.UnitKey==key.UnitKey && x.PresentedAt==key.PresentedAt && x.Color==key.Color)), "Monthly upload persists and retains January history across contexts");
var calendar = (ViewResult)controller.CalendarioImc("2027-01");
Check(((IReadOnlyList<ImcScheduleRow>)calendar.Model!).Single(x=>x.Unit=="TEST-IMC").Due == new DateTime(2027,1,15),"Calendar controller reads persisted inspections");
sealed class MemoryTempData : ITempDataProvider
{
    public IDictionary<string,object> LoadTempData(HttpContext context)=>new Dictionary<string,object>();
    public void SaveTempData(HttpContext context,IDictionary<string,object> values){}
}

