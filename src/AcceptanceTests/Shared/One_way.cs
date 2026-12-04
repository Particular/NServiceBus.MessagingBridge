using System.Threading.Tasks;
using NServiceBus;
using NServiceBus.AcceptanceTesting;
using NServiceBus.AcceptanceTesting.Customization;
using NUnit.Framework;

public class One_way : BridgeAcceptanceTest
{
    const string BridgeErrorQueue = "OneWay_BridgeErrorQueue";
    const string ExceptionInfoStackTraceHeader = "NServiceBus.MessagingBridge.ExceptionInfo.StackTrace";

    [Test]
    public async Task Should_transfer_message_from_endpoint_not_registered_on_the_bridge()
    {
        var context = await Scenario.Define<Context>()
            .WithBridge((bridgeConfiguration, transportBeingTested) =>
            {
                transportBeingTested.ErrorQueue = BridgeErrorQueue;
                bridgeConfiguration.AddTransport(transportBeingTested);

                bridgeConfiguration.AddTestTransportEndpoint<Receiver>();
            })
            .WithEndpoint<Sender>(b => b.When(session => session.Send(new MyMessage())))
            .WithEndpoint<Receiver>()
            .WithEndpoint<BridgeErrorSpy>()
            .Done(c => c.MessageReceived || c.TransferFailure is not null)
            .Run();

        Assert.That(context.MessageReceived, Is.True, $"The bridge did not transfer the message:\n{context.TransferFailure}");
    }

    public class Context : BridgeScenarioContext
    {
        public bool MessageReceived { get; set; }
        public string TransferFailure { get; set; }
    }

    public class Sender : EndpointConfigurationBuilder
    {
        public Sender() =>
            EndpointSetup<DefaultServer>(c => c.ConfigureRouting().RouteToEndpoint(typeof(MyMessage), typeof(Receiver)));
    }

    public class Receiver : EndpointConfigurationBuilder
    {
        public Receiver() => EndpointSetup<DefaultTestServer>();

        public class MyMessageHandler(Context testContext) : IHandleMessages<MyMessage>
        {
            public Task Handle(MyMessage message, IMessageHandlerContext context)
            {
                testContext.MessageReceived = true;
                return Task.CompletedTask;
            }
        }
    }

    public class BridgeErrorSpy : EndpointConfigurationBuilder
    {
        public BridgeErrorSpy() => EndpointSetup<DefaultServer>(c => c.OverrideLocalAddress(BridgeErrorQueue));

        public class MyMessageHandler(Context testContext) : IHandleMessages<MyMessage>
        {
            public Task Handle(MyMessage message, IMessageHandlerContext context)
            {
                testContext.TransferFailure = context.MessageHeaders[ExceptionInfoStackTraceHeader];
                return Task.CompletedTask;
            }
        }
    }

    public class MyMessage : ICommand;
}