namespace Lingarr.Server.Models.Api;

public class ShowCoverage
{
    public int ShowId { get; set; }
    public int TotalEpisodes { get; set; }
    public List<LanguageCoverage> Languages { get; set; } = new();
    public List<SeasonCoverage> Seasons { get; set; } = new();
}
