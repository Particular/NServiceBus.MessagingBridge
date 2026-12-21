#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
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

        Assert.That(exception!.Message, Does.Contain("before calling AddNServiceBusBridge"));
    }

    [Test]
    public void Adding_a_custom_check_after_registration_throws()
    {
        var (configuration, _) = RegisteredConfiguration();

        var exception = Assert.Throws<InvalidOperationException>(configuration.AddCustomCheck<LateCustomCheck>);

        Assert.That(exception!.Message, Does.Contain("before calling AddNServiceBusBridge"));
    }

    [Test]
    public void Renaming_a_transport_after_registration_throws()
    {
        var (_, transport) = RegisteredConfiguration();

        var exception = Assert.Throws<InvalidOperationException>(() => transport.Name = "renamed");

        Assert.That(exception!.Message, Does.Contain("'left'").And.Contain("before calling AddNServiceBusBridge"));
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

    [Test]
    public void Registering_a_second_bridge_throws()
    {
        var services = new ServiceCollection();
        services.AddNServiceBusBridge(new BridgeConfiguration());

        var exception = Assert.Throws<InvalidOperationException>(() => services.AddNServiceBusBridge(new BridgeConfiguration()));

        Assert.That(exception!.Message, Does.Contain("already been registered"));
    }

    [Test]
    public void The_obsolete_host_application_builder_extension_registers_the_bridge()
    {
        var transport = new BridgeTransport(new LearningTransport()) { Name = "left" };
        var configuration = new BridgeConfiguration();
        configuration.AddTransport(transport);
        var builder = Host.CreateApplicationBuilder();

#pragma warning disable CS0618 // Type or member is obsolete
        builder.UseNServiceBusBridge(configuration);
#pragma warning restore CS0618 // Type or member is obsolete

        using (Assert.EnterMultipleScope())
        {
            Assert.That(builder.Services.Count(descriptor => descriptor.ServiceType == typeof(IStartableBridge)), Is.EqualTo(1));
            Assert.That(transport.IsRegistered, Is.True);
        }
    }

    [Test]
    public void The_host_builder_extension_registers_the_bridge()
    {
        var transport = new BridgeTransport(new LearningTransport()) { Name = "left" };
        IServiceCollection? services = null;

        using var host = Host.CreateDefaultBuilder()
            .UseNServiceBusBridge(configuration => configuration.AddTransport(transport))
            .ConfigureServices(serviceCollection => services = serviceCollection)
            .Build();

        AssertBridgeRegistered(services, transport);
    }

    [Test]
    public void The_host_builder_extension_with_context_registers_the_bridge()
    {
        var transport = new BridgeTransport(new LearningTransport()) { Name = "left" };
        HostBuilderContext? receivedContext = null;
        IServiceCollection? services = null;

        using var host = Host.CreateDefaultBuilder()
            .UseNServiceBusBridge((context, configuration) =>
            {
                receivedContext = context;
                configuration.AddTransport(transport);
            })
            .ConfigureServices(serviceCollection => services = serviceCollection)
            .Build();

        Assert.That(receivedContext?.Configuration, Is.Not.Null);
        AssertBridgeRegistered(services, transport);
    }

    static void AssertBridgeRegistered(IServiceCollection? services, BridgeTransport transport)
    {
        Assert.That(services, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(services!.Count(descriptor => descriptor.ServiceType == typeof(IStartableBridge)), Is.EqualTo(1));
            Assert.That(transport.IsRegistered, Is.True);
        }
    }

    static (BridgeConfiguration Configuration, BridgeTransport Transport) RegisteredConfiguration()
    {
        var transport = new BridgeTransport(new LearningTransport()) { Name = "left" };
        var configuration = new BridgeConfiguration();
        configuration.AddTransport(transport);

        new ServiceCollection().AddNServiceBusBridge(configuration);

        return (configuration, transport);
    }

    public sealed class LateCustomCheck() : CustomCheck("Late", "Tests")
    {
        public override Task<CheckResult> PerformCheck(CancellationToken cancellationToken = default) => CheckResult.Pass;
    }
}
