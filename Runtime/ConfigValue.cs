using System;
using System.Globalization;
using System.Text.Json;

namespace Unifetch
{
    public enum ConfigType { String, Boolean, Integer, Number, Json, Bytes }

    /// <summary>Проверенное значение. Text сохраняет исходную запись, в том числе пустые строки.</summary>
    public readonly struct ConfigValue
    {
        private readonly object _parsed;

        public ConfigType Type { get; }
        public string Text { get; }

        private ConfigValue(ConfigType type, string text, object parsed)
        {
            Type = type;
            Text = text;
            _parsed = parsed;
        }

        public static bool TryParse(ConfigType type, string text, out ConfigValue value)
        {
            value = default;
            if (text == null)
                return false;

            object parsed = null;
            switch (type)
            {
                case ConfigType.String:
                    break;
                case ConfigType.Boolean:
                    if (text == "0" || text == "1")
                        parsed = text == "1";
                    else if (bool.TryParse(text, out bool flag))
                        parsed = flag;
                    else
                        return false;
                    break;
                case ConfigType.Integer:
                    if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer))
                        return false;
                    parsed = integer;
                    break;
                case ConfigType.Number:
                    if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
                        double.IsInfinity(number) || double.IsNaN(number))
                        return false;
                    parsed = number;
                    break;
                case ConfigType.Json:
                    try { using var document = JsonDocument.Parse(text); }
                    catch (JsonException) { return false; }
                    catch (ArgumentException) { return false; }
                    break;
                case ConfigType.Bytes:
                    try { parsed = Convert.FromBase64String(text); }
                    catch (FormatException) { return false; }
                    break;
                default:
                    return false;
            }
            value = new ConfigValue(type, text, parsed);
            return true;
        }

        private void Require(ConfigType type)
        {
            if (Type != type || Text == null)
                throw new InvalidOperationException($"Expected {type}, got {Type}.");
        }

        public bool AsBoolean() { Require(ConfigType.Boolean); return (bool)_parsed; }
        public long AsInteger() { Require(ConfigType.Integer); return (long)_parsed; }
        public double AsNumber() { Require(ConfigType.Number); return (double)_parsed; }
        public byte[] AsBytes() { Require(ConfigType.Bytes); return (byte[])((byte[])_parsed).Clone(); }
        public JsonDocument AsJson() { Require(ConfigType.Json); return JsonDocument.Parse(Text); }
        public override string ToString() => Text ?? "";
    }
}
