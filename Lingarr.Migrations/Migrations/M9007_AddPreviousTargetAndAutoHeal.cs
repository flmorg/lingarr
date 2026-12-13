using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9007)]
public class M9007_AddPreviousTargetAndAutoHeal : Migration
{
    public override void Up()
    {
        Alter.Table("translation_request_lines")
            .AddColumn("previous_target").AsCustom("TEXT").Nullable();

        Insert.IntoTable("settings").Row(new { key = "auto_heal_untranslated_lines", value = "false" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "auto_heal_untranslated_lines" });

        if (Schema.Table("translation_request_lines").Column("previous_target").Exists())
        {
            Delete.Column("previous_target").FromTable("translation_request_lines");
        }
    }
}
