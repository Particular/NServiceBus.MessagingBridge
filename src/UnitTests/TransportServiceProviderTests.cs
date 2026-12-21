#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NServiceBus;
using NServiceBus.Transport;
using NUnit.Framework;

[TestFixture]
public class TransportServiceProviderTests
{
    [Test]
    public async Task Each_transport_resolves_its_own_services_and_the_host_services_keyed_by_its_name()
    {
        var storageDirectory = Path.Combine(Path.GetTempPath(), "bridge-transport-service-provider", Guid.NewGuid().ToString("N"));
        var leftTransport = new ServiceRecordingTransport(Path.Combine(storageDirectory, "left"));
        var rightTransport = new ServiceRecordingTransport(Path.Combine(storageDirectory, "right"));

        try
        {
            var bridgeConfiguration = new BridgeConfiguration();

            var left = new BridgeTransport(leftTransport) { Name = "left", AutoCreateQueues = true };
            left.HasEndpoint("Sales");
            left.SendHeartbeatTo("Particular.ServiceControl", TimeSpan.FromMinutes(1));
            bridgeConfiguration.AddTransport(left);

            var right = new BridgeTransport(rightTransport) { Name = "right", AutoCreateQueues = true };
            right.HasEndpoint("Billing");
            bridgeConfiguration.AddTransport(right);

            var builder = Host.CreateApplicationBuilder();
            var leftHostService = new HostService();
            builder.Services.AddKeyedSingleton("MessagingBridge.left", leftHostService);
            builder.Services.AddNServiceBusBridge(bridgeConfiguration);

            using var host = builder.Build();
            await host.StartAsync();
            await host.StopAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(leftTransport.InitializedHosts, Is.SupersetOf(["Billing", "bridge-dispatcher-left", "MessagingBridge.left"]));
                Assert.That(rightTransport.InitializedHosts, Is.SupersetOf(["Sales", "bridge-dispatcher-right"]));
                Assert.That(leftTransport.ResolvedServices, Has.All.SameAs(leftTransport.RegisteredService));
                Assert.That(rightTransport.ResolvedServices, Has.All.SameAs(rightTransport.RegisteredService));
                Assert.That(leftTransport.ResolvedHostServices, Has.All.SameAs(leftHostService));
                Assert.That(rightTransport.ResolvedHostServices, Has.All.Null);
            }
        }
        finally
        {
            if (Directory.Exists(storageDirectory))
            {
                Directory.Delete(storageDirectory, recursive: true);
            }
        }
    }

    sealed class ServiceRecordingTransport(string storageDirectory)
        : TransportDefinition(TransportTransactionMode.SendsAtomicWithReceive, supportsDelayedDelivery: true, supportsPublishSubscribe: true, supportsTTBR: true)
    {
        public TransportService RegisteredService { get; } = new();
        public ConcurrentBag<string> InitializedHosts { get; } = [];
        public ConcurrentBag<TransportService?> ResolvedServices { get; } = [];
        public ConcurrentBag<HostService?> ResolvedHostServices { get; } = [];

        protected override void ConfigureServicesCore(IServiceCollection services) =>
            services.AddSingleton(RegisteredService);

        public override Task<TransportInfrastructure> Initialize(HostSettings hostSettings, ReceiveSettings[] receivers, string[] sendingAddresses, CancellationToken cancellationToken = default)
        {
            InitializedHosts.Add(hostSettings.Name);
            ResolvedServices.Add(hostSettings.ServiceProvider?.GetService<TransportService>());
            ResolvedHostServices.Add(hostSettings.ServiceProvider?.GetService<HostService>());

            return inner.Initialize(hostSettings, receivers, sendingAddresses, cancellationToken);
        }

        public override IReadOnlyCollection<TransportTransactionMode> GetSupportedTransactionModes() => inner.GetSupportedTransactionModes();

        readonly LearningTransport inner = new() { StorageDirectory = storageDirectory };
    }

    sealed class TransportService;

    sealed class HostService;
}
