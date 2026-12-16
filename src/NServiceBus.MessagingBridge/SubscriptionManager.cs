using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NServiceBus;
using NServiceBus.Extensibility;
using NServiceBus.Raw;
using NServiceBus.Routing;
using NServiceBus.Transport;
using NServiceBus.Unicast.Messages;
using NServiceBus.Unicast.Queuing;
using NServiceBus.Unicast.Transport;

partial class SubscriptionManager
{
    public SubscriptionManager(
        ILogger<SubscriptionManager> logger,
        IEndpointRegistry endpointRegistry)
    {
        this.logger = logger;
        this.endpointRegistry = endpointRegistry;
    }

    public async Task SubscribeToEvents(
            IRawEndpoint endpointProxy,
            BridgeEndpoint endpoint,
            CancellationToken cancellationToken = default)
    {
        var subscriptions = endpoint.Subscriptions;

        if (!subscriptions.Any())
        {
            return;
        }

        if (endpointProxy.SubscriptionManager != null)
        {
            var eventTypes = new MessageMetadata[subscriptions.Count];
            var index = 0;
            foreach (var subscription in subscriptions)
            {
                var eventType = GetEventType(endpoint, subscription);

                // Core always lists the message type first in the hierarchies it builds.
                eventTypes[index++] = new MessageMetadata(eventType, [eventType]);
            }

            await endpointProxy.SubscriptionManager.SubscribeAll(eventTypes, new ContextBag(), cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        foreach (var subscription in subscriptions)
        {
            await SendSubscriptionMessage(endpointProxy, subscription, cancellationToken).ConfigureAwait(false);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2057", Justification = "Loading the event type is best effort. A type that is missing or removed by trimming falls back to a name-only stand-in, and a loaded type may lack interfaces that trimming removed.")]
    Type GetEventType(BridgeEndpoint endpoint, BridgeEndpoint.Subscription subscription)
    {
        if (subscription.EventType is { } eventType)
        {
            return eventType;
        }

        if (Type.GetType(subscription.EventTypeAssemblyQualifiedName, false) is { } loadedType)
        {
            return loadedType;
        }

        LogNameOnlySubscription(logger, subscription.EventTypeAssemblyQualifiedName, endpoint.Name);

        return NameOnlyType.Create(subscription.EventTypeAssemblyQualifiedName);
    }

    async Task SendSubscriptionMessage(IRawEndpoint endpointProxy,
            BridgeEndpoint.Subscription subscription,
            CancellationToken cancellationToken)
    {
        var localAddress = endpointProxy.TransportAddress;
        var subscriptionMessage = ControlMessageFactory.Create(MessageIntent.Subscribe);

        subscriptionMessage.Headers[Headers.SubscriptionMessageType] = subscription.EventTypeAssemblyQualifiedName;
        subscriptionMessage.Headers[Headers.ReplyToAddress] = localAddress;
        subscriptionMessage.Headers[Headers.SubscriberTransportAddress] = localAddress;

        subscriptionMessage.Headers[Headers.SubscriberEndpoint] = endpointProxy.EndpointName;
        subscriptionMessage.Headers[Headers.TimeSent] = DateTimeOffsetHelper.ToWireFormattedString(DateTimeOffset.UtcNow);
        subscriptionMessage.Headers[Headers.NServiceBusVersion] = "7.0.0";

        var publisherAddress = endpointRegistry.GetEndpointAddress(subscription.Publisher);
        var transportOperation = new TransportOperation(subscriptionMessage, new UnicastAddressTag(publisherAddress));
        var transportOperations = new TransportOperations(transportOperation);

        try
        {
            await DispatchWithRetries(endpointProxy, transportOperations, 5, cancellationToken).ConfigureAwait(false);
        }
        catch (QueueNotFoundException ex)
        {
            var message = $"Failed to subscribe to {subscription.EventTypeAssemblyQualifiedName} at publisher queue {subscription.Publisher}, reason {ex.Message}";
            throw new QueueNotFoundException(subscription.Publisher, message, ex);
        }
    }

    async Task DispatchWithRetries(
            IRawEndpoint endpointProxy,
            TransportOperations transportOperations,
            int retriesLeft,
            CancellationToken cancellationToken)
    {
        try
        {
            await endpointProxy.Dispatch(transportOperations, new TransportTransaction(), cancellationToken).ConfigureAwait(false);
        }
        catch (QueueNotFoundException ex) when (retriesLeft > 0)
        {
            LogSubscriptionDispatchRetry(logger, ex);

            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            await DispatchWithRetries(endpointProxy, transportOperations, --retriesLeft, cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to send subscription message, retrying")]
    static partial void LogSubscriptionDispatchRetry(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The bridge cannot load event type '{EventType}' that endpoint '{Endpoint}' subscribes to, so it subscribes by name only. Transport features that need the event type, such as topic or storage mappings configured by type, do not apply to this subscription. Register the publisher with the event type if the transport relies on them.")]
    static partial void LogNameOnlySubscription(ILogger logger, string eventType, string endpoint);

    readonly ILogger<SubscriptionManager> logger;
    readonly IEndpointRegistry endpointRegistry;
}