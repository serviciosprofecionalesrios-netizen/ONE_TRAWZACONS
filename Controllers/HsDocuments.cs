using ITServiceDeskApp.Models;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.ViewModels.Hs;
using Microsoft.AspNetCore.Mvc;

namespace ITServiceDeskApp.Controllers;

public partial class HsController
{
    [HttpGet]
    public async Task<IActionResult> DocumentView(int id)
    {
        var document = await _context.HsDocuments.FindAsync(id);
        if (document is null) return NotFound();
        var bytes = await LoadDocumentContent(document);
        var name = DocumentFileName(document);
        var model = new HsDocumentViewer { Id = id, Title = document.Title, FileName = name, Available = bytes is { Length: > 0 } };
        if (model.Available)
        {
            model.Inline = HsDocumentPreview.IsInline(name);
            if (!model.Inline)
            {
                try { model.PreviewHtml = HsDocumentPreview.Render(bytes!, name); }
                catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or IOException or ArgumentException or InvalidOperationException or NotSupportedException)
                { model.PreviewMessage = "No se pudo generar la vista previa. Puedes descargar el archivo original."; }
            }
        }
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> DocumentFile(int id, bool download = false)
    {
        var document = await _context.HsDocuments.FindAsync(id);
        if (document is null) return NotFound();
        var bytes = await LoadDocumentContent(document);
        if (bytes is not { Length: > 0 }) return RedirectToAction(nameof(DocumentView), new { id });
        var name = DocumentFileName(document);
        if (download || !HsDocumentPreview.IsInline(name))
            return File(bytes, HsDocumentPreview.ContentType(name), name);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(bytes, HsDocumentPreview.ContentType(name), enableRangeProcessing: true);
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(12 * 1024 * 1024)]
    public async Task<IActionResult> DocumentUpload(int id, IFormFile? file)
    {
        var document = await _context.HsDocuments.FindAsync(id);
        if (document is null) return NotFound();
        if (file is null || file.Length == 0 || file.Length > HsDocumentPreview.MaxFileBytes)
        {
            TempData["DocumentError"] = "Selecciona un archivo de hasta 10 MB.";
            return RedirectToAction(nameof(DocumentView), new { id });
        }
        await SetDocumentContent(document, file);
        await _context.SaveChangesAsync();
        TempData["DocumentMessage"] = "Archivo guardado correctamente.";
        return RedirectToAction(nameof(DocumentView), new { id });
    }

    private static string DocumentFileName(HsDocument document)
    {
        if (!string.IsNullOrWhiteSpace(document.FileName)) return document.FileName;
        var name = Path.GetFileName(document.FilePath ?? "");
        return name.Length > 33 && name[32] == '_' && Guid.TryParseExact(name[..32], "N", out _) ? name[33..] : name;
    }

    private static async Task SetDocumentContent(HsDocument document, IFormFile file)
    {
        await using var stream = new MemoryStream();
        await file.CopyToAsync(stream);
        document.FileContent = stream.ToArray();
        document.FileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (document.FileName.Length > 255) document.FileName = document.FileName[^255..];
        document.FilePath = null;
    }

    private async Task<byte[]?> LoadDocumentContent(HsDocument document)
    {
        if (document.FileContent is { Length: > 0 }) return document.FileContent;
        const string prefix = "/uploads/hs/documents/";
        if (document.FilePath is null || !document.FilePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var name = document.FilePath[prefix.Length..];
        if (name.Length == 0 || name.Contains('/') || name.Contains('\\') || name.Contains(':') || name is "." or "..") return null;
        var path = Path.Combine(_environment.WebRootPath, "uploads", "hs", "documents", name);
        if (!System.IO.File.Exists(path) || new FileInfo(path).Length > HsDocumentPreview.MaxFileBytes) return null;
        document.FileName = DocumentFileName(document);
        document.FileContent = await System.IO.File.ReadAllBytesAsync(path);
        await _context.SaveChangesAsync();
        return document.FileContent;
    }
}
