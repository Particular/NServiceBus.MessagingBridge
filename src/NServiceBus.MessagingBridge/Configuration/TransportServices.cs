namespace NServiceBus;

using System;
using Configuration.AdvancedExtensibility;
using Microsoft.Extensions.DependencyInjection;

static class TransportServices
{
    public static void AddTransportServices(this IServiceCollection services, BridgeTransport transportConfiguration)
    {
        var serviceKey = ServiceKey(transportConfiguration);
        var transportServices = services.CreateKeyedServiceCollection(serviceKey);

        transportConfiguration.TransportDefinition.ConfigureServices(transportServices);

        // The adapter does not own the root provider, which disposes the services resolved through it.
        services.AddKeyedSingleton(serviceKey, (serviceProvider, _) => serviceProvider.GetKeyedServiceProvider(transportServices));

        transportConfiguration.IsRegistered = true;
    }

    public static IServiceProvider GetTransportServiceProvider(this IServiceProvider serviceProvider, BridgeTransport transportConfiguration) =>
        serviceProvider.GetRequiredKeyedService<IServiceProvider>(ServiceKey(transportConfiguration));

    // Prefixed so the key does not collide with the identifier of an NServiceBus endpoint in the same host.
    public static string ServiceKey(BridgeTransport transportConfiguration) => $"MessagingBridge.{transportConfiguration.Name}";
}
