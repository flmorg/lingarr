using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9001)]
public class M9001_SeedDictionaryProofread : Migration
{
    public override void Up()
    {
        Insert.IntoTable("settings").Row(new { key = "proofread_mode", value = "llm" });
        Insert.IntoTable("settings").Row(new { key = "proofread_after_translation", value = "false" });
        Insert.IntoTable("settings").Row(new { key = "proofread_dictionary_path", value = "/app/config/dictionaries" });
        Insert.IntoTable("settings").Row(new { key = "proofread_allowed_words", value = "" });
    }

    public override void Down()
    {
        Delete.FromTable("settings").Row(new { key = "proofread_mode" });
        Delete.FromTable("settings").Row(new { key = "proofread_after_translation" });
        Delete.FromTable("settings").Row(new { key = "proofread_dictionary_path" });
        Delete.FromTable("settings").Row(new { key = "proofread_allowed_words" });
    }
}
