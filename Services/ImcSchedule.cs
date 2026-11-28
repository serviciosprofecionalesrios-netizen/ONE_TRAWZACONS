using ITServiceDeskApp.Models;
namespace ITServiceDeskApp.Services;
public sealed record ImcScheduleRow(string Unit, DateTime PresentedAt, DateTime Due, int Days, string Color, bool IsOverdue)
{
    public bool Alert => Days <= 5;
    public string Status => IsOverdue ? "Vencida" : Days == 0 ? "Inspección hoy" : Days <= 5 ? "Próxima a vencer" : "Programada";
}
public static class ImcSchedule
{
    private static readonly Lazy<ImcHistory.Inspection[]> CalendarHistory = new(() =>
    {
        using var stream = typeof(ImcSchedule).Assembly.GetManifestResourceStream("ITServiceDeskApp.Resources.ImcCalendarHistory.tsv")!;
        using var reader = new StreamReader(stream);
        reader.ReadLine();
        var rows = new List<ImcHistory.Inspection>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            rows.Add(new(fields[0], DateTime.ParseExact(fields[1], "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), fields[2]));
        }
        return rows.ToArray();
    });
    public static IReadOnlyList<ImcScheduleRow> Build(IEnumerable<OperationalImcInspection> uploaded, DateTime today)
    {
        var saved = uploaded.ToArray();
        // Uploaded records take precedence over snapshots for an identical submission time.
        return saved.Select(x => new ImcHistory.Inspection(x.UnitCode, x.PresentedAt, x.Color))
            .Concat(ImcHistory.Months().SelectMany(month => ImcHistory.InspectionsForMonth(month)))
            .Concat(CalendarHistory.Value)
            .GroupBy(x => HolcimMasterCatalog.Identifier(x.Unit))
            .Select(g => g.OrderByDescending(x => x.PresentedAt).First())
            .Select(x =>
            {
                var due = x.PresentedAt.Date.AddDays(x.Color switch { "Rojo" => 15, "Amarillo" => 5, "Verde" => 45, _ => throw new InvalidOperationException("Semáforo IMC no reconocido.") });
                return new ImcScheduleRow(x.Unit, x.PresentedAt, due, (due - today.Date).Days, x.Color, due < today.Date);
            })
            .OrderBy(x => x.Due).ThenBy(x => x.Unit).ToArray();
    }
}
