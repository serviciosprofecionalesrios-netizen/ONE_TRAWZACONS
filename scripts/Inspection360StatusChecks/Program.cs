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

// HOLCIM's trade prefix stays in the equipment code and is removed only from the head plate.
foreach (var entry in JsonDocument.Parse(File.ReadAllText("Resources/HolcimMastersSeed.json")).RootElement.EnumerateArray().Where(x => x.GetProperty("Kind").GetString() == "equipos"))
{
    var code = entry.GetProperty("Name").GetString()!;
    Check(Inspection360Catalog.ResolveHeadPlate("HOLCIM",code,null)==code[1..],"HOLCIM catalog plate: "+code);
}
Check(Inspection360Catalog.ResolveHeadPlate("HOLCIM","NM348793","NM348793")=="M348793", "Registered trade prefix is removed from the plate");
Check(Inspection360Catalog.ResolveHeadPlate("HOLCIM","NM348793","M123456")=="M123456", "Explicit physical plate is preserved");
Check(Inspection360Catalog.ResolveHeadPlate("EQUINOX","NM348793",null)=="" && Inspection360Catalog.ResolveHeadPlate("EQUINOX","NM348793","NM348793")=="NM348793", "EQUINOX is unchanged");
Check(Inspection360Catalog.ResolveHeadPlate("HOLCIM","OTHER",null)=="", "Unrecognized equipment codes do not invent a plate");
db.OperationalMasterRecords.Add(new(){Kind="equipos",Name="NM348793",Plate=null,RecordKey="equipos:NM348793",CompanyClassification="HOLCIM"});
await db.SaveChangesAsync();
var holcim=Valid();holcim.Company="HOLCIM";holcim.EquipmentCode="NM348793";holcim.HeadPlate="FORGED";
Check(await Controller().Inspeccion360(holcim,default) is RedirectToActionResult,"HOLCIM inspection saves with derived physical plate");
var holcimRecord=db.HsInspections.Single(x=>x.EquipmentCode=="NM348793");
var holcimStored=JsonSerializer.Deserialize<Inspection360Input>(holcimRecord.Inspection360Json!)!;
Check(holcimStored.EquipmentCode=="NM348793" && holcimStored.HeadPlate=="M348793","Save preserves equipment NM code and corrects plate regardless of submitted value");
Check(db.OperationalMasterRecords.Single(x=>x.Name=="NM348793").Plate==null,"Inspection does not rewrite the equipment master");
holcimStored.HeadPlate="NM348793";holcimRecord.Inspection360Json=JsonSerializer.Serialize(holcimStored);await db.SaveChangesAsync();
var legacyHolcim=(Inspection360Input)((ViewResult)await Controller().Inspeccion360(holcimRecord.Id,default)).Model!;
Check(legacyHolcim.HeadPlate=="M348793" && legacyHolcim.EquipmentCode=="NM348793","Legacy inspection displays corrected plate and original equipment code");
Check(await Controller().DescargarInspeccion360(holcimRecord.Id,default) is FileContentResult {ContentType:"application/pdf"},"Legacy HOLCIM PDF generates with corrected plate");
sealed class TestEnvironment:IWebHostEnvironment {
    public string ContentRootPath{get;set;}=Path.Combine(Path.GetTempPath(),"inspection-status-checks");
    public string WebRootPath{get;set;}="";public string ApplicationName{get;set;}="Checks";public string EnvironmentName{get;set;}="Testing";
    public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();
}
