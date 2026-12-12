using ITServiceDeskApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace ITServiceDeskApp.Migrations;
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261211010000_Inspection360")]
public class Inspection360 : Migration
{
    protected virtual bool IsPostgres => false;
    protected override void Up(MigrationBuilder m) =>
        m.AddColumn<string>("Inspection360Json", "HsInspections", type: IsPostgres ? "text" : "nvarchar(max)", nullable: true);
    protected override void Down(MigrationBuilder m) => m.DropColumn("Inspection360Json", "HsInspections");
}
