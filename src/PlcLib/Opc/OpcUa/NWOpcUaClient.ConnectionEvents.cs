using Opc.Ua;
using Opc.Ua.Client;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace NWPLC
{
    public sealed partial class NWOpcUaClient
    {
        private readonly object connectionEventLock = new object();
        private readonly Queue<EventHandler> connectionEvents = new Queue<EventHandler>();
        private bool reportedConnected;
        private bool dispatchingConnectionEvents;
        private volatile bool sessionHealthy;
        private int manualDisconnectRequests;

        /// <summary>Raised after a session opens or recovers, including after automatic reconnect.</summary>
        /// <remarks>
        /// Notifications run in order on a worker thread. Marshal UI changes to the UI thread.
        /// Handlers may call client methods; their exceptions do not fail PLC operations.
        /// </remarks>
        public event EventHandler? ConnectionOpened;

        /// <summary>Raised once when a live connection is lost, disconnected, or disposed.</summary>
        /// <remarks>
        /// Loss is detected by keep-alive or a failed request, not necessarily immediately.
        /// Initial connection failures do not raise this event because no connection was established.
        /// Notifications run in order on a worker thread; marshal UI changes to the UI thread.
        /// </remarks>
        public event EventHandler? ConnectionClosed;

        public override async Task DisconnectAsync()
        {
            // Only an explicit disconnect clears the saved monitors. Reconnect keeps them.
            Interlocked.Increment(ref manualDisconnectRequests);
            try
            {
                await base.DisconnectAsync().ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref manualDisconnectRequests);
            }
        }

        private void SessionKeepAlive(ISession sender, KeepAliveEventArgs args)
        {
            lock (connectionEventLock)
            {
                // Ignore late callbacks from a session that has already been replaced.
                if (!ReferenceEquals(sender, session))
                    return;
                sessionHealthy = !ServiceResult.IsBad(args.Status);
                QueueConnectionState(sessionHealthy);
            }
        }

        private void QueueConnectionState(bool connected)
        {
            lock (connectionEventLock)
            {
                if (reportedConnected == connected)
                    return;
                reportedConnected = connected;
                EventHandler? handlers;
                if (connected)
                    handlers = ConnectionOpened;
                else
                    handlers = ConnectionClosed;
                if (handlers == null)
                    return;
                connectionEvents.Enqueue(handlers);
                if (dispatchingConnectionEvents)
                    return;
                dispatchingConnectionEvents = true;
                ThreadPool.QueueUserWorkItem(_ => DispatchConnectionEvents());
            }
        }

        private void DispatchConnectionEvents()
        {
            while (true)
            {
                EventHandler handlers;
                lock (connectionEventLock)
                {
                    if (connectionEvents.Count == 0)
                    {
                        dispatchingConnectionEvents = false;
                        return;
                    }
                    handlers = connectionEvents.Dequeue();
                }
                // No client semaphore or event lock is held while application code runs.
                foreach (EventHandler handler in handlers.GetInvocationList())
                {
                    try { handler(this, EventArgs.Empty); }
                    catch (Exception ex)
                    {
                        Trace.TraceError("OPC UA connection event handler failed: {0}", ex);
                    }
                }
            }
        }
    }
}
