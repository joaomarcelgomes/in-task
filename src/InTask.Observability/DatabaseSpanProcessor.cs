using System.Diagnostics;
using OpenTelemetry;

namespace InTask.Observability;

internal sealed class DatabaseSpanProcessor : BaseProcessor<Activity>
{
    public override void OnEnd(Activity activity)
    {
        if (activity.Source.Name != "Npgsql")
            return;

        // Keep the parameterized INSERT text for the write path.
        if (activity.GetTagItem("db.query.text") is string query)
        {
            var verb = query.AsSpan().TrimStart();
            var end = verb.IndexOfAny(" \t\r\n");
            var operation = (end < 0 ? verb : verb[..end]).ToString().ToUpperInvariant();
            if (operation is "INSERT" or "UPDATE" or "SELECT" or "DELETE")
            {
                activity.DisplayName = $"postgresql {operation}";
                activity.SetTag("db.operation.name", operation);
            }
            if (operation != "INSERT")
                activity.SetTag("db.query.text", null);
        }
        activity.SetTag("db.npgsql.data_source", null);
        activity.SetTag("db.npgsql.connection_id", null);
    }
}
