using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArcadiaAPI.DataClasses;

internal sealed class InterlockGroupConverter : JsonConverter<bool>
{
    public override bool Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number when reader.TryGetInt32(out var value) && value is 0 or 1 => value == 1,
            _ => throw new JsonException("interlockGroup must be a Boolean or the integer 0 or 1.")
        };

    public override void Write(Utf8JsonWriter writer, bool value, JsonSerializerOptions options) =>
        writer.WriteBooleanValue(value);
}
