using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PuppeteerSharp.Helpers.Json
{
    internal static class JsonHelper
    {
#pragma warning disable IL2026 // The reflection resolver is only used when JsonSerializer.IsReflectionEnabledByDefault is true, which trimmed apps turn off.
        public static readonly Lazy<JsonSerializerOptions> DefaultJsonSerializerSettings = new(() =>
        {
#if NET8_0_OR_GREATER
            IJsonTypeInfoResolver context;

            if (JsonSerializer.IsReflectionEnabledByDefault)
            {
                context = new DefaultJsonTypeInfoResolver();
            }
            else if (Puppeteer.ExtraJsonSerializerContext != null)
            {
                context = JsonTypeInfoResolver.Combine(
                    SystemTextJsonSerializationContext.Default,
                    Puppeteer.ExtraJsonSerializerContext
                );
            }
            else
            {
                context = SystemTextJsonSerializationContext.Default;
            }
#endif

            return new()
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
#if NET8_0_OR_GREATER
                TypeInfoResolver = context,
#endif
                Converters = { new HttpMethodConverter(), new JSHandleConverter() },
            };
        });
#pragma warning restore IL2026

        /// <summary>
        /// Convert a <see cref="JsonElement"/> to an object.
        /// </summary>
        /// <typeparam name="T">Type to convert the <see cref="JsonElement"/> to.</typeparam>
        /// <param name="element">Element to convert.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>Converted value.</returns>
        public static T ToObject<T>(
            this JsonElement element,
            JsonSerializerOptions options = null
        ) => Deserialize<T>(element, options ?? DefaultJsonSerializerSettings.Value);

        /// <summary>
        /// Convert a <see cref="JsonElement"/> to an object.
        /// </summary>
        /// <param name="element">Element to convert.</param>
        /// <param name="type">Type to convert the <see cref="JsonElement"/> to.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>Converted value.</returns>
        public static object ToObject(
            this JsonElement element,
            Type type,
            JsonSerializerOptions options = null
        ) => Deserialize(element, type, options ?? DefaultJsonSerializerSettings.Value);

        /// <summary>
        /// Serialize an object.
        /// </summary>
        /// <typeparam name="T">Object type.</typeparam>
        /// <param name="value">Object to serialize.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>Serialized object.</returns>
        public static string ToJson<T>(this T value, JsonSerializerOptions options = null) =>
            Serialize(value, options ?? DefaultJsonSerializerSettings.Value);

        /// <summary>
        /// Convert a <see cref="JsonDocument"/> to an object.
        /// </summary>
        /// <typeparam name="T">Type to convert the <see cref="JsonElement"/> to.</typeparam>
        /// <param name="document">Document to convert.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>Converted value.</returns>
        public static T ToObject<T>(
            this JsonDocument document,
            JsonSerializerOptions options = null
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            return document.RootElement.ToObject<T>(options ?? DefaultJsonSerializerSettings.Value);
        }

        /// <summary>
        /// Deserializes a string. On .NET 8+ it uses the options' <see cref="JsonTypeInfo"/>, so it is trim safe.
        /// </summary>
        /// <typeparam name="T">Type to deserialize to.</typeparam>
        /// <param name="json">JSON text.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>The deserialized value.</returns>
        public static T Deserialize<T>(string json, JsonSerializerOptions options = null)
        {
            options ??= DefaultJsonSerializerSettings.Value;
#if NET8_0_OR_GREATER
            return JsonSerializer.Deserialize(json, GetTypeInfo<T>(options));
#else
            return JsonSerializer.Deserialize<T>(json, options);
#endif
        }

        /// <summary>
        /// Deserializes UTF-8 JSON.
        /// </summary>
        /// <typeparam name="T">Type to deserialize to.</typeparam>
        /// <param name="utf8Json">UTF-8 JSON bytes.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>The deserialized value.</returns>
        public static T Deserialize<T>(
            ReadOnlySpan<byte> utf8Json,
            JsonSerializerOptions options = null
        )
        {
            options ??= DefaultJsonSerializerSettings.Value;
#if NET8_0_OR_GREATER
            return JsonSerializer.Deserialize(utf8Json, GetTypeInfo<T>(options));
#else
            return JsonSerializer.Deserialize<T>(utf8Json, options);
#endif
        }

        /// <summary>
        /// Deserializes a <see cref="JsonElement"/>.
        /// </summary>
        /// <typeparam name="T">Type to deserialize to.</typeparam>
        /// <param name="element">Element to convert.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>The deserialized value.</returns>
        public static T Deserialize<T>(JsonElement element, JsonSerializerOptions options = null)
        {
            options ??= DefaultJsonSerializerSettings.Value;
#if NET8_0_OR_GREATER
            return JsonSerializer.Deserialize(element, GetTypeInfo<T>(options));
#else
            return JsonSerializer.Deserialize<T>(element, options);
#endif
        }

        /// <summary>
        /// Deserializes a <see cref="JsonElement"/> to a runtime type.
        /// </summary>
        /// <param name="element">Element to convert.</param>
        /// <param name="type">Type to deserialize to.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>The deserialized value.</returns>
        public static object Deserialize(
            JsonElement element,
            Type type,
            JsonSerializerOptions options = null
        )
        {
            options ??= DefaultJsonSerializerSettings.Value;
#if NET8_0_OR_GREATER
            return JsonSerializer.Deserialize(element, GetTypeInfo(options, type));
#else
            return JsonSerializer.Deserialize(element, type, options);
#endif
        }

        /// <summary>
        /// Deserializes from a reader to a runtime type.
        /// </summary>
        /// <param name="reader">Reader.</param>
        /// <param name="type">Type to deserialize to.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>The deserialized value.</returns>
        public static object Deserialize(
            ref Utf8JsonReader reader,
            Type type,
            JsonSerializerOptions options
        )
        {
#if NET8_0_OR_GREATER
            return JsonSerializer.Deserialize(ref reader, GetTypeInfo(options, type));
#else
            return JsonSerializer.Deserialize(ref reader, type, options);
#endif
        }

        /// <summary>
        /// Serializes a value. When <typeparamref name="T"/> is <see cref="object"/>, the runtime type is used.
        /// </summary>
        /// <typeparam name="T">Declared type.</typeparam>
        /// <param name="value">Value to serialize.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>JSON text.</returns>
        public static string Serialize<T>(T value, JsonSerializerOptions options = null)
        {
            options ??= DefaultJsonSerializerSettings.Value;
#if NET8_0_OR_GREATER
            return JsonSerializer.Serialize(value, GetTypeInfoForValue(value, options));
#else
            return JsonSerializer.Serialize(value, options);
#endif
        }

        /// <summary>
        /// Serializes a value to UTF-8 bytes.
        /// </summary>
        /// <typeparam name="T">Declared type.</typeparam>
        /// <param name="value">Value to serialize.</param>
        /// <param name="options">Serialization options.</param>
        /// <returns>UTF-8 JSON bytes.</returns>
        public static byte[] SerializeToUtf8Bytes<T>(T value, JsonSerializerOptions options = null)
        {
            options ??= DefaultJsonSerializerSettings.Value;
#if NET8_0_OR_GREATER
            return JsonSerializer.SerializeToUtf8Bytes(value, GetTypeInfoForValue(value, options));
#else
            return JsonSerializer.SerializeToUtf8Bytes(value, options);
#endif
        }

        /// <summary>
        /// Serializes a value to a writer.
        /// </summary>
        /// <typeparam name="T">Declared type.</typeparam>
        /// <param name="writer">Writer.</param>
        /// <param name="value">Value to serialize.</param>
        /// <param name="options">Serialization options.</param>
        public static void Serialize<T>(
            Utf8JsonWriter writer,
            T value,
            JsonSerializerOptions options
        )
        {
#if NET8_0_OR_GREATER
            JsonSerializer.Serialize(writer, value, GetTypeInfoForValue(value, options));
#else
            JsonSerializer.Serialize(writer, value, options);
#endif
        }

#if NET8_0_OR_GREATER
        private static System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> GetTypeInfo<T>(
            JsonSerializerOptions options
        ) =>
            (System.Text.Json.Serialization.Metadata.JsonTypeInfo<T>)GetTypeInfo(
                options,
                typeof(T)
            );

        private static System.Text.Json.Serialization.Metadata.JsonTypeInfo GetTypeInfoForValue<T>(
            T value,
            JsonSerializerOptions options
        ) =>
            GetTypeInfo(
                options,
                typeof(T) == typeof(object) && value is not null ? value.GetType() : typeof(T)
            );

#pragma warning disable IL2026 // Only reached when JsonSerializer.IsReflectionEnabledByDefault is true, which trimmed apps turn off.
        private static System.Text.Json.Serialization.Metadata.JsonTypeInfo GetTypeInfo(
            JsonSerializerOptions options,
            Type type
        )
        {
            // Caller-supplied options may have no resolver. The JsonSerializer overloads
            // populated it with the reflection resolver, GetTypeInfo does not.
            if (
                options.TypeInfoResolver is null
                && !options.IsReadOnly
                && JsonSerializer.IsReflectionEnabledByDefault
            )
            {
                options.TypeInfoResolver = new DefaultJsonTypeInfoResolver();
            }

            return options.GetTypeInfo(type);
        }
#pragma warning restore IL2026
#endif
    }
}
