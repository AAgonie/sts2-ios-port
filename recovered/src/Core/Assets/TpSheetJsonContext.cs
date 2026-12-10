using System.Text.Json.Serialization;

namespace MegaCrit.Sts2.Core.Assets;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(TpSheetData))]
internal partial class TpSheetJsonContext : JsonSerializerContext
{
}
