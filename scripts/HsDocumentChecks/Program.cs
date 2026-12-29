using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using ITServiceDeskApp.Controllers;
using ITServiceDeskApp.Data;
using ITServiceDeskApp.Models;
using ITServiceDeskApp.Services;
using ITServiceDeskApp.ViewModels.Hs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.FileProviders;
using OfficeOpenXml;
void Check(bool ok,string message){if(!ok)throw new Exception(message);Console.WriteLine("PASS "+message);}
var root=Path.Combine(Path.GetTempPath(),"hs-doc-check-"+Guid.NewGuid());Directory.CreateDirectory(root);
var options=new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
using var db=new ApplicationDbContext(options);
HsController Controller(ApplicationDbContext? context=null){
 var http=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name,"Document QA")],"test"))};
 return new HsController(context??db,new Env(root)){ControllerContext=new(){HttpContext=http},TempData=new TempDataDictionary(http,new TempDataProvider())};
}
byte[] Word(string text){using var output=new MemoryStream();using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true)){using var writer=new StreamWriter(zip.CreateEntry("word/document.xml").Open());writer.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>"+System.Net.WebUtility.HtmlEncode(text)+"</w:t></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>Celda de tabla</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>");}return output.ToArray();}
FormFile Upload(byte[] bytes,string name)=>new(new MemoryStream(bytes),0,bytes.Length,"file",name){Headers=new HeaderDictionary()};
var bytes=Word("Declaración de incidente <script>alert(1)</script>");
var form=new HsDocumentEditViewModel{Code="FOR-13",Title="Declaración",DocumentFile=Upload(bytes,"Declaración de incidente.docx")};
Check(await Controller().DocumentCreate(form) is RedirectToActionResult,"New document with attached Word saves");
var saved=db.HsDocuments.Single();
Check(saved.FileContent!.SequenceEqual(bytes) && saved.FileName=="Declaración de incidente.docx" && saved.FilePath==null,"Original bytes and Unicode filename are stored in database instead of temporary disk");
using(var second=new ApplicationDbContext(options)){
 var viewer=(HsDocumentViewer)((ViewResult)await Controller(second).DocumentView(saved.Id)).Model!;
 Check(viewer.Available && viewer.PreviewHtml!.Contains("Celda de tabla") && viewer.PreviewHtml.Contains("&lt;script&gt;") && !viewer.PreviewHtml.Contains("<script>"),"New request previews Word text/tables and safely encodes markup");
 var original=(FileContentResult)await Controller(second).DocumentFile(saved.Id,true);
 Check(original.FileContents.SequenceEqual(bytes) && original.FileDownloadName=="Declaración de incidente.docx","Download returns exact original with accented filename");
}
var list=(List<HsDocument>)((ViewResult)await Controller().Documents()).Model!;
Check(list.Single().FileName!=null && list.Single().FileContent==null,"Document list excludes binary payloads");
var lost=new HsDocument{Code="LOST",Title="Original ausente",FilePath="/uploads/hs/documents/94a8ae8398244aa18705be4aef43a14b_FOR-13.docx"};db.Add(lost);await db.SaveChangesAsync();
Check(!((HsDocumentViewer)((ViewResult)await Controller().DocumentView(lost.Id)).Model!).Available,"Missing historical attachment opens recovery page without throwing 404");
Check(await Controller().DocumentFile(lost.Id) is RedirectToActionResult{ActionName:"DocumentView"},"Missing original file returns to document rather than broken static URL");
var count=db.HsDocuments.Count();
Check(await Controller().DocumentUpload(lost.Id,Upload(bytes,"restaurado.docx")) is RedirectToActionResult && db.HsDocuments.Count()==count && lost.FileContent!.SequenceEqual(bytes),"Reattach restores same document without duplicate metadata rows");
Check(((HsDocumentViewer)((ViewResult)await Controller().DocumentView(lost.Id)).Model!).Available,"Reattached document immediately previews");
var before=lost.FileContent;
await Controller().DocumentUpload(lost.Id,null);
Check(ReferenceEquals(before,lost.FileContent),"Empty replacement preserves existing attachment");
var large=new FormFile(new MemoryStream(),0,HsDocumentPreview.MaxFileBytes+1,"file","oversize.pdf");
await Controller().DocumentUpload(lost.Id,large);
Check(ReferenceEquals(before,lost.FileContent),"Oversize replacement preserves existing attachment");
var legacyDir=Path.Combine(root,"uploads","hs","documents");Directory.CreateDirectory(legacyDir);
File.WriteAllBytes(Path.Combine(legacyDir,"old.docx"),bytes);
var legacy=new HsDocument{Code="LEGACY",Title="Antiguo",FilePath="/uploads/hs/documents/old.docx"};db.Add(legacy);await db.SaveChangesAsync();
Check(((HsDocumentViewer)((ViewResult)await Controller().DocumentView(legacy.Id)).Model!).Available && legacy.FileContent!.SequenceEqual(bytes),"Existing legacy disk file is recovered into persistent database storage");
var outside=Path.Combine(root,"secret.txt");File.WriteAllText(outside,"private");
foreach(var unsafePath in new[]{"/uploads/hs/documents/../../../secret.txt","/uploads/hs/documents/..\\..\\secret.txt","https://external.example/file.docx"}){
 var blocked=new HsDocument{Code=Guid.NewGuid().ToString("N"),Title="Blocked",FilePath=unsafePath};db.Add(blocked);await db.SaveChangesAsync();
 Check(!((HsDocumentViewer)((ViewResult)await Controller().DocumentView(blocked.Id)).Model!).Available,"Legacy reader rejects traversal or external paths");
}
Check(await Controller().DocumentView(-1) is NotFoundResult && await Controller().DocumentUpload(-1,Upload(bytes,"a.docx")) is NotFoundResult,"Unknown document ids return 404");
var pdfBytes=Encoding.ASCII.GetBytes("%PDF-1.4\nfixture");var pdf=new HsDocument{Code="PDF",Title="PDF",FileName="a.pdf",FileContent=pdfBytes};db.Add(pdf);await db.SaveChangesAsync();
var inline=(FileContentResult)await Controller().DocumentFile(pdf.Id);
Check(inline.ContentType=="application/pdf" && inline.FileDownloadName=="" && inline.EnableRangeProcessing,"PDF serves inline with range support");
ExcelPackage.LicenseContext=LicenseContext.NonCommercial;
using(var package=new ExcelPackage()){
 var sheet=package.Workbook.Worksheets.Add("Reporte");sheet.Cells[1,1].Value="<img onerror=alert(1)>";sheet.Cells[2,1].Value=123;
 var preview=HsDocumentPreview.Render(package.GetAsByteArray(),"reporte.xlsx")!;
 Check(preview.Contains("123") && preview.Contains("&lt;img") && !preview.Contains("<img onerror"),"Excel preview includes values and safely encodes cell text");
}
Check(HsDocumentPreview.Render(bytes,"documento.doc")==null && !HsDocumentPreview.IsInline("file.html"),"Unsupported and active formats never render as raw HTML");
var corrupt=new HsDocument{Code="BAD",Title="Daño",FileName="bad.docx",FileContent=[1,2,3]};db.Add(corrupt);await db.SaveChangesAsync();
Check(((HsDocumentViewer)((ViewResult)await Controller().DocumentView(corrupt.Id)).Model!).PreviewMessage!=null,"Corrupt Office document offers download without crashing");
using(var sql=new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=unused;Database=unused;Trusted_Connection=True;TrustServerCertificate=True").Options)){
 var script=sql.GetService<IMigrator>().GenerateScript("20261211010000_Inspection360","20261228010000_HsDocumentContent");
 Check(script.Contains("varbinary(max)") && script.Contains("FileName"),"SQL Server migration generates binary and filename columns offline");
}
using(var pg=new PostgresApplicationDbContext(new DbContextOptionsBuilder<PostgresApplicationDbContext>().UseNpgsql("Host=unused;Database=unused;Username=unused;Password=unused").Options)){
 var script=pg.GetService<IMigrator>().GenerateScript("20261211010000_Inspection360Postgres","20261228010000_HsDocumentContentPostgres");
 Check(script.Contains("bytea") && script.Contains("FileName"),"PostgreSQL migration generates compatible binary columns offline");
}
sealed class TempDataProvider:ITempDataProvider{public IDictionary<string,object> LoadTempData(HttpContext context)=>new Dictionary<string,object>();public void SaveTempData(HttpContext context,IDictionary<string,object> values){}}
sealed class Env(string root):IWebHostEnvironment{
 public string ContentRootPath{get;set;}=root;public string WebRootPath{get;set;}=root;public string ApplicationName{get;set;}="Checks";public string EnvironmentName{get;set;}="Testing";
 public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();
}
