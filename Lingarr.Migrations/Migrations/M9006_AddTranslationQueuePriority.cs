using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9006)]
public class M9006_AddTranslationQueuePriority : Migration
{
    public override void Up()
    {
        Alter.Table("translation_requests")
            .AddColumn("is_priority").AsBoolean().NotNullable().WithDefaultValue(false)
            .AddColumn("queued_at").AsDateTime().Nullable();

        Insert.IntoTable("settings").Row(new { key = "translation_queue_paused", value = "false" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "translation_queue_paused" });

        foreach (string column in new[] { "queued_at", "is_priority" })
        {
            if (Schema.Table("translation_requests").Column(column).Exists())
            {
                Delete.Column(column).FromTable("translation_requests");
            }
        }
    }
}
