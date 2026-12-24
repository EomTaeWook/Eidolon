using System.Text.Json.Serialization;

namespace Eidolon.Core.Infrastructure
{
    public class CodexReasoningLevelInfo
    {
        public CodexReasoningLevelInfo()
        {
        }

        [JsonPropertyName("effort")]
        public string Effort { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;
    }
}
