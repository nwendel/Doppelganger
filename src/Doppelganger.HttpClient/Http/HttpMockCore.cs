using System.Net;
using System.Text;

namespace Doppelganger.Http;

/// <summary>
/// The state of an <see cref="HttpClientMock"/>: its setups and the requests sent. Every request is handled here: it
/// is recorded, then the latest matching setup responds, or the loose or strict fallback.
/// </summary>
internal sealed class HttpMockCore(MockBehavior behavior)
{
    private readonly Lock _lock = new();
    private readonly List<HttpSetup> _setups = [];
    private readonly List<Sent> _sent = [];

    public void AddSetup(HttpSetup setup)
    {
        lock (_lock)
        {
            _setups.Add(setup);
        }
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, Uri? baseAddress, CancellationToken cancellationToken)
    {
        // Buffered, so the code under test, the matchers and the delegates can all read the content
        string? body = null;
        if (request.Content is not null)
        {
            await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
            body = await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        var call = new HttpCall(request, baseAddress, body);
        HttpSetup[] setups;
        lock (_lock)
        {
            _sent.Add(new Sent(call));
            setups = [.. _setups];
        }

        // The latest matching setup wins
        for (var i = setups.Length - 1; i >= 0; i--)
        {
            if (setups[i].Matcher.Matches(call))
            {
                return setups[i].Respond(call);
            }
        }

        if (behavior == MockBehavior.Strict)
        {
            throw new MockException($"{call} was sent to a strict HttpClient mock, but has no setup.{DescribeSetups(setups)}");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
    }

    public void Verify(IRequestMatcher matcher, Times times)
    {
        int count;
        lock (_lock)
        {
            var matching = _sent.Where(s => matcher.Matches(s.Call)).ToArray();
            foreach (var sent in matching)
            {
                sent.Verified = true;
            }

            count = matching.Length;
        }

        if (!times.Matches(count))
        {
            throw new MockException($"Expected {matcher} to be sent {times}, but it was sent {Times.Format(count)}.{DescribeSent()}");
        }
    }

    public void VerifyNoOtherCalls()
    {
        Sent[] unverified;
        lock (_lock)
        {
            unverified = _sent.Where(static s => !s.Verified).ToArray();
        }

        if (unverified.Length > 0)
        {
            var requests = string.Join(Environment.NewLine, unverified.Select(static s => "    " + s.Call));
            throw new MockException($"Expected no other requests, but these were not verified:{Environment.NewLine}{requests}");
        }
    }

    private static string DescribeSetups(HttpSetup[] setups)
    {
        if (setups.Length == 0)
        {
            return $"{Environment.NewLine}The mock has no setups.";
        }

        var builder = new StringBuilder().AppendLine().Append("Setups:");
        foreach (var setup in setups)
        {
            builder.AppendLine().Append("    ").Append(setup);
        }

        return builder.ToString();
    }

    private string DescribeSent()
    {
        HttpCall[] calls;
        lock (_lock)
        {
            calls = _sent.Select(static s => s.Call).ToArray();
        }

        if (calls.Length == 0)
        {
            return $"{Environment.NewLine}No requests were sent.";
        }

        var builder = new StringBuilder().AppendLine().Append("Requests sent:");
        foreach (var call in calls)
        {
            builder.AppendLine().Append("    ").Append(call);
        }

        return builder.ToString();
    }

    private sealed class Sent(HttpCall call)
    {
        public HttpCall Call { get; } = call;

        public bool Verified { get; set; }
    }
}
