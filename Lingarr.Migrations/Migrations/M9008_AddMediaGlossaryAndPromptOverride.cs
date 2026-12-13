using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9008)]
public class M9008_AddMediaGlossaryAndPromptOverride : Migration
{
    private static readonly string[] Tables = ["shows", "movies"];
    private static readonly string[] Columns = ["glossary", "prompt_override"];

    public override void Up()
    {
        foreach (string table in Tables)
        {
            foreach (string column in Columns)
            {
                if (!Schema.Table(table).Column(column).Exists())
                {
                    Alter.Table(table).AddColumn(column).AsCustom("TEXT").Nullable();
                }
            }
        }
    }

    public override void Down()
    {
        foreach (string table in Tables)
        {
            foreach (string column in Columns)
            {
                if (Schema.Table(table).Column(column).Exists())
                {
                    Delete.Column(column).FromTable(table);
                }
            }
        }
    }
}
