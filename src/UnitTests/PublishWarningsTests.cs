using System;
using System.Linq;
using NUnit.Framework;

[TestFixture]
public class PublishWarningsTests
{
    [Test]
    public void Should_find_every_IL_warning_except_the_core_warnings_fixed_by_core_pull_request_8115()
    {
        var reported = new[]
        {
            "/_/src/NServiceBus.MessagingBridge/AppContextSwitches.cs(13,5): warning IL4000: X",
            "/_/src/NServiceBus.Core/EndpointCreator.cs(10,9): Trim analysis warning IL2026: NServiceBus.EndpointCreator.Configure(): X",
            "/_/src/NServiceBus.MessagingBridge/SubscriptionManager.cs(70,9): Trim analysis warning IL2057: SubscriptionManager.GetEventType(BridgeEndpoint, BridgeEndpoint.Subscription): X",
            "ILLink : Trim analysis warning IL2057: NServiceBus.BridgeEndpoint.AddSubscription(String, Type, String): X",
            "/src/TrimmedEndpoint/Program.cs(3,1): AOT analysis warning IL3050: Program.Main(): X"
        };
        var allowed = new[]
        {
            "/_/src/NServiceBus.Core/Pipeline/Incoming/TransportReceiveToPhysicalMessageConnector.cs(199,17): Trim analysis warning IL2057: NServiceBus.TransportReceiveToPhysicalMessageConnector.DeserializeRoutingStrategy(Dictionary<String,String>): X",
            "ILLink : Trim analysis warning IL2110: NServiceBus.KeyedServiceCollectionAdapter.UnsafeAccessor.GetImplementationType(ServiceDescriptor): Field 'Microsoft.Extensions.DependencyInjection.ServiceDescriptor._implementationType' X",
            "/src/TrimmedEndpoint/Program.cs(4,1): warning CS0618: 'Endpoint' is obsolete."
        };

        Assert.That(PublishWarnings.FindWarnings(string.Join(Environment.NewLine, reported.Concat(allowed))), Is.EquivalentTo(reported));
    }

    [Test]
    public void Should_attribute_bridge_warnings_with_and_without_a_source_location()
    {
        var bridge = new[]
        {
            "/_/src/NServiceBus.MessagingBridge/SubscriptionManager.cs(70,9): Trim analysis warning IL2057: X",
            @"C:\repo\src\NServiceBus.MessagingBridge\Configuration\BridgeEndpoint.cs(1,2): warning IL2026: X",
            "/home/user/.nuget/packages/nservicebus.messagingbridge/5.0.0/lib/net10.0/NServiceBus.MessagingBridge.dll : warning IL2104: X",
            "warning IL2104: Assembly 'NServiceBus.MessagingBridge' produced trim warnings.",
            "ILLink : Trim analysis warning IL2057: NServiceBus.BridgeEndpoint.AddSubscription(String, Type, String): X",
            "ILC : AOT analysis warning IL3050: NServiceBus.Raw.RawEndpoint.Create(RawEndpointConfiguration): X",
            "ILLink : Trim analysis warning IL2026: SubscriptionManager.GetEventType(BridgeEndpoint, BridgeEndpoint.Subscription): X"
        };
        var unrelated = new[]
        {
            "/Users/user/NServiceBus.MessagingBridge/src/TrimmedEndpoint/Program.cs(1,2): warning IL2026: Program.Main(): Calls NServiceBus.BridgeEndpoint.RegisterPublisher().",
            "/_/src/NServiceBus.MessagingBridge.Msmq/Foo.cs(1,2): warning IL2026: X",
            "/_/src/NServiceBus.Core/Pipeline/Incoming/TransportReceiveToPhysicalMessageConnector.cs(199,17): Trim analysis warning IL2057: X",
            "ILLink : Trim analysis warning IL2110: NServiceBus.KeyedServiceCollectionAdapter.UnsafeAccessor.GetImplementationType(ServiceDescriptor): X",
            "ILLink : Trim analysis warning IL2026: NServiceBus.Transport.SubscriptionManager.Subscribe(): X"
        };

        Assert.That(PublishWarnings.FindBridgeWarnings(string.Join("\n", bridge.Concat(unrelated))), Is.EquivalentTo(bridge));
    }

    [TestCase("/src/TrimmedEndpoint", "/_/src/TrimmedEndpoint/Program.cs(2,4): warning IL2026: X")]
    [TestCase("/src/TrimmedEndpoint", "/Users/user/NServiceBus.MessagingBridge/src/TrimmedEndpoint/Program.cs(1,1): AOT analysis warning IL3050: X")]
    [TestCase("/src/TrimmedEndpoint", @"C:\repo\src\TrimmedEndpoint\Program.cs(1,1): warning IL2026: X")]
    [TestCase("/var/folders/tmp/obj/TrimmedEndpoint", "/private/var/folders/tmp/obj/TrimmedEndpoint/release/generated/Generator.g.cs(2,4): warning IL2026: X")]
    [TestCase(@"C:\Temp\obj\TrimmedEndpoint", @"C:\Temp\obj\TrimmedEndpoint\release\generated\Generator.g.cs(2,4): warning IL3050: X")]
    public void Should_find_consumer_warnings_including_generated_files(string directory, string expected)
    {
        var output = string.Join("\r\n", expected, expected,
            "/_/src/TrimmedEndpointOther/Program.cs(1,1): warning IL2026: X",
            "/_/src/NServiceBus.MessagingBridge/Program.cs(1,1): warning IL2026: X",
            "/_/src/TrimmedEndpoint/Program.cs(1,1): warning IL2075: X",
            "warning IL2026: Program.Main(): X");

        Assert.That(PublishWarnings.FindConsumerWarnings(output, directory, "IL2026", "IL3050"), Is.EqualTo(new[] { expected }));
    }
}
