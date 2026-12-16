namespace NServiceBus;

using System;
using Configuration.AdvancedExtensibility;
using Microsoft.Extensions.DependencyInjection;
using Settings;

static class TransportServices
{
    public static void AddTransportServices(this IServiceCollection services, BridgeTransport transportConfiguration)
    {
        var transportServices = new SettingsHolder().GetOrCreateKeyedServiceCollection(services, transportConfiguration.Name);

        transportConfiguration.TransportDefinition.ConfigureServices(transportServices);

        // Factories registered through the keyed collection receive the keyed provider, which Core does not expose otherwise.
        transportServices.AddSingleton(serviceProvider => new TransportServiceProvider(serviceProvider));
    }

    public static IServiceProvider GetTransportServiceProvider(this IServiceProvider serviceProvider, BridgeTransport transportConfiguration) =>
        serviceProvider.GetRequiredKeyedService<TransportServiceProvider>(new KeyedServiceKey(transportConfiguration.Name)).ServiceProvider;

    sealed class TransportServiceProvider(IServiceProvider serviceProvider)
    {
        public IServiceProvider ServiceProvider { get; } = serviceProvider;
    }
}
