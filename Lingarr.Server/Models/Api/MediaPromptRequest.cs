using System.ComponentModel.DataAnnotations;
using Lingarr.Core.Enum;

namespace Lingarr.Server.Models.Api;

public class MediaPromptRequest
{
    [EnumDataType(typeof(MediaType))]
    public required MediaType MediaType { get; set; }
    public required int Id { get; set; }
    public string? Glossary { get; set; }
    public string? PromptOverride { get; set; }
}
