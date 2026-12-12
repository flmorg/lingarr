namespace Lingarr.Server.Models;

public class DictionaryProofreadResult
{
    public int Flagged { get; set; }
    public Dictionary<int, List<string>> Remaining { get; set; } = [];
}
