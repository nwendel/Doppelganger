using System.Text.Json;
using System.Text.Json.Nodes;
using Doppelganger.Matching;

namespace Doppelganger.Http;

/// <summary>
/// Matches a request's JSON body: a plain value is compared with it as JSON, and a matcher gets it deserialized to the
/// matcher's type. A request without a body, or with one that is not JSON, never matches.
/// </summary>
internal sealed class BodyMatcher
{
    private readonly JsonNode? _expected;
    private readonly string? _expectedText;
    private readonly IArgumentMatcher? _matcher;
    private readonly Type? _matcherType;

    public BodyMatcher(object? value, Type type)
    {
        _expected = JsonSerializer.SerializeToNode(value, type, HttpJson.Options);
        _expectedText = _expected?.ToJsonString() ?? "null";
    }

    public BodyMatcher(IArgumentMatcher matcher, Type type)
    {
        _matcher = matcher;
        _matcherType = type;
    }

    public bool Matches(HttpCall call)
    {
        if (call.Body is null)
        {
            return false;
        }

        if (_matcher is null)
        {
            return HttpJson.TryParse(call.Body, out var actual) && JsonNode.DeepEquals(_expected, actual);
        }

        return HttpJson.TryDeserialize(call.Body, _matcherType!, out var value) && _matcher.Matches(value);
    }

    public override string ToString() => _expectedText ?? _matcher!.ToString()!;
}
