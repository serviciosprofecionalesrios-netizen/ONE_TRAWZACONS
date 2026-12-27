using System.Globalization;

namespace ITServiceDeskApp.Services;

public sealed record DieselPeriod(string Key, string Label, DateTime From, DateTime To)
{
    public static DieselPeriod Resolve(DateTime cutoff, string? range, string? from, string? to, string? month)
    {
        cutoff = cutoff.Date;
        var monthStart = new DateTime(cutoff.Year, cutoff.Month, 1);
        switch (range)
        {
            case "hoy": return new("hoy", "Hoy", cutoff, cutoff);
            case "ayer": return new("ayer", "Ayer", cutoff.AddDays(-1), cutoff.AddDays(-1));
            case "semana": return new("semana", "Semana", cutoff.AddDays(-(int)cutoff.DayOfWeek), cutoff);
            case "equinox":
                var basis = cutoff.Day >= 28 ? monthStart : monthStart.AddMonths(-1);
                return new("equinox", "Corte Equinox", basis.AddDays(27), cutoff);
            case "custom":
                var hasFrom = DateTime.TryParseExact(from, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start);
                var hasTo = DateTime.TryParseExact(to, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end);
                if (hasFrom || hasTo)
                {
                    if (!hasFrom) start = end;
                    if (!hasTo) end = start;
                    return new("custom", "Rango personalizado", start <= end ? start : end, start <= end ? end : start);
                }
                break;
        }
        if (DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var selected))
            return new("mes", "Mes", selected, selected.AddMonths(1).AddDays(-1));
        return new("mes", "Mes", monthStart, monthStart.AddMonths(1).AddDays(-1));
    }
}
