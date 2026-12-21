namespace NServiceBus;

using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>
/// Extension methods to register the bridge with the service collection.
/// </summary>
public static class BridgeServiceCollectionExtensions
{
    /// <summary>
    /// Registers the bridge with the service collection so that it starts and stops with the host.
    /// </summary>
    /// <remarks>
    /// The transports, their names, and the custom checks are registered when this method is called, so the bridge
    /// configuration must be complete before the call. Adding a transport or a custom check, or renaming a transport,
    /// afterwards throws an <see cref="InvalidOperationException"/>. Only one bridge can be registered per service collection.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceCollection"/> to add the bridge to.</param>
    /// <param name="bridgeConfiguration">The <see cref="BridgeConfiguration"/> defining the bridged transports and endpoints.</param>
    public static void AddNServiceBusBridge(this IServiceCollection services, BridgeConfiguration bridgeConfiguration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(bridgeConfiguration);

        // The bridge services are not keyed, so a second bridge would replace parts of the first one.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(IStartableBridge)))
        {
            throw new InvalidOperationException("A bridge has already been registered with this service collection. Only one bridge can be registered per service collection.");
        }

        services.AddSingleton(sp => bridgeConfiguration.FinalizeConfiguration(sp.GetRequiredService<ILogger<BridgeConfiguration>>()))
            .AddHostedService<BridgeHostedService>()
            .AddSingleton<IStartableBridge, StartableBridge>()
            .AddSingleton<EndpointProxyFactory>()
            .AddSingleton<SubscriptionManager>()
            .AddSingleton<EndpointRegistry>()
            .AddSingleton<IEndpointRegistry>(sp => sp.GetRequiredService<EndpointRegistry>())
            .AddSingleton<IMessageShovel, MessageShovel>()
            .AddHostedService<HeartbeatSenderBackgroundService>()
            .AddHostedService<CustomChecksBackgroundService>();

        bridgeConfiguration.Register(services);
    }
}
