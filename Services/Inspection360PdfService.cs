using ITServiceDeskApp.Models;
using ITServiceDeskApp.ViewModels.Operaciones;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ITServiceDeskApp.Services;

public static class Inspection360PdfService
{
    public static byte[] Generate(HsInspection record, Inspection360Input input, string webRoot)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var logoPath = Path.Combine(webRoot, "images", "logo-trawzacons.png");
        var logo = File.Exists(logoPath) ? File.ReadAllBytes(logoPath) : null;
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(30);
            page.DefaultTextStyle(x => x.FontSize(9));
            page.Header().BorderBottom(2).BorderColor("#17365f").PaddingBottom(10).Column(header =>
            {
                header.Spacing(6);
                if (logo is not null) header.Item().Height(32).AlignLeft().Image(logo).FitHeight();
                header.Item().Text("TRAWZACONS · Inspección 360").Bold().FontSize(18).FontColor("#17365f");
                header.Item().Text($"Estado: {record.Status}").FontSize(10);
            });
            page.Content().PaddingVertical(12).Column(content =>
            {
                content.Spacing(10);
                content.Item().Text("Datos del equipo").Bold().FontSize(12).FontColor("#17365f");
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns => { columns.RelativeColumn(); columns.RelativeColumn(); });
                    foreach (var field in new[]
                    {
                        ("Empresa", input.Company), ("Sitio", string.IsNullOrWhiteSpace(input.Site) ? record.Site : input.Site),
                        ("Equipo", input.EquipmentCode), ("Placa de cabezal", Inspection360Catalog.ResolveHeadPlate(input.Company, input.EquipmentCode, input.HeadPlate)),
                        ("Placa de góndola", input.TrailerPlate), ("Conductor", input.DriverName),
                        ("Odómetro", input.Odometer?.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("es-NI"))),
                        ("Verifica el equipo", input.Inspector)
                    })
                        table.Cell().BorderBottom(1).BorderColor("#dce5f2").Padding(6)
                            .Text(text => { text.Span(field.Item1 + ": ").Bold(); text.Span(string.IsNullOrWhiteSpace(field.Item2) ? "No registrado" : field.Item2); });
                });
                var sketch = Path.Combine(webRoot, "img", "vehicle-inspection", "croquis-camion-volquete-3d.png");
                if (File.Exists(sketch)) content.Item().Height(185).Image(File.ReadAllBytes(sketch)).FitArea();
                content.Item().Text("Revisión del equipo").Bold().FontSize(12).FontColor("#17365f");
                content.Item().Text("X = malo. ✓ = bueno. — = sin revisar. Los requisitos marcados con X requieren reparación antes de operar.").FontSize(8);
                var failed = input.FailedItems.ToHashSet();
                var passed = input.PassedItems.ToHashSet();
                foreach (var zone in Inspection360Catalog.Zones)
                {
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns => { columns.ConstantColumn(46); columns.RelativeColumn(); });
                        table.Header(header =>
                        {
                            header.Cell().Background("#17365f").Padding(5).Text("Estado").FontColor(Colors.White).Bold();
                            header.Cell().Background("#17365f").Padding(5).Text(zone.Name).FontColor(Colors.White).Bold();
                        });
                        for (var index = 0; index < zone.Items.Length; index++)
                        {
                            var marked = failed.Contains($"{zone.Id}-{index}");
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(4).Text(marked ? "X" : passed.Contains($"{zone.Id}-{index}") ? "✓" : "—").Bold().FontColor(marked ? "#b91c1c" : passed.Contains($"{zone.Id}-{index}") ? "#15803d" : "#64748b");
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(4).Text(zone.Items[index]);
                        }
                    });
                }
                content.Item().Text("Observaciones").Bold().FontSize(12).FontColor("#17365f");
                content.Item().Text(string.IsNullOrWhiteSpace(input.Observations) ? "Sin observaciones." : input.Observations);
                content.Item().Text($"Situaciones inusuales: {(failed.Contains("10-0") ? "X · Detectadas" : passed.Contains("10-0") ? "✓ · Sin situaciones inusuales" : "Sin revisar")}");
                if (!string.IsNullOrWhiteSpace(input.UnusualSituation)) content.Item().Text(input.UnusualSituation);
                content.Item().Text("Registro semanal").Bold().FontSize(12).FontColor("#17365f");
                content.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns => { columns.ConstantColumn(65); columns.ConstantColumn(80); columns.RelativeColumn(); });
                    table.Header(header =>
                    {
                        foreach (var title in new[] { "Día", "Fecha", "Firma · nombre" })
                            header.Cell().Background("#eef3fa").Padding(5).Text(title).Bold();
                    });
                    foreach (var day in new[] { ("L", "Lunes"), ("K", "Martes"), ("M", "Miércoles"), ("J", "Jueves"), ("V", "Viernes"), ("S", "Sábado"), ("D", "Domingo") })
                    {
                        foreach (var value in new[] { day.Item2, input.Dates.GetValueOrDefault(day.Item1) ?? "—", input.Signatures.GetValueOrDefault(day.Item1) ?? "—" })
                            table.Cell().BorderBottom(1).BorderColor("#e2e8f0").Padding(5).Text(string.IsNullOrWhiteSpace(value) ? "—" : value);
                    }
                });
                if (input.Photos.Count > 0)
                {
                    content.Item().PageBreak();
                    content.Item().Text("Evidencias fotográficas").Bold().FontSize(12).FontColor("#17365f");
                    foreach (var slot in Inspection360Evidence.Slots)
                    {
                        var photo = input.Photos.FirstOrDefault(x => x.Slot == slot.Key);
                        if (photo is null) continue;
                        content.Item().ShowEntire().Column(panel =>
                        {
                            panel.Item().PaddingBottom(5).Text(slot.Label).Bold();
                            panel.Item().Height(230).Image(Convert.FromBase64String(photo.Base64)).FitArea();
                        });
                    }
                }
                content.Item().Text($"Guardada el {record.CreatedAtUtc.AddHours(-6):dd/MM/yyyy HH:mm} · Registrada por {record.CreatedBy}").FontSize(8).FontColor("#64748b");
            });
            page.Footer().AlignRight().Text(text => { text.Span("Página "); text.CurrentPageNumber(); text.Span(" de "); text.TotalPages(); });
        })).GeneratePdf();
    }
}
