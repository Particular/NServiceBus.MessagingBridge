using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NServiceBus;
using NServiceBus.Extensibility;
using NServiceBus.Raw;
using NServiceBus.Transport;
using NServiceBus.Unicast.Messages;
using NUnit.Framework;
using UnitTests;

public class SubscriptionManagerTests
{
    const string UnresolvableEventName = "Contracts.ExternalEvent, ExternalContracts, Version=1.0.0.0";

    [Test]
    public async Task Should_subscribe_with_the_registered_type()
    {
        var endpoint = new BridgeEndpoint("Subscriber");
        endpoint.RegisterPublisher<MyEvent>("Publisher");

        var (metadata, logger) = await SubscribeNatively(endpoint);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(metadata.MessageType, Is.SameAs(typeof(MyEvent)));
            Assert.That(metadata.MessageHierarchy, Is.EqualTo(new[] { typeof(MyEvent) }));
            Assert.That(logger.logEntries, Is.Empty);
        }
    }

    [Test]
    public async Task Should_subscribe_with_the_loaded_type_when_registered_by_a_resolvable_name()
    {
        var endpoint = new BridgeEndpoint("Subscriber");
        endpoint.RegisterPublisher(typeof(MyEvent).AssemblyQualifiedName, "Publisher");

        var (metadata, logger) = await SubscribeNatively(endpoint);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(metadata.MessageType, Is.SameAs(typeof(MyEvent)));
            Assert.That(metadata.MessageHierarchy, Is.EqualTo(new[] { typeof(MyEvent) }));
            Assert.That(logger.logEntries, Is.Empty);
        }
    }

    [Test]
    public async Task Should_subscribe_by_name_and_warn_when_the_type_cannot_be_loaded()
    {
        var endpoint = new BridgeEndpoint("Subscriber");
        endpoint.RegisterPublisher(UnresolvableEventName, "Publisher");

        var (metadata, logger) = await SubscribeNatively(endpoint);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(metadata.MessageType, Is.InstanceOf<NameOnlyType>());
            Assert.That(metadata.MessageType.FullName, Is.EqualTo("Contracts.ExternalEvent"));
            Assert.That(metadata.MessageHierarchy, Is.EqualTo(new[] { metadata.MessageType }));
            Assert.That(logger.logEntries, Has.Count.EqualTo(1));
            Assert.That(logger.logEntries.Single(), Does.Contain($"'{UnresolvableEventName}'").And.Contain("'Subscriber'"));
        }
    }

    [Test]
    public async Task Should_subscribe_to_all_registrations_in_order()
    {
        var endpoint = new BridgeEndpoint("Subscriber");
        endpoint.RegisterPublisher<MyEvent>("Publisher");
        endpoint.RegisterPublisher(UnresolvableEventName, "Publisher");
        endpoint.RegisterPublisher(typeof(MyOtherEvent).AssemblyQualifiedName, "Publisher");
        var transportSubscriptionManager = new CapturingSubscriptionManager();

        await new SubscriptionManager(new FakeLogger<SubscriptionManager>(), new FakeEndpointRegistry())
            .SubscribeToEvents(new FakeRawEndpoint(transportSubscriptionManager), endpoint);

        Assert.That(transportSubscriptionManager.Subscribed.Select(m => m.MessageType.FullName),
            Is.EqualTo(new[] { typeof(MyEvent).FullName, "Contracts.ExternalEvent", typeof(MyOtherEvent).FullName }));
    }

    [Test]
    public async Task Should_not_subscribe_without_registrations()
    {
        var transportSubscriptionManager = new CapturingSubscriptionManager();
        var endpointProxy = new FakeRawEndpoint(transportSubscriptionManager);

        await new SubscriptionManager(new FakeLogger<SubscriptionManager>(), new FakeEndpointRegistry())
            .SubscribeToEvents(endpointProxy, new BridgeEndpoint("Subscriber"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(transportSubscriptionManager.Calls, Is.Zero);
            Assert.That(endpointProxy.DispatchedOperations, Is.Empty);
        }
    }

    [Test]
    public async Task Should_send_the_registered_name_without_loading_the_type_for_message_driven_transports()
    {
        var endpoint = new BridgeEndpoint("Subscriber");
        endpoint.RegisterPublisher(UnresolvableEventName, "Publisher");
        var logger = new FakeLogger<SubscriptionManager>();
        var endpointProxy = new FakeRawEndpoint(subscriptionManager: null);

        await new SubscriptionManager(logger, new FakeEndpointRegistry()).SubscribeToEvents(endpointProxy, endpoint);

        var operation = endpointProxy.DispatchedOperations.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(operation.Message.Headers[Headers.SubscriptionMessageType], Is.EqualTo(UnresolvableEventName));
            Assert.That(operation.Message.Headers[Headers.NServiceBusVersion], Is.EqualTo("7.0.0"));
            Assert.That(operation.Destination, Is.EqualTo("Publisher@address"));
            Assert.That(logger.logEntries, Is.Empty);
        }
    }

    static async Task<(MessageMetadata metadata, FakeLogger<SubscriptionManager> logger)> SubscribeNatively(BridgeEndpoint endpoint)
    {
        var logger = new FakeLogger<SubscriptionManager>();
        var transportSubscriptionManager = new CapturingSubscriptionManager();
        var endpointProxy = new FakeRawEndpoint(transportSubscriptionManager);

        await new SubscriptionManager(logger, new FakeEndpointRegistry()).SubscribeToEvents(endpointProxy, endpoint);

        Assert.That(endpointProxy.DispatchedOperations, Is.Empty);
        return (transportSubscriptionManager.Subscribed.Single(), logger);
    }

    class MyEvent : IEvent;

    class MyOtherEvent : IEvent;

    class CapturingSubscriptionManager : ISubscriptionManager
    {
        public List<MessageMetadata> Subscribed { get; } = [];

        public int Calls { get; private set; }

        public Task SubscribeAll(MessageMetadata[] eventTypes, ContextBag context, CancellationToken cancellationToken = default)
        {
            Calls++;
            Subscribed.AddRange(eventTypes);
            return Task.CompletedTask;
        }

        public Task Unsubscribe(MessageMetadata eventType, ContextBag context, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    class FakeRawEndpoint(ISubscriptionManager subscriptionManager) : IRawEndpoint
    {
        public List<UnicastTransportOperation> DispatchedOperations { get; } = [];

        public string TransportAddress => "Subscriber.Proxy";

        public string EndpointName => "Subscriber";

        public ISubscriptionManager SubscriptionManager { get; } = subscriptionManager;

        public Task Dispatch(TransportOperations outgoingMessages, TransportTransaction transaction, CancellationToken cancellationToken = default)
        {
            DispatchedOperations.AddRange(outgoingMessages.UnicastTransportOperations);
            return Task.CompletedTask;
        }

        public string ToTransportAddress(QueueAddress logicalAddress) => logicalAddress.ToString();
    }

    class FakeEndpointRegistry : IEndpointRegistry
    {
        public TargetEndpointDispatcher GetTargetEndpointDispatcher(string sourceEndpointName) => throw new NotImplementedException();

        public IAddressMap AddressMap => throw new NotImplementedException();

        public string GetEndpointAddress(string endpointName) => $"{endpointName}@address";
    }
}
