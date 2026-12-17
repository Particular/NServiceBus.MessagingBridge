namespace NServiceBus;

using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>
/// Extension methods to configure the bridge for the .NET hosted applications builder.
/// </summary>
public static class HostApplicationBuilderExtensions
{
    /// <summary>
    /// Configures the host to start the bridge.
    /// </summary>
    public static IHostApplicationBuilder UseNServiceBusBridge(this IHostApplicationBuilder builder, BridgeConfiguration bridgeConfiguration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(bridgeConfiguration);

        _ = builder.Services.AddSingleton(sp => bridgeConfiguration.FinalizeConfiguration(sp.GetRequiredService<ILogger<BridgeConfiguration>>()))
            .AddHostedService<BridgeHostedService>()
            .AddSingleton<IStartableBridge, StartableBridge>()
            .AddSingleton<EndpointProxyFactory>()
            .AddSingleton<SubscriptionManager>()
            .AddSingleton<EndpointRegistry>()
            .AddSingleton<IEndpointRegistry>(sp => sp.GetRequiredService<EndpointRegistry>())
            .AddSingleton<IMessageShovel, MessageShovel>()
            .AddHostedService<HeartbeatSenderBackgroundService>()
            .AddHostedService<CustomChecksBackgroundService>();

        bridgeConfiguration.ConfigureCustomChecks(builder.Services);
        bridgeConfiguration.ConfigureTransportServices(builder.Services);

        return builder;
    }
}