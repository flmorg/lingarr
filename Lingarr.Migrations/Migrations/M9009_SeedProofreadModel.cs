using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9009)]
public class M9009_SeedProofreadModel : Migration
{
    public override void Up()
    {
        Insert.IntoTable("settings").Row(new { key = "proofread_model", value = "" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "proofread_model" });
    }
}
