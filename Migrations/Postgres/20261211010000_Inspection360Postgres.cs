using ITServiceDeskApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace ITServiceDeskApp.Migrations.Postgres;
[DbContext(typeof(PostgresApplicationDbContext))]
[Migration("20261211010000_Inspection360Postgres")]
public sealed class Inspection360Postgres : ITServiceDeskApp.Migrations.Inspection360
{
    protected override bool IsPostgres => true;
}
