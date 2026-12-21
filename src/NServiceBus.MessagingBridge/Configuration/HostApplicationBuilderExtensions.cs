namespace NServiceBus;

using System;
using Microsoft.Extensions.Hosting;
using Particular.Obsoletes;

/// <summary>
/// Extension methods to configure the bridge for the .NET hosted applications builder.
/// </summary>
public static class HostApplicationBuilderExtensions
{
    /// <summary>
    /// Configures the host to start the bridge.
    /// </summary>
    [ObsoleteMetadata(
        ReplacementTypeOrMember = "IServiceCollection.AddNServiceBusBridge(BridgeConfiguration)",
        TreatAsErrorFromVersion = "6",
        RemoveInVersion = "7")]
    [Obsolete("Use 'IServiceCollection.AddNServiceBusBridge(BridgeConfiguration)' instead. Will be treated as an error from version 6.0.0. Will be removed in version 7.0.0.", false)]
    public static IHostApplicationBuilder UseNServiceBusBridge(this IHostApplicationBuilder builder, BridgeConfiguration bridgeConfiguration)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddNServiceBusBridge(bridgeConfiguration);

        return builder;
    }
}
