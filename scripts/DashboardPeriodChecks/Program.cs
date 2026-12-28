using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using ITServiceDeskApp.Controllers;
using ITServiceDeskApp.Data;
using ITServiceDeskApp.Services.Interfaces;
using ITServiceDeskApp.ViewModels.Operaciones;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS " + message); }
SeguimientoToneladasRowViewModel Row(int month, int day, decimal tonnes, decimal gallons) => new() {
    Equipo = "T1", Conductor = "Conductor", Procedencia = "TRITON", Estado = "FINALIZADO",
    FechaEvento = new DateTime(2026, month, day, 23, 59, 59), Toneladas = tonnes, CombustibleLitros = gallons, Viajes = 1
};
var source = new SeguimientoToneladasViewModel { FechaOperativa = new DateTime(2026,12,27), Rows = [Row(11,28,10,2),Row(12,1,20,4),Row(12,26,30,6),Row(12,27,40,8)] };
using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
var controller = new OperacionesController(null!,new Store(source),null!,null!,null!,null!,db,null!,null!,NullLogger<OperacionesController>.Instance,new TestEnvironment(),null!);
OperacionesDashboardViewModel Dashboard(string? range=null,string? from=null,string? to=null,string? month=null) => (OperacionesDashboardViewModel)((ViewResult)controller.Dashboard(range,from,to,month)).Model!;
var current=Dashboard();
Check(current.ToneladasMovilizadas==90 && current.DieselConsumidoGalones==18,"Default month filters totals");
Check(current.FechaCorteOperativo==new DateTime(2026,12,27) && current.ToneladasDescargadasDia==40,"Monthly daily cards retain operational cutoff");
Check(Dashboard("hoy").ToneladasMovilizadas==40,"Today includes records at 23:59:59");
Check(Dashboard("ayer").ToneladasMovilizadas==30,"Yesterday excludes other dates");
Check(Dashboard("semana").ToneladasMovilizadas==40,"Week starts on Sunday, matching diesel");
Check(Dashboard("equinox").ToneladasMovilizadas==100,"Equinox includes previous month from day 28");
var historical=Dashboard("mes",month:"2026-11");
Check(historical.ToneladasMovilizadas==10 && historical.Hasta==new DateTime(2026,11,30),"Historical month is selectable");
var custom=Dashboard("custom","2026-11-28","2026-12-01");
Check(custom.ToneladasMovilizadas==30 && custom.DieselConsumidoGalones==6,"Custom range crosses months with inclusive boundaries");
Check(custom.TopEquipos.Single().Toneladas==30 && custom.TendenciaDiaria.Count==2,"Rankings and daily chart use selected range");
Check(Dashboard("custom","2026-12-01","2026-11-28").ToneladasMovilizadas==30,"Reversed bounds normalize consistently");
var empty=Dashboard("mes",month:"2025-01");
Check(empty.ToneladasMovilizadas==0 && empty.DieselConsumidoGalones==0 && empty.TopEquipos.Count==0,"Empty period stays empty instead of showing all historical data");
Check(current.ProyeccionCierreMensualToneladas==Dashboard("hoy").ProyeccionCierreMensualToneladas,"Monthly projection retains full month context for same cutoff");
Check(source.Rows.Count==4,"Filtering preserves stored source rows");
// A grouped workbook row may represent several trips; count the imported Viajes value, not rows.
source.Rows[1].Viajes = 3;
source.Rows[1].CombustibleLitros = 4.25m;
var ranked = Dashboard();
Check(ranked.ConductoresMes.Single().Viajes == 5 && ranked.EquiposMes.Single().Viajes == 5, "Driver and equipment tables sum imported trip quantities");
Check(ranked.ConductoresMes.Single().DieselGalones == 18.25m && ranked.EquiposMes.Single().DieselGalones == 18.25m, "Both tables sum uploaded diesel in gallons without conversion");
var todayRanking = Dashboard("hoy");
Check(todayRanking.ConductoresMes.Single().Viajes == 1 && todayRanking.EquiposMes.Single().DieselGalones == 8m, "New columns respect the selected period");
var second = Row(12,27,15m,1.5m); second.Conductor = "Otro conductor"; second.Equipo = "T2"; second.Viajes = 2; source.Rows.Add(second);
var grouped = Dashboard("hoy");
Check(grouped.ConductoresMes.Single(x => x.Nombre == "Otro conductor").Viajes == 2 && grouped.ConductoresMes.Single(x => x.Nombre == "Conductor").DieselGalones == 8m, "Driver groups keep their own trips and diesel");
Check(grouped.EquiposMes.Single(x => x.Nombre == "T2").DieselGalones == 1.5m && grouped.EquiposMes.Single(x => x.Nombre == "T1").Viajes == 1, "Equipment groups keep their own trips and diesel");
Check(grouped.ConductoresMes.First().Nombre == "Conductor" && grouped.EquiposMes.First().Nombre == "T1", "Ranking remains ordered by tonnes");
sealed class Store(SeguimientoToneladasViewModel source):IOperacionesSeguimientoStore {
    public SeguimientoToneladasViewModel? Get()=>source;
    public void Save(SeguimientoToneladasViewModel model)=>throw new NotSupportedException();
}

sealed class TestEnvironment:IWebHostEnvironment{
 public string ContentRootPath{get;set;}=Path.Combine(Path.GetTempPath(),"goal-check-"+Guid.NewGuid());
 public string WebRootPath{get;set;}="";public string ApplicationName{get;set;}="checks";public string EnvironmentName{get;set;}="Testing";
 public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();
}
