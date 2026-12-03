using System.Diagnostics.Metrics;

namespace InTask.Infra.Messaging;

internal static class OutboxMetrics
{
    private static readonly Meter Meter = new("InTask.Outbox");
    internal static readonly Counter<long> Created = Meter.CreateCounter<long>("intask.outbox.created");
    internal static readonly Counter<long> Published = Meter.CreateCounter<long>("intask.outbox.published");
    internal static readonly Counter<long> Deferred = Meter.CreateCounter<long>("intask.outbox.deferred");
    internal static readonly Counter<long> Failed = Meter.CreateCounter<long>("intask.outbox.failed");
    internal static readonly Histogram<double> Confirmation = Meter.CreateHistogram<double>("intask.outbox.publish.duration", "s");
    internal static readonly Histogram<double> Delivery = Meter.CreateHistogram<double>("intask.outbox.delivery.duration", "s");
    internal static readonly Gauge<double> Oldest = Meter.CreateGauge<double>("intask.outbox.oldest.pending.age", "s");
}
