namespace NServiceBus;

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Performance.TimeToBeReceived;
using Routing;
using ServiceControl.Plugin.Heartbeat.Messages;
using Transport;

class HeartbeatServiceControlBackend(string destinationQueue, ReceiveAddresses? receiveAddresses)
{
    public Task Send(EndpointHeartbeat message, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher, CancellationToken cancellationToken = default) =>
        Send(message, HeartbeatMessagesJsonContext.Default.EndpointHeartbeat, timeToBeReceived, dispatcher, cancellationToken);

    public Task Send(RegisterEndpointStartup message, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher, CancellationToken cancellationToken = default) =>
        Send(message, HeartbeatMessagesJsonContext.Default.RegisterEndpointStartup, timeToBeReceived, dispatcher, cancellationToken);

    async Task Send<TMessage>(TMessage message, JsonTypeInfo<TMessage> typeInfo, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        using var bufferWriter = new ArrayPoolBufferWriter<byte>();
        var writer = new Utf8JsonWriter(bufferWriter);
        await using var _ = writer.ConfigureAwait(false);
        JsonSerializer.Serialize(writer, message, typeInfo);
        // Heartbeat messages are non-generic types, which have a full name.
        await Send(bufferWriter.WrittenMemory, typeof(TMessage).FullName!, timeToBeReceived, dispatcher, cancellationToken).ConfigureAwait(false);
    }

    Task Send(ReadOnlyMemory<byte> body, string messageType, TimeSpan timeToBeReceived, IMessageDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var headers = new Dictionary<string, string>
        {
            [Headers.EnclosedMessageTypes] = messageType,
            [Headers.ContentType] = ContentTypes.Json,
            [Headers.MessageIntent] = sendIntent
        };

        if (receiveAddresses != null)
        {
            headers[Headers.ReplyToAddress] = receiveAddresses.MainReceiveAddress;
        }

        var outgoingMessage = new OutgoingMessage(Guid.NewGuid().ToString(), headers, body);
        var properties = new DispatchProperties
        {
            DiscardIfNotReceivedBefore = new DiscardIfNotReceivedBefore(timeToBeReceived)
        };
        var operation = new TransportOperation(outgoingMessage, new UnicastAddressTag(destinationQueue), properties);
        return dispatcher.Dispatch(new TransportOperations(operation), new TransportTransaction(), cancellationToken);
    }

    readonly string sendIntent = MessageIntent.Send.ToString();
}