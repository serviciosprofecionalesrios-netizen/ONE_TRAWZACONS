using ITServiceDeskApp.Models;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.ViewModels.Hs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ITServiceDeskApp.Controllers;

public partial class HsController
{
    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> DocumentView(int id, bool upload = false)
    {
        var document = await _context.HsDocuments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (document is null) return NotFound();
        var viewer = await BuildDocumentViewer(document);
        viewer.UploadMode = upload;
        return View(viewer);
    }

    private async Task<HsDocumentViewer> BuildDocumentViewer(HsDocument document)
    {
        var bytes = await LoadDocumentContent(document);
        var name = DocumentFileName(document);
        var model = new HsDocumentViewer { Id = document.Id, Title = document.Title, FileName = name, Available = bytes is { Length: > 0 } };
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
        return model;
    }

    [HttpGet, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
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
    public async Task<IActionResult> DocumentUpload(int id, [FromForm(Name = "file")] IFormFile? file)
    {
        var document = await _context.HsDocuments.AsTracking().SingleOrDefaultAsync(x => x.Id == id);
        if (document is null) return NotFound();
        var ajax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
        if (file is null || file.Length == 0 || file.Length > HsDocumentPreview.MaxFileBytes)
        {
            if (ajax) return UnprocessableEntity(new { error = "Selecciona un archivo de hasta 10 MB." });
            TempData["DocumentError"] = "Selecciona un archivo de hasta 10 MB.";
            return RedirectToAction(nameof(DocumentView), new { id });
        }
        try { await SetDocumentContent(document, file); }
        catch (InvalidDataException ex)
        {
            if (ajax) return UnprocessableEntity(new { error = ex.Message });
            TempData["DocumentError"] = ex.Message;
            return RedirectToAction(nameof(DocumentView), new { id });
        }
        _context.Entry(document).Property(x => x.FileContent).IsModified = true;
        await _context.SaveChangesAsync();
        await _context.Entry(document).ReloadAsync();
        if (document.FileContent is not { Length: > 0 })
        {
            const string error = "El archivo no quedó guardado. Intenta cargarlo nuevamente.";
            if (ajax) return UnprocessableEntity(new { error });
            TempData["DocumentError"] = error;
            return RedirectToAction(nameof(DocumentView), new { id });
        }
        if (ajax)
        {
            var viewer = await BuildDocumentViewer(document);
            return Json(new { viewer.Available, viewer.FileName, viewer.Inline, viewer.PreviewHtml, viewer.PreviewMessage,
                fileUrl = Url.Action(nameof(DocumentFile), new { id }), downloadUrl = Url.Action(nameof(DocumentFile), new { id, download = true }),
                message = "Archivo guardado. La vista previa está lista." });
        }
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
        if (stream.Length == 0 || stream.Length > HsDocumentPreview.MaxFileBytes || stream.Length != file.Length)
            throw new InvalidDataException("No se recibió el archivo completo. Selecciónalo de nuevo para cargarlo.");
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
        var tracked = await _context.HsDocuments.FindAsync(document.Id);
        if (tracked is not null)
        {
            tracked.FileName = document.FileName;
            tracked.FileContent = document.FileContent;
            await _context.SaveChangesAsync();
        }
        return document.FileContent;
    }
}
