using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9002)]
public class M9002_AddTranslationProgress : Migration
{
    public override void Up()
    {
        Alter.Table("translation_requests")
            .AddColumn("progress").AsInt32().NotNullable().WithDefaultValue(0)
            .AddColumn("processed_lines").AsInt32().Nullable()
            .AddColumn("total_lines").AsInt32().Nullable();
    }

    public override void Down()
    {
        foreach (string column in new[] { "total_lines", "processed_lines", "progress" })
        {
            if (Schema.Table("translation_requests").Column(column).Exists())
            {
                Delete.Column(column).FromTable("translation_requests");
            }
        }
    }
}
