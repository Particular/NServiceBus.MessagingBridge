using System.Diagnostics.CodeAnalysis;
using NServiceBus;

interface IAddressMap
{
    void Add(BridgeTransport transport, BridgeEndpoint endpoint);

    bool TryTranslate(string targetTransport, string address, [NotNullWhen(true)] out string? bestMatch);
}
