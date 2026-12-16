namespace NServiceBus;

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Raw;

partial class StartableBridge(
    FinalizedBridgeConfiguration configuration,
    EndpointRegistry endpointRegistry,
    SubscriptionManager subscriptionManager,
    ILogger<StartableBridge> logger) : IStartableBridge
{
    public async Task<IStoppableBridge> Start(CancellationToken cancellationToken = default)
    {
        var stoppableEndpointProxies = new List<IStoppableRawEndpoint>();

        foreach (var endpointRegistration in await endpointRegistry.Initialize(configuration.TransportConfigurations, cancellationToken).ConfigureAwait(false))
        {
            var stoppableRawEndpoint = await endpointRegistration.RawEndpoint.Start(cancellationToken)
                .ConfigureAwait(false);

            stoppableEndpointProxies.Add(stoppableRawEndpoint);

            // If the endpoint is null, it is a dispatcher endpoint and we don't need to subscribe to events
            if (endpointRegistration.Endpoint != null)
            {
                await subscriptionManager.SubscribeToEvents(endpointRegistration.RawEndpoint, endpointRegistration.Endpoint, cancellationToken)
                   .ConfigureAwait(false);
            }
        }

        LogStartupComplete(logger);

        return new RunningBridge(stoppableEndpointProxies);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Bridge startup complete")]
    static partial void LogStartupComplete(ILogger logger);
}
