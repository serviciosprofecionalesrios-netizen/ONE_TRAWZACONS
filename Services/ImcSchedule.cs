using ITServiceDeskApp.Models;
namespace ITServiceDeskApp.Services;
public sealed record ImcScheduleRow(string Unit, DateTime PresentedAt, DateTime Due, int Days)
{
    public bool Alert => Days <= 5;
    public string Status => Days < 0 ? "Vencida" : Days == 0 ? "Inspección hoy" : Days <= 5 ? "Próxima a vencer" : "Programada";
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
        return ImcHistory.Months(saved.Select(x => x.Month))
            .SelectMany(month => ImcHistory.InspectionsForMonth(month, saved))
            .Concat(CalendarHistory.Value)
            .GroupBy(x => HolcimMasterCatalog.Identifier(x.Unit))
            .Select(g => g.OrderByDescending(x => x.PresentedAt).First())
            .Select(x => new ImcScheduleRow(x.Unit, x.PresentedAt, x.PresentedAt.Date.AddDays(45),
                (x.PresentedAt.Date.AddDays(45) - today.Date).Days))
            .OrderBy(x => x.Due).ThenBy(x => x.Unit).ToArray();
    }
}

