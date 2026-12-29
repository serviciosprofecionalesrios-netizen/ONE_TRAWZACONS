using System.Security.Claims;
using ITServiceDeskApp.Data;
using ITServiceDeskApp.Models;
using ITServiceDeskApp.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
ClaimsPrincipal Person(string email="leslieantonioespinoza@trawzacons.com",string profile=UserAccessProfiles.OperationsHsEditor)=>new(new ClaimsIdentity([new Claim(ClaimTypes.Email,email),new Claim(ClaimTypes.Role,"Administrator"),new Claim(UserAccessProfiles.ClaimType,profile)],"test"));
bool Allowed(string controller,string action,string method="GET",ClaimsPrincipal? user=null){
 var http=new DefaultHttpContext{User=user??Person()};http.Request.Method=method;
 var route=new RouteData();route.Values["controller"]=controller;
 var descriptor=new ActionDescriptor{RouteValues=new Dictionary<string,string?>{{"action",action}}};
 var context=new AuthorizationFilterContext(new ActionContext(http,route,descriptor),[]);
 new AccessProfileAuthorizationFilter().OnAuthorization(context);return context.Result is null;
}
Check(UserAccessProfiles.Resolve(Person())==UserAccessProfiles.OperationsHsEditor,"Leslie keeps Operations and HS profile");
Check(UserAccessProfiles.HasAdditionalMaintenanceAccess(Person()),"Leslie receives additional Maintenance access");
Check(UserAccessProfiles.HasAdditionalMaintenanceAccess(Person(" LESLIEANTONIOESPINOZA@TRAWZACONS.COM ")),"Email matching ignores case and surrounding whitespace");
foreach(var controller in new[]{"MaintenanceRepairs","MaintenanceInventory","MaintenanceReports","MaintenanceAppointments","MaintenanceTechnicians"})
 Check(Allowed(controller,"Index"),"Leslie opens "+controller);
foreach(var controller in new[]{"MaintenanceRepairs","MaintenanceInventory","MaintenanceAppointments"})
 Check(Allowed(controller,"Create","POST"),"Leslie uses maintenance operational forms: "+controller);
foreach(var action in new[]{"Index","MaintenanceBoard","GetMaintenanceMenuMetrics","CreateMaintenance","CreateMaintenanceDraft","CreateArticleOutput","Details","DownloadPdf","Edit","QuickTake","QuickAssign","QuickStatus"})
 Check(Allowed("Tickets",action,action.StartsWith("Quick")?"POST":"GET"),"Maintenance ticket action allowed: "+action);
Check(Allowed("Calendar","Index"),"Maintenance calendar is accessible");
foreach(var controller in new[]{"MaintenanceInventory","MaintenanceRepairs","Tickets"})
 Check(!Allowed(controller,"Delete","POST"),"Deletion remains restricted: "+controller);
Check(!Allowed("MaintenanceTechnicians","Create","POST"),"Technician administration remains restricted");
foreach(var controller in new[]{"Users","Finance","FinanceInvoices","Audit","InventoryMaster"})
 Check(!Allowed(controller,"Index"),"Unrelated module stays restricted: "+controller);
foreach(var action in new[]{"CreateFinance","ApproveFinanceRequest","FinanceAccounting","GetFinanceMenuMetrics","ApproveMaintenanceCost"})
 Check(!Allowed("Tickets",action,"POST"),"No new financial approval access: "+action);
Check(Allowed("Hs","Documents") && Allowed("Hs","DocumentUpload","POST") && Allowed("Operaciones","Dashboard") && Allowed("Operaciones","SeguimientoToneladas","POST"),"Existing HS and Operations access remains available");
Check(!Allowed("MaintenanceInventory","Index",user:Person("roldanzamora@trawzacons.com",UserAccessProfiles.OperationsHsReadOnly)),"Roldan does not inherit Leslie's grant");
Check(!Allowed("MaintenanceInventory","Index",user:Person("other@example.com")),"Other HS editors do not inherit Leslie's grant");
Check(Allowed("MaintenanceInventory","Index",user:Person(profile:UserAccessProfiles.OperationsHsReadOnly)),"Existing session with stale profile claim receives configured additional access");
var guest=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Email,"leslieantonioespinoza@trawzacons.com")]));
Check(!UserAccessProfiles.HasAdditionalMaintenanceAccess(guest),"Unauthenticated email never grants additional access");
using var db=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
db.Tickets.AddRange(new Ticket{Id=1,Department="Mantenimiento"},new Ticket{Id=2,Department="Finanzas"},new Ticket{Id=3,Department="IT"},new Ticket{Id=4,Department="Inventario",IncidentType="Salida de articulos"});await db.SaveChangesAsync();
async Task<(ActionExecutingContext Context,bool Called)> Scope(string controller,string action,Dictionary<string,object?> arguments,ClaimsPrincipal? user=null){
 var route=new RouteData();route.Values["controller"]=controller;
 var actionContext=new ActionContext(new DefaultHttpContext{User=user??Person()},route,new ActionDescriptor{RouteValues=new Dictionary<string,string?>{{"action",action}}});
 var context=new ActionExecutingContext(actionContext,[],arguments,new object());bool called=false;
 await new AdditionalMaintenanceScopeFilter(db).OnActionExecutionAsync(context,()=>{called=true;return Task.FromResult(new ActionExecutedContext(actionContext,[],new object()));});
 return(context,called);
}
var index=await Scope("Tickets","Index",new(){{"department","Finanzas"}});
Check(index.Called && (string)index.Context.ActionArguments["department"]! == "Mantenimiento","Shared ticket list is forced to Maintenance");
var outputs=await Scope("Tickets","Index",new(){{"department","Inventario"}});
Check(outputs.Called && (string)outputs.Context.ActionArguments["incidentType"]! == "Salida de articulos","Dispatch list cannot expose unrelated inventory requests");
var calendar=await Scope("Calendar","Index",new(){{"scope","it"}});
Check(calendar.Called && (string)calendar.Context.ActionArguments["scope"]! == "maintenance","Shared calendar is forced to Maintenance");
foreach(var action in new[]{"Details","DownloadPdf","Edit","QuickTake","QuickAssign","QuickStatus"}){
 Check((await Scope("Tickets",action,new(){{"id",1}})).Called,"Maintenance record allowed: "+action);
 foreach(var id in new[]{2,3}){var result=await Scope("Tickets",action,new(){{"id",id},{"department","Mantenimiento"}});Check(!result.Called && result.Context.Result is ForbidResult,"Reject out-of-module ticket "+id+" on "+action);}
}
Check((await Scope("Tickets","Details",new(){{"id",4}})).Called,"Maintenance dispatch record remains accessible");
var forged=await Scope("Tickets","Edit",new(){{"id",1},{"ticket",new Ticket{Id=1,Department="Finanzas"}}});
Check(!forged.Called && forged.Context.Result is ForbidResult,"Maintenance ticket cannot be moved into Finance through posted data");
var admin=await Scope("Tickets","Details",new(){{"id",2}},Person("admin@trawzacons.com"));
Check(admin.Called,"Configured administrator keeps existing unrestricted scope");
