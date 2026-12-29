using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using OfficeOpenXml;

namespace ITServiceDeskApp.Services;

public static class HsDocumentPreview
{
    public const int MaxFileBytes = 10 * 1024 * 1024;
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static string Encode(string value) => WebUtility.HtmlEncode(value);

    public static bool IsInline(string name) => Path.GetExtension(name).ToLowerInvariant() is ".pdf" or ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp";
    public static string ContentType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif", ".webp" => "image/webp",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".doc" => "application/msword", ".xls" => "application/vnd.ms-excel", ".txt" => "text/plain",
        _ => "application/octet-stream"
    };

    public static string? Render(byte[] bytes, string name)
    {
        if (bytes.Length > MaxFileBytes) throw new InvalidDataException("El archivo excede el tamaño permitido.");
        return Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".docx" => RenderWord(bytes), ".xlsx" => RenderExcel(bytes),
            ".txt" or ".csv" => "<pre>" + Encode(Encoding.UTF8.GetString(bytes)) + "</pre>",
            _ => null
        };
    }

    private static XDocument ReadXml(ZipArchiveEntry entry)
    {
        if (entry.Length > 4 * 1024 * 1024) throw new InvalidDataException("Documento demasiado grande para vista previa.");
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 });
        return XDocument.Load(reader);
    }

    private static string RenderWord(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entry = zip.GetEntry("word/document.xml") ?? throw new InvalidDataException("Falta el contenido del documento.");
        var xml = ReadXml(entry);
        var body = xml.Root?.Element(W + "body") ?? throw new InvalidDataException("Documento Word no válido.");
        var relationships = zip.GetEntry("word/_rels/document.xml.rels");
        var images = relationships is null ? new Dictionary<string, string>() : ReadXml(relationships).Root!.Elements()
            .Where(x => (string?)x.Attribute("TargetMode") != "External" && x.Attribute("Id") is not null)
            .GroupBy(x => (string)x.Attribute("Id")!).ToDictionary(x => x.Key, x => (string?)x.First().Attribute("Target") ?? "");
        var imageBytes = 0L;
        string Paragraph(XElement paragraph)
        {
            var html = new StringBuilder("<p>");
            foreach (var run in paragraph.Descendants(W + "r"))
            {
                var properties = run.Element(W + "rPr");
                var bold = properties?.Element(W + "b") is not null;
                var italic = properties?.Element(W + "i") is not null;
                if (bold) html.Append("<strong>");
                if (italic) html.Append("<em>");
                foreach (var text in run.Descendants().Where(x => x.Name == W + "t" || x.Name == W + "tab" || x.Name == W + "br"))
                    html.Append(text.Name == W + "br" ? "<br>" : text.Name == W + "tab" ? "&emsp;" : Encode(text.Value));
                if (italic) html.Append("</em>");
                if (bold) html.Append("</strong>");
                foreach (var image in run.Descendants(A + "blip"))
                {
                    if (!images.TryGetValue((string?)image.Attribute(R + "embed") ?? "", out var target)) continue;
                    var imageEntry = zip.GetEntry("word/" + target.TrimStart('/'));
                    if (imageEntry is null || imageEntry.Length > 2 * 1024 * 1024 || imageBytes + imageEntry.Length > 6 * 1024 * 1024 || !IsInline(target) || Path.GetExtension(target).Equals(".pdf", StringComparison.OrdinalIgnoreCase)) continue;
                    imageBytes += imageEntry.Length;
                    using var buffer = new MemoryStream(); using var source = imageEntry.Open(); source.CopyTo(buffer);
                    html.Append("<img alt=\"Imagen del documento\" src=\"data:").Append(ContentType(target)).Append(";base64,").Append(Convert.ToBase64String(buffer.ToArray())).Append("\">");
                }
            }
            return html.Append("</p>").ToString();
        }
        var result = new StringBuilder();
        foreach (var element in body.Elements())
        {
            if (element.Name == W + "p") result.Append(Paragraph(element));
            else if (element.Name == W + "tbl")
            {
                result.Append("<table><tbody>");
                foreach (var row in element.Elements(W + "tr"))
                {
                    result.Append("<tr>");
                    foreach (var cell in row.Elements(W + "tc"))
                    {
                        result.Append("<td>");
                        foreach (var paragraph in cell.Elements(W + "p")) result.Append(Paragraph(paragraph));
                        result.Append("</td>");
                    }
                    result.Append("</tr>");
                }
                result.Append("</tbody></table>");
            }
        }
        return result.ToString();
    }

    private static string RenderExcel(byte[] bytes)
    {
        // Bound expanded XML before EPPlus opens user-supplied workbooks.
        using (var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read))
            if (zip.Entries.Sum(x => x.Length) > 40L * 1024 * 1024) throw new InvalidDataException("Libro demasiado grande para vista previa.");
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
        using var package = new ExcelPackage(new MemoryStream(bytes));
        var html = new StringBuilder();
        foreach (var sheet in package.Workbook.Worksheets.Take(20))
        {
            html.Append("<h3>").Append(Encode(sheet.Name)).Append("</h3>");
            if (sheet.Dimension is null) { html.Append("<p>Hoja vacía.</p>"); continue; }
            var lastRow = Math.Min(sheet.Dimension.End.Row, 1000);
            var lastColumn = Math.Min(sheet.Dimension.End.Column, 60);
            html.Append("<table><tbody>");
            for (var row = sheet.Dimension.Start.Row; row <= lastRow; row++)
            {
                html.Append("<tr>");
                for (var column = sheet.Dimension.Start.Column; column <= lastColumn; column++)
                    html.Append("<td>").Append(Encode(sheet.Cells[row, column].Text)).Append("</td>");
                html.Append("</tr>");
            }
            html.Append("</tbody></table>");
            if (sheet.Dimension.End.Row > lastRow || sheet.Dimension.End.Column > lastColumn)
                html.Append("<p>Vista previa limitada a 1,000 filas y 60 columnas. Descarga el original para ver el contenido completo.</p>");
        }
        return html.ToString();
    }
}
