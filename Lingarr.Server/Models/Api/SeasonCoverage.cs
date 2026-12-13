namespace Lingarr.Server.Models.Api;

public class SeasonCoverage
{
    public int SeasonId { get; set; }
    public int TotalEpisodes { get; set; }
    public List<LanguageCoverage> Languages { get; set; } = new();
}
