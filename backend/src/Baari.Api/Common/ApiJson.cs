using System.Text.Json;
using System.Text.Json.Serialization;

namespace Baari.Api.Common;

public static class ApiJson
{
    /// <summary>The same settings for the API and the live connection, so the web app sees one shape.</summary>
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    }
}
