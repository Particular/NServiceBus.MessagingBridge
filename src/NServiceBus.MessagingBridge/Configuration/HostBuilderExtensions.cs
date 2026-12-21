namespace NServiceBus;

using System;
using Microsoft.Extensions.Hosting;

/// <summary>
/// Extension methods to configure the bridge for the .NET generic host.
/// </summary>
public static class HostBuilderExtensions
{
    /// <summary>
    /// Configures the host to start the bridge.
    /// </summary>
    public static IHostBuilder UseNServiceBusBridge(this IHostBuilder hostBuilder, Action<BridgeConfiguration> bridgeConfigurationAction)
    {
        ArgumentNullException.ThrowIfNull(hostBuilder);
        ArgumentNullException.ThrowIfNull(bridgeConfigurationAction);

        return hostBuilder.UseNServiceBusBridge((_, rc) => bridgeConfigurationAction(rc));
    }

    /// <summary>
    /// Configures the host to start the bridge.
    /// </summary>
    public static IHostBuilder UseNServiceBusBridge(this IHostBuilder hostBuilder, Action<HostBuilderContext, BridgeConfiguration> bridgeConfigurationAction)
    {
        ArgumentNullException.ThrowIfNull(hostBuilder);
        ArgumentNullException.ThrowIfNull(bridgeConfigurationAction);

        hostBuilder.ConfigureServices((hostBuilderContext, serviceCollection) =>
        {
            var bridgeConfiguration = new BridgeConfiguration();

            bridgeConfigurationAction(hostBuilderContext, bridgeConfiguration);

            serviceCollection.AddNServiceBusBridge(bridgeConfiguration);
        });

        return hostBuilder;
    }
}