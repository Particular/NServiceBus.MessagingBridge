#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using NServiceBus;
using NUnit.Framework;

[TestFixture]
public class LateBridgeConfigurationTests
{
    [Test]
    public void Adding_a_transport_after_registration_throws()
    {
        var (configuration, _) = RegisteredConfiguration();

        var exception = Assert.Throws<InvalidOperationException>(() => configuration.AddTransport(new BridgeTransport(new LearningTransport()) { Name = "late" }));

        Assert.That(exception!.Message, Does.Contain("before calling UseNServiceBusBridge"));
    }

    [Test]
    public void Adding_a_custom_check_after_registration_throws()
    {
        var (configuration, _) = RegisteredConfiguration();

        var exception = Assert.Throws<InvalidOperationException>(configuration.AddCustomCheck<LateCustomCheck>);

        Assert.That(exception!.Message, Does.Contain("before calling UseNServiceBusBridge"));
    }

    [Test]
    public void Renaming_a_transport_after_registration_throws()
    {
        var (_, transport) = RegisteredConfiguration();

        var exception = Assert.Throws<InvalidOperationException>(() => transport.Name = "renamed");

        Assert.That(exception!.Message, Does.Contain("'left'").And.Contain("before calling UseNServiceBusBridge"));
    }

    [Test]
    public void Renaming_a_transport_before_registration_is_allowed()
    {
        var transport = new BridgeTransport(new LearningTransport()) { Name = "left" };
        var configuration = new BridgeConfiguration();
        configuration.AddTransport(transport);

        transport.Name = "renamed";

        Assert.That(transport.Name, Is.EqualTo("renamed"));
    }

    static (BridgeConfiguration Configuration, BridgeTransport Transport) RegisteredConfiguration()
    {
        var transport = new BridgeTransport(new LearningTransport()) { Name = "left" };
        var configuration = new BridgeConfiguration();
        configuration.AddTransport(transport);

        Host.CreateApplicationBuilder().UseNServiceBusBridge(configuration);

        return (configuration, transport);
    }

    public sealed class LateCustomCheck() : CustomCheck("Late", "Tests")
    {
        public override Task<CheckResult> PerformCheck(CancellationToken cancellationToken = default) => CheckResult.Pass;
    }
}
