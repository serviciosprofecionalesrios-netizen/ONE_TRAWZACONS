namespace ITServiceDeskApp.ViewModels.Hs;

public sealed class HsDocumentViewer
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string FileName { get; set; } = "";
    public bool Available { get; set; }
    public bool UploadMode { get; set; }
    public bool Inline { get; set; }
    public string? PreviewHtml { get; set; }
    public string? PreviewMessage { get; set; }
}
