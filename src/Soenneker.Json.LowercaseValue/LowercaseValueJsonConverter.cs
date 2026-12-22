using System.Text.Json.Serialization;
using System.Text.Json;
using System;
using System.Buffers;
using System.Text;
using System.Text.Unicode;
using Soenneker.Extensions.String;

namespace Soenneker.Json.LowercaseValue;

/// <summary>
/// Converts JSON string values to invariant lowercase when reading and writing.
/// </summary>
public sealed class LowercaseValueJsonConverter : JsonConverter<object>
{
    // Static cached exception messages to reduce allocation cost for frequently thrown exceptions.
    private const string _cannotConvertError = $"{nameof(LowercaseValueJsonConverter)} cannot be applied to the specified type.";

    /// <summary>
    /// Determines whether the requested type is <see cref="string"/>.
    /// </summary>
    /// <param name="typeToConvert">The type to convert.</param>
    /// <returns><see langword="true"/> for <see cref="string"/>; otherwise, <see langword="false"/>.</returns>
    public override bool CanConvert(Type typeToConvert)
    {
        return typeToConvert == typeof(string);
    }

    /// <summary>
    /// Reads a JSON string and converts it to invariant lowercase.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="typeToConvert">The type to convert.</param>
    /// <param name="options">The options.</param>
    /// <returns>The result of the operation.</returns>
    public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (typeToConvert != typeof(string))
            throw new InvalidOperationException(_cannotConvertError);

        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Expected a JSON string but found {reader.TokenType}.");

        if (!reader.HasValueSequence && !reader.ValueIsEscaped)
        {
            ReadOnlySpan<byte> source = reader.ValueSpan;
            if (Ascii.IsValid(source))
            {
                return string.Create(source.Length, source, static (destination, bytes) =>
                    Ascii.ToLower(bytes, destination, out _));
            }

            if (source.Length < 64)
                return ReadUnicode(ref reader, source);
        }

        long length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length <= Array.MaxLength)
            return ReadEncoded(ref reader, (int)length);

        return reader.GetString()?.ToLowerInvariantFast();
    }

    private static string ReadUnicode(ref Utf8JsonReader reader, ReadOnlySpan<byte> source)
    {
        Span<char> buffer = stackalloc char[source.Length];
        if (Utf8.ToUtf16(source, buffer, out _, out int written, replaceInvalidSequences: false) != OperationStatus.Done)
            return reader.GetString()!;

        Span<char> value = buffer[..written];
        // Keep the original text for whole-string casing if the first
        // uppercase letter is non-ASCII, matching ToLowerInvariantFast.
        bool asciiLed = false;
        foreach (ref char c in value)
        {
            if (!char.IsUpper(c))
                continue;

            if (!asciiLed)
            {
                if (!char.IsAscii(c))
                    return string.Create(value.Length, (ReadOnlySpan<char>)value, static (destination, text) =>
                        text.ToLowerInvariant(destination));
                asciiLed = true;
            }

            c = char.ToLowerInvariant(c);
        }

        return new string(value);
    }

    private static string ReadEncoded(ref Utf8JsonReader reader, int length)
    {
        char[]? rented = null;
        Span<char> buffer = length <= 512 ? stackalloc char[length] : (rented = ArrayPool<char>.Shared.Rent(length));
        try
        {
            Span<char> value = buffer[..reader.CopyString(buffer)];
            if (!Ascii.IsValid(value))
                return string.Create(value.Length, (ReadOnlySpan<char>)value, static (destination, source) =>
                    LowerUnicode(source, destination));

            Ascii.ToLowerInPlace(value, out _);
            return value.ToString();
        }
        finally
        {
            if (rented is not null)
                ArrayPool<char>.Shared.Return(rented, clearArray: true);
        }
    }

    private static void LowerUnicode(ReadOnlySpan<char> source, Span<char> destination)
    {
        // Match ToLowerInvariantFast: the first uppercase character selects whole-string
        // Unicode casing or per-character casing for an ASCII-led change.
        bool asciiLed = false;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (char.IsAscii(c))
            {
                if (source.Length - i >= 64 && char.IsAscii(source[i + 1]) && Ascii.IsValid(source.Slice(i, 16)))
                {
                    Ascii.ToLower(source[i..], destination[i..], out int written);
                    asciiLed = asciiLed || !source.Slice(i, written).SequenceEqual(destination.Slice(i, written));
                    i += written - 1;
                    continue;
                }

                if (char.IsAsciiLetterUpper(c))
                {
                    asciiLed = true;
                    c = (char)(c + 32);
                }
            }
            else if (char.IsUpper(c))
            {
                if (!asciiLed)
                {
                    source.ToLowerInvariant(destination);
                    return;
                }

                c = char.ToLowerInvariant(c);
            }

            destination[i] = c;
        }
    }

    /// <summary>
    /// Writes a string as an invariant-lowercase JSON string.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="value">The value.</param>
    /// <param name="options">The options.</param>
    public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
    {
        if (value is not string stringValue)
            throw new InvalidOperationException(_cannotConvertError);

        if (stringValue.Length <= 512)
        {
            // ASCII characters map one-to-one to UTF-8 bytes, including those escaped by the JSON writer.
            Span<byte> utf8 = stackalloc byte[stringValue.Length];
            if (Ascii.ToLower(stringValue, utf8, out _) == OperationStatus.Done)
            {
                writer.WriteStringValue(utf8);
                return;
            }

            Span<char> lower = stackalloc char[stringValue.Length];
            LowerUnicode(stringValue, lower);
            writer.WriteStringValue(lower);
            return;
        }

        if (Ascii.IsValid(stringValue))
        {
            if (!stringValue.AsSpan().ContainsAnyInRange('A', 'Z'))
            {
                writer.WriteStringValue(stringValue);
                return;
            }

            byte[] rented = ArrayPool<byte>.Shared.Rent(stringValue.Length);
            try
            {
                Span<byte> utf8 = rented.AsSpan(0, stringValue.Length);
                Ascii.ToLower(stringValue, utf8, out _);
                writer.WriteStringValue(utf8);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rented, clearArray: true);
            }
            return;
        }

        char[] buffer = ArrayPool<char>.Shared.Rent(stringValue.Length);
        try
        {
            Span<char> lower = buffer.AsSpan(0, stringValue.Length);
            LowerUnicode(stringValue, lower);
            writer.WriteStringValue(lower);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer, clearArray: true);
        }
    }
}
