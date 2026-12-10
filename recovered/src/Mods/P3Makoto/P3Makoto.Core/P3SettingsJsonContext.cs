using System.Text.Json.Serialization;
using P3Makoto.Core;

namespace P3Makoto.Core
{
	[JsonSourceGenerationOptions(WriteIndented = true)]
	[JsonSerializable(typeof(P3Settings.Data))]
	internal partial class P3SettingsJsonContext : JsonSerializerContext
	{
	}
}
