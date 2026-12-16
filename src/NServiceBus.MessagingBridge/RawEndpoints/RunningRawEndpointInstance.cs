namespace NServiceBus.Raw
{
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging;
    using NServiceBus.Settings;
    using NServiceBus.Transport;

    class RunningRawEndpointInstance : IReceivingRawEndpoint
    {
        public RunningRawEndpointInstance(
            string endpointName,
            RawTransportReceiver? receiver,
            TransportInfrastructure transportInfrastructure,
            ILoggerFactory loggerFactory)
        {
            this.receiver = receiver;
            this.transportInfrastructure = transportInfrastructure;
            this.loggerFactory = loggerFactory;
            logger = loggerFactory.CreateLogger<RunningRawEndpointInstance>();
            EndpointName = endpointName;
        }

        public Task Dispatch(TransportOperations outgoingMessages, TransportTransaction transaction, CancellationToken cancellationToken = default) => transportInfrastructure.Dispatcher.Dispatch(outgoingMessages, transaction, cancellationToken);

        public string ToTransportAddress(QueueAddress logicalAddress) => transportInfrastructure.ToTransportAddress(logicalAddress);

        public async Task<IStoppableRawEndpoint> StopReceiving(CancellationToken cancellationToken = default)
        {
            if (receiver != null)
            {
                logger.LogInformation("Stopping receiver.");
                await receiver.Stop(cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Receiver stopped.");
            }
            return new StoppableRawEndpoint(transportInfrastructure, loggerFactory.CreateLogger<StoppableRawEndpoint>());
        }

        // TransportAddress and SubscriptionManager throw for a send-only instance, which has no receiver.
        public string TransportAddress => receiver!.Receiver.ReceiveAddress;
        public string EndpointName { get; }
        public ISubscriptionManager? SubscriptionManager => receiver!.Receiver.Subscriptions;

        public IReadOnlySettings Settings => throw new System.NotImplementedException();

        public async Task Stop(CancellationToken cancellationToken = default)
        {
            var stoppable = await StopReceiving(cancellationToken).ConfigureAwait(false);
            await stoppable.Stop(cancellationToken).ConfigureAwait(false);
        }

        readonly TransportInfrastructure transportInfrastructure;
        readonly RawTransportReceiver? receiver;
        readonly ILoggerFactory loggerFactory;
        readonly ILogger logger;
    }
}