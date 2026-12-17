using System.Threading.Tasks;
using NServiceBus;
using NServiceBus.AcceptanceTesting;
using NUnit.Framework;
using Conventions = NServiceBus.AcceptanceTesting.Customization.Conventions;

class Publishing_by_name_only : BridgeAcceptanceTest
{
    [Test]
    public async Task Subscriber_should_get_the_event_the_bridge_cannot_load()
    {
        // The assembly name and version are not the event's, so the bridge cannot load the type and subscribes by name only.
        var unloadableEventName = $"{typeof(NameOnlyPublishedEvent).FullName}, ExternalContracts, Version=1.0.0.0";

        var context = await Scenario.Define<Context>()
            .WithBridge((bridgeConfiguration, transportBeingTested) =>
            {
                transportBeingTested.AddTestEndpoint<Publisher>();
                bridgeConfiguration.AddTransport(transportBeingTested);

                var subscriberEndpoint = new BridgeEndpoint(Conventions.EndpointNamingConvention(typeof(Subscriber)));

                subscriberEndpoint.RegisterPublisher(unloadableEventName, Conventions.EndpointNamingConvention(typeof(Publisher)));
                bridgeConfiguration.AddTestTransportEndpoint(subscriberEndpoint);
            }, metadata => metadata.RegisterPublisherFor<NameOnlyPublishedEvent, Publisher>())
            .WithEndpoint<Publisher>(b => b
                .When(c => c.TransportBeingTested.SupportsPublishSubscribe || c.SubscriberSubscribed, (session, _) => session.Publish(new NameOnlyPublishedEvent())))
            .WithEndpoint<Subscriber>()
            .Done(c => c.SubscriberGotEvent)
            .Run();

        Assert.That(context.SubscriberGotEvent, Is.True);
    }

    public class Context : BridgeScenarioContext
    {
        public bool SubscriberSubscribed { get; set; }
        public bool SubscriberGotEvent { get; set; }
    }

    class Publisher : EndpointConfigurationBuilder
    {
        public Publisher() =>
            EndpointSetup<DefaultPublisher>(c =>
            {
                c.OnEndpointSubscribed<Context>((_, ctx) =>
                {
                    ctx.SubscriberSubscribed = true;
                });
            }, metadata => metadata.RegisterSelfAsPublisherFor<NameOnlyPublishedEvent>(this));
    }

    class Subscriber : EndpointConfigurationBuilder
    {
        public Subscriber() => EndpointSetup<DefaultTestServer>(_ => { }, metadata => metadata.RegisterPublisherFor<NameOnlyPublishedEvent, Publisher>());

        public class MessageHandler(Context context) : IHandleMessages<NameOnlyPublishedEvent>
        {
            public Task Handle(NameOnlyPublishedEvent message, IMessageHandlerContext handlerContext)
            {
                context.SubscriberGotEvent = true;
                return Task.CompletedTask;
            }
        }
    }

    // Event names must be unique across fixtures: the RabbitMQ conventional topology derives exchange names from the type name only.
    public class NameOnlyPublishedEvent : IEvent;
}
