using ITServiceDeskApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ITServiceDeskApp.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261228010000_HsDocumentContent")]
public class HsDocumentContent : Migration
{
    protected virtual bool IsPostgres => false;
    protected override void Up(MigrationBuilder m)
    {
        m.AddColumn<byte[]>("FileContent", "HsDocuments", type: IsPostgres ? "bytea" : "varbinary(max)", nullable: true);
        m.AddColumn<string>("FileName", "HsDocuments", type: IsPostgres ? "character varying(255)" : "nvarchar(255)", maxLength: 255, nullable: true);
    }
    protected override void Down(MigrationBuilder m)
    {
        m.DropColumn("FileContent", "HsDocuments");
        m.DropColumn("FileName", "HsDocuments");
    }
}
