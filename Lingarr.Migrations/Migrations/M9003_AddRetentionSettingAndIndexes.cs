using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9003)]
public class M9003_AddRetentionSettingAndIndexes : Migration
{
    public override void Up()
    {
        Insert.IntoTable("settings").Row(new { key = "translation_request_retention_days", value = "7" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "translation_request_retention_days" });
    }
}
