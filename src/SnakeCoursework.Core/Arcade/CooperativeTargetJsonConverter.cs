using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnakeCoursework.Core.Arcade;

/// <summary>Хранит цель в виде строки цифр, чтобы большой счёт оставался точным при повторе.</summary>
internal sealed class CooperativeTargetJsonConverter : JsonConverter<BigInteger?>
{
    public override BigInteger? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.String && ArcadeOptions.TryParseCooperativeTarget(reader.GetString(), out BigInteger target))
            return target;
        throw new JsonException("Цель кооператива должна быть положительным целым числом.");
    }

    public override void Write(Utf8JsonWriter writer, BigInteger? value, JsonSerializerOptions options)
    {
        if (value is { } target) writer.WriteStringValue(target.ToString(CultureInfo.InvariantCulture));
        else writer.WriteNullValue();
    }
}
