using System.Text.Json.Serialization;
using Swivurl.Core.Ipc;
using Swivurl.Core.Models;

namespace Swivurl.Core.Storage;

/// <summary>Source-generated serializers: no reflection, so the Native AOT launcher stays small and fast.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    // Before the general string converter: an unknown name must not make the whole file unreadable.
    Converters = [
        typeof(LenientEnumConverter<ThemeMode>), typeof(LenientEnumConverter<BackdropKind>),
        typeof(LenientEnumConverter<PatternKind>), typeof(LenientEnumConverter<DayFilter>),
        typeof(LenientEnumConverter<DayOfWeek>)])]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(HistoryEntry))]
[JsonSerializable(typeof(LaunchRequest))]
internal sealed partial class SwivurlJsonContext : JsonSerializerContext;

/// <summary>Compact variant used for one-line formats (history lines, IPC frames).</summary>
[JsonSourceGenerationOptions(
    WriteIndented = false,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(HistoryEntry))]
[JsonSerializable(typeof(LaunchRequest))]
internal sealed partial class SwivurlCompactJsonContext : JsonSerializerContext;
