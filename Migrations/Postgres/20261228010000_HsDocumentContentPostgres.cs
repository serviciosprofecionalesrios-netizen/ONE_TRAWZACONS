using ITServiceDeskApp.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ITServiceDeskApp.Migrations.Postgres;

[DbContext(typeof(PostgresApplicationDbContext))]
[Migration("20261228010000_HsDocumentContentPostgres")]
public sealed class HsDocumentContentPostgres : ITServiceDeskApp.Migrations.HsDocumentContent
{
    protected override bool IsPostgres => true;
}
