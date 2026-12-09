using System.Diagnostics;
using System.Text;

namespace InTask.Observability;

public static class MessageTrace
{
    public static ActivityContext Parent(string? parent, string? state)
    {
        ActivityContext.TryParse(parent, state, isRemote: true, out var context);
        return context;
    }

    public static ActivityContext Extract(IDictionary<string, object?>? headers)
    {
        string? Read(string key) => headers?.TryGetValue(key, out var value) == true && value is byte[] bytes
            ? Encoding.UTF8.GetString(bytes) : null;
        return Parent(Read("traceparent"), Read("tracestate"));
    }

    public static IDictionary<string, object?>? Inject(Activity? activity)
    {
        if (activity?.IdFormat != ActivityIdFormat.W3C || activity.Id is null)
            return null;
        var headers = new Dictionary<string, object?> { ["traceparent"] = activity.Id };
        if (!string.IsNullOrEmpty(activity.TraceStateString))
            headers["tracestate"] = activity.TraceStateString;
        return headers;
    }
}
