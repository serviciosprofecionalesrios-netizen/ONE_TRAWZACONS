using ITServiceDeskApp.Models;

namespace ITServiceDeskApp.ViewModels.Operaciones;

public sealed class Inspection360Dashboard
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public string? Inspector { get; set; }
    public string? Site { get; set; }
    public List<string> Inspectors { get; set; } = [];
    public List<string> Sites { get; set; } = [];
    public int Total { get; set; }
    public int WithFailures { get; set; }
    public int Failures { get; set; }
    public int Page { get; set; }
    public int Pages { get; set; }
    public List<Inspection360Summary> ByInspector { get; set; } = [];
    public List<Inspection360Summary> BySite { get; set; } = [];
    public List<Inspection360Summary> ByEquipment { get; set; } = [];
    public List<HsInspection> Records { get; set; } = [];
}

public sealed record Inspection360Summary(string Name, int Inspections, int WithFailures, int Failures);
