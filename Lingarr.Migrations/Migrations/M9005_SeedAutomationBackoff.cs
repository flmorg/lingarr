using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9005)]
public class M9005_SeedAutomationBackoff : Migration
{
    public override void Up()
    {
        Insert.IntoTable("settings").Row(new { key = "automation_max_failures", value = "3" });
        Insert.IntoTable("settings").Row(new { key = "automation_movie_processing_index", value = "0" });
        Insert.IntoTable("settings").Row(new { key = "automation_show_processing_index", value = "0" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "automation_max_failures" });
        Delete.FromTable("settings").Row(new { key = "automation_movie_processing_index" });
        Delete.FromTable("settings").Row(new { key = "automation_show_processing_index" });
    }
}
