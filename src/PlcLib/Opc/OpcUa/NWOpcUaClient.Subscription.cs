using Opc.Ua;
using Opc.Ua.Client;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC
{
    public sealed partial class NWOpcUaClient
    {
        private Subscription? subscription;
        private readonly Dictionary<string, MonitoredItem> monitored = new Dictionary<string, MonitoredItem>(StringComparer.Ordinal);
        private readonly Dictionary<string, MonitorRequest> requestedMonitors = new Dictionary<string, MonitorRequest>(StringComparer.Ordinal);

        private sealed class MonitorRequest
        {
            public int Interval { get; }
            public IProgress<OpcTagValue> Updates { get; }

            public MonitorRequest(int interval, IProgress<OpcTagValue> updates)
            {
                Interval = interval;
                Updates = updates;
            }
        }

        /// <summary>Monitors a node; successful registrations are restored when a session reconnects.</summary>
        /// <remarks>Automatic reconnect is request-driven. An explicit disconnect clears registrations.</remarks>
        public Task<PlcResult<bool>> SubscribeAsync(string address, int interval, IProgress<OpcTagValue> updates)
        {
            if (interval < 100 || interval > 60000)
                return Task.FromResult(PlcResult.Fail<bool>("Use an interval of 100 to 60000 ms.", PlcErrorCode.InvalidValue));
            if (updates == null)
                throw new ArgumentNullException(nameof(updates));

            return ExecuteAsync(async () =>
            {
                await AddMonitorAsync(address, interval, updates).ConfigureAwait(false);
                if (!requestedMonitors.ContainsKey(address))
                    requestedMonitors.Add(address, new MonitorRequest(interval, updates));
                return true;
            });
        }

        private async Task RestoreMonitorsAsync()
        {
            // Called during session creation under the existing client operation semaphore.
            foreach (var entry in requestedMonitors)
                await AddMonitorAsync(entry.Key, entry.Value.Interval, entry.Value.Updates).ConfigureAwait(false);
        }

        private async Task AddMonitorAsync(string address, int interval, IProgress<OpcTagValue> updates)
        {
            var node = NodeId.Parse(address);
            var current = session!;
            if (monitored.ContainsKey(address))
                return;
            if (subscription == null)
            {
                var created = new Subscription(current.DefaultSubscription)
                {
                    PublishingInterval = interval, PublishingEnabled = true
                };
                if (!current.AddSubscription(created))
                    throw new InvalidOperationException("Could not add the subscription.");
                try
                {
                    await created.CreateAsync(CancellationToken.None).ConfigureAwait(false);
                    subscription = created;
                }
                catch
                {
                    await current.RemoveSubscriptionAsync(created, CancellationToken.None).ConfigureAwait(false);
                    throw;
                }
            }

            var item = new MonitoredItem(subscription.DefaultItem)
            {
                StartNodeId = node, AttributeId = Attributes.Value, SamplingInterval = interval,
                MonitoringMode = MonitoringMode.Reporting, QueueSize = 1, DiscardOldest = true
            };
            item.Notification += (_, args) =>
            {
                if (ReferenceEquals(current, session) && args.NotificationValue is MonitoredItemNotification change)
                    updates.Report(ToTag(address, change.Value));
            };
            subscription.AddItem(item);
            try
            {
                await subscription.ApplyChangesAsync(CancellationToken.None).ConfigureAwait(false);
                if (ServiceResult.IsBad(item.Status.Error))
                    throw new ServiceResultException(item.Status.Error);
                monitored.Add(address, item);
            }
            catch
            {
                subscription.RemoveItem(item);
                throw;
            }
        }

        public Task<PlcResult<bool>> UnsubscribeAsync(string address)
        {
            return ExecuteAsync(async () =>
            {
                if (subscription == null || !monitored.TryGetValue(address, out var item))
                {
                    requestedMonitors.Remove(address);
                    return true;
                }
                if (monitored.Count == 1)
                {
                    await session!.RemoveSubscriptionAsync(subscription, CancellationToken.None).ConfigureAwait(false);
                    subscription = null;
                }
                else
                {
                    subscription.RemoveItem(item);
                    await subscription.ApplyChangesAsync(CancellationToken.None).ConfigureAwait(false);
                }
                monitored.Remove(address);
                requestedMonitors.Remove(address);
                return true;
            });
        }
    }
}
