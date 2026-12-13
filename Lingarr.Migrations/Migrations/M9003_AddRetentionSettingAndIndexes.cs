using FluentMigrator;

namespace Lingarr.Migrations.Migrations;

[Migration(9003)]
public class M9003_AddRetentionSettingAndIndexes : Migration
{
    private const string StatusIndex = "ix_translation_requests_status";
    private const string SubtitleTargetIndex = "ix_translation_requests_subtitle_to_translate_target_language";
    private const string CreatedAtIndex = "ix_translation_requests_created_at";
    private const string MovieRadarrIndex = "ix_movies_radarr_id";
    private const string EpisodeSonarrIndex = "ix_episodes_sonarr_id";
    private const string ShowSonarrIndex = "ix_shows_sonarr_id";

    public override void Up()
    {
        Insert.IntoTable("settings").Row(new { key = "translation_request_retention_days", value = "7" });

        Create.Index(StatusIndex).OnTable("translation_requests").OnColumn("status");
        Create.Index(CreatedAtIndex).OnTable("translation_requests").OnColumn("created_at");
        Create.Index(MovieRadarrIndex).OnTable("movies").OnColumn("radarr_id");
        Create.Index(EpisodeSonarrIndex).OnTable("episodes").OnColumn("sonarr_id");
        Create.Index(ShowSonarrIndex).OnTable("shows").OnColumn("sonarr_id");

        IfDatabase("sqlite", "postgresql").Create.Index(SubtitleTargetIndex)
            .OnTable("translation_requests")
            .OnColumn("subtitle_to_translate").Ascending()
            .OnColumn("target_language").Ascending();
        IfDatabase("mysql").Execute.Sql(
            $"CREATE INDEX {SubtitleTargetIndex} ON translation_requests (subtitle_to_translate(255), target_language(64))");
    }

    public override void Down()
    {
        DropIndexIfExists("translation_requests", SubtitleTargetIndex);
        DropIndexIfExists("shows", ShowSonarrIndex);
        DropIndexIfExists("episodes", EpisodeSonarrIndex);
        DropIndexIfExists("movies", MovieRadarrIndex);
        DropIndexIfExists("translation_requests", CreatedAtIndex);
        DropIndexIfExists("translation_requests", StatusIndex);

        Delete.FromTable("settings").Row(new { key = "translation_request_retention_days" });
    }

    private void DropIndexIfExists(string table, string index)
    {
        if (Schema.Table(table).Index(index).Exists())
        {
            Delete.Index(index).OnTable(table);
        }
    }
}
