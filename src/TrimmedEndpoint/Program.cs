using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Hosting;

var storageRoot = Path.Combine(Path.GetTempPath(), "nservicebus-bridge-learning-trimmed");
if (Directory.Exists(storageRoot))
{
    Directory.Delete(storageRoot, recursive: true);
}

var leftStorageDirectory = Path.Combine(storageRoot, "left");
var rightStorageDirectory = Path.Combine(storageRoot, "right");

const string serviceControlQueue = "Particular.ServiceControl";
var serviceControlQueueDirectory = Path.Combine(leftStorageDirectory, serviceControlQueue);
// The learning transport only delivers to queue directories that already exist.
Directory.CreateDirectory(serviceControlQueueDirectory);

var bridgeConfiguration = new BridgeConfiguration();

var leftTransport = new BridgeTransport(new LearningTransport { StorageDirectory = leftStorageDirectory })
{
    Name = "left",
    AutoCreateQueues = true
};
var senderEndpoint = new BridgeEndpoint("Sender");
// A bridge usually runs without the message assemblies, so the event is registered by its assembly-qualified name.
senderEndpoint.RegisterPublisher("MyEvent, TrimmedEndpoint", "Receiver");
senderEndpoint.RegisterPublisher<TypeRegisteredEvent>("Receiver");
// The bridge cannot load this assembly, so it subscribes by name only, as it does when the message assembly is not deployed with it.
senderEndpoint.RegisterPublisher("ExternalEvent, ExternalContracts, Version=1.0.0.0", "Receiver");
leftTransport.HasEndpoint(senderEndpoint);
leftTransport.SendHeartbeatTo(serviceControlQueue, frequency: TimeSpan.FromMilliseconds(500));
leftTransport.ReportCustomChecksTo(serviceControlQueue);
bridgeConfiguration.AddTransport(leftTransport);

var rightTransport = new BridgeTransport(new LearningTransport { StorageDirectory = rightStorageDirectory })
{
    Name = "right",
    AutoCreateQueues = true
};
rightTransport.HasEndpoint("Receiver");
bridgeConfiguration.AddTransport(rightTransport);
bridgeConfiguration.AddCustomCheck<TrimmedScenarioCustomCheck>();

var builder = Host.CreateApplicationBuilder(args);
builder.UseNServiceBusBridge(bridgeConfiguration);
using var bridgeHost = builder.Build();

// The bridge creates the proxy queues and subscribes on behalf of the sender, so it has to start before the endpoints.
await bridgeHost.StartAsync();

var receiverConfiguration = CreateEndpointConfiguration("Receiver");
receiverConfiguration.UseTransport(new LearningTransport { StorageDirectory = rightStorageDirectory });
receiverConfiguration.AddHandler<MyCommandHandler>();
receiverConfiguration.AddMessageType<MyEvent>();
receiverConfiguration.AddMessageType<ExternalEvent>();
receiverConfiguration.AddMessageType<TypeRegisteredEvent>();
receiverConfiguration.AddMessageType<MyReply>();
var receiver = await Endpoint.Start(receiverConfiguration);

var senderConfiguration = CreateEndpointConfiguration("Sender");
senderConfiguration.AddHandler<MyReplyHandler>();
senderConfiguration.AddHandler<MyEventSubscriber>();
senderConfiguration.AddHandler<ExternalEventSubscriber>();
senderConfiguration.AddHandler<TypeRegisteredEventSubscriber>();
senderConfiguration.AddMessageType<MyCommand>();
var senderRouting = senderConfiguration.UseTransport(new LearningTransport { StorageDirectory = leftStorageDirectory });
senderRouting.RouteToEndpoint(typeof(MyCommand), "Receiver");
var sender = await Endpoint.Start(senderConfiguration);

// Send path: the bridge forwards the command from the left transport to the receiver on the right transport.
await sender.Send<MyCommand>(new MyCommand("hello"));
await WaitFor(() => MyCommandHandler.Invoked);

// Reply path: the bridge translates the reply-to address and forwards the reply back to the sender.
await WaitFor(() => MyReplyHandler.Invoked);

// Publish path: the bridge subscribed on behalf of the sender and forwards the event to the left transport.
await WaitFor(() => MyEventSubscriber.Invoked);
await WaitFor(() => TypeRegisteredEventSubscriber.Invoked);
await WaitFor(() => ExternalEventSubscriber.Invoked);

// Heartbeat and custom check paths: the bridge reports to the ServiceControl queue on the left transport.
await WaitFor(() => QueueContains(serviceControlQueueDirectory, "\"EndpointName\"") &&
                    QueueContains(serviceControlQueueDirectory, $"\"{TrimmedScenarioCustomCheck.CheckId}\""));

await sender.Stop();
await receiver.Stop();
await bridgeHost.StopAsync();

if (!MyCommandHandler.Invoked)
{
    Console.Error.WriteLine("The command was not forwarded to the receiver.");
    return 1;
}

Console.WriteLine("SEND-SUCCESS");

if (!MyReplyHandler.Invoked)
{
    Console.Error.WriteLine("The reply was not forwarded to the sender.");
    return 2;
}

Console.WriteLine("REPLY-SUCCESS");

if (!MyEventSubscriber.Invoked)
{
    Console.Error.WriteLine("The event that was registered by its assembly-qualified name was not forwarded to the subscriber.");
    return 3;
}

Console.WriteLine("PUBLISH-STRING-REGISTRATION-SUCCESS");

if (!TypeRegisteredEventSubscriber.Invoked)
{
    Console.Error.WriteLine("The event that was registered with its type was not forwarded to the subscriber.");
    return 7;
}

Console.WriteLine("PUBLISH-TYPE-REGISTRATION-SUCCESS");

if (!ExternalEventSubscriber.Invoked)
{
    Console.Error.WriteLine("The event that the bridge subscribed to by name only was not forwarded to the subscriber.");
    return 6;
}

Console.WriteLine("PUBLISH-NAME-ONLY-SUCCESS");

if (!QueueContains(serviceControlQueueDirectory, "\"EndpointName\""))
{
    Console.Error.WriteLine($"No serialized heartbeat message was found in '{serviceControlQueueDirectory}'.");
    return 4;
}

Console.WriteLine("HEARTBEAT-SUCCESS");

if (!TrimmedScenarioCustomCheck.Invoked || !QueueContains(serviceControlQueueDirectory, $"\"{TrimmedScenarioCustomCheck.CheckId}\""))
{
    Console.Error.WriteLine($"CustomCheckInvoked={TrimmedScenarioCustomCheck.Invoked}. No serialized custom check result was found in '{serviceControlQueueDirectory}'.");
    return 5;
}

Console.WriteLine("CUSTOM-CHECK-SUCCESS");

Console.WriteLine("TRIM-VALIDATION-SUCCESS");
return 0;

static EndpointConfiguration CreateEndpointConfiguration(string endpointName)
{
    var configuration = new EndpointConfiguration(endpointName);
    configuration.AssemblyScanner().Disable = true;
    configuration.UseSerialization<SystemJsonSerializer>().Options(new JsonSerializerOptions
    {
        TypeInfoResolver = TrimmedEndpointJsonContext.Default
    });
    configuration.EnableInstallers();
    return configuration;
}

static bool QueueContains(string queueDirectory, string text) =>
    Directory.Exists(queueDirectory) &&
    Directory.EnumerateFiles(queueDirectory, "*", SearchOption.AllDirectories)
        .Any(file =>
        {
            try
            {
                return File.ReadAllText(file).Contains(text);
            }
            catch (IOException)
            {
                return false;
            }
        });

static async Task WaitFor(Func<bool> condition, int iterations = 150)
{
    for (var i = 0; i < iterations && !condition(); i++)
    {
        await Task.Delay(100);
    }
}

[Handler]
public sealed class MyCommandHandler : IHandleMessages<MyCommand>
{
    public static bool Invoked;

    public async Task Handle(MyCommand message, IMessageHandlerContext context)
    {
        Invoked = true;
        await context.Reply<MyReply>(new MyReply(message.SomeValue));
        await context.Publish<MyEvent>(new MyEvent(message.SomeValue));
        await context.Publish<TypeRegisteredEvent>(new TypeRegisteredEvent(message.SomeValue));
        await context.Publish<ExternalEvent>(new ExternalEvent(message.SomeValue));
    }
}

[Handler]
public sealed class MyReplyHandler : IHandleMessages<MyReply>
{
    public static bool Invoked;

    public Task Handle(MyReply message, IMessageHandlerContext context)
    {
        Invoked = true;
        return Task.CompletedTask;
    }
}

[Handler]
public sealed class MyEventSubscriber : IHandleMessages<MyEvent>
{
    public static bool Invoked;

    public Task Handle(MyEvent message, IMessageHandlerContext context)
    {
        Invoked = true;
        return Task.CompletedTask;
    }
}

[Handler]
public sealed class TypeRegisteredEventSubscriber : IHandleMessages<TypeRegisteredEvent>
{
    public static bool Invoked;

    public Task Handle(TypeRegisteredEvent message, IMessageHandlerContext context)
    {
        Invoked = true;
        return Task.CompletedTask;
    }
}

[Handler]
public sealed class ExternalEventSubscriber : IHandleMessages<ExternalEvent>
{
    public static bool Invoked;

    public Task Handle(ExternalEvent message, IMessageHandlerContext context)
    {
        Invoked = true;
        return Task.CompletedTask;
    }
}

public sealed class TrimmedScenarioCustomCheck() : CustomCheck(CheckId, "TrimmedScenario")
{
    public const string CheckId = "TrimmedScenarioCustomCheck";
    public static bool Invoked;

    public override Task<CheckResult> PerformCheck(CancellationToken cancellationToken = default)
    {
        Invoked = true;
        return CheckResult.Pass;
    }
}

public sealed record MyCommand(string SomeValue) : ICommand;

public sealed record MyReply(string SomeValue) : IMessage;

public sealed record MyEvent(string SomeValue) : IEvent;

public sealed record ExternalEvent(string SomeValue) : IEvent;

public sealed record TypeRegisteredEvent(string SomeValue) : IEvent;

[JsonSerializable(typeof(MyCommand))]
[JsonSerializable(typeof(MyReply))]
[JsonSerializable(typeof(MyEvent))]
[JsonSerializable(typeof(ExternalEvent))]
[JsonSerializable(typeof(TypeRegisteredEvent))]
public sealed partial class TrimmedEndpointJsonContext : JsonSerializerContext;
