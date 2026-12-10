using System.Text.Json.Serialization;

namespace P5Joker;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(CutIn.Clip))]
[JsonSerializable(typeof(P5Settings.Preferences))]
[JsonSerializable(typeof(P5Settings.SavedPreferences))]
internal partial class P5JsonContext : JsonSerializerContext
{
}
