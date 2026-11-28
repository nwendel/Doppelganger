using System.Text.Json;
using System.Text.Json.Nodes;

namespace Doppelganger.Http;

// Same web defaults as ReadFromJsonAsync and PostAsJsonAsync
internal static class HttpJson
{
    public static JsonSerializerOptions Options => JsonSerializerOptions.Web;

    public static bool TryParse(string json, out JsonNode? node)
    {
        try
        {
            node = JsonNode.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            node = null;
            return false;
        }
    }

    public static bool TryDeserialize(string json, Type type, out object? value)
    {
        try
        {
            value = JsonSerializer.Deserialize(json, type, Options);
            return true;
        }
        catch (JsonException)
        {
            value = null;
            return false;
        }
        catch (NotSupportedException)
        {
            value = null;
            return false;
        }
    }
}
