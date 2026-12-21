namespace NServiceBus;

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Performance.TimeToBeReceived;
using Routing;
using ServiceControl.Plugin.CustomChecks.Messages;
using Transport;

class CustomCheckServiceControlBackend(
    string destinationQueue,
    IMessageDispatcher messageDispatcher)
{
    public async Task Send(ReportCustomCheckResult messageToSend, TimeSpan? timeToLive = null, CancellationToken cancellationToken = default)
    {
        using var bufferWriter = new ArrayPoolBufferWriter<byte>();
        var writer = new Utf8JsonWriter(bufferWriter);
        await using var _ = writer.ConfigureAwait(false);
        JsonSerializer.Serialize(writer, messageToSend, CustomCheckMessagesJsonContext.Default.ReportCustomCheckResult);
        await Send(bufferWriter.WrittenMemory, MessageType, timeToLive, cancellationToken).ConfigureAwait(false);
    }

    static readonly string MessageType = typeof(ReportCustomCheckResult).FullName!;

    Task Send(ReadOnlyMemory<byte> body, string messageType, TimeSpan? timeToBeReceived, CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>
        {
            [Headers.EnclosedMessageTypes] = messageType,
            [Headers.ContentType] = ContentTypes.Json,
            [Headers.MessageIntent] = nameof(MessageIntent.Send)
        };

        var outgoingMessage = new OutgoingMessage(Guid.NewGuid().ToString(), headers, body);

        var dispatchProperties = new DispatchProperties();

        if (timeToBeReceived != null)
        {
            dispatchProperties.DiscardIfNotReceivedBefore = new DiscardIfNotReceivedBefore(timeToBeReceived.Value);
        }

        var operation =
            new TransportOperation(outgoingMessage, new UnicastAddressTag(destinationQueue), dispatchProperties);
        return messageDispatcher.Dispatch(new TransportOperations(operation), new TransportTransaction(),
            cancellationToken);
    }
}