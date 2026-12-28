using System.Security.Claims;
using System.Text.Json;
using ITServiceDeskApp.Controllers;
using ITServiceDeskApp.Data;
using ITServiceDeskApp.Models;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.ViewModels.Operaciones;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

void Check(bool condition,string message) { if(!condition) throw new Exception(message); Console.WriteLine("PASS " + message); }
using var db=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
db.OperationalMasterRecords.AddRange(
    new(){Kind="equipos",Name="EQ-1",Plate="M123",RecordKey="equipos:EQ1",CompanyClassification="EQUINOX"},
    new(){Kind="gondolas",Name="G123",RecordKey="gondolas:G123"},
    new(){Kind="conductores",Name="Conductor Prueba",RecordKey="conductores:PRUEBA"});
db.Users.Add(new(){FullName="Roldan Jose Zamora Garcia",Email="roldanzamora@trawzacons.com",IsActive=true});
await db.SaveChangesAsync();
OperacionesController Controller() {
    var http=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Email,"admin@trawzacons.com"),new Claim(ClaimTypes.Role,"Administrator")],"test"))};
    return new OperacionesController(null!,null!,null!,null!,null!,null!,db,null!,null!,NullLogger<OperacionesController>.Instance,new TestEnvironment(),null!){ControllerContext=new(){HttpContext=http}};
}
Inspection360Input Valid()=>new(){Company="EQUINOX",Site="El Limón",EquipmentCode="EQ-1",HeadPlate="M123",TrailerPlate="G123",DriverName="Conductor Prueba",Inspector="Roldan Jose Zamora Garcia",Odometer=100,Dates=new(){["L"]="2026-12-07"},Signatures=new(){["L"]="Firma Prueba"}};
var mixed=Valid(); mixed.FailedItems=["1-0"]; mixed.PassedItems=["1-1","1-1","7-7"];
Check(await Controller().Inspeccion360(mixed,default) is RedirectToActionResult,"Mixed good/bad inspection saves");
var saved=db.HsInspections.Single();
var stored=JsonSerializer.Deserialize<Inspection360Input>(saved.Inspection360Json!)!;
Check(stored.FailedItems.SequenceEqual(["1-0"]) && stored.PassedItems.SequenceEqual(["1-1","7-7"]),"JSON persists both marks and deduplicates good items");
Check(saved.FindingsCount==1 && saved.Status=="Requiere reparación","Only X creates repair findings");
var reopened=(Inspection360Input)((ViewResult)await Controller().Inspeccion360(saved.Id,default)).Model!;
Check(reopened.PassedItems.Count==2 && reopened.FailedItems.Count==1,"Reopening restores both marks");
foreach(var scenario in new[]{"conflict","unknown","excess"}) {
    var input=Valid();
    if(scenario=="conflict") {input.FailedItems=["1-0"];input.PassedItems=["1-0"];}
    if(scenario=="unknown") input.PassedItems=["999-1"];
    if(scenario=="excess") input.PassedItems=Enumerable.Repeat("1-0",101).ToList();
    var controller=Controller();
    Check(await controller.Inspeccion360(input,default) is ViewResult && !controller.ModelState.IsValid && db.HsInspections.Count()==1,"Reject "+scenario+" without saving");
}
var good=Valid();good.PassedItems=["1-0","1-1","10-0"];
Check(await Controller().Inspeccion360(good,default,id:saved.Id) is RedirectToActionResult,"Administrator changes bad to good");
stored=JsonSerializer.Deserialize<Inspection360Input>(saved.Inspection360Json!)!;
Check(stored.FailedItems.Count==0 && stored.PassedItems.Count==3 && saved.FindingsCount==0 && saved.Status=="Completada","Good selections remove previous repair findings");
var legacy=JsonSerializer.Deserialize<Inspection360Input>("{\"FailedItems\":[\"1-0\"]}")!;
Check(legacy.PassedItems.Count==0 && legacy.FailedItems.Single()=="1-0","Legacy blanks stay unreviewed rather than good");
QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = true;
var download=(FileContentResult)await Controller().DescargarInspeccion360(saved.Id,default);
Check(System.Text.Encoding.ASCII.GetString(download.FileContents,0,5)=="%PDF-","PDF with check marks generates successfully");
var blank=(Inspection360Input)((ViewResult)await Controller().Inspeccion360((int?)null,default)).Model!;
Check(blank.PassedItems.Count==0 && blank.FailedItems.Count==0,"New inspection starts with neither mark");
sealed class TestEnvironment:IWebHostEnvironment {
    public string ContentRootPath{get;set;}=Path.Combine(Path.GetTempPath(),"inspection-status-checks");
    public string WebRootPath{get;set;}="";public string ApplicationName{get;set;}="Checks";public string EnvironmentName{get;set;}="Testing";
    public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();
}
