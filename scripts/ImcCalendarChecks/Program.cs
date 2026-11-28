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
using Microsoft.Extensions.DependencyInjection;
void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
var parser = typeof(ImcSchedule).Assembly.GetType("ITServiceDeskApp.Services.ImcInspectionWorkbook")!.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static)!;
using var file = File.OpenRead(args[0]);
var rows = (List<OperationalImcInspection>)parser.Invoke(null, new object[]{file})!;
Console.WriteLine($"Workbook: {rows.Count} inspections, {rows.Min(x=>x.PresentedAt):yyyy-MM-dd} to {rows.Max(x=>x.PresentedAt):yyyy-MM-dd}");
Check(rows.Count > 0, "Attached workbook accepted by real importer");
OperationalImcInspection Row(DateTime date) => new(){ UnitCode="TEST-IMC", UnitKey="TESTIMC", PresentedAt=date, Month=date.ToString("yyyy-MM"), Color="Verde" };
var initial = Row(new DateTime(2026,1,1,23,59,0));
ImcScheduleRow At(DateTime today) => ImcSchedule.Build(new[]{initial},today).Single(x=>x.Unit=="TEST-IMC");
Check(At(new(2026,2,9)).Due == new DateTime(2026,2,15), "45 calendar days include weekends and ignore submission hour");
Check(!At(new(2026,2,9)).Alert && At(new(2026,2,10)).Alert, "Alert starts exactly five days before");
Check(At(new(2026,2,15)).Status == "Inspección hoy" && At(new(2026,2,16)).Status == "Vencida", "Due and overdue boundaries");
var updated = ImcSchedule.Build(new[]{initial, Row(new DateTime(2026,2,14)),initial},new(2026,2,15)).Single(x=>x.Unit=="TEST-IMC");
Check(updated.Due == new DateTime(2026,3,31) && !updated.Alert,"Latest inspection resets deadline without duplicate equipment");
Check(At(new(2026,2,13)).Days==2 && At(new(2026,2,14)).Days==1, "Saturday and Sunday count in remaining days");
Check(At(new(2026,2,15)).Due.DayOfWeek==DayOfWeek.Sunday, "Sunday deadline stays on Sunday");
Check(At(new(2026,2,21)).IsOverdue, "Overdue stays expired during weekend");
var saturday = Row(new DateTime(2026,1,6));
Check(ImcSchedule.Build(new[]{saturday},new(2026,2,20)).Single(x=>x.Unit=="TEST-IMC").Due==new DateTime(2026,2,20), "45 days remain calendar days across weeks");
foreach(var color in new[]{"Verde","Amarillo","Rojo"})
{
    var latest = Row(new DateTime(2026,11,27)); latest.Color=color;
    Check(ImcSchedule.Build(new[]{initial,latest},new(2026,11,28)).Single(x=>x.Unit=="TEST-IMC").Color==color,"Latest inspection selects color "+color);
}
foreach(var rule in new[]{(Color:"Rojo",Due:new DateTime(2026,12,12),Days:15),(Color:"Amarillo",Due:new DateTime(2026,12,2),Days:5),(Color:"Verde",Due:new DateTime(2027,1,11),Days:45)})
{
    var inspection=Row(new DateTime(2026,11,27,23,59,0));inspection.Color=rule.Color;
    ImcScheduleRow Scheduled(DateTime today)=>ImcSchedule.Build(new[]{inspection},today).Single(x=>x.Unit=="TEST-IMC");
    Check(Scheduled(new(2026,11,27)).Due==rule.Due && Scheduled(new(2026,11,27)).Days==rule.Days,"Deadline follows latest inspection color: "+rule.Color);
    Check(!Scheduled(rule.Due.AddDays(-6)).Alert && Scheduled(rule.Due.AddDays(-5)).Alert,"Five-day alert boundary for "+rule.Color);
    Check(Scheduled(rule.Due).Status=="Inspección hoy" && Scheduled(rule.Due.AddDays(1)).IsOverdue,"Due and overdue states for "+rule.Color);
    var renewal=Row(new DateTime(2026,11,28));renewal.Color="Verde";
    Check(ImcSchedule.Build(new[]{inspection,renewal},new(2026,11,28)).Single(x=>x.Unit=="TEST-IMC").Due==new DateTime(2027,1,12),"New green inspection replaces previous deadline for "+rule.Color);
}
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
var builder=Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(new Microsoft.AspNetCore.Builder.WebApplicationOptions {ApplicationName=typeof(OperacionesController).Assembly.FullName});
builder.Services.AddControllersWithViews().AddApplicationPart(typeof(OperacionesController).Assembly);
builder.Services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
await using var renderApp=builder.Build();
using var scope=renderApp.Services.CreateScope();
var razor=scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Mvc.Razor.IRazorViewEngine>();
async Task<string> Render(bool all, string month)
{
    var renderHttp=new DefaultHttpContext {RequestServices=scope.ServiceProvider};
    var routes=new Microsoft.AspNetCore.Routing.RouteData(); routes.Routers.Add(new Microsoft.AspNetCore.Routing.RouteCollection());routes.Values["controller"]="Operaciones";
    var action=new ActionContext(renderHttp,routes,new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
    var view=razor.GetView(null,"/Views/Operaciones/CalendarioImc.cshtml",false);
    Check(view.Success,"Calendar Razor view resolves");
    var data=new Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary<IReadOnlyList<ImcScheduleRow>>(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(),new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary()) {Model=new[]{new ImcScheduleRow("GREEN-TEST",new(2026,12,1),new(2027,1,15),45,"Verde",false),new ImcScheduleRow("YELLOW-TEST",new(2026,11,1),new(2026,12,16),20,"Amarillo",false),new ImcScheduleRow("RED-TEST",new(2026,10,1),new(2026,12,3),4,"Rojo",false)}};
    data["Month"]=month;data["All"]=all;data["Today"]=new DateTime(2026,11,28);data["CanManage"]=false;
    using var writer=new StringWriter();
    await view.View!.RenderAsync(new Microsoft.AspNetCore.Mvc.Rendering.ViewContext(action,view.View,data,new TempDataDictionary(renderHttp,new MemoryTempData()),writer,new Microsoft.AspNetCore.Mvc.ViewFeatures.HtmlHelperOptions()));
    return System.Net.WebUtility.HtmlDecode(writer.ToString());
}
var allHtml=await Render(true,"2026-11");
Check(allHtml.Contains("Verdes (1)") && allHtml.Contains("Amarillas (1)") && allHtml.Contains("Rojas (1)"),"Separate green, yellow and red tables include all equipment");
Check(allHtml.Contains("15/01/2027") && allHtml.Contains("Fecha en que debe pasar") && allHtml.Contains("Días calendario restantes"),"Tables show actual due date and calendar day balance");
var monthHtml=await Render(false,"2027-01");
Check(monthHtml.Contains("GREEN-TEST") && !monthHtml.Contains("YELLOW-TEST") && monthHtml.Contains("Rojas (0)"),"Month filter applies to color tables without hiding global alerts");
sealed class MemoryTempData : ITempDataProvider
{
    public IDictionary<string,object> LoadTempData(HttpContext context)=>new Dictionary<string,object>();
    public void SaveTempData(HttpContext context,IDictionary<string,object> values){}
}
