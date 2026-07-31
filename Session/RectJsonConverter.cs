using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using WpfRect = System.Windows.Rect;

namespace UIInspector.Session
{
    /// <summary>
    /// Serializes <see cref="System.Windows.Rect"/> as a flat
    /// <c>{ "x": .., "y": .., "width": .., "height": .. }</c> object.
    ///
    /// A hand-written converter is required rather than the default reflection
    /// behaviour because <see cref="WpfRect"/> is hostile to it in two ways:
    ///   - It exposes a dozen derived properties (Left, Right, TopLeft, Size, …)
    ///     that would bloat the JSON and fight each other on the way back in.
    ///   - <see cref="WpfRect.Empty"/> stores infinities, which have no JSON
    ///     number representation, and its X/Y setters throw on an empty rect.
    /// Both hazards are collapsed to a zero rect here so a single odd capture can
    /// never corrupt the whole favorites file.
    /// </summary>
    internal sealed class RectJsonConverter : JsonConverter<WpfRect>
    {
        public override WpfRect Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException("Expected an object for a bounding rectangle.");

            double x = 0, y = 0, width = 0, height = 0;

            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName)
                    continue;

                string name = reader.GetString() ?? string.Empty;

                if (!reader.Read())
                    break;

                double value = reader.TokenType == JsonTokenType.Number
                    ? reader.GetDouble()
                    : 0;

                if (!double.IsFinite(value))
                    value = 0;

                switch (name.ToLowerInvariant())
                {
                    case "x":      x      = value; break;
                    case "y":      y      = value; break;
                    case "width":  width  = value; break;
                    case "height": height = value; break;
                }
            }

            // The Rect constructor throws on a negative extent.
            return new WpfRect(x, y, Math.Max(width, 0), Math.Max(height, 0));
        }

        public override void Write(
            Utf8JsonWriter writer, WpfRect value, JsonSerializerOptions options)
        {
            bool writable = !value.IsEmpty
                         && double.IsFinite(value.X)     && double.IsFinite(value.Y)
                         && double.IsFinite(value.Width) && double.IsFinite(value.Height);

            writer.WriteStartObject();
            writer.WriteNumber("x",      writable ? value.X      : 0);
            writer.WriteNumber("y",      writable ? value.Y      : 0);
            writer.WriteNumber("width",  writable ? value.Width  : 0);
            writer.WriteNumber("height", writable ? value.Height : 0);
            writer.WriteEndObject();
        }
    }
}
