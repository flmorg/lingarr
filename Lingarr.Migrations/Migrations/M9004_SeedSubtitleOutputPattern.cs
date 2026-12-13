using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9004)]
public class M9004_SeedSubtitleOutputPattern : Migration
{
    public override void Up()
    {
        Insert.IntoTable("settings").Row(new { key = "subtitle_output_pattern", value = "{name}.{lang}.{tag}" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "subtitle_output_pattern" });
    }
}
